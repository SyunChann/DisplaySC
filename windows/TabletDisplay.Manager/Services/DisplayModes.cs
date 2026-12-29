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
