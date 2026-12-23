// Media Foundation H.264 인코더 MFT 래퍼.
// 하드웨어 인코더(NVENC 등)를 먼저 찾고, 없으면 소프트웨어 인코더로 폴백하며 그 사실을 Description에 명시한다.
using System.Runtime.InteropServices;
using Vortice;
using Vortice.MediaFoundation;

internal sealed class H264Encoder : IDisposable
{
    private readonly IMFTransform _transform;
    private readonly int _width, _height;
    public string Description { get; }

    private static readonly Guid MftFriendlyName = new("314ffbae-5b41-4c95-9c19-4e7d586face3");
    private const uint MftEnumFlagHardware = 0x00000004;
    private const uint MftEnumFlagSortAndFilter = 0x00000040;
    private const uint MftEnumFlagSyncMft = 0x00000001;
    private const uint MftEnumFlagAsyncMft = 0x00000002;

    public H264Encoder(int width, int height, int fps, int bitrate)
    {
        _width = width; _height = height;
        MediaFactory.MFStartup();

        var nv12 = VideoFormatGuids.FromFourCC(new FourCC("NV12"));
        var h264 = VideoFormatGuids.FromFourCC(new FourCC("H264"));
        var inputInfo = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = nv12 };
        var outputInfo = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = h264 };

        // 1순위: 하드웨어 (NVENC 등), 2순위: 소프트웨어 폴백
        (_transform, Description) =
            TryCreate(MftEnumFlagHardware | MftEnumFlagSortAndFilter, inputInfo, outputInfo, hardware: true)
            ?? TryCreate(MftEnumFlagSyncMft | MftEnumFlagAsyncMft | MftEnumFlagSortAndFilter, inputInfo, outputInfo, hardware: false)
            ?? throw new InvalidOperationException("H.264 인코더 MFT를 찾지 못했습니다. Media Foundation 코덱 팩/그래픽 드라이버를 확인하세요.");

        // 출력 타입 먼저, 그다음 입력 타입 (인코더 MFT 권장 순서)
        var outType = MediaFactory.MFCreateMediaType();
        outType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        outType.Set(MediaTypeAttributeKeys.Subtype, h264);
        outType.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)bitrate);
        outType.Set(MediaTypeAttributeKeys.FrameSize, Pack2(width, height));
        outType.Set(MediaTypeAttributeKeys.FrameRate, Pack2(fps, 1));
        outType.Set(MediaTypeAttributeKeys.PixelAspectRatio, Pack2(1, 1));
        outType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
        _transform.SetOutputType(0, outType, 0);

        var inType = MediaFactory.MFCreateMediaType();
        inType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        inType.Set(MediaTypeAttributeKeys.Subtype, nv12);
        inType.Set(MediaTypeAttributeKeys.FrameSize, Pack2(width, height));
        inType.Set(MediaTypeAttributeKeys.FrameRate, Pack2(fps, 1));
        inType.Set(MediaTypeAttributeKeys.PixelAspectRatio, Pack2(1, 1));
        inType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
        inType.Set(MediaTypeAttributeKeys.DefaultStride, (uint)width);
        _transform.SetInputType(0, inType, 0);

        _transform.ProcessMessage(TMessageType.MessageNotifyBeginStreaming, UIntPtr.Zero);
        _transform.ProcessMessage(TMessageType.MessageNotifyStartOfStream, UIntPtr.Zero);
    }

    private static ulong Pack2(int a, int b) => ((ulong)(uint)a << 32) | (uint)b;

    private static (IMFTransform, string)? TryCreate(uint flags, RegisterTypeInfo input, RegisterTypeInfo output, bool hardware)
    {
        IntPtr activatesPtr; uint count;
        try
        {
            MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, flags, input, output,
                out activatesPtr, out count);
        }
        catch { return null; }
        if (count == 0) return null;
        try
        {
            for (int i = 0; i < count; i++)
            {
                IntPtr p = Marshal.ReadIntPtr(activatesPtr, i * IntPtr.Size);
                var activate = new IMFActivate(p);
                string name = "(이름 없음)";
                try { name = activate.GetAllocatedString(MftFriendlyName); } catch { /* 이름 없어도 진행 */ }
                IMFTransform? transform = null;
                try { activate.ActivateObject<IMFTransform>(typeof(IMFTransform).GUID, out transform); } catch { }
                activate.Dispose();
                if (transform != null)
                {
                    string kind = hardware ? "하드웨어" : "소프트웨어(폴백: CPU 부하 큼, 고fps 어려움)";
                    return (transform, $"{name} [{kind}]");
                }
            }
            return null;
        }
        finally
        {
            for (int i = 0; i < count; i++)
                Marshal.Release(Marshal.ReadIntPtr(activatesPtr, i * IntPtr.Size));
            Marshal.FreeCoTaskMem(activatesPtr);
        }
    }

    /// <summary>NV12 프레임 1장을 넣고, 나온 H.264 패킷(Annex B)들을 반환한다. 패킷이 없을 수도 있다(인코더 지연).</summary>
    public List<(byte[] Data, bool KeyFrame)> Encode(byte[] nv12, long ptsUs, int fps)
    {
        var sample = MediaFactory.MFCreateSample();
        var buffer = MediaFactory.MFCreateMemoryBuffer(nv12.Length);
        buffer.Lock(out IntPtr ptr, out _, out _);
        Marshal.Copy(nv12, 0, ptr, nv12.Length);
        buffer.Unlock();
        buffer.CurrentLength = nv12.Length;
        sample.AddBuffer(buffer);
        sample.SampleTime = ptsUs * 10;              // 100ns 단위
        sample.SampleDuration = 10_000_000 / fps;
        _transform.ProcessInput(0, sample, 0);
        sample.Dispose();
        buffer.Dispose();

        var result = new List<(byte[], bool)>();
        while (true)
        {
            var outBuf = new OutputDataBuffer { StreamID = 0 };
            var hr = _transform.ProcessOutput(ProcessOutputFlags.None, 1, ref outBuf, out _);
            if (hr.Failure) break; // MF_E_TRANSFORM_NEED_MORE_INPUT 등
            if (outBuf.Sample == null) break;
            using var outSample = outBuf.Sample;
            using var contiguous = outSample.ConvertToContiguousBuffer();
            contiguous.Lock(out IntPtr p, out _, out int len);
            var data = new byte[len];
            Marshal.Copy(p, data, 0, len);
            contiguous.Unlock();
            bool key = ContainsIdr(data);
            result.Add((data, key));
        }
        return result;
    }

    // Annex B NAL 타입 5(IDR) 포함 여부
    private static bool ContainsIdr(byte[] data)
    {
        for (int i = 0; i + 4 < data.Length; i++)
        {
            if (data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 1)
            {
                if ((data[i + 3] & 0x1F) == 5) return true;
            }
            else if (data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 0 && data[i + 3] == 1)
            {
                if ((data[i + 4] & 0x1F) == 5) return true;
            }
        }
        return false;
    }

    public void Dispose()
    {
        try { _transform.ProcessMessage(TMessageType.MessageNotifyEndOfStream, UIntPtr.Zero); } catch { }
        _transform.Dispose();
        MediaFactory.MFShutdown();
    }
}
