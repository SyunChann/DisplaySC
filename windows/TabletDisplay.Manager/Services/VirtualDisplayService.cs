using System.IO;
using System.Text;
using TabletDisplay.Manager.Models;

namespace TabletDisplay.Manager.Services;

/// <summary>
/// Virtual Display Driver(VirtualDrivers, MIT)는 별도 설치하는 드라이버다.
/// 이 클래스는 드라이버가 읽는 vdd_settings.xml 프로파일 생성/적용만 담당한다.
/// 기본 설정 위치는 C:\VirtualDisplayDriver\vdd_settings.xml 이다.
/// </summary>
public sealed class VirtualDisplayService
{
    public const string DefaultSettingsDir = @"C:\VirtualDisplayDriver";
    public string SettingsPath => Path.Combine(DefaultSettingsDir, "vdd_settings.xml");

    public bool IsDriverDirPresent => Directory.Exists(DefaultSettingsDir);

    /// <summary>선택한 해상도·주사율을 포함하는 vdd_settings.xml을 생성한다.</summary>
    public static string BuildSettingsXml(DisplayProfile profile, string gpuFriendlyName = "default")
    {
        var rates = new SortedSet<int> { 60, 90, 120, profile.RefreshRateHz };
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        sb.AppendLine("<!-- TabletDisplay가 생성한 Virtual Display Driver 설정 -->");
        sb.AppendLine("<vdd_settings>");
        sb.AppendLine("  <monitors>");
        sb.AppendLine("    <count>1</count>");
        sb.AppendLine("  </monitors>");
        sb.AppendLine("  <gpu>");
        sb.AppendLine($"    <friendlyname>{Escape(gpuFriendlyName)}</friendlyname>");
        sb.AppendLine("  </gpu>");
        sb.AppendLine("  <global>");
        foreach (var r in rates)
            sb.AppendLine($"    <g_refresh_rate>{r}</g_refresh_rate>");
        sb.AppendLine("  </global>");
        sb.AppendLine("  <resolutions>");
        // 대상 해상도를 첫 항목으로, 흔한 대체 해상도를 함께 제공한다.
        var resolutions = new List<(int, int)> { (profile.Width, profile.Height) };
        foreach (var r in new[] { (2560, 1600), (1920, 1200), (1920, 1080) })
            if (!resolutions.Contains(r)) resolutions.Add(r);
        foreach (var (w, h) in resolutions)
        {
            sb.AppendLine("    <resolution>");
            sb.AppendLine($"      <width>{w}</width>");
            sb.AppendLine($"      <height>{h}</height>");
            sb.AppendLine($"      <refresh_rate>{profile.RefreshRateHz}</refresh_rate>");
            sb.AppendLine("    </resolution>");
        }
        sb.AppendLine("  </resolutions>");
        sb.AppendLine("  <options>");
        sb.AppendLine("    <CustomEdid>false</CustomEdid>");
        sb.AppendLine("    <EdidCeaOverride>false</EdidCeaOverride>");
        sb.AppendLine("    <SDR10bit>false</SDR10bit>");
        sb.AppendLine("  </options>");
        sb.AppendLine("</vdd_settings>");
        return sb.ToString();
    }

    /// <summary>백업 후 적용. 드라이버 재시작(장치 다시 시작 또는 재부팅)이 필요할 수 있다.</summary>
    public string ApplySettings(string xml)
    {
        Directory.CreateDirectory(DefaultSettingsDir);
        if (File.Exists(SettingsPath))
            File.Copy(SettingsPath, SettingsPath + $".bak-{DateTime.Now:yyyyMMdd-HHmmss}");
        File.WriteAllText(SettingsPath, xml, new UTF8Encoding(false));
        return SettingsPath;
    }

    private static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
