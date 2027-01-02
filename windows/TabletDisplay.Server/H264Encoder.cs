// Media Foundation H.264 인코더 MFT 래퍼.
// 하드웨어 인코더(NVENC 등) 후보를 하나씩 실제로 설정까지 시도하고, 실패하면 다음 후보,
// 최종적으로 소프트웨어 인코더로 폴백한다. 비동기 MFT(NVENC 등)는 잠금 해제 + 이벤트 펌프로 처리한다.
using System.Runtime.InteropServices;
using Vortice;
using Vortice.MediaFoundation;

internal sealed class H264Encoder : IDisposable
{
    private readonly IMFTransform _transform;
    private readonly IMFMediaEventGenerator? _events; // 비동기 MFT일 때만
    private readonly bool _providesSamples;
    private readonly int _outputBufferSize;
    private readonly int _width, _height;
    private byte[]? _sequenceHeader; // SPS/PPS (Annex B), IDR에 없을 때 앞에 붙인다
    private int _needInput;
    private int _haveOutput;
    private bool _disposed;

    public string Description { get; }
    public CodecBitrate? OpenAdaptiveBitrate() => CodecBitrate.TryOpen(_transform.NativePointer);

    private const uint MftEnumFlagHardware = 0x00000004;
    private const uint MftEnumFlagSortAndFilter = 0x00000040;
    private const uint MftEnumFlagSyncMft = 0x00000001;
    private const uint MftEnumFlagAsyncMft = 0x00000002;
    private const int MfEventFlagNoWait = 0x00000001;

    public H264Encoder(int width, int height, int fps, int bitrate)
    {
        if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0)
            throw new ArgumentException($"인코더 해상도는 짝수여야 합니다: {width}x{height}");
        _width = width; _height = height;
        MediaFactory.MFStartup();
        try
        {
            var nv12 = VideoFormatGuids.FromFourCC(new FourCC("NV12"));
            var h264 = VideoFormatGuids.FromFourCC(new FourCC("H264"));
            var inputInfo = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = nv12 };
            var outputInfo = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = h264 };

            var failures = new List<string>();
            var created =
                TryCreateAndConfigure(MftEnumFlagHardware | MftEnumFlagSortAndFilter, inputInfo, outputInfo,
                    hardware: true, width, height, fps, bitrate, nv12, h264, failures)
                ?? TryCreateAndConfigure(MftEnumFlagSyncMft | MftEnumFlagAsyncMft | MftEnumFlagSortAndFilter, inputInfo, outputInfo,
                    hardware: false, width, height, fps, bitrate, nv12, h264, failures)
                ?? throw new InvalidOperationException(
                    "사용 가능한 H.264 인코더 MFT가 없습니다. 후보별 실패: " + string.Join(" | ", failures));

            _transform = created.Transform;
            _events = created.Events;
            _providesSamples = created.ProvidesSamples;
            _outputBufferSize = created.OutputBufferSize;
            _sequenceHeader = created.SequenceHeader;
            Description = created.Description;
            // Read-only capability check for the next GPU-surface input path. Do not
            // send SET_D3D_MANAGER until the capture adapter/surface lifetime is supported.
            try
            {
                using var attrs = _transform.Attributes;
                var attribute = new Guid("206b4fc8-fcf9-4c51-afe3-9764369e33a0"); // MF_SA_D3D11_AWARE
                bool aware = attrs != null && attrs.GetUInt32(attribute, out uint value).Success && value != 0;
                ServerLog.Info($"GPU 직접 입력 진단: D3D11 aware={aware}, 현재 CPU 메모리 NV12 입력");
            }
            catch (Exception ex) { ServerLog.Info("GPU 직접 입력 지원 확인 불가: " + ex.Message); }
            ServerLog.Info($"인코더 선택: {Description}, 출력 샘플 제공={_providesSamples}, " +
                           $"버퍼={_outputBufferSize}, SPS/PPS 헤더={(_sequenceHeader?.Length ?? 0)}바이트");
        }
        catch
        {
            MediaFactory.MFShutdown();
            throw;
        }
    }

    private sealed record Created(IMFTransform Transform, IMFMediaEventGenerator? Events,
        bool ProvidesSamples, int OutputBufferSize, byte[]? SequenceHeader, string Description);

    private static ulong Pack2(int a, int b) => ((ulong)(uint)a << 32) | (uint)b;

    private static Created? TryCreateAndConfigure(uint flags, RegisterTypeInfo input, RegisterTypeInfo output,
        bool hardware, int width, int height, int fps, int bitrate, Guid nv12, Guid h264, List<string> failures)
    {
        IntPtr activatesPtr; uint count;
        try
        {
            MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, flags, input, output,
                out activatesPtr, out count);
        }
        catch (Exception ex)
        {
            failures.Add($"{(hardware ? "하드웨어" : "소프트웨어")} 열거 실패: {ex.Message}");
            return null;
        }
        if (count == 0)
        {
            failures.Add($"{(hardware ? "하드웨어" : "소프트웨어")} 후보 없음");
            return null;
        }
        ServerLog.Info($"인코더 후보 {(hardware ? "하드웨어" : "소프트웨어")} {count}개 발견");
        var candidates = new List<(IMFActivate Activate, string Name)>();
        try
        {
            for (int i = 0; i < count; i++)
            {
                IntPtr p = Marshal.ReadIntPtr(activatesPtr, i * IntPtr.Size);
                // Own each enumerated IMFActivate exactly once, including unused fallback candidates.
                var activate = new IMFActivate(p);
                string name = "(이름 없음)";
                try { name = activate.GetAllocatedString(TransformAttributeKeys.MftFriendlyNameAttribute) ?? name; }
                catch { /* 이름 없어도 진행 */ }
                candidates.Add((activate, name));
            }
            // Prefer NVENC on NVIDIA-equipped systems; stable sorting preserves all other fallbacks.
            foreach (var (activate, name) in candidates.OrderByDescending(c =>
                hardware && (c.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("NVENC", StringComparison.OrdinalIgnoreCase))))
            {
                IMFTransform? transform = null;
                try
                {
                    activate.ActivateObject<IMFTransform>(typeof(IMFTransform).GUID, out transform);
                    if (transform == null) throw new InvalidOperationException("ActivateObject 결과 없음");
                    var created = Configure(transform, name, hardware, width, height, fps, bitrate, nv12, h264);
                    transform = null; // 소유권 이전
                    return created;
                }
                catch (Exception ex)
                {
                    ServerLog.Warn($"인코더 후보 제외: {name} - {ex.GetType().Name}: {ex.Message}");
                    failures.Add($"{name}: {ex.Message}");
                    transform?.Dispose();
                }
            }
            return null;
        }
        finally
        {
            foreach (var candidate in candidates) candidate.Activate.Dispose();
            Marshal.FreeCoTaskMem(activatesPtr);
        }
    }

    private static Created Configure(IMFTransform transform, string name, bool hardware,
        int width, int height, int fps, int bitrate, Guid nv12, Guid h264)
    {
        // 비동기 MFT(NVENC 등)는 잠금을 풀지 않으면 ProcessInput이 MF_E_TRANSFORM_ASYNC_LOCKED로 실패한다.
        IMFMediaEventGenerator? events = null;
        bool isAsync = false;
        try
        {
            using var attrs = transform.Attributes;
            if (attrs != null && attrs.GetUInt32(TransformAttributeKeys.TransformAsync, out uint asyncVal).Success && asyncVal != 0)
            {
                isAsync = true;
                attrs.Set(TransformAttributeKeys.TransformAsyncUnlock, 1u);
            }
        }
        catch (Exception ex) { ServerLog.Warn($"인코더 속성 확인 실패({name}): {ex.Message}"); }
        if (isAsync)
        {
            events = transform.QueryInterface<IMFMediaEventGenerator>();
            ServerLog.Info($"비동기 인코더 잠금 해제: {name}");
        }

        // 출력 타입 먼저, 그다음 입력 타입 (인코더 MFT 권장 순서)
        using (var outType = MediaFactory.MFCreateMediaType())
        {
            outType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            outType.Set(MediaTypeAttributeKeys.Subtype, h264);
            outType.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)bitrate);
            outType.Set(MediaTypeAttributeKeys.FrameSize, Pack2(width, height));
            outType.Set(MediaTypeAttributeKeys.FrameRate, Pack2(fps, 1));
            outType.Set(MediaTypeAttributeKeys.PixelAspectRatio, Pack2(1, 1));
            outType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
            transform.SetOutputType(0, outType, 0);
        }
        using (var inType = MediaFactory.MFCreateMediaType())
        {
            inType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            inType.Set(MediaTypeAttributeKeys.Subtype, nv12);
            inType.Set(MediaTypeAttributeKeys.FrameSize, Pack2(width, height));
            inType.Set(MediaTypeAttributeKeys.FrameRate, Pack2(fps, 1));
            inType.Set(MediaTypeAttributeKeys.PixelAspectRatio, Pack2(1, 1));
            inType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
            inType.Set(MediaTypeAttributeKeys.DefaultStride, (uint)width);
            inType.Set(MediaTypeAttributeKeys.SampleSize, (uint)(width * height * 3 / 2));
            transform.SetInputType(0, inType, 0);
        }

        var info = transform.GetOutputStreamInfo(0);
        bool provides = (info.Flags & (int)OutputStreamInfoFlags.OutputStreamProvidesSamples) != 0;
        int bufSize = Math.Max((int)info.Size, width * height);

        byte[]? sequenceHeader = TryReadSequenceHeader(transform);

        transform.ProcessMessage(TMessageType.MessageNotifyBeginStreaming, UIntPtr.Zero);
        transform.ProcessMessage(TMessageType.MessageNotifyStartOfStream, UIntPtr.Zero);

        string kind = hardware ? "하드웨어" : "소프트웨어(폴백: CPU 부하 큼, 고fps 어려움)";
        return new Created(transform, events, provides, bufSize, sequenceHeader,
            $"{name} [{kind}{(isAsync ? ", 비동기" : "")}]");
    }

    // 출력 타입의 MF_MT_MPEG_SEQUENCE_HEADER에서 SPS/PPS를 Annex B로 정규화해 보관.
    // 일부 인코더는 첫 IDR에 SPS/PPS를 넣지 않아 클라이언트 디코더가 시작하지 못한다.
    private static byte[]? TryReadSequenceHeader(IMFTransform transform)
    {
        try
        {
            using var current = transform.GetOutputCurrentType(0);
            if (current == null) return null;
            byte[] blob = current.GetAllocatedBlob(MediaTypeAttributeKeys.MpegSequenceHeader).ToArray();
            if (blob == null || blob.Length == 0) return null;
            return NormalizeSequenceHeader(blob);
        }
        catch (Exception ex)
        {
            ServerLog.Warn($"SPS/PPS 헤더 읽기 실패(첫 IDR에 포함되길 기대): {ex.Message}");
            return null;
        }
    }

    private static byte[]? NormalizeSequenceHeader(byte[] blob)
    {
        // 이미 Annex B(00 00 00 01 / 00 00 01)면 그대로
        if (blob.Length >= 4 && blob[0] == 0 && blob[1] == 0 && (blob[2] == 1 || (blob[2] == 0 && blob[3] == 1)))
            return blob;
        // avcC 형식: [버전][프로파일3][길이크기][SPS개수][SPS길이2+SPS][PPS개수][PPS길이2+PPS]
        try
        {
            if (blob.Length < 7 || blob[0] != 1) return null;
            int pos = 5;
            int spsCount = blob[pos++] & 0x1F;
            using var ms = new MemoryStream();
            for (int i = 0; i < spsCount; i++)
            {
                int len = (blob[pos] << 8) | blob[pos + 1]; pos += 2;
                ms.Write(new byte[] { 0, 0, 0, 1 }); ms.Write(blob, pos, len); pos += len;
            }
            int ppsCount = blob[pos++];
            for (int i = 0; i < ppsCount; i++)
            {
                int len = (blob[pos] << 8) | blob[pos + 1]; pos += 2;
                ms.Write(new byte[] { 0, 0, 0, 1 }); ms.Write(blob, pos, len); pos += len;
            }
            return ms.Length > 0 ? ms.ToArray() : null;
        }
        catch { return null; }
    }

    /// <summary>NV12 프레임 1장을 넣고, 나온 H.264 패킷(Annex B)들을 반환한다. 패킷이 없을 수도 있다(인코더 지연).</summary>
    public List<(byte[] Data, bool KeyFrame, long PtsUs)> Encode(byte[] nv12, long ptsUs, int fps)
        => EncodeCore(nv12, ptsUs, fps, true, out _);

    // Never wait for the async MFT to finish the current frame. The streaming loop
    // drains available output independently and can retry the newest raw frame.
    public List<(byte[] Data, bool KeyFrame, long PtsUs)> TryEncodePipelined(
        byte[] nv12, long ptsUs, int fps, out bool accepted)
        => EncodeCore(nv12, ptsUs, fps, false, out accepted);

    private List<(byte[] Data, bool KeyFrame, long PtsUs)> EncodeCore(
        byte[] nv12, long ptsUs, int fps, bool wait, out bool accepted)
    {
        accepted = false;
        int expected = _width * _height * 3 / 2;
        if (nv12.Length != expected)
            throw new ArgumentException($"NV12 버퍼 크기 불일치: {nv12.Length} != {expected} ({_width}x{_height})");

        var result = new List<(byte[], bool, long)>();
        if (_events != null)
        {
            PumpEvents();
            DrainOutput(result);
            if (!wait && _needInput <= 0) return result;
            // 인코더가 입력을 받을 준비가 될 때까지 짧게 대기 (무한 대기 금지)
            var deadline = DateTime.UtcNow.AddMilliseconds(500);
            while (_needInput <= 0 && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(1);
                PumpEvents();
                DrainOutput(result);
            }
            if (_needInput <= 0)
            {
                ServerLog.Warn("인코더가 입력을 받지 않아 프레임 1장 건너뜀");
                return result;
            }
            _needInput--;
        }

        using var sample = MediaFactory.MFCreateSample();
        using var buffer = MediaFactory.MFCreateMemoryBuffer(nv12.Length);
        buffer.Lock(out IntPtr ptr, out _, out _);
        try { Marshal.Copy(nv12, 0, ptr, nv12.Length); }
        finally { buffer.Unlock(); }
        buffer.CurrentLength = nv12.Length;
        sample.AddBuffer(buffer);
        sample.SampleTime = ptsUs * 10;              // 100ns 단위
        sample.SampleDuration = 10_000_000 / Math.Max(1, fps);

        try
        {
            _transform.ProcessInput(0, sample, 0);
        }
        catch (Exception ex) when (_events == null && IsNotAccepting(ex))
        {
            // 동기 MFT가 가득 참: 출력을 비우고 한 번만 재시도
            DrainOutput(result);
            _transform.ProcessInput(0, sample, 0);
        }

        accepted = true;
        if (_events != null)
        {
            if (!wait)
            {
                PumpEvents();
                DrainOutput(result);
                return result;
            }
            var deadline = DateTime.UtcNow.AddMilliseconds(Math.Clamp(1000 / fps, 3, 16));
            while (DateTime.UtcNow < deadline)
            {
                PumpEvents();
                if (_haveOutput > 0) { DrainOutput(result); break; }
                Thread.Sleep(1);
            }
            PumpEvents();
            DrainOutput(result);
        }
        else
        {
            DrainOutput(result);
        }
        return result;
    }

    public List<(byte[] Data, bool KeyFrame, long PtsUs)> PollOutput()
    {
        var result = new List<(byte[], bool, long)>();
        if (_events != null) PumpEvents();
        DrainOutput(result);
        return result;
    }

    private static bool IsNotAccepting(Exception ex) =>
        ex.Message.Contains("NOTACCEPTING", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("0xC00D36B5", StringComparison.OrdinalIgnoreCase); // MF_E_NOTACCEPTING

    private void PumpEvents()
    {
        if (_events == null) return;
        while (true)
        {
            IMFMediaEvent? ev;
            try { ev = _events.GetEvent(MfEventFlagNoWait); }
            catch { return; } // MF_E_NO_EVENTS_AVAILABLE 등
            if (ev == null) return;
            using (ev)
            {
                var type = ev.EventType;
                if (type == MediaEventTypes.TransformNeedInput) _needInput++;
                else if (type == MediaEventTypes.TransformHaveOutput) _haveOutput++;
                else if (type == MediaEventTypes.Error)
                    ServerLog.Warn($"인코더 오류 이벤트: {ev.Status}");
            }
        }
    }

    private int _unexpectedOutputCount;

    private void DrainOutput(List<(byte[], bool, long)> result)
    {
        // 비동기 MFT(NVENC)는 출력이 준비되지 않았을 때 ProcessOutput을 부르면
        // MF_E_TRANSFORM_NEED_MORE_INPUT이 아니라 E_UNEXPECTED(0x8000FFFF)를 돌려준다.
        // HaveOutput 이벤트를 받은 횟수만큼만 호출해 정상 흐름에서 경고를 만들지 않는다.
        while (_events == null || _haveOutput > 0)
        {
            if (_events != null) _haveOutput--;
            IMFSample? allocated = null;
            var outBuf = new OutputDataBuffer { StreamID = 0 };
            if (!_providesSamples)
            {
                // MFT가 샘플을 제공하지 않으면 호출자가 버퍼를 할당해 넘겨야 한다.
                allocated = MediaFactory.MFCreateSample();
                var buf = MediaFactory.MFCreateMemoryBuffer(_outputBufferSize);
                allocated.AddBuffer(buf);
                buf.Dispose();
                outBuf.Sample = allocated;
            }
            SharpGen.Runtime.Result hr;
            try
            {
                hr = _transform.ProcessOutput(ProcessOutputFlags.None, 1, ref outBuf, out _);
            }
            catch (Exception ex)
            {
                allocated?.Dispose();
                outBuf.Events?.Dispose();
                if (IsNeedMoreInput(ex)) return;
                if (IsStreamChange(ex)) { HandleStreamChange(); continue; }
                throw;
            }
            outBuf.Events?.Dispose();
            if (hr.Failure)
            {
                allocated?.Dispose();
                if (hr == ResultCode.TransformNeedMoreInput) return;
                if (hr == ResultCode.TransformStreamChange) { HandleStreamChange(); continue; }
                if (_events != null && hr.Code == unchecked((int)0x8000FFFF))
                {
                    // 출력 없음 상태의 E_UNEXPECTED는 정상 흐름으로 보고 경고하지 않는다.
                    // 이벤트 카운터가 어긋난 경우를 대비해 남은 카운터도 비운다.
                    _haveOutput = 0;
                    if (++_unexpectedOutputCount == 1)
                        ServerLog.Info("인코더 출력 없음(E_UNEXPECTED)은 정상 흐름으로 처리해 이후 경고를 생략합니다.");
                    return;
                }
                ServerLog.Warn($"ProcessOutput 실패: {hr}");
                return;
            }
            var outSample = outBuf.Sample;
            if (outSample == null) { allocated?.Dispose(); return; }
            try
            {
                using var contiguous = outSample.ConvertToContiguousBuffer();
                contiguous.Lock(out IntPtr p, out _, out int len);
                byte[] data;
                try
                {
                    data = new byte[len];
                    if (len > 0) Marshal.Copy(p, data, 0, len);
                }
                finally { contiguous.Unlock(); }
                if (data.Length == 0) continue;
                bool key = ContainsNalType(data, 5);
                try
                {
                    if (outSample.GetUInt32(SampleAttributeKeys.CleanPoint, out uint clean).Success && clean != 0)
                        key = true;
                }
                catch { /* 속성 없으면 IDR 판정만 사용 */ }
                if (key && _sequenceHeader != null && !ContainsNalType(data, 7))
                {
                    var merged = new byte[_sequenceHeader.Length + data.Length];
                    _sequenceHeader.CopyTo(merged, 0);
                    data.CopyTo(merged, _sequenceHeader.Length);
                    data = merged;
                }
                result.Add((data, key, outSample.SampleTime / 10));
            }
            finally
            {
                outSample.Dispose();
                if (!ReferenceEquals(allocated, outSample)) allocated?.Dispose();
            }
        }
    }

    private void HandleStreamChange()
    {
        ServerLog.Warn("인코더 출력 형식 변경 감지, 새 형식 적용");
        using var type = _transform.GetOutputAvailableType(0, 0);
        if (type != null)
        {
            _transform.SetOutputType(0, type, 0);
            _sequenceHeader = TryReadSequenceHeader(_transform) ?? _sequenceHeader;
        }
    }

    private static bool IsNeedMoreInput(Exception ex) =>
        ex.Message.Contains("NEED_MORE_INPUT", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("0xC00D6D72", StringComparison.OrdinalIgnoreCase); // MF_E_TRANSFORM_NEED_MORE_INPUT

    private static bool IsStreamChange(Exception ex) =>
        ex.Message.Contains("STREAM_CHANGE", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("0xC00D6D61", StringComparison.OrdinalIgnoreCase); // MF_E_TRANSFORM_STREAM_CHANGE

    // Annex B NAL 타입 포함 여부 (5=IDR, 7=SPS)
    private static bool ContainsNalType(byte[] data, int nalType)
    {
        for (int i = 0; i + 3 < data.Length; i++)
        {
            if (data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 1)
            {
                if ((data[i + 3] & 0x1F) == nalType) return true;
            }
            else if (i + 4 < data.Length && data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 0 && data[i + 3] == 1)
            {
                if ((data[i + 4] & 0x1F) == nalType) return true;
            }
        }
        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _transform.ProcessMessage(TMessageType.MessageNotifyEndOfStream, UIntPtr.Zero); } catch { }
        try { _transform.ProcessMessage(TMessageType.MessageNotifyEndStreaming, UIntPtr.Zero); } catch { }
        _events?.Dispose();
        _transform.Dispose();
        MediaFactory.MFShutdown();
    }
}
