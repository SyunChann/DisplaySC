using System.Runtime.InteropServices;

// TCP write completion is a congestion proxy, not a network RTT measurement.
// Never infer congestion from a static desktop's low FPS or low encoded bitrate.
internal sealed class AdaptiveBitratePolicy
{
    public int Current { get; private set; }
    public int Ceiling { get; }
    public int Floor { get; }
    private int bad, good, cooldown;
    public AdaptiveBitratePolicy(int ceiling) { Ceiling = Current = ceiling; Floor = Math.Min(ceiling, Math.Max(8, ceiling / 4)); }
    public int? Observe(long packets, double mbps, double avgWriteMs, double peakWriteMs, int fps)
    {
        if (cooldown > 0) { cooldown--; return null; }
        if (packets < 10) { bad = good = 0; return null; }
        double budget = 1000.0 / Math.Max(1, fps);
        bool congested = avgWriteMs > Math.Max(2.5, budget * .4) || peakWriteMs > 80;
        bool healthy = avgWriteMs < Math.Max(1, budget * .15) && peakWriteMs < 15 && mbps >= Current * .25;
        bad = congested ? bad + 1 : 0;
        good = healthy ? good + 1 : 0;
        if (bad >= 2 && Current > Floor) return Math.Max(Floor, (int)Math.Floor(Current * .75));
        if (good >= 8 && Current < Ceiling) return Math.Min(Ceiling, Current + Math.Max(2, Ceiling / 10));
        return null;
    }
    public void Applied(int actual) { Current = actual; bad = good = 0; cooldown = 3; }
    public static void SelfTest()
    {
        var p = new AdaptiveBitratePolicy(40);
        if (p.Observe(0,0,0,0,120) != null || p.Observe(120,25,5,90,120) != null || p.Observe(120,25,5,90,120) != 30)
            throw new InvalidOperationException("Adaptive decrease test failed");
        p.Applied(30);
        for (int i=0;i<3;i++) if (p.Observe(120,20,0.1,1,120) != null) throw new InvalidOperationException("Cooldown test failed");
        for (int i=0;i<7;i++) if (p.Observe(120,20,0.1,1,120) != null) throw new InvalidOperationException("Adaptive recovery too early");
        if (p.Observe(120,20,0.1,1,120) != 34) throw new InvalidOperationException("Adaptive recovery test failed");
        p.Applied(10);
        for (int i=0;i<12;i++) if (p.Observe(120,1,0.1,1,120) != null) throw new InvalidOperationException("Static screen false recovery");
        if (p.Observe(120,20,10,100,120) != null || p.Observe(120,20,10,100,120) != null) throw new InvalidOperationException("Floor test failed");
        ServerLog.Info("Adaptive bitrate self-test passed: congestion, slow recovery, cooldown, idle, floor.");
    }
}

// Native ICodecAPI (Windows x64). Use the documented UINT32 MeanBitRate property,
// query supported/modifiable and check readback; never restart MFT midstream.
internal sealed class CodecBitrate : IDisposable
{
    private IntPtr api;
    private static Guid Iid = new("901db4c7-31ce-41a2-85dc-8fa0bf41b8da");
    private static Guid Mean = new("f7222374-2144-4815-b550-a37f8e12ee52");
    [StructLayout(LayoutKind.Explicit, Size=24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public uint UInt;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CheckFn(IntPtr self, ref Guid key);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ValueFn(IntPtr self, ref Guid key, ref Variant value);
    [DllImport("oleaut32.dll")] private static extern int VariantClear(ref Variant value);
    private T Slot<T>(int slot) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(api), slot * IntPtr.Size));
    private CodecBitrate(IntPtr api) { this.api = api; }
    public static CodecBitrate? TryOpen(IntPtr transform)
    {
        if (IntPtr.Size != 8) return null;
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (Marshal.QueryInterface(transform, ref Iid, out ptr) != 0 || ptr == IntPtr.Zero) return null;
            var result = new CodecBitrate(ptr);
            if (result.Slot<CheckFn>(3)(ptr, ref Mean) != 0 ||
                result.Slot<CheckFn>(4)(ptr, ref Mean) != 0 || result.Read() == null) return null;
            ptr = IntPtr.Zero; // transfer queried reference
            return result;
        }
        catch (Exception ex) { ServerLog.Warn("ICodecAPI 확인 실패: " + ex.Message); return null; }
        finally { if (ptr != IntPtr.Zero) Marshal.Release(ptr); }
    }
    public uint? Read()
    {
        Variant v = default;
        try { return Slot<ValueFn>(8)(api, ref Mean, ref v) == 0 && v.Type == 19 ? v.UInt : null; }
        finally { VariantClear(ref v); }
    }
    public bool TrySet(int mbps)
    {
        uint requested = checked((uint)mbps * 1000000);
        var value = new Variant { Type = 19, UInt = requested };
        try { return Slot<ValueFn>(9)(api, ref Mean, ref value) == 0 && Read() == requested; }
        catch (Exception ex) { ServerLog.Warn("ICodecAPI 변경 실패: " + ex.Message); return false; }
    }
    public void Dispose() { if (api != IntPtr.Zero) { Marshal.Release(api); api = IntPtr.Zero; } }
}
