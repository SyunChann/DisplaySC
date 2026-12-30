using System.Runtime.InteropServices;

namespace TabletDisplay.Manager.Services;
internal static class DisplayModes
{
    internal sealed record Mode(int Width, int Height, int Hz)
    {
        public override string ToString() => $"{Width} × {Height} / {Hz} Hz";
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, X, Y, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public short LogPixels;
        public int Bits, Width, Height, Flags, Frequency, IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string name, int number, ref DevMode mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string name, ref DevMode mode, IntPtr hwnd, uint flags, IntPtr param);
    private static DevMode Empty() => new() { Size = (short)Marshal.SizeOf<DevMode>(), Device = "", Form = "" };
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice info, uint flags);
    private static DisplayDevice EmptyDevice() => new() { Size = Marshal.SizeOf<DisplayDevice>(), Name = "", Description = "", Id = "", Key = "" };
    internal static bool TryAttachMtt(string instanceId, Mode mode)
    {
        var candidates = new List<string>();
        int right = 0;
        for (uint i = 0; ; i++)
        {
            var adapter = EmptyDevice();
            if (!EnumDisplayDevices(null, i, ref adapter, 0)) break;
            if ((adapter.Flags & 1) != 0)
            {
                var current = Empty();
                if (EnumDisplaySettings(adapter.Name, -1, ref current)) right = Math.Max(right, current.X + current.Width);
                continue;
            }
            if ((adapter.Flags & 4) != 0) continue; // never touch primary
            bool isMtt = string.Equals(adapter.Id, instanceId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(adapter.Id, @"ROOT\MttVDD", StringComparison.OrdinalIgnoreCase)
                || string.Equals(adapter.Id, "MttVDD", StringComparison.OrdinalIgnoreCase);
            if (!isMtt) continue;
            var monitor = EmptyDevice();
            if (EnumDisplayDevices(adapter.Name, 0, ref monitor, 0) &&
                string.Equals(monitor.Description.Trim(), "VDD by MTT", StringComparison.OrdinalIgnoreCase))
                candidates.Add(adapter.Name);
        }
        if (candidates.Count != 1 || right <= 0) return false;
        string name = candidates[0];
        if (!List(name).Contains(mode)) return false;
        var d = Empty();
        if (!EnumDisplaySettings(name, -2, ref d)) return false;
        d.X = right; d.Y = 0; d.Width = mode.Width; d.Height = mode.Height; d.Frequency = mode.Hz;
        d.Fields = 0x20 | 0x80000 | 0x100000 | 0x400000; // position and requested mode only
        if (ChangeDisplaySettingsEx(name, ref d, IntPtr.Zero, 2, IntPtr.Zero) != 0) return false;
        return ChangeDisplaySettingsEx(name, ref d, IntPtr.Zero, 1, IntPtr.Zero) == 0;
    }
    internal static bool IsPrimary(string name)
    {
        var d = Empty();
        if (!EnumDisplaySettings(name, -1, ref d)) throw new InvalidOperationException("화면 위치 조회 실패");
        return d.X == 0 && d.Y == 0;
    }
    internal sealed record DesktopRect(int X, int Y, int W, int H);
    internal static DesktopRect? Bounds(string name)
    {
        var d = Empty();
        return EnumDisplaySettings(name, -1, ref d) ? new(d.X, d.Y, d.Width, d.Height) : null;
    }
    // Only called after validating an independent MTT output and physical topology.
    internal static bool TryPosition(string name, int x, int y)
    {
        var d = Empty();
        if (!EnumDisplaySettings(name, -1, ref d) || (d.X == 0 && d.Y == 0)) return false;
        if (d.X == x && d.Y == y) return true;
        d.X = x; d.Y = y;
        d.Fields = 0x20; // DM_POSITION only, not resolution or refresh
        return ChangeDisplaySettingsEx(name, ref d, IntPtr.Zero, 2, IntPtr.Zero) == 0 &&
               ChangeDisplaySettingsEx(name, ref d, IntPtr.Zero, 0, IntPtr.Zero) == 0;
    }
    internal static Mode? Current(string name)
    {
        var d = Empty();
        return EnumDisplaySettings(name, -1, ref d) ? new(d.Width, d.Height, d.Frequency) : null;
    }
    internal static Mode[] List(string name)
    {
        var modes = new HashSet<Mode>();
        for (int i = 0; ; i++)
        {
            var d = Empty();
            if (!EnumDisplaySettings(name, i, ref d)) break;
            if (d.Bits >= 32 && d.Width >= 800 && d.Height >= 600 && d.Width <= 3840 && d.Height <= 2160 && d.Width % 2 == 0 && d.Height % 2 == 0 && d.Frequency is >= 30 and <= 144 && d.Orientation == 0)
                modes.Add(new(d.Width, d.Height, d.Frequency));
        }
        return modes.OrderBy(m => m.Width).ThenBy(m => m.Height).ThenBy(m => m.Hz).ToArray();
    }
    internal static void Apply(string name, Mode mode)
    {
        var d = Empty();
        if (!EnumDisplaySettings(name, -1, ref d)) throw new InvalidOperationException("현재 화면 모드를 읽을 수 없습니다.");
        d.Width = mode.Width; d.Height = mode.Height; d.Frequency = mode.Hz;
        d.Fields = 0x80000 | 0x100000 | 0x400000; // width, height, frequency only
        int test = ChangeDisplaySettingsEx(name, ref d, IntPtr.Zero, 2, IntPtr.Zero);
        if (test != 0) throw new InvalidOperationException($"지원되지 않는 화면 모드: {test}");
        int result = ChangeDisplaySettingsEx(name, ref d, IntPtr.Zero, 0, IntPtr.Zero);
        if (result != 0) throw new InvalidOperationException($"화면 모드 적용 실패: {result}");
    }
}
