using System.Buffers.Binary;
using TabletDisplay.Manager.Services;

internal sealed record TabletCapabilities(int Width, int Height, int MaxHz)
{
    public static TabletCapabilities? Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length != 12) return null;
        int w = BinaryPrimitives.ReadInt32LittleEndian(payload);
        int h = BinaryPrimitives.ReadInt32LittleEndian(payload[4..]);
        int hz = BinaryPrimitives.ReadInt32LittleEndian(payload[8..]);
        return w is >= 800 and <= 8192 && h is >= 600 and <= 8192 && w >= h && hz is >= 30 and <= 240 ? new(w,h,hz) : null;
    }
}

// The selected PC preset is a ceiling, not a request to exceed the panel or VDD.
internal static class TabletModePolicy
{
    public static DisplayModes.Mode? Choose(IEnumerable<DisplayModes.Mode> supported, DisplayModes.Mode ceiling, TabletCapabilities caps)
    {
        double ratio = (double)caps.Width / caps.Height;
        return supported
            .Where(m => m.Width >= 800 && m.Height >= 600 && m.Width <= Math.Min(ceiling.Width, caps.Width) &&
                m.Height <= Math.Min(ceiling.Height, caps.Height) && m.Width >= m.Height &&
                m.Hz >= 30 && m.Hz <= Math.Min(ceiling.Hz, caps.MaxHz))
            .OrderBy(m => Math.Abs((double)m.Width / m.Height / ratio - 1) > .03 ? 1 : 0)
            .ThenByDescending(m => m.Hz)
            .ThenBy(m => Math.Abs((double)m.Width / m.Height / ratio - 1) > .03 ? Math.Abs((double)m.Width / m.Height / ratio - 1) : 0)
            .ThenByDescending(m => (long)m.Width*m.Height)
            .FirstOrDefault();
    }
    public static void SelfTest()
    {
        DisplayModes.Mode[] modes = { new(1920,1080,120), new(1920,1200,60), new(1920,1200,120), new(2560,1600,60), new(2944,1840,144) };
        if (Choose(modes, new(2944,1840,144), new(2944,1840,120)) != new DisplayModes.Mode(1920,1200,120) ||
            Choose(modes, new(1920,1200,60), new(2944,1840,120)) != new DisplayModes.Mode(1920,1200,60) ||
            Choose(modes, new(2944,1840,144), new(1280,800,60)) != null ||
            ParseInvalid())
            throw new InvalidOperationException("Tablet mode policy test failed");
        ServerLog.Info("Tablet mode self-test passed: panel aspect, VDD list, PC ceiling, Hz cap, invalid capabilities.");
    }
    private static bool ParseInvalid() => TabletCapabilities.Parse(new byte[12]) != null ||
        TabletCapabilities.Parse(new byte[11]) != null;
}
