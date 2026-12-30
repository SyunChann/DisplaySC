using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

internal sealed class LanDiscovery : IDisposable
{
    public const int Port = 47801;
    private readonly UdpClient receiver;
    private readonly UdpClient sender;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private readonly byte[] local, mask;
    private readonly string fingerprint, name;
    private readonly int tcpPort;
    public LanDiscovery(IPAddress address, string fingerprint, int tcpPort)
    {
        this.fingerprint = fingerprint; this.tcpPort = tcpPort; local = address.GetAddressBytes();
        mask = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .First(a => a.Address.Equals(address)).IPv4Mask.GetAddressBytes();
        name = Convert.ToBase64String(Encoding.UTF8.GetBytes(Environment.MachineName));
        receiver = new UdpClient(AddressFamily.InterNetwork);
        sender = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            receiver.Client.ExclusiveAddressUse = true;
            receiver.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            sender.Client.Bind(new IPEndPoint(address, 0));
            loop = RunAsync();
        }
        catch { receiver.Dispose(); sender.Dispose(); stop.Dispose(); throw; }
    }
    private async Task RunAsync()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var packet = await receiver.ReceiveAsync(stop.Token);
                byte[] remote = packet.RemoteEndPoint.Address.GetAddressBytes();
                if (!SameSubnet(local, mask, remote) || packet.Buffer.Length != 41) continue;
                string query = Encoding.ASCII.GetString(packet.Buffer);
                if (!query.StartsWith("DSC_FIND:") || !query.AsSpan(9).ToString().All(char.IsAsciiHexDigit)) continue;
                string response = $"DSC_PC:{query[9..]}:{tcpPort}:{fingerprint}:{name}";
                await sender.SendAsync(Encoding.ASCII.GetBytes(response), packet.RemoteEndPoint, stop.Token);
            }
        }
        catch (Exception ex) when (!stop.IsCancellationRequested) { ServerLog.Warn("LAN PC 검색 중단: " + ex.Message); }
        catch (Exception) when (stop.IsCancellationRequested) { }
    }
    internal static bool SameSubnet(byte[] local, byte[] mask, byte[] remote)
        => local.Length == 4 && mask.Length == 4 && remote.Length == 4 &&
           Enumerable.Range(0,4).All(i => (local[i] & mask[i]) == (remote[i] & mask[i]));
    public void Dispose()
    {
        stop.Cancel(); receiver.Dispose(); sender.Dispose();
        try { loop.GetAwaiter().GetResult(); } catch { }
        stop.Dispose();
    }
}
