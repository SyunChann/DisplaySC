using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TabletDisplay.Shared;

internal sealed class DxgiCaptureException(string operation, int code)
    : InvalidOperationException($"DXGI {operation} 실패: 0x{unchecked((uint)code):X8} ({code})")
{
    public bool Recoverable => code == unchecked((int)0x887A0001) // INVALID_CALL
        || code == unchecked((int)0x887A0026); // ACCESS_LOST
}

// Used only by the existing capture worker (or the serial path). Never switch
// to another monitor, reset the encoder, or reuse a failed frame.
internal sealed class RecoveringCapture : IDisposable
{
    private readonly DisplayInfo _display;
    private readonly ConversionMode _conversion;
    private readonly CancellationToken _token;
    private DesktopCapture? _capture;
    private long _retryWindow;
    private int _attempts;
    public RecoveringCapture(DisplayInfo display, ConversionMode conversion, CancellationToken token)
    {
        _display = display; _conversion = conversion; _token = token;
        _capture = new DesktopCapture(display, conversion);
    }
    public long LastAcquiredTick => _capture!.LastAcquiredTick;
    public double LastAcquireMs => _capture!.LastAcquireMs;
    public double LastReadbackMs => _capture!.LastReadbackMs;
    public double LastConversionMs => _capture!.LastConversionMs;

    public bool TryCaptureNv12(byte[] buffer, int width, int height, int timeoutMs)
    {
        try { return _capture!.TryCaptureNv12(buffer, width, height, timeoutMs); }
        catch (DxgiCaptureException ex) when (ex.Recoverable)
        {
            ServerLog.Warn(ex.Message + " — 캡처 객체 복구 시도");
            var previous = _capture;
            _capture = null;
            try { previous?.Dispose(); }
            catch (Exception cleanup) { ServerLog.Warn("DXGI 이전 캡처 정리: " + cleanup.Message); }
            Exception last = ex;
            long now = Stopwatch.GetTimestamp();
            if (_retryWindow == 0 || Stopwatch.GetElapsedTime(_retryWindow, now).TotalSeconds >= 30)
            {
                _retryWindow = now; _attempts = 0;
            }
            while (_attempts < 3)
            {
                _token.ThrowIfCancellationRequested();
                int attempt = ++_attempts;
                if (_token.WaitHandle.WaitOne(250 * attempt)) _token.ThrowIfCancellationRequested();
                // Before recreating DXGI, verify this exact source is still independent.
                if (!DisplayTopology.GetActive().Any(t => t.Independent &&
                    t.Source.Equals(_display.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("DXGI 복구 중 독립 가상 화면이 사라졌습니다.", last);
                try
                {
                    _capture = new DesktopCapture(_display, _conversion);
                    ServerLog.Info($"DXGI 캡처 재생성 완료 ({attempt}/3). 기존 세션 유지.");
                    return false;
                }
                catch (Exception retry)
                {
                    last = retry;
                    ServerLog.Warn($"DXGI 캡처 재생성 실패 ({attempt}/3): {retry.Message}");
                }
            }
            throw new InvalidOperationException("DXGI 캡처 복구 한도 초과. 재연결이 필요합니다.", last);
        }
    }

    public void Dispose() => _capture?.Dispose();
}

internal static partial class Program
{
    private const int NetworkWriteTimeoutSeconds = 12;
    private static async Task WritePacketAsync(NetworkStream stream, ReadOnlyMemory<byte> header,
        ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(NetworkWriteTimeoutSeconds));
        long started = Stopwatch.GetTimestamp();
        try
        {
            await stream.WriteAsync(header, timeout.Token);
            if (!payload.IsEmpty) await stream.WriteAsync(payload, timeout.Token);
            double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (elapsed >= 1000) ServerLog.Warn($"TCP 전송 정체 후 재개: {elapsed:F0}ms (패킷 {header.Length + payload.Length}바이트)");
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            // A partial TCP packet cannot be resent safely: end this connection so the next
            // session starts with a fresh header and keyframe.
            throw new TimeoutException($"TCP 영상 전송 {NetworkWriteTimeoutSeconds}초 시간 초과 (실측 {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}ms, 네트워크 또는 수신/디코더 정체)", ex);
        }
    }

    private static void ConfigureKeepAlive(TcpClient client)
    {
        try
        {
            client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 15);
            client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
            client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception ex) { ServerLog.Warn("TCP KeepAlive 세부 설정 실패: " + ex.Message); }
    }
}

// Handle-scoped power request, safe across async continuations. Never prevents
// explicit user sleep/lock. Only held while a client has authenticated.
internal sealed class SessionPowerRequest : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ReasonContext
    {
        public uint Version, Flags;
        public IntPtr SimpleReasonString;
        // Reserve the full native union (detailed reason is larger than the simple pointer).
        public uint ReservedId, ReservedCount;
        public IntPtr ReservedStrings;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle PowerCreateRequest(ref ReasonContext context);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerSetRequest(SafeFileHandle handle, int type);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerClearRequest(SafeFileHandle handle, int type);
    private readonly SafeFileHandle _handle;
    private bool _system, _display;
    private SessionPowerRequest(SafeFileHandle handle) { _handle = handle; }

    public static SessionPowerRequest? TryCreate()
    {
        var reason = Marshal.StringToHGlobalUni("DisplaySC 태블릿 확장 화면 연결");
        SessionPowerRequest? request = null;
        try
        {
            var context = new ReasonContext { Version = 0, Flags = 1, SimpleReasonString = reason };
            var handle = PowerCreateRequest(ref context);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                ServerLog.Warn($"절전 방지 요청 생성 실패: Win32 {error}");
                return null;
            }
            request = new SessionPowerRequest(handle);
            request._system = PowerSetRequest(handle, 1);
            request._display = PowerSetRequest(handle, 0);
            ServerLog.Info($"연결 중 절전 방지: 시스템={request._system}, 화면={request._display}");
            return request;
        }
        catch (Exception ex)
        {
            request?.Dispose();
            ServerLog.Warn("절전 방지 요청 실패: " + ex.Message);
            return null;
        }
        finally { Marshal.FreeHGlobal(reason); }
    }
    public void Dispose()
    {
        try
        {
            if (_system) PowerClearRequest(_handle, 1);
            if (_display) PowerClearRequest(_handle, 0);
        }
        finally { _handle.Dispose(); }
    }
}
