using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using TabletDisplay.Shared;

internal static partial class Program
{
    private sealed record RawFrame(byte[] Buffer, long PtsUs);

    // Three reusable NV12 buffers: producer, latest mailbox, consumer.
    // A newer raw frame may replace an older raw frame, never an encoded H.264 packet.
    private sealed class RawMailbox
    {
        private readonly ConcurrentQueue<byte[]> _free = new();
        private RawFrame? _latest;
        private long _dropped;
        public long Dropped => Interlocked.Read(ref _dropped);
        public RawMailbox(int size)
        {
            for (int i = 0; i < 3; i++) _free.Enqueue(new byte[size]);
        }
        public bool TryRent(out byte[]? buffer) => _free.TryDequeue(out buffer);
        public void Return(byte[] buffer) => _free.Enqueue(buffer);
        public void Publish(RawFrame frame)
        {
            var old = Interlocked.Exchange(ref _latest, frame);
            if (old != null) Drop(old);
        }
        public RawFrame? Take() => Interlocked.Exchange(ref _latest, null);
        public void Drop(RawFrame frame)
        {
            Interlocked.Increment(ref _dropped);
            Return(frame.Buffer);
        }
    }

    private sealed class CaptureCounters
    {
        public long Captured, AcquireUs, ReadbackUs, ConvertUs;
    }

    // Scope the Windows timer request to a streaming session. It helps 1 ms
    // yields but Windows may ignore it when the process is occluded.
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);

    private static async Task StreamPipelinedAsync(Stream stream, DisplayInfo display,
        int width, int height, Options opt, CancellationToken ct, PeerMonitor peer)
    {
        ServerLog.Info($"저지연 파이프라인: {width}x{height} @{opt.Fps}, 원본 최신 1장, TCP v{(peer.TimingEnabled ? 3 : 2)}");
        using var encoder = new H264Encoder(width, height, opt.Fps, opt.BitrateMbps * 1_000_000);
        ServerLog.Info($"인코더: {encoder.Description}");
        using var codecRate = opt.AdaptiveBitrate ? encoder.OpenAdaptiveBitrate() : null;
        var adaptation = codecRate != null ? new AdaptiveBitratePolicy(opt.BitrateMbps) : null;
        if (opt.AdaptiveBitrate) ServerLog.Info(adaptation == null ? "적응 비트레이트: 인코더 미지원 / 고정 목표" : $"적응 비트레이트: 목표 {adaptation.Current}Mbps, 범위 {adaptation.Floor}~{adaptation.Ceiling}Mbps");
        using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = session.Token;
        var mailbox = new RawMailbox(checked(width * height * 3 / 2));
        var captureStats = new CaptureCounters();
        long start = Stopwatch.GetTimestamp();
        long PtsNow() => ClockTelemetry.TicksToUs(Stopwatch.GetTimestamp() - start);
        bool timer = timeBeginPeriod(1) == 0;
        Task? producer = null;
        RawFrame? pending = null;
        Exception? primaryFailure = null;

        try
        {
            var header = new byte[peer.TimingEnabled ? 32 : 24];
            "TDSP"u8.CopyTo(header);
            BitConverter.TryWriteBytes(header.AsSpan(4), (ushort)(peer.TimingEnabled ? 3 : 2));
            BitConverter.TryWriteBytes(header.AsSpan(6), (ushort)1);
            BitConverter.TryWriteBytes(header.AsSpan(8), width);
            BitConverter.TryWriteBytes(header.AsSpan(12), height);
            BitConverter.TryWriteBytes(header.AsSpan(16), opt.Fps);
            BitConverter.TryWriteBytes(header.AsSpan(20), opt.BitrateMbps * 1_000_000);
            if (peer.TimingEnabled) BitConverter.TryWriteBytes(header.AsSpan(24), ClockTelemetry.TicksToUs(start));
            await WritePacketAsync(stream, header, ReadOnlyMemory<byte>.Empty, token);

            producer = Task.Factory.StartNew(() =>
            {
                // DXGI context exclusively belongs to this worker.
                using var capture = new RecoveringCapture(display, opt.Conversion, token);
                long interval = Stopwatch.Frequency / opt.Fps;
                long next = Stopwatch.GetTimestamp();
                long lastTopology = 0;
                while (!token.IsCancellationRequested)
                {
                    long now = Stopwatch.GetTimestamp();
                    if (now - lastTopology >= Stopwatch.Frequency)
                    {
                        if (!DisplayTopology.GetActive().Any(t => t.Independent &&
                            t.Source.Equals(display.Name, StringComparison.OrdinalIgnoreCase)))
                            throw new InvalidOperationException("가상 확장 화면이 사라졌습니다.");
                        lastTopology = now;
                    }
                    if (now < next) { Thread.Sleep(1); continue; }
                    if (!mailbox.TryRent(out var buffer) || buffer == null)
                    {
                        Thread.Sleep(1);
                        continue;
                    }
                    bool published = false;
                    try
                    {
                        if (!capture.TryCaptureNv12(buffer, width, height, 8))
                            continue;
                        long pts = ClockTelemetry.TicksToUs(capture.LastAcquiredTick - start);
                        next = Math.Max(next + interval, capture.LastAcquiredTick);
                        Interlocked.Add(ref captureStats.AcquireUs, (long)(capture.LastAcquireMs * 1000));
                        Interlocked.Add(ref captureStats.ReadbackUs, (long)(capture.LastReadbackMs * 1000));
                        Interlocked.Add(ref captureStats.ConvertUs, (long)(capture.LastConversionMs * 1000));
                        Interlocked.Increment(ref captureStats.Captured);
                        mailbox.Publish(new RawFrame(buffer, pts));
                        published = true;
                    }
                    finally { if (!published) mailbox.Return(buffer); }
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            long sent = 0, bytes = 0, accepted = 0, ageUs = 0, submitUs = 0, sendUs = 0;
            long lastCap = 0, lastSent = 0, lastBytes = 0, lastAccepted = 0, lastAge = 0, lastSubmit = 0, lastSend = 0;
            long lastDrop = 0, lastAcquire = 0, lastReadback = 0, lastConvert = 0;
            long lastReport = Stopwatch.GetTimestamp();
            long peakWriteUs = 0;
            var fh = new byte[13];
            var latency = new PipelineLatency();

            async Task Send(List<(byte[] Data, bool KeyFrame, long PtsUs)> packets)
            {
                // Observe the entire output batch before any socket write can delay subsequent samples.
                long outputAt = PtsNow();
                foreach (var packet in packets) latency.Output(packet.PtsUs, outputAt);
                foreach (var (data, key, pts) in packets)
                {
                    BitConverter.TryWriteBytes(fh.AsSpan(0), data.Length);
                    BitConverter.TryWriteBytes(fh.AsSpan(4), pts);
                    fh[12] = key ? (byte)1 : (byte)0;
                    long before = PtsNow();
                    await WritePacketAsync(stream, fh, data, token);
                    long writeUs = PtsNow() - before;
                    latency.Written(pts, PtsNow(), writeUs);
                    sendUs += writeUs;
                    peakWriteUs = Math.Max(peakWriteUs, writeUs);
                    ageUs += Math.Max(0, PtsNow() - pts);
                    sent++;
                    bytes += 13L + data.Length;
                }
            }

            while (!token.IsCancellationRequested)
            {
                if (producer.IsCompleted) { await producer; break; }
                await SendClockProbeAsync(stream, peer, token);
                var newest = mailbox.Take();
                if (newest != null)
                {
                    if (pending != null) mailbox.Drop(pending);
                    pending = newest;
                }
                bool fed = false;
                if (pending != null)
                {
                    long before = PtsNow();
                    var packets = encoder.TryEncodePipelined(pending.Buffer, pending.PtsUs, opt.Fps, out fed);
                    if (fed)
                    {
                        latency.Submitted(pending.PtsUs, before);
                        submitUs += PtsNow() - before;
                        accepted++;
                        mailbox.Return(pending.Buffer);
                        pending = null;
                    }
                    await Send(packets);
                }
                else await Send(encoder.PollOutput());

                long now = Stopwatch.GetTimestamp();
                double sec = (now - lastReport) / (double)Stopwatch.Frequency;
                if (sec >= 1)
                {
                    long cap = Interlocked.Read(ref captureStats.Captured);
                    long acq = Interlocked.Read(ref captureStats.AcquireUs);
                    long read = Interlocked.Read(ref captureStats.ReadbackUs);
                    long conv = Interlocked.Read(ref captureStats.ConvertUs);
                    long drop = mailbox.Dropped;
                    long cn = Math.Max(1, cap - lastCap), sn = Math.Max(1, sent - lastSent), en = Math.Max(1, accepted - lastAccepted);
                    ServerLog.Info($"[실측/저지연] 캡처 {(cap-lastCap)/sec:F1}fps, 입력 {(accepted-lastAccepted)/sec:F1}fps, 전송 {(sent-lastSent)/sec:F1}fps, {(bytes-lastBytes)*8/sec/1e6:F1}Mbps, 원본 교체 {drop-lastDrop}장, 대기 {(acq-lastAcquire)/1000.0/cn:F2}ms, 읽기 {(read-lastReadback)/1000.0/cn:F2}ms, 변환 {(conv-lastConvert)/1000.0/cn:F2}ms, 입력 호출 {(submitUs-lastSubmit)/1000.0/en:F2}ms, 전송 호출 {(sendUs-lastSend)/1000.0/sn:F2}ms, 캡처~전송 호출 완료 {(ageUs-lastAge)/1000.0/sn:F2}ms");
                    var metrics = latency.Report();
                    ServerLog.Info($"[성능/PC] {metrics}");
                    if (adaptation != null && codecRate != null)
                    {
                        int? nextRate = adaptation.Observe(sent - lastSent, (bytes - lastBytes)*8/sec/1e6, (sendUs - lastSend)/1000.0/sn, peakWriteUs/1000.0, opt.Fps);
                        if (nextRate is int target)
                        {
                            if (codecRate.TrySet(target)) { adaptation.Applied(target); ServerLog.Info($"적응 비트레이트: 목표 {target}Mbps"); }
                            else
                            {
                                // Do not assume the old target stayed unchanged after a rejected/readback-mismatched write.
                                ServerLog.Warn("적응 비트레이트: 변경 확인 실패, 추가 변경 중단");
                                adaptation = null;
                            }
                        }
                    }
                    peakWriteUs = 0;
                    lastReport = now; lastCap = cap; lastSent = sent; lastBytes = bytes; lastAccepted = accepted;
                    lastAge = ageUs; lastSubmit = submitUs; lastSend = sendUs; lastDrop = drop;
                    lastAcquire = acq; lastReadback = read; lastConvert = conv;
                }
                if (!fed) await Task.Delay(1, token);
            }
        }
        catch (Exception ex)
        {
            primaryFailure = ex;
            throw;
        }
        finally
        {
            session.Cancel();
            if (pending != null) mailbox.Return(pending.Buffer);
            try { if (producer != null) await producer; }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (primaryFailure != null)
            {
                if (!ReferenceEquals(ex, primaryFailure)) ServerLog.Warn("캡처 작업 종료 중 추가 오류: " + ex.Message);
            }
            finally
            {
                var last = mailbox.Take();
                if (last != null) mailbox.Return(last.Buffer);
                if (timer) timeEndPeriod(1);
            }
        }
    }
}
