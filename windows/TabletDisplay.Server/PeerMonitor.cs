using System.Net;
using System.Net.Sockets;

internal static class ReconnectGracePolicy
{
    public const int Seconds = 15;
    public static bool ShouldHold(bool enabled, bool streaming, bool transportFailure, bool allowsGrace, bool stopping)
        => enabled && streaming && transportFailure && allowsGrace && !stopping;
}

// Optional post-auth client control. Old clients send no control byte; EOF is
// treated as unexpected. ASCII D (0x44) denotes an explicit user/app stop.
internal sealed class PeerMonitor
{
    private int _reason; // 0 active, 1 EOF/error, 2 explicit stop, 3 invalid control
    public bool Ended => Volatile.Read(ref _reason) != 0;
    public bool EndedUnexpectedly => Volatile.Read(ref _reason) == 1;
    public bool AllowsGrace => Volatile.Read(ref _reason) is 0 or 1;
    public string Description => Volatile.Read(ref _reason) switch
    {
        1 => "태블릿 TCP 연결 종료 (예기치 않은 연결 끊김)",
        2 => "태블릿 수동 연결 종료",
        3 => "알 수 없는 클라이언트 제어 데이터",
        _ => "전송 종료"
    };
    public Task Completion { get; }
    public bool TimingEnabled { get; }
    private ClockProbe? _probe;
    public ClockProbe? TakeClockProbe() => Interlocked.Exchange(ref _probe, null);

    public PeerMonitor(TcpClient client, CancellationTokenSource session)
    {
        Completion = WatchAsync(client.GetStream(), session);
    }

    public PeerMonitor(Stream stream, CancellationTokenSource session, bool timingEnabled = false)
    {
        TimingEnabled = timingEnabled;
        Completion = WatchAsync(stream, session);
    }

    private async Task WatchAsync(Stream stream, CancellationTokenSource session)
    {
        try
        {
            var data = new byte[1];
            while (!session.IsCancellationRequested)
            {
                int count = await stream.ReadAsync(data, session.Token);
                if (session.IsCancellationRequested) return;
                if (TimingEnabled && count == 1 && data[0] == (byte)'C')
                {
                    var timestamp = new byte[8];
                    await stream.ReadExactlyAsync(timestamp, session.Token);
                    Interlocked.Exchange(ref _probe, new ClockProbe(BitConverter.ToInt64(timestamp), ClockTelemetry.NowUs()));
                    continue;
                }
                Volatile.Write(ref _reason, count == 0 ? 1 : data[0] == (byte)'D' ? 2 : 3);
                break;
            }
        }
        catch (Exception) when (session.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            Volatile.Write(ref _reason, 1);
            ServerLog.Warn("TCP 수신/연결 상태 오류: " + ex.Message);
        }
        try { session.Cancel(); } catch (ObjectDisposedException) { }
    }

    public static async Task SelfTestAsync()
    {
        static async Task VerifyAsync(int control, bool unexpected, bool allowed)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, limit.Token);
                using var server = await listener.AcceptTcpClientAsync(limit.Token);
                using var session = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
                var monitor = new PeerMonitor(server, session);
                if (control < 0) client.Client.Shutdown(SocketShutdown.Send);
                else
                {
                    await client.GetStream().WriteAsync(new byte[] { (byte)control }, limit.Token);
                    client.Client.Shutdown(SocketShutdown.Send);
                }
                await monitor.Completion.WaitAsync(limit.Token);
                if (!monitor.Ended || monitor.EndedUnexpectedly != unexpected || monitor.AllowsGrace != allowed ||
                    !session.IsCancellationRequested)
                    throw new InvalidOperationException("TCP 종료 제어 테스트 실패");
            }
            finally { listener.Stop(); }
        }
        await VerifyAsync('D', false, false);
        await VerifyAsync(-1, true, true);
        await VerifyAsync('X', false, false);
        await VerifyAsync('C', false, false); // timing not negotiated
        using (var session = new CancellationTokenSource())
        {
            var control = new byte[10]; control[0] = (byte)'C';
            BitConverter.TryWriteBytes(control.AsSpan(1), 12345L);
            control[9] = (byte)'D';
            using var stream = new MemoryStream(control);
            var monitor = new PeerMonitor(stream, session, timingEnabled: true);
            await monitor.Completion;
            var probe = monitor.TakeClockProbe();
            if (probe?.ClientSentUs != 12345L || monitor.TakeClockProbe() != null ||
                !monitor.Ended || monitor.AllowsGrace || monitor.EndedUnexpectedly)
                throw new InvalidOperationException("Clock probe / manual stop control test failed");
        }
        if (!ReconnectGracePolicy.ShouldHold(true, true, true, true, false) ||
            ReconnectGracePolicy.ShouldHold(false, true, true, true, false) ||
            ReconnectGracePolicy.ShouldHold(true, false, true, true, false) ||
            ReconnectGracePolicy.ShouldHold(true, true, false, true, false) ||
            ReconnectGracePolicy.ShouldHold(true, true, true, false, false) ||
            ReconnectGracePolicy.ShouldHold(true, true, true, true, true))
            throw new InvalidOperationException("재연결 유예 정책 테스트 실패");
        ServerLog.Info("Reconnect self-test passed: TCP manual/EOF/invalid control, grace policy.");
    }
}
