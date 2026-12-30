using System.IO;
using System.Text.Json;
using TabletDisplay.Shared;
using TabletDisplay.Manager.Services;

// Store only the VDD position. Physical monitor identity and geometry form a guard,
// never a prescription for rearranging physical monitors.
internal static class VirtualPlacement
{
    internal sealed record Physical(string Path, DisplayModes.DesktopRect Bounds);
    internal sealed record Saved(int X, int Y, int W, int H, Physical[] Physicals);
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplaySC", "virtual-placement.json");
    private static Physical[]? Physicals(IReadOnlyList<DisplayTopology.Target> topology)
    {
        var result = new List<Physical>();
        foreach (var t in topology.Where(t => !t.IsKnownVdd))
        {
            if (t.IsIndirect || t.TargetCount != 1 || string.IsNullOrWhiteSpace(t.DevicePath) ||
                DisplayModes.Bounds(t.Source) is not { } rect || rect.W <= 0 || rect.H <= 0)
                return null;
            result.Add(new(t.DevicePath.ToUpperInvariant(), rect));
        }
        if (result.Count == 0 || result.Select(x => x.Path).Distinct().Count() != result.Count) return null;
        return result.OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    }
    internal static bool Valid(DisplayModes.DesktopRect v, IEnumerable<DisplayModes.DesktopRect> physical)
    {
        if ((v.X == 0 && v.Y == 0) || v.W <= 0 || v.H <= 0 || Math.Abs((long)v.X) > 30000 || Math.Abs((long)v.Y) > 30000) return false;
        long right = (long)v.X + v.W, bottom = (long)v.Y + v.H;
        bool adjacent = false;
        foreach (var r in physical)
        {
            long rr = (long)r.X + r.W, rb = (long)r.Y + r.H;
            bool xOverlap = Math.Max(v.X, r.X) < Math.Min(right, rr);
            bool yOverlap = Math.Max(v.Y, r.Y) < Math.Min(bottom, rb);
            if (xOverlap && yOverlap) return false;
            if ((xOverlap && (bottom == r.Y || v.Y == rb)) || (yOverlap && (right == r.X || v.X == rr))) adjacent = true;
        }
        return adjacent;
    }
    internal static void Save()
    {
        try
        {
            var topology = DisplayTopology.GetActive();
            var t = topology.SingleOrDefault(x => x.IsKnownVdd && x.Independent);
            var physical = Physicals(topology);
            if (t == null || physical == null || DisplayModes.IsPrimary(t.Source) || DisplayModes.Bounds(t.Source) is not { } v ||
                !Valid(v, physical.Select(x => x.Bounds))) return;
            var saved = new Saved(v.X, v.Y, v.W, v.H, physical);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(tmp, JsonSerializer.Serialize(saved)); File.Move(tmp, FilePath, true); }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
            ServerLog.Info($"가상 모니터 배치 저장: ({v.X},{v.Y})");
        }
        catch (Exception ex) { ServerLog.Warn("가상 모니터 배치 저장 생략: " + ex.Message); }
    }
    internal static void Restore(DisplayTopology.Target t)
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath));
            var topology = DisplayTopology.GetActive();
            var current = topology.SingleOrDefault(x => x.IsKnownVdd && x.Independent);
            var physical = Physicals(topology);
            if (saved == null || saved.Physicals == null || physical == null || !saved.Physicals.SequenceEqual(physical) ||
                current == null || current.Source != t.Source || current.DevicePath != t.DevicePath || DisplayModes.IsPrimary(current.Source) ||
                DisplayModes.Bounds(current.Source) is not { } v || saved.W != v.W || saved.H != v.H ||
                !Valid(new(saved.X, saved.Y, v.W, v.H), physical.Select(x => x.Bounds)))
            { ServerLog.Info("가상 모니터 배치 복원 생략: 모니터 구성 또는 해상도 변경"); return; }
            if (!DisplayModes.TryPosition(current.Source, saved.X, saved.Y))
            { ServerLog.Warn("가상 모니터 배치 복원 실패: Windows에서 배치를 확인하세요."); return; }
            var after = Physicals(DisplayTopology.GetActive());
            if (after == null || !physical.SequenceEqual(after) || DisplayModes.Bounds(current.Source) != new DisplayModes.DesktopRect(saved.X, saved.Y, v.W, v.H))
                ServerLog.Warn("가상 모니터 배치 적용 결과가 예상과 다릅니다. Windows에서 배치를 확인하세요.");
            else ServerLog.Info($"가상 모니터 배치 복원: ({saved.X},{saved.Y})");
        }
        catch (Exception ex) { ServerLog.Warn("가상 모니터 배치 복원 생략: " + ex.Message); }
    }
    internal static void SelfTest()
    {
        DisplayModes.DesktopRect[] p = { new(0,0,2560,1440), new(2560,-580,1440,2560) };
        if (!Valid(new(371,1440,1920,1200), p) || !Valid(new(-1920,0,1920,1200),p) ||
            Valid(new(0,0,1920,1200),p) || Valid(new(4000,3000,1920,1200),p) || Valid(new(2559,0,1920,1200),p))
            throw new InvalidOperationException("Virtual placement safety test failed");
        ServerLog.Info("Virtual placement self-test passed: adjacency, overlap, negative coordinates.");
    }
}
