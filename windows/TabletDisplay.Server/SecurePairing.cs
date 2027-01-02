using System.IO;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

internal sealed class SecurePairing : IDisposable
{
    internal static readonly SslApplicationProtocol TimingProtocol = new("displaysc-timing-v1");
    private const string Subject = "CN=DisplaySC Local TLS";
    private readonly X509Certificate2 cert;
    private readonly string tokenPath;
    public string Fingerprint => Convert.ToHexString(cert.GetCertHash(HashAlgorithmName.SHA256));
    public SecurePairing() : this(Subject, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplaySC", "paired-device.sha256")) { }
    private SecurePairing(string subject, string path)
    {
        tokenPath = path;
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        var matches = store.Certificates.Find(X509FindType.FindBySubjectDistinguishedName, subject, false);
        var existing = matches.Cast<X509Certificate2>().Where(c => c.HasPrivateKey && c.NotBefore <= DateTime.Now && c.NotAfter > DateTime.Now.AddDays(1))
            .OrderByDescending(c => c.NotAfter).FirstOrDefault();
        if (existing != null) { cert = existing; return; }
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        var oid = new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") };
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(oid, false));
        using var generated = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(10));
        byte[] pfx = generated.Export(X509ContentType.Pfx, "");
        try { cert = new X509Certificate2(pfx, "", X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet); store.Add(cert); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }
    public async Task<SslStream> OpenAsync(Stream transport, CancellationToken ct)
    {
        var ssl = new SslStream(transport, leaveInnerStreamOpen: false);
        try
        {
            await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions {
                ServerCertificate = cert, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                ClientCertificateRequired = false, CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                ApplicationProtocols = new List<SslApplicationProtocol> { TimingProtocol }
            }, ct);
            return ssl;
        }
        catch { ssl.Dispose(); throw; }
    }
    public async Task<bool> AuthenticateAsync(Stream stream, string code, CancellationToken ct, Action<TabletCapabilities>? onCapabilities = null, Action? onPreview = null)
    {
        var kind = new byte[1]; await stream.ReadExactlyAsync(kind, ct);
        if (kind[0] == (byte)'I')
        {
            // Certificate preview only. No credentials, no token, no VDD, no session.
            onPreview?.Invoke();
            await stream.WriteAsync(new byte[] { 0 }, ct);
            return false;
        }
        bool extended = kind[0] is (byte)'r' or (byte)'p' or (byte)'t';
        byte mode = extended ? (byte)char.ToUpperInvariant((char)kind[0]) : kind[0];
        bool paired = mode == (byte)'R', save = mode == (byte)'P';
        if (!paired && !save && mode != (byte)'T') return false;
        var value = new byte[paired ? 32 : 6]; await stream.ReadExactlyAsync(value, ct);
        bool ok;
        if (paired)
        {
            byte[]? hash = File.Exists(tokenPath) ? File.ReadAllBytes(tokenPath) : null;
            ok = hash != null && hash.Length == 32 && CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(value));
        }
        else ok = CryptographicOperations.FixedTimeEquals(value, Encoding.ASCII.GetBytes(code));
        CryptographicOperations.ZeroMemory(value);
        if (!ok)
        {
            await stream.WriteAsync(new byte[] { 0 }, ct);
            return false;
        }
        if (extended)
        {
            var caps = new byte[12]; await stream.ReadExactlyAsync(caps, ct);
            var parsed = TabletCapabilities.Parse(caps);
            if (parsed == null) { await stream.WriteAsync(new byte[] { 0 }, ct); return false; }
            onCapabilities?.Invoke(parsed);
        }
        if (save)
        {
            byte[] secret = RandomNumberGenerator.GetBytes(32);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(tokenPath)!);
                string temp = tokenPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.WriteAllBytes(temp, SHA256.HashData(secret)); File.Move(temp, tokenPath, true); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                byte[] response = new byte[33]; response[0] = 1; secret.CopyTo(response, 1);
                try { await stream.WriteAsync(response, ct); } finally { CryptographicOperations.ZeroMemory(response); }
                ServerLog.Info("신뢰 태블릿 페어링 저장 (기존 등록 교체)");
            }
            finally { CryptographicOperations.ZeroMemory(secret); }
        }
        else await stream.WriteAsync(new byte[] { 1 }, ct);
        return true;
    }
    public static async Task SelfTestAsync()
    {
        string subject = "CN=DisplaySC CI " + Guid.NewGuid().ToString("N");
        string path = Path.Combine(Path.GetTempPath(), "DisplaySC-test-" + Guid.NewGuid().ToString("N"));
        using var pairing = new SecurePairing(subject, path);
        try
        {
            async Task<byte[]?> Attempt(byte kind, byte[] value, bool expected, bool timing = false)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                listener.Start();
                try
                {
                    using var client = new System.Net.Sockets.TcpClient();
                    await client.ConnectAsync(System.Net.IPAddress.Loopback, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                    using var accepted = await listener.AcceptTcpClientAsync(timeout.Token);
                    TabletCapabilities? receivedCaps = null;
                    bool preview = false;
                    var serverAuth = Task.Run(async () => {
                        try {
                            using var server = await pairing.OpenAsync(accepted.GetStream(), timeout.Token);
                            if ((server.NegotiatedApplicationProtocol == TimingProtocol) != timing) throw new InvalidOperationException("ALPN negotiation test failed");
                            return await pairing.AuthenticateAsync(server, "123456", timeout.Token, caps => receivedCaps = caps, () => preview = true);
                        } catch (Exception ex) { ServerLog.Exception("TLS self-test server", ex); throw; }
                    });
                    using var tls = new SslStream(client.GetStream(), false, (_, remote, _, _) =>
                        remote != null && Convert.ToHexString(remote.GetCertHash(HashAlgorithmName.SHA256)) == pairing.Fingerprint);
                    await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {
                        TargetHost = "DisplaySC test", EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                        ApplicationProtocols = timing ? new List<SslApplicationProtocol> { TimingProtocol } : null
                    }, timeout.Token);
                    await tls.WriteAsync(new byte[] { kind }, timeout.Token);
                    await tls.WriteAsync(value, timeout.Token);
                    if (kind == (byte)'t')
                    {
                        var caps = new byte[12]; System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(caps, 2944);
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(caps.AsSpan(4), 1840);
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(caps.AsSpan(8), 120);
                        await tls.WriteAsync(caps, timeout.Token);
                    }
                    var response = new byte[1]; await tls.ReadExactlyAsync(response, timeout.Token);
                    byte[]? secret = null;
                    if (expected && kind == (byte)'P') { secret = new byte[32]; await tls.ReadExactlyAsync(secret, timeout.Token); }
                    if ((response[0] == 1) != expected || await serverAuth != expected)
                        throw new InvalidOperationException("TLS pairing self-test failed");
                    if (preview != (kind == (byte)'I')) throw new InvalidOperationException("TLS preview self-test failed");
                    if (kind == (byte)'t' && expected && receivedCaps != new TabletCapabilities(2944,1840,120)) throw new InvalidOperationException("TLS capability test failed");
                    return secret;
                }
                finally { listener.Stop(); }
            }
            await Attempt((byte)'I', Array.Empty<byte>(), false);
            if (File.Exists(path)) throw new InvalidOperationException("Certificate preview must not create a token");
            await Attempt((byte)'T', "000000"u8.ToArray(), false);
            await Attempt((byte)'T', "123456"u8.ToArray(), true);
            await Attempt((byte)'T', "123456"u8.ToArray(), true, timing: true);
            await Attempt((byte)'t', "123456"u8.ToArray(), true);
            if (File.Exists(path)) throw new InvalidOperationException("Temporary authentication persisted a key");
            var token = await Attempt((byte)'P', "123456"u8.ToArray(), true) ?? throw new InvalidOperationException("No pairing token");
            if (File.ReadAllBytes(path).SequenceEqual(token)) throw new InvalidOperationException("Pairing key stored without hashing");
            await Attempt((byte)'R', token, true);
            await Attempt((byte)'R', new byte[32], false);
            File.Delete(path);
            await Attempt((byte)'R', token, false);
            if (!LanDiscovery.SameSubnet(new byte[]{192,168,55,237}, new byte[]{255,255,255,0}, new byte[]{192,168,55,41}) ||
                LanDiscovery.SameSubnet(new byte[]{192,168,55,237}, new byte[]{255,255,255,0}, new byte[]{192,168,45,41}))
                throw new InvalidOperationException("LAN scope test failed");
            ServerLog.Info("Secure pairing self-test passed: TLS pin, temporary/code authentication, saved token, revocation, LAN scope.");
        }
        finally {
            File.Delete(path);
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            store.Remove(pairing.cert);
        }
    }
    public void Dispose() => cert.Dispose();
}
