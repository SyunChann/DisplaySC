using System.Runtime.InteropServices;
using System.Text;
using TabletDisplay.Shared;

// A short, in-memory snapshot around a VDD topology transition, not a background
// window manager. Physical monitor identity is the DisplayConfig device path,
// never a friendly name (two identical monitors) or a transient DISPLAY number.
internal sealed class WindowPlacementSnapshot
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly Rect Offset(int x, int y) =>
            new() { Left = Left + x, Top = Top + y, Right = Right + x, Bottom = Bottom + y };
        public readonly bool Near(Rect other) =>
            Math.Abs((long)Left - other.Left) <= 2 && Math.Abs((long)Top - other.Top) <= 2 &&
            Math.Abs((long)Right - other.Right) <= 2 && Math.Abs((long)Bottom - other.Bottom) <= 2;
        public readonly bool Intersects(Rect other) =>
            Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public uint Length, Flags, ShowCmd;
        public Point MinPosition, MaxPosition;
        public Rect NormalPosition;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }
    private sealed record PhysicalMonitor(IntPtr Handle, string Path, Rect Bounds, Rect Work);
    private sealed record Window(IntPtr Handle, uint Thread, uint Process, string ClassName,
        PhysicalMonitor Monitor, Rect Bounds, Placement Placement, bool Maximized);

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attribute, out int value, uint size);

    private readonly List<Window> _windows;
    private WindowPlacementSnapshot(List<Window> windows) { _windows = windows; }

    // GetWindowRect, monitor rectangles and SetWindowPos must use the same
    // DPI context. Never hold a thread context across an await.
    private static T WithPhysicalCoordinates<T>(Func<T> action)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4)); // per-monitor aware v2
        if (previous == IntPtr.Zero) throw new InvalidOperationException("창 위치 DPI 컨텍스트 설정 실패");
        try { return action(); }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    private static List<PhysicalMonitor> PhysicalMonitors()
    {
        var topology = DisplayTopology.GetActive();
        var candidates = topology.Where(t => !t.IsIndirect && !t.IsKnownVdd &&
            t.TargetCount == 1 && !string.IsNullOrWhiteSpace(t.DevicePath)).ToArray();
        var result = new List<PhysicalMonitor>();
        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>(), Device = "" };
            if (!GetMonitorInfo(handle, ref info)) return true;
            var matches = candidates.Where(t => t.Source.Equals(info.Device, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 1 && candidates.Count(t => t.DevicePath.Equals(matches[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase)) == 1)
                result.Add(new PhysicalMonitor(handle, matches[0].DevicePath, info.Bounds, info.Work));
            return true;
        }, IntPtr.Zero)) throw new InvalidOperationException("물리 모니터 열거 실패");
        return result;
    }

    private static bool Eligible(IntPtr hwnd, out uint thread, out uint pid, out string name)
    {
        thread = 0; pid = 0; name = "";
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || hwnd == GetShellWindow() ||
            GetWindow(hwnd, 4) != IntPtr.Zero) return false; // GW_OWNER: dialogs/tool windows follow parent
        int style = GetWindowLong(hwnd, -16), ex = GetWindowLong(hwnd, -20);
        if ((style & 0x40000000) != 0 || (ex & (0x80 | 0x08000000)) != 0) return false; // child/tool/noactivate
        if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        var cls = new StringBuilder(256);
        if (GetClassName(hwnd, cls, cls.Capacity) <= 0) return false;
        name = cls.ToString();
        if (name is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow") return false;
        thread = GetWindowThreadProcessId(hwnd, out pid);
        return thread != 0 && pid != 0 && pid != (uint)Environment.ProcessId;
    }

    private static bool IsDragging(uint thread)
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(thread, ref info) && (info.Flags & 2) != 0; // GUI_INMOVESIZE
    }

    public static WindowPlacementSnapshot? TryCapture(string transition)
    {
        try
        {
            return WithPhysicalCoordinates<WindowPlacementSnapshot?>(() =>
            {
                var monitors = PhysicalMonitors();
                var windows = new List<Window>();
                if (monitors.Count == 0) return null;
                if (!EnumWindows((hwnd, _) =>
                {
                    if (!Eligible(hwnd, out uint thread, out uint pid, out string name) || IsDragging(thread)) return true;
                    var monitor = monitors.FirstOrDefault(m => m.Handle == MonitorFromWindow(hwnd, 0));
                    if (monitor == null || !GetWindowRect(hwnd, out var rect) || !rect.Intersects(monitor.Bounds) ||
                        rect.Width <= 0 || rect.Height <= 0) return true;
                    var placement = new Placement { Length = (uint)Marshal.SizeOf<Placement>() };
                    if (!GetWindowPlacement(hwnd, ref placement)) return true;
                    bool maximized = IsZoomed(hwnd);
                    // Borderless fullscreen windows are left alone (games, exclusive-style video).
                    if (!maximized && rect.Near(monitor.Bounds)) return true;
                    windows.Add(new Window(hwnd, thread, pid, name, monitor, rect, placement, maximized));
                    return true;
                }, IntPtr.Zero)) throw new InvalidOperationException("창 열거 실패");
                ServerLog.Info($"창 위치 보존 [{transition}]: 물리 화면 {monitors.Count}개, 창 {windows.Count}개 기록");
                return new WindowPlacementSnapshot(windows);
            });
        }
        catch (Exception ex)
        {
            ServerLog.Warn($"창 위치 기록 실패 [{transition}], 연결 계속: {ex.Message}");
            return null;
        }
    }

    // Only translate coordinates if the same physical monitor still has the
    // same dimensions and work-area insets. Never change its Windows mode.
    private static bool TryOffset(PhysicalMonitor old, PhysicalMonitor current, out int x, out int y)
    {
        x = current.Bounds.Left - old.Bounds.Left;
        y = current.Bounds.Top - old.Bounds.Top;
        return old.Path.Equals(current.Path, StringComparison.OrdinalIgnoreCase) &&
            old.Bounds.Width == current.Bounds.Width && old.Bounds.Height == current.Bounds.Height &&
            old.Work.Offset(x, y).Near(current.Work);
    }

    public async Task RestoreAsync(string transition)
    {
        if (_windows.Count == 0) return;
        // Allow Windows' initial display-change messages to settle; one pass only.
        await Task.Delay(350);
        try
        {
            WithPhysicalCoordinates(() =>
            {
                var monitors = PhysicalMonitors();
                int queued = 0, unchanged = 0, skipped = 0, failed = 0;
                foreach (var saved in _windows)
                {
                    var hwnd = saved.Handle;
                    var target = monitors.SingleOrDefault(m => m.Path.Equals(saved.Monitor.Path, StringComparison.OrdinalIgnoreCase));
                    if (target == null || !TryOffset(saved.Monitor, target, out int x, out int y) ||
                        !Eligible(hwnd, out uint thread, out uint pid, out string name) ||
                        thread != saved.Thread || pid != saved.Process || name != saved.ClassName ||
                        IsDragging(thread) || IsZoomed(hwnd) != saved.Maximized ||
                        !GetWindowRect(hwnd, out var actual))
                    { skipped++; continue; }

                    Rect desired = saved.Bounds.Offset(x, y);
                    if (!desired.Intersects(target.Bounds)) { skipped++; continue; }
                    bool ok;
                    if (saved.Maximized)
                    {
                        var now = new Placement { Length = (uint)Marshal.SizeOf<Placement>() };
                        if (!GetWindowPlacement(hwnd, ref now)) { skipped++; continue; }
                        // Placement uses workspace coordinates, not screen coordinates.
                        // For a relocated physical monitor, translate the normal rectangle only;
                        // the maximize-position field may be driver-dependent, so skip instead.
                        if (x != 0 || y != 0) { skipped++; continue; }
                        if (actual.Near(desired) && now.NormalPosition.Near(saved.Placement.NormalPosition))
                        { unchanged++; continue; }
                        var placement = saved.Placement;
                        placement.Flags |= 4; // WPF_ASYNCWINDOWPLACEMENT
                        placement.ShowCmd = 3; // already maximized; never restore/minimize for a move
                        ok = SetWindowPlacement(hwnd, ref placement);
                    }
                    else
                    {
                        if (actual.Near(desired)) { unchanged++; continue; }
                        // Screen-coordinate rect, no activation, no z-order change; async to
                        // avoid blocking on a hung third-party window.
                        const uint flags = 0x0004 | 0x0010 | 0x0200 | 0x4000;
                        ok = SetWindowPos(hwnd, IntPtr.Zero, desired.Left, desired.Top, desired.Width, desired.Height, flags);
                    }
                    if (ok) queued++; else failed++;
                }
                ServerLog.Info($"창 위치 보존 [{transition}]: 복원 요청 {queued}개, 유지 {unchanged}개, 제외 {skipped}개, 실패 {failed}개");
                return 0;
            });
        }
        catch (Exception ex) { ServerLog.Warn($"창 위치 복원 실패 [{transition}], 연결 계속: {ex.Message}"); }
    }

    public static void SelfTest()
    {
        var left = new PhysicalMonitor(IntPtr.Zero, "display-A", new Rect { Left = 0, Top = 0, Right = 2560, Bottom = 1440 },
            new Rect { Left = 0, Top = 0, Right = 2560, Bottom = 1400 });
        var portrait = new PhysicalMonitor(IntPtr.Zero, "display-B",
            new Rect { Left = 2560, Top = -580, Right = 4000, Bottom = 1980 },
            new Rect { Left = 2560, Top = -580, Right = 4000, Bottom = 1940 });
        var moved = portrait with { Bounds = portrait.Bounds.Offset(-4000, 100), Work = portrait.Work.Offset(-4000, 100) };
        var window = new Rect { Left = 2600, Top = -400, Right = 3500, Bottom = 700 };
        if (!TryOffset(portrait, moved, out int x, out int y) || x != -4000 || y != 100 ||
            !window.Offset(x, y).Near(new Rect { Left = -1400, Top = -300, Right = -500, Bottom = 800 }) ||
            TryOffset(left, portrait, out _, out _) ||
            TryOffset(portrait, moved with { Work = moved.Work.Offset(0, 20) }, out _, out _) ||
            TryOffset(portrait, moved with { Bounds = left.Bounds }, out _, out _))
            throw new InvalidOperationException("창 위치 좌표/물리 모니터 식별 테스트 실패");
        ServerLog.Info("Window layout self-test passed: physical identity, portrait negative coordinates, work-area guard.");
    }
}
