using System.IO;
using System.Diagnostics;
using System.Text;
using TabletDisplay.Manager.Models;

namespace TabletDisplay.Manager.Services;

/// <summary>
/// Sunshine(LizardByte, GPL-3.0)는 별도 설치된 외부 프로그램을 그대로 사용한다.
/// 이 클래스는 설치 여부 확인, 프로세스 실행/종료, 설정 파일(sunshine.conf) 생성만 담당하며
/// Sunshine 코드를 포함하거나 링크하지 않는다.
/// </summary>
public sealed class SunshineService
{
    public string? ExecutablePath { get; private set; }
    public string? ConfigDir => ExecutablePath == null
        ? null
        : Path.Combine(Path.GetDirectoryName(ExecutablePath)!, "config");
    public string? ConfigPath => ConfigDir == null ? null : Path.Combine(ConfigDir, "sunshine.conf");

    public bool IsInstalled => ExecutablePath != null && File.Exists(ExecutablePath);

    public bool IsRunning => Process.GetProcessesByName("sunshine").Length > 0;

    /// <summary>기본 설치 경로와 PATH에서 sunshine.exe를 찾는다.</summary>
    public string? Detect()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sunshine", "sunshine.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Sunshine", "sunshine.exe"),
        };
        ExecutablePath = candidates.FirstOrDefault(File.Exists)
                         ?? ProcessRunner.FindExecutable("sunshine.exe");
        return ExecutablePath;
    }

    public void Start()
    {
        if (!IsInstalled) throw new InvalidOperationException("Sunshine이 설치되어 있지 않습니다.");
        if (IsRunning) return;
        Process.Start(new ProcessStartInfo
        {
            FileName = ExecutablePath!,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath!)!,
            UseShellExecute = true, // 관리자 권한 승격 프롬프트 허용
        });
    }

    public void Stop()
    {
        foreach (var p in Process.GetProcessesByName("sunshine"))
        {
            try { p.Kill(entireProcessTree: true); } catch { /* 권한 부족 시 무시 */ }
            p.Dispose();
        }
    }

    public static void OpenWebUi() =>
        Process.Start(new ProcessStartInfo("https://localhost:47990") { UseShellExecute = true });

    /// <summary>
    /// NVENC 인코딩 기준 sunshine.conf 내용을 생성한다.
    /// 키 이름은 Sunshine 공식 문서(docs.lizardbyte.dev Configuration)를 따른다.
    /// </summary>
    public static string BuildConfig(DisplayProfile profile, string? outputName)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# TabletDisplay가 생성한 Sunshine 설정");
        sb.AppendLine("# Sunshine 자체는 LizardByte의 GPL-3.0 프로그램이며 별도 설치가 필요합니다.");
        sb.AppendLine("sunshine_name = TabletDisplay");
        sb.AppendLine("locale = ko");
        sb.AppendLine();
        sb.AppendLine("# --- 인코더: NVIDIA NVENC (RTX 4070 SUPER 등) ---");
        sb.AppendLine("encoder = nvenc");
        sb.AppendLine("nvenc_preset = 1");               // P1 = 가장 빠름(저지연)
        sb.AppendLine("nvenc_latency_over_power = enabled");
        sb.AppendLine("nvenc_twopass = disabled");
        // hevc_mode: 0=클라이언트 결정, 1=HEVC 비활성, 2=HEVC 8비트, 3=HEVC 10비트(HDR)
        // av1_mode : 0=클라이언트 결정, 1=AV1 비활성, 2=AV1 8비트, 3=AV1 10비트(HDR)
        switch (profile.Codec)
        {
            case "hevc":
                sb.AppendLine("hevc_mode = 2");
                sb.AppendLine("av1_mode = 1");
                break;
            case "av1":
                sb.AppendLine("hevc_mode = 1");
                sb.AppendLine("av1_mode = 2");
                break;
            default: // h264
                sb.AppendLine("hevc_mode = 1");
                sb.AppendLine("av1_mode = 1");
                break;
        }
        sb.AppendLine();
        sb.AppendLine("# --- 디스플레이 ---");
        if (!string.IsNullOrWhiteSpace(outputName))
            sb.AppendLine($"output_name = {outputName.Trim()}"); // 예: \\\\.\\DISPLAY2 (가상 디스플레이)
        else
            sb.AppendLine("# output_name = \\\\.\\DISPLAY2  # 가상 디스플레이 번호를 확인해 주석을 해제하세요");
        // Sunshine이 광고하는 FPS 모드. 실제 달성 FPS는 클라이언트 설정·네트워크·디코더에 달려 있다.
        var fpsModes = new SortedSet<int> { 30, 60, 90, 120, profile.RefreshRateHz };
        sb.AppendLine($"fps = [{string.Join(", ", fpsModes)}]");
        sb.AppendLine($"# 목표 해상도 {profile.Width}x{profile.Height}@{profile.RefreshRateHz}Hz는");
        sb.AppendLine("# Virtual Display Driver 설정(vdd_settings.xml)과 Moonlight 클라이언트 해상도 설정이 함께 맞아야 합니다.");
        sb.AppendLine();
        sb.AppendLine("# --- 네트워크 ---");
        sb.AppendLine("upnp = disabled"); // LAN 전용 사용 권장. 외부 접속이 필요하면 직접 켜세요.
        return sb.ToString();
    }

    /// <summary>기존 설정을 백업한 뒤 새 설정을 적용한다. Program Files 쓰기에는 관리자 권한이 필요할 수 있다.</summary>
    public string ApplyConfig(string configText)
    {
        if (ConfigPath == null) throw new InvalidOperationException("Sunshine 설치 경로를 먼저 확인하세요.");
        Directory.CreateDirectory(ConfigDir!);
        if (File.Exists(ConfigPath))
        {
            var backup = ConfigPath + $".bak-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(ConfigPath, backup);
        }
        File.WriteAllText(ConfigPath, configText, new UTF8Encoding(false));
        return ConfigPath;
    }
}
