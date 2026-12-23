// TabletDisplay 자체 서버: DXGI Desktop Duplication 캡처 -> Media Foundation H.264 인코딩 -> TCP 전송
// 외부 스트리밍 프로그램(Sunshine/Moonlight 등)을 사용하지 않는다.
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Vortice;
using TabletDisplay.Shared;
using System.Security.Cryptography;
using System.Text;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

internal sealed class Options
{
    public int DisplayIndex = -1;
    public string? DisplayName;
    public string Bind = "127.0.0.1";
    public string Token = Environment.GetEnvironmentVariable("DISPLAYSC_TOKEN") ?? "";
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
                case "--source": o.DisplayName = Next(); break;
                case "--bind": o.Bind = Next(); break;
                case "--fps": o.Fps = Math.Clamp(int.Parse(Next()), 1, 144); break;
                case "--port": o.Port = int.Parse(Next()); break;
                case "--bitrate": o.BitrateMbps = Math.Clamp(int.Parse(Next()), 1, 200); break;
                case "--width": o.Width = int.Parse(Next()); break;
                case "--height": o.Height = int.Parse(Next()); break;
                case "--list": o.ListOnly = true; break;
                case "--help":
                    Console.WriteLine("사용법: TabletDisplay.Server [--list] [--source GDI이름 | --display N] [--bind IPv4] [--fps 1..144] [--port 47800] [--bitrate Mbps] [--width W --height H]");
                    Environment.Exit(0); break;
                default: throw new ArgumentException($"알 수 없는 옵션: {args[i]} (--help 참고)");
            }
        }
        if (o.Port is < 1024 or > 65535) throw new ArgumentException("포트 범위 오류");
        if (!o.ListOnly && (o.Token.Length != 6 || !o.Token.All(char.IsAsciiDigit))) throw new ArgumentException("DISPLAYSC_TOKEN 환경 변수에 6자리 연결 코드를 설정하세요.");
        return o;
    }
}

internal sealed record DisplayInfo(int Index, IDXGIAdapter1 Adapter, IDXGIOutput1 Output, string Name,
    int Width, int Height, int Left, int Top)
{
    // 데스크톱 좌표 원점(0,0)에 있는 디스플레이가 주 모니터다.
    public bool IsPrimary => Left == 0 && Top == 0;
    public string Describe() =>
        $"[{Index}] {Name} {Width}x{Height} 위치({Left},{Top}){(IsPrimary ? " [주 모니터]" : " [보조 모니터]")}";
}

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ServerLog.Error($"처리되지 않은 예외: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ServerLog.Exception("관찰되지 않은 작업 예외", e.Exception);
            e.SetObserved();
        };
        ServerLog.Info($"TabletDisplay.Server 시작 (인자: {string.Join(' ', args)}), 로그: {ServerLog.FilePath}");
        try
        {
            return await RunAsync(args);
        }
        catch (Exception ex)
        {
            ServerLog.Exception("치명적 오류로 종료", ex);
            PauseBeforeExit();
            return 1;
        }
    }

    // 더블클릭/cmd 실행 시 오류를 읽을 수 있게 창을 바로 닫지 않는다.
    private static void PauseBeforeExit()
    {
        if (Console.IsInputRedirected) return;
        Console.WriteLine("오류가 발생했습니다. 위 내용과 server.log를 확인하세요. Enter를 누르면 종료합니다.");
        try { Console.ReadLine(); } catch { }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        Options opt;
        try { opt = Options.Parse(args); }
        catch (Exception ex) { ServerLog.Error($"옵션 오류: {ex.Message}"); PauseBeforeExit(); return 2; }

        var displays = EnumerateDisplays();
        ServerLog.Info("== 디스플레이 목록 ==");
        foreach (var d in displays)
            ServerLog.Info($"  {d.Describe()}");
        var topology = DisplayTopology.GetActive();
        foreach (var t in topology) ServerLog.Info($"  {t} · 기술={t.Technology}, 연결 대상={t.TargetCount} · {(t.Independent ? "독립 가상 화면" : "전송 제외")}");
        ServerLog.Info("독립 가상 화면만 전송합니다. 주 모니터/기존 물리 화면/복제는 제외됩니다.");
        if (opt.ListOnly) return 0;
        if (opt.DisplayName != null)
            opt.DisplayIndex = displays.FindIndex(d => d.Name.Equals(opt.DisplayName, StringComparison.OrdinalIgnoreCase));
        else if (opt.DisplayIndex < 0)
        {
            var matches = displays.Where(d => !d.IsPrimary && topology.Any(t => t.Independent && t.Source.Equals(d.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matches.Length == 1) opt.DisplayIndex = matches[0].Index;
        }
        if (opt.DisplayIndex < 0 || opt.DisplayIndex >= displays.Count)
        {
            ServerLog.Error($"--display {opt.DisplayIndex} 없음. 위 목록에서 고르세요. 가상 모니터를 켰다면 그 번호를 지정하세요.");
            PauseBeforeExit();
            return 2;
        }
        var display = displays[opt.DisplayIndex];
        var target = topology.SingleOrDefault(t => t.Independent && t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase));
        if (display.IsPrimary || target == null)
            throw new InvalidOperationException("독립적인 가상 확장 모니터가 아닙니다. Windows 디스플레이에서 확장 및 VDD를 확인하세요.");
        if (target.RefreshHz > 0 && opt.Fps > target.RefreshHz + 0.5)
            throw new InvalidOperationException($"목표 FPS {opt.Fps}가 실제 가상 화면 주사율 {target.RefreshHz:F1}Hz보다 높습니다.");
        if ((opt.Width != 0 && opt.Width != display.Width) || (opt.Height != 0 && opt.Height != display.Height))
            throw new InvalidOperationException("전송 크기는 실제 확장 화면과 같아야 합니다. Windows 디스플레이 설정에서 해상도를 변경하세요.");
        int outW = display.Width;
        int outH = display.Height;
        if (outW < 2 || outH < 2 || outW > 3840 || outH > 2160 || outW % 2 != 0 || outH % 2 != 0)
            throw new InvalidOperationException("지원되는 짝수 해상도(최대 3840×2160)를 선택하세요.");
        ServerLog.Info($"선택된 디스플레이: {display.Describe()} -> 전송 {outW}x{outH} @{opt.Fps}fps(목표), 비트레이트 {opt.BitrateMbps}Mbps");

        if (!IPAddress.TryParse(opt.Bind, out var bind) || bind.AddressFamily != AddressFamily.InterNetwork || bind.Equals(IPAddress.Any))
            throw new ArgumentException("--bind에는 실제 IPv4 주소 또는 127.0.0.1을 입력하세요.");
        var listener = new TcpListener(bind, opt.Port);
        listener.Start();
        ServerLog.Info($"TCP {bind}:{opt.Port} 대기 중. 태블릿 앱에서 이 PC의 IP를 입력하세요. (종료: Ctrl+C)");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        while (!cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(cts.Token); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                ServerLog.Exception("연결 수락 실패, 계속 대기", ex);
                await Task.Delay(500, cts.Token).ContinueWith(_ => { });
                continue;
            }
            try
            {
                client.NoDelay = true;
                ServerLog.Info($"클라이언트 연결: {client.Client.RemoteEndPoint}");
                using (var authTimeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
                {
                    authTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                    var auth = new byte[6];
                    await client.GetStream().ReadExactlyAsync(auth, authTimeout.Token);
                    if (!CryptographicOperations.FixedTimeEquals(auth, Encoding.ASCII.GetBytes(opt.Token)))
                    {
                        ServerLog.Warn("연결 코드 불일치");
                        await Task.Delay(1000, cts.Token);
                        continue;
                    }
                }
                // Re-check topology on every connection. Never silently stream a different desktop.
                if (!DisplayTopology.GetActive().Any(t => t.Independent && t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("가상 화면 연결이 변경되었습니다. 서버를 다시 시작하세요.");
                await StreamToClientAsync(client, display, outW, outH, opt, cts.Token);
                ServerLog.Info("세션 정상 종료");
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { client.Dispose(); break; }
            catch (Exception ex)
            {
                // 세션 오류로 프로세스를 죽이지 않는다. 전체 스택을 로그에 남기고 다음 연결을 기다린다.
                ServerLog.Exception("세션 종료(오류)", ex);
            }
            finally { client.Dispose(); }
            if (!cts.IsCancellationRequested) ServerLog.Info("다음 연결 대기 중...");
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
                if (!desc.AttachedToDesktop) { output.Dispose(); continue; }
                var r = desc.DesktopCoordinates;
                var output1 = output.QueryInterface<IDXGIOutput1>();
                output.Dispose();
                list.Add(new DisplayInfo(index++, adapter, output1,
                    desc.DeviceName, r.Right - r.Left, r.Bottom - r.Top, r.Left, r.Top));
            }
        }
        return list;
    }

    private static async Task StreamToClientAsync(TcpClient client, DisplayInfo display, int outW, int outH, Options opt, CancellationToken ct)
    {
        ServerLog.Info($"세션 시작: 캡처 {display.Describe()} -> {outW}x{outH} @{opt.Fps}fps");
        using var encoder = new H264Encoder(outW, outH, opt.Fps, opt.BitrateMbps * 1_000_000);
        ServerLog.Info($"인코더: {encoder.Description}");
        var stream = client.GetStream();

        // 핸드셰이크 헤더 (docs/PROTOCOL.md)
        var header = new byte[24];
        "TDSP"u8.CopyTo(header);
        BitConverter.TryWriteBytes(header.AsSpan(4), (ushort)2);       // 버전
        BitConverter.TryWriteBytes(header.AsSpan(6), (ushort)1);       // 코덱 1=H.264
        BitConverter.TryWriteBytes(header.AsSpan(8), outW);
        BitConverter.TryWriteBytes(header.AsSpan(12), outH);
        BitConverter.TryWriteBytes(header.AsSpan(16), opt.Fps);
        BitConverter.TryWriteBytes(header.AsSpan(20), opt.BitrateMbps * 1_000_000);
        await stream.WriteAsync(header, ct);

        long frameIntervalTicks = Stopwatch.Frequency / opt.Fps;
        long startTick = Stopwatch.GetTimestamp();
        var stats = new Stats();
        using var pipeline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var pending = new BlockingCollection<RawFrame>(boundedCapacity: 1);
        var free = new ConcurrentQueue<byte[]>();
        for (int i = 0; i < 3; i++) free.Enqueue(new byte[checked(outW * outH * 3 / 2)]);

        // DXGI device/context and mapping remain on a single dedicated producer thread.
        // One pending raw frame limits latency. Only pre-encoder frames may be replaced.
        var captureTask = Task.Factory.StartNew(() =>
        {
            try
            {
                using var capture = new DesktopCapture(display);
                ServerLog.Info("DXGI 캡처 초기화 완료 (병렬 캡처/인코딩, 최신 프레임 큐 1)");
                long nextTick = Stopwatch.GetTimestamp();
                long lastTopologyCheck = 0;
                while (!pipeline.IsCancellationRequested)
                {
                    long now = Stopwatch.GetTimestamp();
                    if (now - lastTopologyCheck >= Stopwatch.Frequency)
                    {
                        if (!DisplayTopology.GetActive().Any(t => t.Independent && t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase)))
                            throw new InvalidOperationException("가상 확장 화면이 사라졌습니다.");
                        lastTopologyCheck = Stopwatch.GetTimestamp();
                    }
                    while ((now = Stopwatch.GetTimestamp()) < nextTick && !pipeline.IsCancellationRequested)
                    {
                        double remainingMs = (nextTick - now) * 1000.0 / Stopwatch.Frequency;
                        if (remainingMs > 1.5) pipeline.Token.WaitHandle.WaitOne(Math.Max(1, (int)remainingMs - 1));
                        else Thread.SpinWait(64);
                    }
                    if (pipeline.IsCancellationRequested) break;
                    nextTick = Math.Max(nextTick + frameIntervalTicks, Stopwatch.GetTimestamp());
                    var timer = Stopwatch.StartNew();
                    if (!capture.TryCaptureBgra(out IntPtr bgra, out int stride, out int capW, out int capH, timeoutMs: 30))
                        continue;
                    long pts = (Stopwatch.GetTimestamp() - startTick) * 1_000_000 / Stopwatch.Frequency;
                    byte[]? buffer = null;
                    try
                    {
                        Interlocked.Increment(ref stats.Captured);
                        if (capW != outW || capH != outH) throw new InvalidOperationException("실제 디스플레이 해상도가 변경되었습니다. 서버를 재시작하세요.");
                        if (!free.TryDequeue(out buffer))
                        {
                            Interlocked.Increment(ref stats.RawDropped);
                            continue;
                        }
                        unsafe { BgraToNv12((byte*)bgra, stride, capW, capH, buffer, outW, outH); }
                        Volatile.Write(ref stats.LastCaptureMs, timer.Elapsed.TotalMilliseconds);
                        var raw = new RawFrame(buffer, pts);
                        if (!pending.TryAdd(raw))
                        {
                            if (pending.TryTake(out var stale))
                            {
                                free.Enqueue(stale.Data);
                                Interlocked.Increment(ref stats.RawDropped);
                            }
                            if (!pending.TryAdd(raw))
                            {
                                Interlocked.Increment(ref stats.RawDropped);
                                continue;
                            }
                        }
                        buffer = null; // ownership transferred to consumer
                    }
                    finally
                    {
                        capture.ReleaseMapped();
                        if (buffer != null) free.Enqueue(buffer);
                    }
                }
            }
            finally { pending.CompleteAdding(); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        async Task SendPackets(List<(byte[] Data, bool KeyFrame, long PtsUs)> packets)
        {
            foreach (var (data, key, packetPts) in packets)
            {
                var fh = new byte[13];
                BitConverter.TryWriteBytes(fh.AsSpan(0), data.Length);
                BitConverter.TryWriteBytes(fh.AsSpan(4), packetPts);
                fh[12] = key ? (byte)1 : (byte)0;
                using var sendTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                sendTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                await stream.WriteAsync(fh, sendTimeout.Token);
                await stream.WriteAsync(data, sendTimeout.Token);
                stats.BytesSent += 13 + data.Length;
                stats.FramesSent++;
            }
        }

        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (client.Client.Poll(0, SelectMode.SelectRead) && client.Available == 0) break;
                if (!pending.TryTake(out var raw, 4, pipeline.Token))
                {
                    await SendPackets(encoder.PollOutput());
                    stats.MaybeReport();
                    if (pending.IsCompleted) break;
                    continue;
                }
                List<(byte[] Data, bool KeyFrame, long PtsUs)> packets;
                var encSw = Stopwatch.StartNew();
                try { packets = encoder.Encode(raw.Data, raw.PtsUs, opt.Fps); }
                finally { free.Enqueue(raw.Data); }
                stats.EncodeMsTotal += encSw.Elapsed.TotalMilliseconds;
                stats.EncodeCount++;
                await SendPackets(packets);
                stats.MaybeReport();
            }
        }
        finally
        {
            pipeline.Cancel();
            await captureTask;
        }
    }

    private sealed record RawFrame(byte[] Data, long PtsUs);

    // BGRA -> NV12, BT.601 limited range. Native-size capture only.
    // Process two rows / two pixels together and avoid per-pixel scaling divisions.
    private static unsafe void BgraToNv12(byte* src, int stride, int sw, int sh, byte[] dst, int dw, int dh)
    {
        if (src == null || sw != dw || sh != dh || dw < 2 || dh < 2 || (dw & 1) != 0 || (dh & 1) != 0 ||
            stride < dw * 4 || dst.Length != checked(dw * dh * 3 / 2))
            throw new ArgumentException("NV12 변환 버퍼 또는 해상도 오류");
        fixed (byte* d = dst)
        {
            byte* uv = d + dw * dh;
            for (int y = 0; y < dh; y += 2)
            {
                byte* row0 = src + y * stride;
                byte* row1 = row0 + stride;
                byte* y0 = d + y * dw;
                byte* y1 = y0 + dw;
                byte* uvRow = uv + (y / 2) * dw;
                for (int x = 0; x < dw; x += 2)
                {
                    byte* p0 = row0 + x * 4;
                    byte* p1 = row1 + x * 4;
                    int b = p0[0], g = p0[1], r = p0[2];
                    y0[x] = (byte)(((66 * r + 129 * g + 25 * b + 128) >> 8) + 16);
                    y0[x + 1] = Luma(p0 + 4);
                    y1[x] = Luma(p1);
                    y1[x + 1] = Luma(p1 + 4);
                    uvRow[x] = (byte)(((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128);
                    uvRow[x + 1] = (byte)(((112 * r - 94 * g - 18 * b + 128) >> 8) + 128);
                }
            }
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static unsafe byte Luma(byte* p) => (byte)(((66 * p[2] + 129 * p[1] + 25 * p[0] + 128) >> 8) + 16);

    private sealed class Stats
    {
        public long Captured, FramesSent, BytesSent, EncodeCount, RawDropped;
        public double LastCaptureMs;
        public double EncodeMsTotal;
        private long _lastReport = Stopwatch.GetTimestamp();
        private long _lastCaptured, _lastSent, _lastBytes, _lastEncodeCount, _lastDropped;
        private double _lastEncodeMs;

        public void MaybeReport()
        {
            long now = Stopwatch.GetTimestamp();
            double sec = (now - _lastReport) / (double)Stopwatch.Frequency;
            if (sec < 1.0) return;
            long captured = Interlocked.Read(ref Captured);
            long dropped = Interlocked.Read(ref RawDropped);
            double capFps = (captured - _lastCaptured) / sec;
            double sentFps = (FramesSent - _lastSent) / sec;
            double mbps = (BytesSent - _lastBytes) * 8 / sec / 1_000_000.0;
            long encN = EncodeCount - _lastEncodeCount;
            double encMs = encN > 0 ? (EncodeMsTotal - _lastEncodeMs) / encN : 0;
            ServerLog.Info($"[실측] 캡처 {capFps:F1}fps, 전송 {sentFps:F1}fps, 인코딩 평균 {encMs:F2}ms, 전송 {mbps:F1}Mbps (최근 캡처+변환 {Volatile.Read(ref LastCaptureMs):F2}ms, 원본 프레임 교체 {dropped - _lastDropped}장)");
            _lastReport = now; _lastCaptured = captured; _lastSent = FramesSent; _lastDropped = dropped;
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
    // DXGI는 커서를 캡처 이미지에 넣지 않고 별도 메타데이터로 준다. 모양/위치를 보관해 프레임에 합성한다.
    private byte[]? _cursorShape;
    private OutduplPointerShapeInfo _cursorInfo;
    private int _cursorX, _cursorY;
    private bool _cursorVisible;

    public DesktopCapture(DisplayInfo display)
    {
        var hr = D3D11.D3D11CreateDevice(display.Adapter, DriverType.Unknown,
            DeviceCreationFlags.BgraSupport, new[] { FeatureLevel.Level_11_0 },
            out _device, out _context);
        if (hr.Failure) throw new InvalidOperationException($"D3D11 디바이스 생성 실패: {hr}");
        try
        {
            _duplication = display.Output.DuplicateOutput(_device);
        }
        catch (Exception ex)
        {
            _context.Dispose();
            _device.Dispose();
            throw new InvalidOperationException(
                $"DXGI DuplicateOutput 실패(디스플레이 {display.Name}). 가상 모니터 드라이버 상태/다른 캡처 프로그램 점유를 확인하세요: {ex.Message}", ex);
        }
    }

    public bool TryCaptureBgra(out IntPtr data, out int stride, out int width, out int height, int timeoutMs)
    {
        data = IntPtr.Zero; stride = 0; width = 0; height = 0;
        var hr = _duplication.AcquireNextFrame((uint)timeoutMs, out OutduplFrameInfo frameInfo, out IDXGIResource resource);
        if (hr.Failure)
        {
            resource?.Dispose();
            // DXGI_ERROR_WAIT_TIMEOUT(0x887A0027)은 변화 없음. 그 외(액세스 손실 등)는 세션 오류로 올려 재연결하게 한다.
            if (hr.Code == unchecked((int)0x887A0027)) return false;
            throw new InvalidOperationException($"DXGI AcquireNextFrame 실패: {hr}");
        }
        _frameHeld = true;
        try
        {
        UpdateCursor(frameInfo);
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
                CPUAccessFlags = CpuAccessFlags.Read | CpuAccessFlags.Write, MiscFlags = ResourceOptionFlags.None,
            });
        }
        _context.CopyResource(_staging, texture);
        var mapped = _context.Map(_staging, 0, MapMode.ReadWrite, Vortice.Direct3D11.MapFlags.None);
        _mapped = true;
        CompositeCursor(mapped.DataPointer, (int)mapped.RowPitch, (int)desc.Width, (int)desc.Height);
        data = mapped.DataPointer;
        stride = (int)mapped.RowPitch;
        width = (int)desc.Width;
        height = (int)desc.Height;
        return true;
        }
        catch
        {
            ReleaseMapped();
            throw;
        }
    }


    private void UpdateCursor(OutduplFrameInfo frameInfo)
    {
        if (frameInfo.LastMouseUpdateTime != 0)
        {
            _cursorX = frameInfo.PointerPosition.Position.X;
            _cursorY = frameInfo.PointerPosition.Position.Y;
            _cursorVisible = frameInfo.PointerPosition.Visible;
        }
        if (frameInfo.PointerShapeBufferSize == 0) return;
        var buffer = new byte[frameInfo.PointerShapeBufferSize];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            var hr = _duplication.GetFramePointerShape((uint)buffer.Length, handle.AddrOfPinnedObject(),
                out uint required, out OutduplPointerShapeInfo info);
            if (hr.Success)
            {
                _cursorShape = buffer;
                _cursorInfo = info;
            }
            else if (required > buffer.Length)
            {
                // 필요한 크기가 더 크면 그 크기로 한 번 재시도
                buffer = new byte[required];
                handle.Free();
                handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                hr = _duplication.GetFramePointerShape((uint)buffer.Length, handle.AddrOfPinnedObject(),
                    out _, out info);
                if (hr.Success) { _cursorShape = buffer; _cursorInfo = info; }
            }
        }
        catch { /* 커서 모양 실패는 화면 전송을 막지 않는다 */ }
        finally { if (handle.IsAllocated) handle.Free(); }
    }

    // 커서 모양을 BGRA 프레임에 합성한다. 타입: 1=Monochrome(AND/XOR 1bpp), 2=Color(BGRA), 4=MaskedColor
    private unsafe void CompositeCursor(IntPtr data, int stride, int width, int height)
    {
        if (!_cursorVisible || _cursorShape == null || data == IntPtr.Zero) return;
        int cw = (int)_cursorInfo.Width;
        int ch = (int)_cursorInfo.Height;
        int pitch = (int)_cursorInfo.Pitch;
        if (cw <= 0 || ch <= 0 || pitch <= 0) return;
        if ((long)pitch * ch > _cursorShape.Length || (int)_cursorInfo.Type == 1 && pitch < (cw + 7) / 8 || (int)_cursorInfo.Type != 1 && pitch < (long)cw * 4) return;
        byte* dst = (byte*)data;
        fixed (byte* shape = _cursorShape)
        {
            int type = (int)_cursorInfo.Type;
            if (type == 1)
            {
                int rows = ch / 2; // 위쪽 절반 AND 마스크, 아래쪽 절반 XOR 마스크
                for (int y = 0; y < rows; y++)
                {
                    int dy = _cursorY + y;
                    if (dy < 0 || dy >= height) continue;
                    for (int x = 0; x < cw; x++)
                    {
                        int dx = _cursorX + x;
                        if (dx < 0 || dx >= width) continue;
                        int byteIdx = x / 8;
                        int bit = 0x80 >> (x % 8);
                        bool andBit = (shape[y * pitch + byteIdx] & bit) != 0;
                        bool xorBit = (shape[(y + rows) * pitch + byteIdx] & bit) != 0;
                        byte* px = dst + dy * stride + dx * 4;
                        if (!andBit && !xorBit) { px[0] = px[1] = px[2] = 0; }        // 검정
                        else if (!andBit && xorBit) { px[0] = px[1] = px[2] = 255; } // 흰색
                        else if (andBit && xorBit) { px[0] ^= 255; px[1] ^= 255; px[2] ^= 255; } // 반전
                        // andBit && !xorBit: 투명
                    }
                }
            }
            else // Color / MaskedColor: BGRA
            {
                for (int y = 0; y < ch; y++)
                {
                    int dy = _cursorY + y;
                    if (dy < 0 || dy >= height) continue;
                    byte* srow = shape + y * pitch;
                    for (int x = 0; x < cw; x++)
                    {
                        int dx = _cursorX + x;
                        if (dx < 0 || dx >= width) continue;
                        byte* sp = srow + x * 4;
                        byte* px = dst + dy * stride + dx * 4;
                        int a = sp[3];
                        if (type == 4 && a == 255)
                        {
                            // MaskedColor: 알파 0xFF면 XOR
                            px[0] ^= sp[0]; px[1] ^= sp[1]; px[2] ^= sp[2];
                        }
                        else if (a > 0)
                        {
                            // 알파 합성 (프리멀티플라이드 가정 없이 일반 블렌딩)
                            px[0] = (byte)((sp[0] * a + px[0] * (255 - a)) / 255);
                            px[1] = (byte)((sp[1] * a + px[1] * (255 - a)) / 255);
                            px[2] = (byte)((sp[2] * a + px[2] * (255 - a)) / 255);
                        }
                    }
                }
            }
        }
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
