using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using TabletDisplay.Manager.Services;
using TabletDisplay.Shared;

namespace TabletDisplay.Manager;

public partial class MainWindow : Window
{
    private Process? server;
    private bool serverOwnsVdd;
    private string? adb;
    private bool usbMapped;
    private bool busy;
    private bool closing;
    private bool exitRequested;
    private bool settingsReady;
    private ConnectionSettings previousSettings = new();
    private Dictionary<string, ConnectionSettings> profiles = new();
    private bool startupReady;
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripMenuItem? trayStop;
    private Drawing.Icon? trayIcon;
    private Forms.ContextMenuStrip? trayMenu;
    private string? pairAddress, pairToken, pairFingerprint;
    private static readonly Regex Performance = new(@"전송 (?<fps>[0-9.,]+)fps, (?:인코딩 평균 [0-9.,]+ms, 전송 )?(?<mbps>[0-9.,]+)Mbps", RegexOptions.CultureInvariant);
    private static readonly Regex Processing = new(@"캡처~전송 호출 완료 (?<ms>[0-9.,]+)ms", RegexOptions.CultureInvariant);
    private const string Port = "tcp:47800";
    public MainWindow()
    {
        InitializeComponent();
        AutoModeBox.ItemsSource = new[] {
            new DisplayModes.Mode(1920,1200,60), new DisplayModes.Mode(1920,1200,120),
            new DisplayModes.Mode(2560,1600,60), new DisplayModes.Mode(2560,1600,120),
            new DisplayModes.Mode(2944,1840,60), new DisplayModes.Mode(2944,1840,120), new DisplayModes.Mode(2944,1840,144)
        };
        AutoModeBox.SelectedIndex = 0;
        InitializeTray();
        VersionText.Text = "v" + ReleaseInfo.Current + " · 태블릿 확장 모니터";
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) HideToTray(); };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveSettings(); };
        Loaded += async (_, _) => {
            if (settingsReady) return;
            LoadSettings();
            settingsReady = true;
            try { profiles = ConnectionSettingsStore.LoadProfiles(); RefreshProfiles(); } catch (Exception ex) { Log("프로필 읽기 실패: " + ex.Message); }
            RefreshStartup();
            if (Environment.GetCommandLineArgs().Contains("--tray") && tray != null) Dispatcher.BeginInvoke(new Action(HideToTray));
            foreach (var box in new[] { AutoModeBox, DisplayBox, ModeBox, BitrateBox, ConversionBox, TransportBox, IpBox })
                box.SelectionChanged += (_, _) => QueueSettingsSave();
            foreach (var box in new[] { AutoDisplayBox, LowLatencyBox, KeepAwakeBox, PreserveWindowsBox, ReconnectGraceBox, RememberPlacementBox, DarkModeBox, TabletAutoModeBox, AdaptiveBitrateBox })
            {
                box.Checked += (_, _) => QueueSettingsSave();
                box.Unchecked += (_, _) => QueueSettingsSave();
            }
            if (Automatic)
            {
                busy = true; StartButton.IsEnabled = false; LockSettings(true);
                SetStatus("가상 화면 확인 중", "#F7D58B");
                try { await RecoverIdleVddAsync(); }
                finally { busy = false; Reset(); }
            }
        };
        Closing += (_, e) =>
        {
            if (closing) return;
            e.Cancel = true;
            if (tray != null) Dispatcher.BeginInvoke(new Action(HideToTray));
            else Dispatcher.BeginInvoke(new Action(async () => await ExitProgramAsync())); // 트레이 생성 실패 시 종료할 방법은 유지
        };
    }
    private void HideToTray()
    {
        if (tray == null) return;
        ShowInTaskbar = false;
        Hide();
    }

    private async Task ExitProgramAsync()
    {
        if (exitRequested) return;
        exitRequested = true;
        HideToTray(); // 실제 정리는 백그라운드에서, 창은 즉시 숨김
        SetStatus("종료 중", "#F7D58B");
        saveTimer.Stop(); SaveSettings();
        // 시작/종료 작업이 진행 중이면 동시에 장치를 변경하지 않는다.
        while (busy) await Task.Delay(50);
        busy = true;
        SetStatus("종료 중", "#F7D58B");
        try { await StopServerAsync(); await RemoveUsb(); }
        finally
        {
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            trayMenu?.Dispose(); trayIcon?.Dispose();
            closing = true; Close();
        }
    }
    private void InitializeTray()
    {
        try
        {
            trayIcon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
            trayStop = new Forms.ToolStripMenuItem("서버 종료", null, (_, _) => Dispatcher.BeginInvoke(new Action(() => StopClick(this, null!)))) { Enabled = false };
            trayMenu = new Forms.ContextMenuStrip();
            trayMenu.Items.Add("DisplaySC 열기", null, (_, _) => Dispatcher.BeginInvoke(new Action(RestoreWindow)));
            trayMenu.Items.Add(trayStop);
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add("프로그램 종료", null, (_, _) => Dispatcher.BeginInvoke(new Action(async () => await ExitProgramAsync())));
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "DisplaySC · 대기 중", ContextMenuStrip = trayMenu, Visible = true };
            tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(RestoreWindow));
        }
        catch (Exception ex)
        {
            tray?.Dispose(); tray = null;
            trayMenu?.Dispose(); trayMenu = null; trayIcon?.Dispose(); trayIcon = null;
            Log("트레이 초기화 실패: " + ex.Message);
        }
    }
    private void RestoreWindow()
    {
        if (exitRequested) return;
        ShowInTaskbar = true;
        Show(); WindowState = WindowState.Normal; Activate();
    }
    private void QueueSettingsSave()
    {
        if (!settingsReady || exitRequested || closing) return;
        saveTimer.Stop(); saveTimer.Start();
    }
    private void LoadSettings()
    {
        try { previousSettings = ConnectionSettingsStore.Load(); }
        catch (Exception ex) { Log("저장된 설정 읽기 실패, 기본값 사용: " + ex.Message); }
        ApplySettings(previousSettings);
        DarkModeBox.IsChecked = previousSettings.DarkMode;
        ApplyTheme(previousSettings.DarkMode);
    }
    private void ApplySettings(ConnectionSettings value)
    {
        AutoDisplayBox.IsChecked = value.Automatic;
        TransportBox.SelectedIndex = value.Usb ? 0 : 1;
        Refresh();
        AutoModeChanged(this, null!); TransportChanged(TransportBox, null!);
        var preset = new DisplayModes.Mode(value.Width, value.Height, value.Hz);
        if (AutoModeBox.Items.Contains(preset)) AutoModeBox.SelectedItem = preset;
        if (value.ManualSource != null)
        {
            var target = DisplayBox.Items.OfType<DisplayTopology.Target>().FirstOrDefault(t => t.Source == value.ManualSource);
            if (target != null)
            {
                DisplayBox.SelectedItem = target;
                var manual = new DisplayModes.Mode(value.ManualWidth, value.ManualHeight, value.ManualHz);
                if (ModeBox.Items.Contains(manual)) ModeBox.SelectedItem = manual;
            }
            else if (!value.Automatic) { DisplayBox.SelectedIndex = -1; Log("저장한 가상 화면을 찾을 수 없습니다. 다시 선택하세요."); }
        }
        if (value.Ip == null && !Usb) IpBox.SelectedIndex = IpBox.Items.Count == 1 ? 0 : -1;
        if (value.Ip != null)
        {
            if (IpBox.Items.Contains(value.Ip)) IpBox.SelectedItem = value.Ip;
            else if (!Usb)
            {
                IpBox.SelectedIndex = IpBox.Items.Count == 1 ? 0 : -1;
                Log("저장한 LAN 주소가 변경되었습니다. PC 주소를 다시 확인하세요.");
            }
        }
        var bitrate = BitrateBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x => x.Content?.ToString() == value.Bitrate.ToString());
        if (bitrate != null) BitrateBox.SelectedItem = bitrate;
        var conversion = ConversionBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x => x.Tag?.ToString() == value.Conversion);
        if (conversion != null) ConversionBox.SelectedItem = conversion;
        LowLatencyBox.IsChecked = value.LowLatency;
        KeepAwakeBox.IsChecked = value.KeepAwake;
        PreserveWindowsBox.IsChecked = value.PreserveWindows;
        ReconnectGraceBox.IsChecked = value.ReconnectGrace;
        RememberPlacementBox.IsChecked = value.RememberPlacement;
        TabletAutoModeBox.IsChecked = value.TabletAutoMode;
        AdaptiveBitrateBox.IsChecked = value.AdaptiveBitrate;
    }
    private bool SaveSettings()
    {
        if (!settingsReady) return false;
        try
        {
            var preset = AutoModeBox.SelectedItem as DisplayModes.Mode;
            var manual = ModeBox.SelectedItem as DisplayModes.Mode;
            var bitrate = (BitrateBox.SelectedItem as ComboBoxItem)?.Content?.ToString();
            var value = previousSettings with
            {
                Automatic = Automatic, Usb = Usb, Ip = IpBox.SelectedItem as string ?? previousSettings.Ip,
                Width = preset?.Width ?? previousSettings.Width, Height = preset?.Height ?? previousSettings.Height,
                Hz = preset?.Hz ?? previousSettings.Hz,
                ManualSource = Selected?.Source ?? previousSettings.ManualSource,
                ManualWidth = manual?.Width ?? previousSettings.ManualWidth,
                ManualHeight = manual?.Height ?? previousSettings.ManualHeight,
                ManualHz = manual?.Hz ?? previousSettings.ManualHz,
                Bitrate = int.TryParse(bitrate, out int b) ? b : previousSettings.Bitrate,
                Conversion = (ConversionBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto",
                LowLatency = LowLatencyBox.IsChecked == true,
                KeepAwake = KeepAwakeBox.IsChecked == true,
                PreserveWindows = PreserveWindowsBox.IsChecked == true,
                ReconnectGrace = ReconnectGraceBox.IsChecked == true,
                RememberPlacement = RememberPlacementBox.IsChecked == true,
                TabletAutoMode = TabletAutoModeBox.IsChecked == true,
                AdaptiveBitrate = AdaptiveBitrateBox.IsChecked == true,
                DarkMode = DarkModeBox.IsChecked == true,
            };
            ConnectionSettingsStore.Save(value); previousSettings = value; return true;
        }
        catch (Exception ex) { Log("설정 저장 실패: " + ex.Message); return false; }
    }
    private void RefreshProfiles(string? selected = null)
    {
        ProfileBox.ItemsSource = profiles.Keys.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
        ProfileBox.SelectedItem = selected;
        if (ProfileBox.SelectedIndex < 0 && ProfileBox.Items.Count > 0) ProfileBox.SelectedIndex = 0;
    }
    private void ProfileSaveClick(object sender, RoutedEventArgs e)
    {
        if (busy || server != null) return;
        string name = ProfileName.Text.Trim();
        if (name.Length == 0) { MessageBox.Show("프로필 이름을 입력하세요.", "DisplaySC"); return; }
        if (profiles.ContainsKey(name) && MessageBox.Show("기존 프로필을 덮어쓸까요?", "DisplaySC", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            saveTimer.Stop(); if (!SaveSettings()) throw new IOException("현재 설정 저장 실패");
            var next = new Dictionary<string, ConnectionSettings>(profiles) { [name] = previousSettings };
            ConnectionSettingsStore.SaveProfiles(next); profiles = next; RefreshProfiles(name);
        }
        catch (Exception ex) { MessageBox.Show("프로필 저장 실패: " + ex.Message, "DisplaySC"); }
    }
    private void ProfileLoadClick(object sender, RoutedEventArgs e)
    {
        if (busy || server != null || ProfileBox.SelectedItem is not string name || !profiles.TryGetValue(name, out var profile)) return;
        try { previousSettings = profile with { DarkMode = DarkModeBox.IsChecked == true }; ApplySettings(previousSettings); ProfileName.Text = name; saveTimer.Stop(); if (!SaveSettings()) throw new IOException("현재 설정 저장 실패"); }
        catch (Exception ex) { MessageBox.Show("프로필 불러오기 실패: " + ex.Message, "DisplaySC"); }
    }
    private void ProfileDeleteClick(object sender, RoutedEventArgs e)
    {
        if (busy || server != null || ProfileBox.SelectedItem is not string name) return;
        if (MessageBox.Show("선택한 프로필을 삭제할까요?", "DisplaySC", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { var next = new Dictionary<string, ConnectionSettings>(profiles); next.Remove(name); ConnectionSettingsStore.SaveProfiles(next); profiles = next; RefreshProfiles(); }
        catch (Exception ex) { MessageBox.Show("프로필 삭제 실패: " + ex.Message, "DisplaySC"); }
    }
    private void ThemeChanged(object sender, RoutedEventArgs e)
    {
        if (DarkModeBox == null) return;
        ApplyTheme(DarkModeBox.IsChecked == true);
        QueueSettingsSave();
    }
    private static void ApplyTheme(bool dark)
    {
        string[] keys = { "Ink", "Muted", "Accent", "Line", "WindowBg", "CardBg", "ButtonBg", "FieldBg", "SelectedBg", "HoverBg", "PairBg", "PairInk" };
        string[] light = { "#152F42","#5B7082","#087D70","#D9E4EA","#EDF3F6","#FFFFFF","#F1F6F8","#F8FAFC","#DDF5EF","#EAF2F5","#EAF7F3","#17685E" };
        string[] night = { "#E4EDF4","#A6BACB","#087D70","#344B5A","#101D29","#192B39","#263D4C","#1F3444","#245D58","#304C60","#183C3C","#A4F3DB" };
        for (int i = 0; i < keys.Length; i++)
            Application.Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString((dark ? night : light)[i]));
    }
    private void RefreshStartup()
    {
        startupReady = false;
        try { StartupBox.IsChecked = StartupTask.IsEnabled(); StartupBox.IsEnabled = true; startupReady = true; }
        catch (Exception ex) { StartupBox.IsEnabled = false; Log("자동 실행 상태 확인 실패: " + ex.Message); }
    }
    private void StartupClick(object sender, RoutedEventArgs e)
    {
        if (!startupReady) return;
        try { StartupTask.Set(StartupBox.IsChecked == true); }
        catch (Exception ex) { MessageBox.Show("자동 실행 설정 실패: " + ex.Message, "DisplaySC"); }
        finally { RefreshStartup(); }
    }
    private async void UpdateClick(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false; UpdateText.Text = "최신 릴리스 확인 중…";
        try
        {
            var latest = await ReleaseInfo.LatestAsync();
            UpdateText.Text = Version.Parse(latest) > Version.Parse(ReleaseInfo.Current)
                ? $"새 버전 v{latest} 사용 가능 · 다운로드 페이지에서 설치하세요."
                : $"최신 버전입니다 (v{ReleaseInfo.Current}).";
        }
        catch (Exception ex) { UpdateText.Text = "확인 실패: " + ex.Message + " · 다운로드 페이지에서 확인하세요."; }
        finally { UpdateButton.IsEnabled = true; }
    }
    private void ReleaseClick(object sender, RoutedEventArgs e)
    {
        try { Open(ReleaseInfo.Releases); }
        catch (Exception ex) { UpdateText.Text = ex.Message; }
    }
    private DisplayTopology.Target? Selected => DisplayBox.SelectedItem as DisplayTopology.Target;
    private bool Automatic => AutoDisplayBox.IsChecked == true;
    private bool Usb => TransportBox.SelectedIndex == 0;
    private void Log(string s, Process? source = null)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(new Action(() => {
            if (LogBox.Text.Length > 30000) LogBox.Text = LogBox.Text[^16000..];
            LogBox.AppendText(s + Environment.NewLine); LogBox.ScrollToEnd();
            if (source == null || !ReferenceEquals(source, server)) return;
            if (s.Contains("세션 시작:") || s.Contains("저지연 파이프라인:")) SetStatus("화면 준비", "#F7D58B");
            else if (s.Contains("재연결 유예 중")) { SetStatus("재연결 대기", "#F7D58B"); ClearMetrics(); }
            else if (s.Contains("기존 가상 모니터 재연결:")) SetStatus("재연결 중", "#F7D58B");
            else if (s.Contains("다음 연결 대기 중")) { SetStatus("연결 대기", "#F7D58B"); ClearMetrics(); }
            else if (s.Contains("치명적 오류") || s.Contains("세션 종료(오류)") || s.Contains("연결 코드 불일치")) LogExpander.IsExpanded = true;
            if (s.Contains("전송 모드: ")) ActualModeText.Text = s[(s.IndexOf("전송 모드: ", StringComparison.Ordinal))..];
            if (s.Contains("적응 비트레이트: ")) TargetRateText.Text = s[(s.IndexOf("적응 비트레이트: ", StringComparison.Ordinal))..];
            if (s.Contains("고정 비트레이트 목표: ")) TargetRateText.Text = s[(s.IndexOf("고정 비트레이트 목표: ", StringComparison.Ordinal))..];
            if (s.Contains("[성능/PC]"))
            {
                var start = s.IndexOf("[성능/PC]", StringComparison.Ordinal);
                PipelineText.Text = s[(start + "[성능/PC]".Length)..].Trim();
            }
            if (s.Contains("[실측"))
            {
                var match = Performance.Match(s);
                if (match.Success) { SetStatus("연결됨", "#62E6D0"); FpsText.Text = match.Groups["fps"].Value; MbpsText.Text = match.Groups["mbps"].Value; }
                var latency = Processing.Match(s);
                LatencyText.Text = latency.Success ? latency.Groups["ms"].Value : "—";
            }
        }));
    }
    private void SetStatus(string label, string color)
    {
        StatusText.Text = label;
        if (tray != null) tray.Text = "DisplaySC · " + label;
        if (trayStop != null) trayStop.Enabled = server != null && label != "종료 중" && label != "준비 중";
        StatusDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
    private void ClearMetrics() { FpsText.Text = MbpsText.Text = LatencyText.Text = "—"; PipelineText.Text = "인코더/전송 P95: —"; ActualModeText.Text = "전송 모드: —"; TargetRateText.Text = "인코더 목표: —"; }
    private void LockSettings(bool locked)
    {
        SettingsPanel.IsEnabled = !locked;
        ConnectionPanel.IsEnabled = !locked;
        ProfilePanel.IsEnabled = !locked;
    }
    private void CopyClick(object sender, RoutedEventArgs e)
    {
        if (pairAddress == null || pairToken == null) return;
        try { Clipboard.SetText($"PC 주소: {pairAddress}\n연결 코드: {pairToken}\n인증 지문: {pairFingerprint}"); }
        catch (Exception ex) { Log("복사 실패: " + ex.Message); LogExpander.IsExpanded = true; }
    }
    private void Refresh()
    {
        if (busy || server != null) return;
        try
        {
            string? previous = Selected?.Source;
            var list = DisplayTopology.GetActive().Where(x => x.Independent).ToArray();
            DisplayBox.ItemsSource = list;
            DisplayBox.SelectedItem = list.FirstOrDefault(t => t.Source == previous) ?? list.FirstOrDefault();
            DisplayStatus.Text = Automatic ? "연결 대기 중에는 가상 화면이 없어도 정상입니다." : list.Length == 0 ? "독립 가상 화면 없음. 서명된 VDD 설치 후 Windows에서 '디스플레이 확장'을 설정하세요." : "복제 및 물리 모니터는 자동으로 제외됩니다.";
            var previousIp = IpBox.SelectedItem as string;
            IpBox.ItemsSource = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).Distinct().ToArray();
            if (previousIp != null && IpBox.Items.Contains(previousIp)) IpBox.SelectedItem = previousIp;
            else IpBox.SelectedIndex = 0;
        }
        catch (Exception ex) { Log(ex.Message); }
    }
    private void AutoModeChanged(object sender, RoutedEventArgs e)
    {
        if (AutoModeBox == null || ModeBox == null || ApplyButton == null || DisplayBox == null || ManualPanel == null) return;
        ManualPanel.Visibility = Automatic ? Visibility.Collapsed : Visibility.Visible;
        DisplayBox.IsEnabled = !Automatic;
        AutoModeBox.Visibility = Automatic ? Visibility.Visible : Visibility.Collapsed;
        if (TabletAutoModeBox != null) TabletAutoModeBox.Visibility = Automatic ? Visibility.Visible : Visibility.Collapsed;
        if (AutoModeHint != null) AutoModeHint.Visibility = Automatic ? Visibility.Visible : Visibility.Collapsed;
        ModeBox.Visibility = Automatic ? Visibility.Collapsed : Visibility.Visible;
        ApplyButton.Visibility = Automatic ? Visibility.Collapsed : Visibility.Visible;
        AutoHint.Visibility = Automatic ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }
    private void DisplayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ModeBox == null) return;
        try { var t = Selected; var modes = t == null ? Array.Empty<DisplayModes.Mode>() : DisplayModes.List(t.Source); ModeBox.ItemsSource = modes; var current = t == null ? null : DisplayModes.Current(t.Source); ModeBox.SelectedItem = t == null ? null : modes.FirstOrDefault(m => m == current) ?? modes.FirstOrDefault(m => m.Width == 1920 && m.Height == 1200 && m.Hz == 60) ?? modes.FirstOrDefault(); }
        catch (Exception ex) { Log(ex.Message); }
    }
    private void TransportChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IpBox == null || ConnectInfo == null) return;
        IpBox.IsEnabled = !Usb;
        ConnectInfo.Text = Usb ? "USB 디버깅 승인 필요 · 태블릿 주소 127.0.0.1" : "같은 LAN · 자동 검색 지원 · TLS 암호화";
    }
    private void RevokeClick(object sender, RoutedEventArgs e)
    {
        if (server != null || busy) return;
        if (MessageBox.Show("등록된 태블릿의 자동 인증을 해제할까요? 다음 연결에는 새 코드와 지문이 필요합니다.", "DisplaySC", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplaySC", "paired-device.sha256"));
            MessageBox.Show("등록된 태블릿을 해제했습니다.", "DisplaySC");
        }
        catch (Exception ex) { MessageBox.Show("등록 해제 실패: " + ex.Message, "DisplaySC"); }
    }
    private void RefreshClick(object sender, RoutedEventArgs e) => Refresh();
    private void SettingsClick(object sender, RoutedEventArgs e) => Open("ms-settings:display");
    private void DriverClick(object sender, RoutedEventArgs e) => Open("https://github.com/VirtualDrivers/Virtual-Display-Driver/releases");
    private static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (server != null || busy) throw new InvalidOperationException("서버를 먼저 종료하세요.");
            var t = Selected ?? throw new InvalidOperationException("가상 화면을 선택하세요.");
            var mode = ModeBox.SelectedItem as DisplayModes.Mode ?? throw new InvalidOperationException("해상도를 선택하세요.");
            if (!DisplayTopology.GetActive().Any(x => x.Independent && x.Source == t.Source)) throw new InvalidOperationException("가상 화면 구성이 변경되었습니다.");
            DisplayModes.Apply(t.Source, mode); Log($"가상 화면 모드 적용: {mode}"); Refresh();
        }
        catch (Exception ex) { Log(ex.Message); }
    }
    private async void StartClick(object sender, RoutedEventArgs e)
    {
        if (exitRequested || busy || server != null) return;
        saveTimer.Stop(); SaveSettings();
        busy = true; StartButton.IsEnabled = false; LockSettings(true); RevokeButton.IsEnabled = false; pairFingerprint = null; ClearMetrics(); SetStatus("준비 중", "#F7D58B");
        PairInfo.Text = "서버 준비 중…";
        try
        {
            bool automatic = Automatic;
            DisplayTopology.Target? t = null;
            DisplayModes.Mode current;
            if (automatic)
            {
                using var identity = WindowsIdentity.GetCurrent();
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("자동 모드는 TabletDisplay.exe를 마우스 오른쪽 클릭하여 관리자 권한으로 실행하세요.");
                current = AutoModeBox.SelectedItem as DisplayModes.Mode ?? throw new InvalidOperationException("자동 모드 해상도를 선택하세요.");
            }
            else
            {
                t = Selected ?? throw new InvalidOperationException("먼저 독립 가상 화면을 연결하세요.");
                current = DisplayModes.Current(t.Source) ?? throw new InvalidOperationException("현재 모드 확인 실패");
                var desired = ModeBox.SelectedItem as DisplayModes.Mode ?? current;
                if (desired != current) throw new InvalidOperationException("선택한 해상도/주사율을 먼저 적용하세요.");
            }
            if (current.Hz is < 30 or > 144) throw new InvalidOperationException("30~144Hz 모드를 사용하세요.");
            string bind = Usb ? "127.0.0.1" : IpBox.SelectedItem as string ?? throw new InvalidOperationException("PC IP를 선택하세요.");
            var serverPath = Path.Combine(AppContext.BaseDirectory, "server", "TabletDisplay.Server.exe");
            if (!File.Exists(serverPath)) throw new FileNotFoundException("서버가 없습니다. build.ps1로 함께 빌드하세요.", serverPath);
            Log($"연결 방식: {(Usb ? "USB (ADB reverse)" : "Wi-Fi / USB 테더링")}, 서버 주소: {bind}:47800");
            if (Usb)
            {
                adb = new AdbService().Detect() ?? throw new InvalidOperationException("Android SDK platform-tools(adb)를 설치하세요.");
                var mapped = await ProcessRunner.RunAsync(adb, new[] { "-d", "reverse", "--no-rebind", Port, Port });
                if (!mapped.Success) throw new InvalidOperationException("USB 장치 하나를 연결하고 USB 디버깅을 승인하세요: " + mapped.Combined);
                usbMapped = true;
                var reverseList = await ProcessRunner.RunAsync(adb, new[] { "-d", "reverse", "--list" });
                if (!reverseList.Success || !Regex.IsMatch(reverseList.Combined, @"(?:^|\s)tcp:47800\s+tcp:47800(?:\s|$)"))
                    throw new InvalidOperationException("USB reverse 연결 확인 실패: " + reverseList.Combined);
                Log("ADB reverse 확인: " + Port);
            }
            var token = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            var psi = new ProcessStartInfo(serverPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
            foreach (var arg in new[] { "--fps", current.Hz.ToString(), "--bind", bind, "--bitrate", ((ComboBoxItem)BitrateBox.SelectedItem).Content.ToString()! }) psi.ArgumentList.Add(arg);
            if (automatic)
                foreach (var arg in new[] { "--auto-display", "--width", current.Width.ToString(), "--height", current.Height.ToString() }) psi.ArgumentList.Add(arg);
            else { psi.ArgumentList.Add("--source"); psi.ArgumentList.Add(t!.Source); }
            psi.ArgumentList.Add("--conversion");
            psi.ArgumentList.Add((ConversionBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto");
            if (LowLatencyBox.IsChecked != true) psi.ArgumentList.Add("--serial");
            if (KeepAwakeBox.IsChecked == true) psi.ArgumentList.Add("--keep-awake");
            if (PreserveWindowsBox.IsChecked != true) psi.ArgumentList.Add("--no-preserve-windows");
            if (ReconnectGraceBox.IsChecked != true) psi.ArgumentList.Add("--no-reconnect-grace");
            if (RememberPlacementBox.IsChecked != true) psi.ArgumentList.Add("--no-remember-placement");
            if (automatic && TabletAutoModeBox.IsChecked == true) psi.ArgumentList.Add("--tablet-auto-mode");
            if (AdaptiveBitrateBox.IsChecked == true && LowLatencyBox.IsChecked == true) psi.ArgumentList.Add("--adaptive-bitrate");
            psi.Environment["DISPLAYSC_TOKEN"] = token;
            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            server = process;
            serverOwnsVdd = automatic;
            process.OutputDataReceived += (_, a) => {
                if (a.Data == null) return;
                Log(a.Data, process);
                if (a.Data.Contains("TLS 인증 지문: "))
                {
                    var fingerprint = Regex.Match(a.Data, @"TLS 인증 지문: ([A-F0-9]{16})");
                    if (fingerprint.Success) Dispatcher.BeginInvoke(new Action(() => { if (ReferenceEquals(server, process)) pairFingerprint = fingerprint.Groups[1].Value; }));
                }
                if (a.Data.Contains($"TCP {bind}:47800 대기 중"))
                    Dispatcher.BeginInvoke(new Action(() => {
                        if (ReferenceEquals(server, process))
                        {
                            pairAddress = bind; pairToken = token;
                            PairInfo.Text = $"{(Usb ? "USB" : "Wi-Fi")} · 주소: {bind}\n연결 코드: {token}\n인증 지문: {pairFingerprint}\n태블릿에 표시된 지문과 비교 후 승인";
                            CopyButton.IsEnabled = true;
                            SetStatus("연결 대기", "#F7D58B");
                        }
                    }));
            };
            process.ErrorDataReceived += (_, a) => { if (a.Data != null) Log(a.Data, process); };
            process.Exited += (_, _) => Dispatcher.BeginInvoke(new Action(async () => {
                if (ReferenceEquals(server, process))
                {
                    busy = true; await StopServerAsync(); await RemoveUsb(); busy = false; Reset(); Log("서버 종료");
                }
            }));
            if (!process.Start()) throw new InvalidOperationException("서버 시작 실패");
            PairInfo.Text = "서버 준비 중…";
            process.BeginOutputReadLine(); process.BeginErrorReadLine();
            StopButton.IsEnabled = true;

            Log("서버 준비 완료 후 태블릿 앱에서 주소와 코드를 입력하세요.");
        }
        catch (Exception ex) { Log(ex.Message); LogExpander.IsExpanded = true; await StopServerAsync(); await RemoveUsb(); busy = false; Reset(); }
        finally { busy = false; if (server == null) StartButton.IsEnabled = true; }
    }
    private async Task StopServerAsync()
    {
        var p = server; server = null;
        bool recover = serverOwnsVdd; serverOwnsVdd = false;
        if (p == null) return;
        var elapsed = Stopwatch.StartNew();
        bool clean = false;
        try
        {
            if (!p.HasExited)
            {
                await p.StandardInput.WriteLineAsync("stop");
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(55));
                await p.WaitForExitAsync(timeout.Token);
            }
            clean = p.ExitCode == 0;
            if (recover && DisplayTopology.GetActive().Any(t => t.IsKnownVdd)) clean = false;
        }
        catch (Exception ex)
        {
            Log("서버 정상 종료 실패: " + ex.Message + ". MTT 가상 모니터가 남으면 재시작하거나 장치 관리자에서 비활성화하세요.");
            try
            {
                if (!p.HasExited) p.Kill(entireProcessTree: true);
                using var killed = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await p.WaitForExitAsync(killed.Token);
            }
            catch { /* recovery guard refuses to interfere with a still-running server */ }
        }
        finally { p.Dispose(); Log($"서버 종료 대기: {elapsed.Elapsed.TotalMilliseconds:F0}ms"); }
        if (recover && !clean) await RecoverIdleVddAsync();
    }
    private async Task RecoverIdleVddAsync()
    {
        try
        {
            var serverPath = Path.Combine(AppContext.BaseDirectory, "server", "TabletDisplay.Server.exe");
            var result = await ProcessRunner.RunAsync(serverPath, new[] { "--cleanup-vdd" }, timeoutMs: 45000, utf8: true);
            if (!string.IsNullOrWhiteSpace(result.Combined)) Log(result.Combined);
            if (!result.Success) throw new InvalidOperationException($"가상 화면 정리 실패 (종료 코드 {result.ExitCode}). 실행 로그를 확인하세요.");
        }
        catch (Exception ex) { Log(ex.Message); LogExpander.IsExpanded = true; }
    }
    private async Task RemoveUsb()
    {
        if (!usbMapped || adb == null) return;
        usbMapped = false; var result = await ProcessRunner.RunAsync(adb, new[] { "-d", "reverse", "--remove", Port });
        if (!result.Success) Log("USB reverse 해제 확인: " + result.Combined);
    }
    private void Reset()
    {
        pairAddress = pairToken = pairFingerprint = null; RevokeButton.IsEnabled = true; CopyButton.IsEnabled = false;
        PairInfo.Text = "연결 시작 후 태블릿에 주소와 코드 입력";
        StopButton.IsEnabled = false; StartButton.IsEnabled = !busy;
        LockSettings(false); ClearMetrics(); SetStatus("대기 중", "#A5BCCB"); Refresh();
    }
    private async void StopClick(object sender, RoutedEventArgs e)
    {
        if (exitRequested || busy || server == null) return;
        busy = true; StopButton.IsEnabled = false; CopyButton.IsEnabled = false; SetStatus("종료 중", "#F7D58B"); await StopServerAsync(); await RemoveUsb(); busy = false; Reset();
    }
}
