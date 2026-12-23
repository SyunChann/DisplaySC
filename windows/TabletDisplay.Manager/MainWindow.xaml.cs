using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TabletDisplay.Manager.Models;
using TabletDisplay.Manager.Services;

namespace TabletDisplay.Manager;

public partial class MainWindow : Window
{
    private readonly SunshineService _sunshine = new();
    private readonly VirtualDisplayService _vdd = new();
    private readonly AdbService _adb = new();
    private readonly StatsService _stats = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        InitializeComponent();
        ProfileCombo.ItemsSource = DisplayProfile.Presets;
        ProfileCombo.SelectedIndex = 0;
        RefreshStatus();
        ShowLocalIps();
        PreviewConfigs();
        _timer.Tick += (_, _) => UpdateStats();
        _timer.Start();
        Log("TabletDisplay 관리 프로그램을 시작했습니다.");
        Log("Sunshine, Virtual Display Driver, Moonlight는 각 프로젝트에서 별도로 설치해야 합니다. (THIRD_PARTY_NOTICES.md 참고)");
    }

    private DisplayProfile SelectedProfile =>
        ProfileCombo.SelectedItem as DisplayProfile ?? DisplayProfile.Presets[0];

    private void Log(string message)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        LogBox.ScrollToEnd();
    }

    private void RefreshStatus()
    {
        var sunshinePath = _sunshine.Detect();
        SunshineStatusText.Text = sunshinePath == null
            ? "Sunshine: 설치를 찾지 못했습니다. 공식 릴리스에서 설치하세요."
            : $"Sunshine: 설치됨 ({sunshinePath}) / 실행 중: {(_sunshine.IsRunning ? "예" : "아니오")}";

        VddStatusText.Text = _vdd.IsDriverDirPresent
            ? $"Virtual Display Driver: 설정 폴더 있음 ({VirtualDisplayService.DefaultSettingsDir})"
            : "Virtual Display Driver: 설정 폴더가 없습니다. 드라이버를 먼저 설치하세요.";

        var adbPath = _adb.Detect();
        AdbStatusText.Text = adbPath == null
            ? "adb: 찾지 못했습니다. Android SDK platform-tools 설치 시 USB 기능을 쓸 수 있습니다."
            : $"adb: {adbPath}";
    }

    private void ShowLocalIps()
    {
        try
        {
            var ips = Dns.GetHostAddresses(Dns.GetHostName())
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.ToString());
            LocalIpText.Text = "이 PC의 LAN IP: " + string.Join(", ", ips);
        }
        catch (Exception ex)
        {
            LocalIpText.Text = $"LAN IP 확인 실패: {ex.Message}";
        }
    }

    private void PreviewConfigs()
    {
        var profile = SelectedProfile;
        ConfigPreviewBox.Text =
            "===== sunshine.conf =====\r\n" +
            SunshineService.BuildConfig(profile, OutputNameBox.Text) +
            "\r\n===== vdd_settings.xml =====\r\n" +
            VirtualDisplayService.BuildSettingsXml(profile, GpuNameBox.Text);
    }

    private void UpdateStats()
    {
        var s = _stats.Sample();
        var cpu = s.SunshineCpuPercent is { } c ? $"{c:F1}%" : "측정 대기";
        var mem = s.SunshineMemoryMb is { } m ? $"{m:F0} MB" : "-";
        var up = s.SunshineUptime is { } u ? u.ToString(@"hh\:mm\:ss") : "-";
        StatsText.Text =
            $"Sunshine 실행: {(s.SunshineRunning ? "예" : "아니오")}   CPU: {cpu}   메모리: {mem}   가동: {up}\r\n" +
            $"네트워크(전체 어댑터 실측): 송신 {s.NetworkSendMbps:F1} Mbps / 수신 {s.NetworkReceiveMbps:F1} Mbps\r\n" +
            $"선택 프로파일: {SelectedProfile}";
    }

    private static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    // ---- 이벤트 핸들러 ----
    private void OnRefreshStatus(object sender, RoutedEventArgs e) { RefreshStatus(); Log("상태를 다시 확인했습니다."); }

    private void OnStartSunshine(object sender, RoutedEventArgs e)
    {
        try { _sunshine.Start(); Log("Sunshine 시작을 요청했습니다."); }
        catch (Exception ex) { Log($"Sunshine 시작 실패: {ex.Message}"); }
        RefreshStatus();
    }

    private void OnStopSunshine(object sender, RoutedEventArgs e)
    {
        _sunshine.Stop();
        Log("Sunshine 종료를 요청했습니다. (서비스로 실행 중이면 관리자 권한이 필요할 수 있습니다)");
        RefreshStatus();
    }

    private void OnOpenWebUi(object sender, RoutedEventArgs e) => SunshineService.OpenWebUi();
    private void OnOpenSunshineDownload(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/LizardByte/Sunshine/releases");
    private void OnOpenVddDownload(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/VirtualDrivers/Virtual-Display-Driver/releases");

    private void OnProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) PreviewConfigs();
    }

    private void OnPreviewConfigs(object sender, RoutedEventArgs e) => PreviewConfigs();

    private void OnApplySunshineConfig(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = SunshineService.BuildConfig(SelectedProfile, OutputNameBox.Text);
            var path = _sunshine.ApplyConfig(text);
            Log($"Sunshine 설정을 적용했습니다: {path} (기존 파일은 .bak으로 백업)");
            Log("적용하려면 Sunshine을 재시작하세요.");
        }
        catch (UnauthorizedAccessException)
        {
            Log("권한이 부족합니다. 이 프로그램을 관리자 권한으로 다시 실행한 뒤 적용하세요.");
        }
        catch (Exception ex) { Log($"Sunshine 설정 적용 실패: {ex.Message}"); }
    }

    private void OnApplyVddConfig(object sender, RoutedEventArgs e)
    {
        try
        {
            var xml = VirtualDisplayService.BuildSettingsXml(SelectedProfile, GpuNameBox.Text);
            var path = _vdd.ApplySettings(xml);
            Log($"VDD 설정을 적용했습니다: {path} (기존 파일은 .bak으로 백업)");
            Log("적용하려면 가상 디스플레이 장치를 다시 시작하거나 PC를 재부팅하세요.");
        }
        catch (UnauthorizedAccessException)
        {
            Log("권한이 부족합니다. 이 프로그램을 관리자 권한으로 다시 실행한 뒤 적용하세요.");
        }
        catch (Exception ex) { Log($"VDD 설정 적용 실패: {ex.Message}"); }
    }

    private async void OnAdbDevices(object sender, RoutedEventArgs e)
    {
        _adb.Detect();
        var r = await _adb.DevicesAsync();
        Log("adb devices:\r\n" + r.Combined);
    }

    private async void OnAdbReverse(object sender, RoutedEventArgs e)
    {
        _adb.Detect();
        Log(await _adb.ReverseSunshinePortsAsync());
    }

    private async void OnAdbReverseRemove(object sender, RoutedEventArgs e)
    {
        _adb.Detect();
        Log(await _adb.RemoveReverseAsync());
    }
}
