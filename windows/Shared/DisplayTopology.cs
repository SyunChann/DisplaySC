using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace TabletDisplay.Shared;

// QueryDisplayConfig returns the physical/indirect targets for each active GDI source.
// A cloned source has multiple active targets. Never treat it as an independent tablet.
public static class DisplayTopology
{
    public sealed record Target(string Source, string Name, int Technology, int TargetCount, uint RefreshNumerator, uint RefreshDenominator)
    {
        public string DevicePath { get; init; } = "";
        public bool IsIndirect => Technology is 16 or 17;
        // Some IddCx drivers advertise a conventional connector type (e.g. HDMI).
        // Permit only the observed, exact VDD monitor identity as a compatibility fallback.
        public bool IsKnownVdd => string.Equals(Name.Trim(), "VDD by MTT", StringComparison.OrdinalIgnoreCase);
        public bool Independent => (IsIndirect || IsKnownVdd) && TargetCount == 1;
        public double RefreshHz => RefreshDenominator == 0 ? 0 : (double)RefreshNumerator / RefreshDenominator;
        public override string ToString() => $"{Source} · {Name} · {RefreshHz:F1} Hz";
    }
    [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] private struct Rational { public uint Numerator, Denominator; }
    [StructLayout(LayoutKind.Sequential)] private struct SourceInfo { public Luid Adapter; public uint Id, Mode, Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct TargetInfo
    {
        public Luid Adapter; public uint Id, Mode; public int Technology, Rotation, Scaling;
        public Rational Refresh; public int ScanLine, Available; public uint Flags;
    }
    [StructLayout(LayoutKind.Sequential)] private struct PathInfo { public SourceInfo Source; public TargetInfo Target; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public int Type; public uint Size; public Luid Adapter; public uint Id; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct TargetName
    {
        public Header Header; public uint Flags; public int Technology; public ushort Manufacturer, Product; public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Friendly;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] PathInfo[] pathArray, ref uint modes, IntPtr modeArray, IntPtr topology);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] private static extern int GetSource(ref SourceName name);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] private static extern int GetTarget(ref TargetName name);

    public static IReadOnlyList<Target> GetActive()
    {
        const uint active = 2;
        for (int retry = 0; retry < 4; retry++)
        {
            int status = GetDisplayConfigBufferSizes(active, out uint pathCount, out uint modeCount);
            if (status != 0) throw new InvalidOperationException($"DisplayConfig 크기 조회 실패: {status}");
            var paths = new PathInfo[checked((int)pathCount)];
            // DISPLAYCONFIG_MODE_INFO: 16-byte header + 48-byte union.
            IntPtr modes = Marshal.AllocHGlobal(checked((int)Math.Max(1u, modeCount) * 64));
            try
            {
                status = QueryDisplayConfig(active, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (status == 122) continue;
                if (status != 0) throw new InvalidOperationException($"DisplayConfig 조회 실패: {status}");
                var list = paths.Take((int)pathCount).ToArray();
                var result = new List<Target>();
                foreach (var p in list)
                {
                    var src = new SourceName { Header = new Header { Type = 1, Size = (uint)Marshal.SizeOf<SourceName>(), Adapter = p.Source.Adapter, Id = p.Source.Id } };
                    if (GetSource(ref src) != 0 || string.IsNullOrWhiteSpace(src.Name)) continue;
                    var dst = new TargetName { Header = new Header { Type = 2, Size = (uint)Marshal.SizeOf<TargetName>(), Adapter = p.Target.Adapter, Id = p.Target.Id } };
                    bool foundTarget = GetTarget(ref dst) == 0;
                    var name = foundTarget ? dst.Friendly : "";
                    int count = list.Count(q => q.Source.Id == p.Source.Id && q.Source.Adapter.Low == p.Source.Adapter.Low && q.Source.Adapter.High == p.Source.Adapter.High);
                    result.Add(new Target(src.Name, string.IsNullOrWhiteSpace(name) ? "디스플레이" : name, p.Target.Technology, count, p.Target.Refresh.Numerator, p.Target.Refresh.Denominator)
                    { DevicePath = foundTarget ? dst.Path ?? "" : "" });
                }
                return result;
            }
            finally { Marshal.FreeHGlobal(modes); }
        }
        throw new InvalidOperationException("디스플레이 구성이 변경 중입니다. 다시 시도하세요.");
    }
}
