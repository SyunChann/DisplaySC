// TabletDisplay 자체 서버: DXGI Desktop Duplication 캡처 -> Media Foundation H.264 인코딩 -> TCP 전송
// 외부 스트리밍 프로그램(Sunshine/Moonlight 등)을 사용하지 않는다.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

internal sealed class Options
{
    public int DisplayIndex = 0;
    public int Fps = 60;
    public int Port = 47800;
    public int BitrateMbps = 40;
    public int Width = 0;   // 0 = 캡처 해상도 그대로
    public int Height = 0;
    public bool ListOnly = false;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} 뒤에 값이 필요합니다.");
            switch (args[i])
            {
                case "--display": o.DisplayIndex = int.Parse(Next()); break;
                case "--fps": o.Fps = Math.Clamp(int.Parse(Next()), 1, 144); break;
                case "--port": o.Port = int.Parse(Next()); break;
                case "--bitrate": o.BitrateMbps = Math.Clamp(int.Parse(Next()), 1, 200); break;
                case "--width": o.Width = int.Parse(Next()); break;
                case "--height": o.Height = int.Parse(Next()); break;
                case "--list": o.ListOnly = true; break;
                case "--help":
                    Console.WriteLine("사용법: TabletDisplay.Server [--list] [--display N] [--fps 1..144] [--port 47800] [--bitrate Mbps] [--width W --height H]");
                    Environment.Exit(0); break;
                default: throw new ArgumentException($"알 수 없는 옵션: {args[i]} (--help 참고)");
            }
        }
        return o;
    }
}

internal sealed record DisplayInfo(int Index, IDXGIAdapter1 Adapter, IDXGIOutput1 Output, string Name, int Width, int Height);

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Options opt;
        try { opt = Options.Parse(args); }
        catch (Exception ex) { Console.Error.WriteLine($"[오류] {ex.Message}"); return 2; }

        var displays = EnumerateDisplays();
        Console.WriteLine("== 디스플레이 목록 ==");
        foreach (var d in displays)
            Console.WriteLine($"  [{d.Index}] {d.Name}  {d.Width}x{d.Height}");
        if (opt.ListOnly) return 0;
        if (opt.DisplayIndex < 0 || opt.DisplayIndex >= displays.Count)
        {
            Console.Error.WriteLine($"[오류] --display {opt.DisplayIndex} 없음. 위 목록에서 고르세요. 가상 모니터를 켰다면 그 번호를 지정하세요.");
            return 2;
        }
        var display = displays[opt.DisplayIndex];
        int outW = opt.Width > 0 ? opt.Width & ~1 : display.Width & ~1;
        int outH = opt.Height > 0 ? opt.Height & ~1 : display.Height & ~1;
        Console.WriteLine($"선택: [{display.Index}] {display.Name} -> 전송 {outW}x{outH} @{opt.Fps}fps(목표), 비트레이트 {opt.BitrateMbps}Mbps");

        var listener = new TcpListener(IPAddress.Any, opt.Port);
        listener.Start();
        Console.WriteLine($"TCP {opt.Port} 대기 중. 태블릿 앱에서 이 PC의 IP를 입력하세요. (종료: Ctrl+C)");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        while (!cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(cts.Token); }
            catch (OperationCanceledException) { break; }
            client.NoDelay = true;
            Console.WriteLine($"클라이언트 연결: {client.Client.RemoteEndPoint}");
            try { await StreamToClientAsync(client, display, outW, outH, opt, cts.Token); }
            catch (Exception ex) { Console.Error.WriteLine($"[세션 종료] {ex.Message}"); }
            client.Dispose();
            Console.WriteLine("다음 연결 대기 중...");
        }
        listener.Stop();
        return 0;
    }

    private static List<DisplayInfo> EnumerateDisplays()
    {
        var list = new List<DisplayInfo>();
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        int index = 0;
        for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1 adapter).Success; a++)
        {
            for (uint o = 0; adapter.EnumOutputs(o, out IDXGIOutput output).Success; o++)
            {
                var desc = output.Description;
                var r = desc.DesktopCoordinates;
                list.Add(new DisplayInfo(index++, adapter, output.QueryInterface<IDXGIOutput1>(),
                    desc.DeviceName, r.Right - r.Left, r.Bottom - r.Top));
            }
        }
        return list;
    }

    private static async Task StreamToClientAsync(TcpClient client, DisplayInfo display, int outW, int outH, Options opt, CancellationToken ct)
    {
        using var capture = new DesktopCapture(display);
        using var encoder = new H264Encoder(outW, outH, opt.Fps, opt.BitrateMbps * 1_000_000);
        Console.WriteLine($"인코더: {encoder.Description}");
        var stream = client.GetStream();

        // 핸드셰이크 헤더 (docs/PROTOCOL.md)
        var header = new byte[24];
        "TDSP"u8.CopyTo(header);
        BitConverter.TryWriteBytes(header.AsSpan(4), (ushort)1);       // 버전
        BitConverter.TryWriteBytes(header.AsSpan(6), (ushort)1);       // 코덱 1=H.264
        BitConverter.TryWriteBytes(header.AsSpan(8), outW);
        BitConverter.TryWriteBytes(header.AsSpan(12), outH);
        BitConverter.TryWriteBytes(header.AsSpan(16), opt.Fps);
        BitConverter.TryWriteBytes(header.AsSpan(20), opt.BitrateMbps * 1_000_000);
        await stream.WriteAsync(header, ct);

        long frameIntervalTicks = Stopwatch.Frequency / opt.Fps;
        long nextTick = Stopwatch.GetTimestamp();
        long startTick = nextTick;
        long frameIndex = 0;
        var stats = new Stats();
        var nv12 = new byte[outW * outH * 3 / 2];

        while (!ct.IsCancellationRequested)
        {
            // 목표 fps 페이싱 (실측 fps는 통계로 표시, 보장 아님)
            long now = Stopwatch.GetTimestamp();
            if (now < nextTick)
            {
                int waitMs = (int)((nextTick - now) * 1000 / Stopwatch.Frequency);
                if (waitMs > 0) await Task.Delay(waitMs, ct);
            }
            nextTick = Math.Max(nextTick + frameIntervalTicks, Stopwatch.GetTimestamp());

            var capSw = Stopwatch.StartNew();
            bool got = capture.TryCaptureBgra(out IntPtr bgra, out int stride, timeoutMs: 100);
            if (!got) continue; // 화면 변화 없음: 이전 프레임 유지 (클라이언트가 마지막 화면 표시)
            stats.Captured++;
            unsafe { BgraToNv12((byte*)bgra, stride, display.Width, display.Height, nv12, outW, outH); }
            capture.ReleaseMapped();
            capSw.Stop();

            var encSw = Stopwatch.StartNew();
            long ptsUs = (Stopwatch.GetTimestamp() - startTick) * 1_000_000 / Stopwatch.Frequency;
            var packets = encoder.Encode(nv12, ptsUs, opt.Fps);
            encSw.Stop();
            stats.EncodeMsTotal += encSw.Elapsed.TotalMilliseconds;
            stats.EncodeCount++;

            foreach (var (data, key) in packets)
            {
                var fh = new byte[13];
                BitConverter.TryWriteBytes(fh.AsSpan(0), data.Length);
                BitConverter.TryWriteBytes(fh.AsSpan(4), ptsUs);
                fh[12] = key ? (byte)1 : (byte)0;
                await stream.WriteAsync(fh, ct);
                await stream.WriteAsync(data, ct);
                stats.BytesSent += 13 + data.Length;
                stats.FramesSent++;
            }
            frameIndex++;
            stats.MaybeReport(capSw.Elapsed.TotalMilliseconds);
        }
    }

    // BGRA(캡처) -> NV12(인코더 입력), BT.601 limited range. 해상도가 다르면 최근접 샘플링.
    private static unsafe void BgraToNv12(byte* src, int stride, int sw, int sh, byte[] dst, int dw, int dh)
    {
        fixed (byte* d = dst)
        {
            byte* yPlane = d;
            byte* uvPlane = d + dw * dh;
            for (int y = 0; y < dh; y++)
            {
                int sy = y * sh / dh;
                byte* row = src + sy * stride;
                for (int x = 0; x < dw; x++)
                {
                    int sx = x * sw / dw;
                    byte* p = row + sx * 4;
                    int b = p[0], g = p[1], r = p[2];
                    yPlane[y * dw + x] = (byte)Math.Clamp(((66 * r + 129 * g + 25 * b + 128) >> 8) + 16, 0, 255);
                    if ((y & 1) == 0 && (x & 1) == 0)
                    {
                        int u = ((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128;
                        int v = ((112 * r - 94 * g - 18 * b + 128) >> 8) + 128;
                        int uvIndex = (y / 2) * dw + x;
                        uvPlane[uvIndex] = (byte)Math.Clamp(u, 0, 255);
                        uvPlane[uvIndex + 1] = (byte)Math.Clamp(v, 0, 255);
                    }
                }
            }
        }
    }

    private sealed class Stats
    {
        public long Captured, FramesSent, BytesSent, EncodeCount;
        public double EncodeMsTotal;
        private long _lastReport = Stopwatch.GetTimestamp();
        private long _lastCaptured, _lastSent, _lastBytes, _lastEncodeCount;
        private double _lastEncodeMs;

        public void MaybeReport(double lastCaptureMs)
        {
            long now = Stopwatch.GetTimestamp();
            double sec = (now - _lastReport) / (double)Stopwatch.Frequency;
            if (sec < 1.0) return;
            double capFps = (Captured - _lastCaptured) / sec;
            double sentFps = (FramesSent - _lastSent) / sec;
            double mbps = (BytesSent - _lastBytes) * 8 / sec / 1_000_000.0;
            long encN = EncodeCount - _lastEncodeCount;
            double encMs = encN > 0 ? (EncodeMsTotal - _lastEncodeMs) / encN : 0;
            Console.WriteLine($"[실측] 캡처 {capFps:F1}fps, 전송 {sentFps:F1}fps, 인코딩 평균 {encMs:F2}ms, 전송 {mbps:F1}Mbps (최근 캡처+변환 {lastCaptureMs:F2}ms)");
            _lastReport = now; _lastCaptured = Captured; _lastSent = FramesSent;
            _lastBytes = BytesSent; _lastEncodeCount = EncodeCount; _lastEncodeMs = EncodeMsTotal;
        }
    }
}

/// <summary>DXGI Desktop Duplication 캡처. 스테이징 텍스처로 복사해 CPU에서 읽는다.</summary>
internal sealed class DesktopCapture : IDisposable
{
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIOutputDuplication _duplication;
    private ID3D11Texture2D? _staging;
    private bool _mapped;
    private bool _frameHeld;

    public DesktopCapture(DisplayInfo display)
    {
        var hr = D3D11.D3D11CreateDevice(display.Adapter, DriverType.Unknown,
            DeviceCreationFlags.BgraSupport, new[] { FeatureLevel.Level_11_0 },
            out _device, out _context);
        if (hr.Failure) throw new InvalidOperationException($"D3D11 디바이스 생성 실패: {hr}");
        _duplication = display.Output.DuplicateOutput(_device);
    }

    public bool TryCaptureBgra(out IntPtr data, out int stride, int timeoutMs)
    {
        data = IntPtr.Zero; stride = 0;
        var hr = _duplication.AcquireNextFrame((uint)timeoutMs, out _, out IDXGIResource resource);
        if (hr.Failure) return false; // 타임아웃(변화 없음) 또는 액세스 손실
        _frameHeld = true;
        using var texture = resource.QueryInterface<ID3D11Texture2D>();
        resource.Dispose();
        var desc = texture.Description;
        if (_staging == null || _staging.Description.Width != desc.Width || _staging.Description.Height != desc.Height)
        {
            _staging?.Dispose();
            _staging = _device.CreateTexture2D(new Texture2DDescription
            {
                Width = desc.Width, Height = desc.Height, MipLevels = 1, ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Staging, BindFlags = BindFlags.None,
                CPUAccessFlags = CpuAccessFlags.Read, MiscFlags = ResourceOptionFlags.None,
            });
        }
        _context.CopyResource(_staging, texture);
        var mapped = _context.Map(_staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        _mapped = true;
        data = mapped.DataPointer;
        stride = (int)mapped.RowPitch;
        return true;
    }

    public void ReleaseMapped()
    {
        if (_mapped && _staging != null) { _context.Unmap(_staging, 0); _mapped = false; }
        if (_frameHeld) { _duplication.ReleaseFrame(); _frameHeld = false; }
    }

    public void Dispose()
    {
        ReleaseMapped();
        _staging?.Dispose();
        _duplication.Dispose();
        _context.Dispose();
        _device.Dispose();
    }
}
