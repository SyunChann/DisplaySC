// TabletDisplay 자체 서버: DXGI Desktop Duplication 캡처 -> Media Foundation H.264 인코딩 -> TCP 전송
// 외부 스트리밍 프로그램(Sunshine/Moonlight 등)을 사용하지 않는다.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Vortice;
using TabletDisplay.Shared;
using TabletDisplay.Manager.Services;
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
    public bool AutoDisplay = false;
    public bool TabletAutoMode = false;
    public bool AdaptiveBitrate = false;
    public Options WithMode(DisplayModes.Mode mode) { var copy = (Options)MemberwiseClone(); copy.Width = mode.Width; copy.Height = mode.Height; copy.Fps = mode.Hz; return copy; }
    public bool KeepAwake = false;
    public bool PreserveWindows = true;
    public bool ReconnectGrace = true;
    public bool RememberPlacement = true;
    public ConversionMode Conversion = ConversionMode.Auto;
    public bool Serial = Environment.GetEnvironmentVariable("DISPLAYSC_SERIAL") == "1";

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
                case "--auto-display": o.AutoDisplay = true; break;
                case "--tablet-auto-mode": o.TabletAutoMode = true; break;
                case "--adaptive-bitrate": o.AdaptiveBitrate = true; break;
                case "--keep-awake": o.KeepAwake = true; break;
                case "--no-preserve-windows": o.PreserveWindows = false; break;
                case "--no-remember-placement": o.RememberPlacement = false; break;
                case "--no-reconnect-grace": o.ReconnectGrace = false; break;
                case "--conversion":
                    o.Conversion = Next().ToLowerInvariant() switch {
                        "auto" => ConversionMode.Auto, "gpu" => ConversionMode.Gpu, "cpu" => ConversionMode.Cpu,
                        _ => throw new ArgumentException("변환 모드는 auto/gpu/cpu 중 하나입니다.")
                    }; break;
                case "--serial": o.Serial = true; break;
                case "--help":
                    Console.WriteLine("사용법: TabletDisplay.Server [--list] [--source GDI이름 | --display N] [--bind IPv4] [--fps 1..144] [--port 47800] [--bitrate Mbps] [--width W --height H] [--serial] [--conversion auto|gpu|cpu] [--auto-display --width W --height H] [--keep-awake] [--no-preserve-windows] [--no-reconnect-grace] [--no-remember-placement] [--tablet-auto-mode] [--adaptive-bitrate]");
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

internal static partial class Program
{
    private static int Main(string[] args)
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
            if (args.Length == 1 && args[0] == "--test-clock") { ClockTelemetry.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--test-latency") { PipelineLatency.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--test-gpu") { GpuNv12Converter.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--test-window-layout") { WindowPlacementSnapshot.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--test-virtual-placement") { VirtualPlacement.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--test-adaptive") { TabletModePolicy.SelfTest(); AdaptiveBitratePolicy.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--test-pairing") { SecurePairing.SelfTestAsync().GetAwaiter().GetResult(); return 0; }
            if (args.Length == 1 && args[0] == "--test-reconnect") { PeerMonitor.SelfTestAsync().GetAwaiter().GetResult(); return 0; }
            if (args.Length == 1 && args[0] == "--test-vdd-guard") { VddGuard.SelfTest(); return 0; }
            if (args.Length == 1 && args[0] == "--list") return RunAsync(args).GetAwaiter().GetResult();
            // Hold on the synchronous main thread across all async server/cleanup work.
            using var guard = VddGuard.Acquire();
            if (args.Length == 1 && args[0] == "--cleanup-vdd")
            {
                new AutoVirtualDisplay(preserveWindows: true, rememberPlacement: false).InitializeAsync(allowMissing: true).GetAwaiter().GetResult();
                return 0;
            }
            return RunAsync(args).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            ServerLog.Exception("치명적 오류로 종료", ex);
            if (!args.Contains("--cleanup-vdd")) PauseBeforeExit();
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

        AutoVirtualDisplay? auto = null;
        DisplayInfo? display = null;
        int outW = 0, outH = 0;
        if (opt.AutoDisplay && !opt.ListOnly)
        {
            if (opt.Width is < 800 or > 3840 || opt.Height is < 600 or > 2160 ||
                opt.Width % 2 != 0 || opt.Height % 2 != 0 || opt.Fps < 30 ||
                opt.DisplayName != null || opt.DisplayIndex >= 0)
                throw new ArgumentException("자동 모드는 해상도/주사율만 지정하세요.");
            auto = new AutoVirtualDisplay(opt.PreserveWindows, opt.RememberPlacement);
            await auto.InitializeAsync();
        }
        else
        {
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
        display = displays[opt.DisplayIndex];
        var target = topology.SingleOrDefault(t => t.Independent && t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase));
        if (display.IsPrimary || target == null)
            throw new InvalidOperationException("독립적인 가상 확장 모니터가 아닙니다. Windows 디스플레이에서 확장 및 VDD를 확인하세요.");
        if (target.RefreshHz > 0 && opt.Fps > target.RefreshHz + 0.5)
            throw new InvalidOperationException($"목표 FPS {opt.Fps}가 실제 가상 화면 주사율 {target.RefreshHz:F1}Hz보다 높습니다.");
        if ((opt.Width != 0 && opt.Width != display.Width) || (opt.Height != 0 && opt.Height != display.Height))
            throw new InvalidOperationException("전송 크기는 실제 확장 화면과 같아야 합니다. Windows 디스플레이 설정에서 해상도를 변경하세요.");
        outW = display.Width;
        outH = display.Height;
        if (outW < 2 || outH < 2 || outW > 3840 || outH > 2160 || outW % 2 != 0 || outH % 2 != 0)
            throw new InvalidOperationException("지원되는 짝수 해상도(최대 3840×2160)를 선택하세요.");
        ServerLog.Info($"선택된 디스플레이: {display.Describe()} -> 전송 {outW}x{outH} @{opt.Fps}fps(목표), 비트레이트 {opt.BitrateMbps}Mbps");

        }

        if (!IPAddress.TryParse(opt.Bind, out var bind) || bind.AddressFamily != AddressFamily.InterNetwork || bind.Equals(IPAddress.Any))
            throw new ArgumentException("--bind에는 실제 IPv4 주소 또는 127.0.0.1을 입력하세요.");
        using var pairing = new SecurePairing();
        ServerLog.Info("TLS 인증 지문: " + pairing.Fingerprint[..16]);
        var listener = new TcpListener(bind, opt.Port);
        listener.Start();
        LanDiscovery? discovery = null;
        if (!IPAddress.IsLoopback(bind))
        {
            try { discovery = new LanDiscovery(bind, pairing.Fingerprint, opt.Port); ServerLog.Info("LAN PC 검색 UDP 47801 활성화"); }
            catch (Exception ex) { ServerLog.Warn("LAN PC 검색을 시작하지 못했습니다. 수동 IP 연결 가능: " + ex.Message); }
        }
        using var discoveryLease = discovery;
        ServerLog.Info($"TCP {bind}:{opt.Port} 대기 중. 태블릿 앱에서 이 PC의 IP를 입력하세요. (종료: Ctrl+C)");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        if (Console.IsInputRedirected)
            _ = Task.Run(() =>
            {
                try { Console.ReadLine(); cts.Cancel(); }
                catch (ObjectDisposedException) { }
            });

        // Ownership survives only the bounded reconnect grace, never server shutdown.
        bool heldVdd = false;
        bool cleanupFailed = false;
        DisplayTopology.Target? heldTarget = null;
        DisplayModes.Mode? heldMode = null;
        TabletCapabilities? heldCaps = null;
        long graceUntil = 0;
        SessionPowerRequest? powerRequest = null;
        async Task ReleaseVddAsync()
        {
            var release = heldVdd;
            heldVdd = false; heldTarget = null; heldMode = null; heldCaps = null; graceUntil = 0;
            powerRequest?.Dispose(); powerRequest = null;
            if (!release || auto == null) return;
            try { await auto.DisableAsync(cleanup: true); }
            catch (Exception ex)
            {
                cleanupFailed = true;
                ServerLog.Exception("가상 모니터 정리 실패. 장치 관리자에서 MTT VDD 상태 확인", ex);
                cts.Cancel();
            }
        }
        double RemainingGrace() => Math.Max(0, (graceUntil - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency);
        try
        {
            while (!cts.IsCancellationRequested)
            {
                if (heldVdd && RemainingGrace() <= 0)
                {
                    ServerLog.Info("재연결 유예 종료: 가상 모니터 제거");
                    await ReleaseVddAsync();
                    ServerLog.Info("다음 연결 대기 중...");
                }
                if (cts.IsCancellationRequested) break;
                TcpClient client;
                using (var acceptTimeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
                {
                    if (heldVdd) acceptTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(0.001, RemainingGrace())));
                    try { client = await listener.AcceptTcpClientAsync(acceptTimeout.Token); }
                    catch (OperationCanceledException)
                    {
                        if (cts.IsCancellationRequested) break;
                        continue; // deadline is checked again at the top
                    }
                    catch (Exception ex)
                    {
                        ServerLog.Exception("연결 수락 실패, 계속 대기", ex);
                        await Task.Delay(500, cts.Token).ContinueWith(_ => { });
                        continue;
                    }
                }
                using var closeOnStop = cts.Token.Register(static state => ((TcpClient)state!).Dispose(), client);
                List<DisplayInfo>? sessionDisplays = null;
                using var session = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                PeerMonitor? peer = null;
                System.Net.Security.SslStream? secure = null;
                bool authenticated = false, streaming = false, transportFailure = false;
                TabletCapabilities? caps = null;
                Options sessionOpt = opt;
                try
                {
                    client.NoDelay = true;
                    ConfigureKeepAlive(client);
                    ServerLog.Info($"클라이언트 연결: {client.Client.RemoteEndPoint}");
                    using (var authTimeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
                    {
                        double remaining = heldVdd ? Math.Min(8, RemainingGrace()) : 8;
                        authTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(0.001, remaining)));
                        secure = await pairing.OpenAsync(client.GetStream(), authTimeout.Token);
                        bool preview = false;
                        if (!await pairing.AuthenticateAsync(secure, opt.Token, authTimeout.Token, value => caps = value, () => preview = true))
                        {
                            if (preview) { ServerLog.Info("PC 인증 지문 확인 요청 완료 (인증/가상 화면 생성 없음)"); continue; }
                            ServerLog.Warn("연결 코드 불일치");
                            // Preserve the existing pairing rate limit without extending grace.
                            await Task.Delay(TimeSpan.FromSeconds(heldVdd ? Math.Min(1, RemainingGrace()) : 1), cts.Token);
                            continue;
                        }
                    }
                    authenticated = true;
                    peer = new PeerMonitor(secure!, session, secure!.NegotiatedApplicationProtocol == SecurePairing.TimingProtocol);
                    ServerLog.Info(peer.TimingEnabled ? "종단 간 지연 계측: 협상 완료" : "종단 간 지연 계측: 미지원 (기존 프로토콜)");
                    if (auto != null)
                    {
                        var requestedCaps = opt.TabletAutoMode ? caps : null;
                        if (opt.TabletAutoMode && caps == null) ServerLog.Info("태블릿 정보 없음: PC 선택 모드 사용");
                        DisplayTopology.Target? target = heldVdd && heldTarget != null && heldMode != null && heldCaps == requestedCaps && RemainingGrace() > 0
                            ? auto.ReuseActive(heldTarget, heldMode.Width, heldMode.Height, heldMode.Hz) : null;
                        if (heldVdd && target == null) await ReleaseVddAsync();
                        session.Token.ThrowIfCancellationRequested();
                        if (opt.KeepAwake && powerRequest == null) powerRequest = SessionPowerRequest.TryCreate();
                        if (target == null)
                        {
                            heldVdd = true; // cleanup even if activation/configuration fails
                            target = await auto.EnableAsync(opt.Width, opt.Height, opt.Fps, session.Token, requestedCaps);
                        }
                        else
                        {
                            ServerLog.Info($"기존 가상 모니터 재연결: {target.Source}, 유예 잔여 {RemainingGrace():F1}초");
                        }
                        heldTarget = target;
                        heldMode = DisplayModes.Current(target.Source) ?? throw new InvalidOperationException("확장 화면 모드 확인 실패");
                        heldCaps = requestedCaps;
                        sessionOpt = opt.WithMode(heldMode);
                        sessionDisplays = EnumerateDisplays();
                        display = sessionDisplays.SingleOrDefault(d => !d.IsPrimary && d.Name.Equals(target.Source, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidOperationException("자동 생성된 DXGI 화면을 찾을 수 없습니다.");
                        outW = display.Width; outH = display.Height;
                        if (outW != sessionOpt.Width || outH != sessionOpt.Height || target.RefreshHz + 0.5 < sessionOpt.Fps)
                            throw new InvalidOperationException("자동 화면 해상도 또는 주사율이 요청과 다릅니다.");
                    }
                    else if (opt.KeepAwake) powerRequest = SessionPowerRequest.TryCreate();
                    if (display == null) throw new InvalidOperationException("대상 화면이 없습니다.");
                    if (!DisplayTopology.GetActive().Any(t => t.Independent && t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("가상 화면 연결이 변경되었습니다. 서버를 다시 시작하세요.");
                    session.Token.ThrowIfCancellationRequested();
                    streaming = true;
                    ServerLog.Info($"전송 모드: {outW}x{outH} / {sessionOpt.Fps}Hz");
                    ServerLog.Info($"고정 비트레이트 목표: {sessionOpt.BitrateMbps}Mbps");
                    if (sessionOpt.Serial)
                    {
                        if (sessionOpt.AdaptiveBitrate) ServerLog.Info("직렬 경로: 고정 비트레이트 사용");
                        await StreamToClientAsync(secure!, display, outW, outH, sessionOpt, session.Token, peer);
                    }
                    else await StreamPipelinedAsync(secure!, display, outW, outH, sessionOpt, session.Token, peer);
                    transportFailure = peer.EndedUnexpectedly;
                    ServerLog.Info("세션 종료: " + peer.Description);
                }
                catch (Exception) when (cts.IsCancellationRequested) { break; }
                catch (Exception ex) when (peer?.Ended == true && (ex is OperationCanceledException or IOException or SocketException))
                {
                    transportFailure = peer.EndedUnexpectedly;
                    ServerLog.Info("세션 종료: " + peer.Description);
                }
                catch (Exception ex)
                {
                    transportFailure = ex is TimeoutException or IOException or SocketException;
                    ServerLog.Exception("세션 종료(오류)", ex);
                }
                finally
                {
                    session.Cancel();
                    client.Dispose();
                    if (peer != null) await peer.Completion;
                    secure?.Dispose();
                    if (sessionDisplays != null)
                    {
                        foreach (var d in sessionDisplays) d.Output.Dispose();
                        foreach (var adapter in sessionDisplays.Select(d => d.Adapter).Distinct()) adapter.Dispose();
                        display = null;
                    }
                    if (heldVdd && authenticated)
                    {
                        if (ReconnectGracePolicy.ShouldHold(opt.ReconnectGrace, streaming, transportFailure,
                            peer?.AllowsGrace == true, cts.IsCancellationRequested) && heldTarget != null)
                        {
                            graceUntil = Stopwatch.GetTimestamp() + ReconnectGracePolicy.Seconds * Stopwatch.Frequency;
                            ServerLog.Info($"재연결 유예 중 ({ReconnectGracePolicy.Seconds}초): 가상 모니터 유지");
                        }
                        else await ReleaseVddAsync();
                    }
                    else if (!heldVdd)
                    {
                        powerRequest?.Dispose(); powerRequest = null;
                    }
                    // Unauthenticated traffic never renews the grace deadline.
                }
                if (!cts.IsCancellationRequested && !heldVdd) ServerLog.Info("다음 연결 대기 중...");
            }
        }
        finally
        {
            listener.Stop();
            await ReleaseVddAsync();
        }
        return cleanupFailed ? 1 : 0;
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

    private static async Task StreamToClientAsync(Stream stream, DisplayInfo display, int outW, int outH, Options opt, CancellationToken ct, PeerMonitor peer)
    {
        ServerLog.Info($"세션 시작: 캡처 {display.Describe()} -> {outW}x{outH} @{opt.Fps}fps");
        using var capture = new RecoveringCapture(display, opt.Conversion, ct);
        ServerLog.Info("DXGI 캡처 초기화 완료");
        using var encoder = new H264Encoder(outW, outH, opt.Fps, opt.BitrateMbps * 1_000_000);
        ServerLog.Info($"인코더: {encoder.Description}");

        // 핸드셰이크 헤더 (docs/PROTOCOL.md)
        long startTick = Stopwatch.GetTimestamp();
        var header = new byte[peer.TimingEnabled ? 32 : 24];
        "TDSP"u8.CopyTo(header);
        BitConverter.TryWriteBytes(header.AsSpan(4), (ushort)(peer.TimingEnabled ? 3 : 2));       // 버전
        BitConverter.TryWriteBytes(header.AsSpan(6), (ushort)1);       // 코덱 1=H.264
        BitConverter.TryWriteBytes(header.AsSpan(8), outW);
        BitConverter.TryWriteBytes(header.AsSpan(12), outH);
        BitConverter.TryWriteBytes(header.AsSpan(16), opt.Fps);
        BitConverter.TryWriteBytes(header.AsSpan(20), opt.BitrateMbps * 1_000_000);
        if (peer.TimingEnabled) BitConverter.TryWriteBytes(header.AsSpan(24), ClockTelemetry.TicksToUs(startTick));
        await WritePacketAsync(stream, header, ReadOnlyMemory<byte>.Empty, ct);

        long frameIntervalTicks = Stopwatch.Frequency / opt.Fps;
        long nextTick = Stopwatch.GetTimestamp();
        long frameIndex = 0;
        var stats = new Stats();
        var nv12 = new byte[checked(outW * outH * 3 / 2)];

        async Task SendPackets(List<(byte[] Data, bool KeyFrame, long PtsUs)> packets)
        {
            foreach (var (data, key, packetPts) in packets)
            {
                var fh = new byte[13];
                BitConverter.TryWriteBytes(fh.AsSpan(0), data.Length);
                BitConverter.TryWriteBytes(fh.AsSpan(4), packetPts);
                fh[12] = key ? (byte)1 : (byte)0;
                await WritePacketAsync(stream, fh, data, ct);
                stats.BytesSent += 13 + data.Length;
                stats.FramesSent++;
            }
        }

        long lastTopologyCheck = 0;
        while (!ct.IsCancellationRequested)
        {
            if (Stopwatch.GetTimestamp() - lastTopologyCheck >= Stopwatch.Frequency)
            {
                if (!DisplayTopology.GetActive().Any(t => t.Independent && t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("가상 확장 화면이 사라졌습니다.");
                lastTopologyCheck = Stopwatch.GetTimestamp();
            }
            await SendClockProbeAsync(stream, peer, ct);
            // 목표 fps 페이싱 (실측 fps는 통계로 표시, 보장 아님)
            long now = Stopwatch.GetTimestamp();
            if (now < nextTick)
            {
                int waitMs = (int)((nextTick - now) * 1000 / Stopwatch.Frequency);
                if (waitMs > 0) await Task.Delay(waitMs, ct);
            }
            nextTick = Math.Max(nextTick + frameIntervalTicks, Stopwatch.GetTimestamp());

            var capSw = Stopwatch.StartNew();
            bool got = capture.TryCaptureNv12(nv12, outW, outH, timeoutMs: 100);
            if (!got)
            {
                await SendPackets(encoder.PollOutput());
                stats.MaybeReport(0);
                continue;
            } // 화면 변화 없음: 이전 프레임 유지 (클라이언트가 마지막 화면 표시)
            stats.Captured++;
            stats.AcquireMsTotal += capture.LastAcquireMs;
            stats.ReadbackMsTotal += capture.LastReadbackMs;
            capSw.Stop();
            stats.ConvertMsTotal += capture.LastConversionMs;

            var encSw = Stopwatch.StartNew();
            long ptsUs = ClockTelemetry.TicksToUs(capture.LastAcquiredTick - startTick);
            var packets = encoder.Encode(nv12, ptsUs, opt.Fps);
            encSw.Stop();
            stats.EncodeMsTotal += encSw.Elapsed.TotalMilliseconds;
            stats.EncodeCount++;

            var sendSw = Stopwatch.StartNew();
            await SendPackets(packets);
            stats.SendMsTotal += sendSw.Elapsed.TotalMilliseconds;
            frameIndex++;
            stats.MaybeReport(capSw.Elapsed.TotalMilliseconds);
        }
    }

    // BGRA -> NV12, BT.601 limited range. Native-size capture only.
    // Process two rows / two pixels together and avoid per-pixel scaling divisions.
    internal static unsafe void BgraToNv12(byte* src, int stride, int sw, int sh, byte[] dst, int dw, int dh)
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
        public long Captured, FramesSent, BytesSent, EncodeCount;
        public double EncodeMsTotal, AcquireMsTotal, ReadbackMsTotal, ConvertMsTotal, SendMsTotal;
        private long _lastReport = Stopwatch.GetTimestamp();
        private long _lastCaptured, _lastSent, _lastBytes, _lastEncodeCount;
        private double _lastEncodeMs, _lastAcquireMs, _lastReadbackMs, _lastConvertMs, _lastSendMs;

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
            long capN = Captured - _lastCaptured;
            double acquireMs = capN > 0 ? (AcquireMsTotal - _lastAcquireMs) / capN : 0;
            double readbackMs = capN > 0 ? (ReadbackMsTotal - _lastReadbackMs) / capN : 0;
            double convertMs = capN > 0 ? (ConvertMsTotal - _lastConvertMs) / capN : 0;
            double sendMs = capN > 0 ? (SendMsTotal - _lastSendMs) / capN : 0;
            ServerLog.Info($"[실측] 캡처 {capFps:F1}fps, 전송 {sentFps:F1}fps, 인코딩 평균 {encMs:F2}ms, 전송 {mbps:F1}Mbps (프레임 대기 {acquireMs:F2}ms, GPU 읽기/커서 {readbackMs:F2}ms, 색 변환 {convertMs:F2}ms, 전송 호출 {sendMs:F2}ms)");
            _lastReport = now; _lastCaptured = Captured; _lastSent = FramesSent;
            _lastBytes = BytesSent; _lastEncodeCount = EncodeCount; _lastEncodeMs = EncodeMsTotal;
            _lastAcquireMs = AcquireMsTotal; _lastReadbackMs = ReadbackMsTotal; _lastConvertMs = ConvertMsTotal; _lastSendMs = SendMsTotal;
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
    private GpuNv12Converter? _gpu;
    private readonly ConversionMode _conversion;
    private bool _gpuFailed;
    private bool _loggedMode;
    public double LastConversionMs { get; private set; }
    private bool _mapped;
    private bool _frameHeld;
    public double LastAcquireMs { get; private set; }
    public long LastAcquiredTick { get; private set; }
    public double LastReadbackMs { get; private set; }
    // DXGI는 커서를 캡처 이미지에 넣지 않고 별도 메타데이터로 준다. 모양/위치를 보관해 프레임에 합성한다.
    private byte[]? _cursorShape;
    private OutduplPointerShapeInfo _cursorInfo;
    private int _cursorX, _cursorY;
    private bool _cursorVisible;

    public DesktopCapture(DisplayInfo display, ConversionMode conversion = ConversionMode.Cpu)
    {
        _conversion = conversion;
        try { ServerLog.Info($"캡처 GPU: {display.Adapter.Description1.Description} (vendor=0x{display.Adapter.Description1.VendorId:X4})"); }
        catch (Exception ex) { ServerLog.Info("캡처 GPU 정보 확인 불가: " + ex.Message); }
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

    // Both paths preserve the DXGI cursor and transmit the same packed NV12 format.
    public bool TryCaptureNv12(byte[] destination, int expectedW, int expectedH, int timeoutMs)
    {
        try
        {
            if (!TryCaptureCore(out IntPtr bgra, out int stride, out int w, out int h, timeoutMs, destination))
                return false;
            if (w != expectedW || h != expectedH)
                throw new InvalidOperationException("실제 디스플레이 해상도가 변경되었습니다. 서버를 재시작하세요.");
            if (bgra != IntPtr.Zero)
            {
                var sw = Stopwatch.StartNew();
                unsafe { Program.BgraToNv12((byte*)bgra, stride, w, h, destination, expectedW, expectedH); }
                LastConversionMs = sw.Elapsed.TotalMilliseconds;
            }
            return true;
        }
        finally { ReleaseMapped(); }
    }

    private bool TryCaptureCore(out IntPtr data, out int stride, out int width, out int height, int timeoutMs, byte[] destination)
    {
        data = IntPtr.Zero; stride = 0; width = 0; height = 0;
        var acquireSw = Stopwatch.StartNew();
        var hr = _duplication.AcquireNextFrame((uint)timeoutMs, out OutduplFrameInfo frameInfo, out IDXGIResource resource);
        if (hr.Failure)
        {
            resource?.Dispose();
            // 변화 없음은 정상. 복구 가능한 DXGI 상태 오류는 상위 캡처 복구기에 전달한다.
            if (hr.Code == unchecked((int)0x887A0027)) return false;
            throw new DxgiCaptureException("AcquireNextFrame", hr.Code);
        }
        LastAcquiredTick = Stopwatch.GetTimestamp();
        LastAcquireMs = acquireSw.Elapsed.TotalMilliseconds;
        var readbackSw = Stopwatch.StartNew();
        _frameHeld = true;
        try
        {
        using var acquiredResource = resource;
        UpdateCursor(frameInfo);
        using var texture = acquiredResource.QueryInterface<ID3D11Texture2D>();
        var desc = texture.Description;
        if (_conversion != ConversionMode.Cpu && !_gpuFailed)
        {
            try
            {
                _gpu ??= new GpuNv12Converter(_device, _context, (int)desc.Width, (int)desc.Height);
                _gpu.Convert(texture, destination, _cursorShape, _cursorX, _cursorY, (int)_cursorInfo.Width,
                    (int)_cursorInfo.Height, (int)_cursorInfo.Pitch, (int)_cursorInfo.Type, _cursorVisible);
                width = (int)desc.Width; height = (int)desc.Height;
                LastReadbackMs = _gpu.LastReadbackMs;
                LastConversionMs = Math.Max(0, readbackSw.Elapsed.TotalMilliseconds - LastReadbackMs);
                if (!_loggedMode) { ServerLog.Info("색상 변환: GPU compute / NV12 readback (인코더는 CPU 메모리 입력)"); _loggedMode = true; }
                return true;
            }
            catch (Exception ex) when (_conversion == ConversionMode.Auto)
            {
                _gpu?.Dispose(); _gpu = null; _gpuFailed = true; _loggedMode = false;
                ServerLog.Warn("GPU 변환 실패, CPU로 자동 전환: " + ex.Message);
                readbackSw.Restart();
            }
        }
        if (!_loggedMode) { ServerLog.Info("색상 변환: CPU BGRA→NV12"); _loggedMode = true; }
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
        LastReadbackMs = readbackSw.Elapsed.TotalMilliseconds;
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
        if (_frameHeld)
        {
            _frameHeld = false; // a failed release must not be repeated by the outer finally
            var hr = _duplication.ReleaseFrame();
            if (hr.Failure) throw new DxgiCaptureException("ReleaseFrame", hr.Code);
        }
    }

    public void Dispose()
    {
        try { ReleaseMapped(); }
        finally
        {
            _gpu?.Dispose();
            _staging?.Dispose();
            _duplication.Dispose();
            _context.Dispose();
            _device.Dispose();
        }
    }
}
