using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using TabletDisplay.Manager.Services;
using TabletDisplay.Shared;

namespace TabletDisplay.Manager;

public partial class MainWindow : Window
{
    private Process? server;
    private string? adb;
    private bool usbMapped;
    private bool busy;
    private const string Port = "tcp:47800";
    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => { Refresh(); TransportChanged(TransportBox, null!); };
        Closing += (_, _) => { StopServer(); if (usbMapped && adb != null) { try { Task.Run(() => ProcessRunner.RunAsync(adb, new[] { "-d", "reverse", "--remove", Port }, 2000)).GetAwaiter().GetResult(); } catch { } } };
    }
    private DisplayTopology.Target? Selected => DisplayBox.SelectedItem as DisplayTopology.Target;
    private bool Usb => TransportBox.SelectedIndex == 0;
    private void Log(string s)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(new Action(() => {
            if (LogBox.Text.Length > 30000) LogBox.Text = LogBox.Text[^16000..];
            LogBox.AppendText(s + Environment.NewLine); LogBox.ScrollToEnd();
        }));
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
            DisplayStatus.Text = list.Length == 0 ? "독립 가상 화면 없음. 서명된 VDD 설치 후 Windows에서 '디스플레이 확장'을 설정하세요." : "복제 및 물리 모니터는 자동으로 제외됩니다.";
            IpBox.ItemsSource = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).Distinct().ToArray();
            IpBox.SelectedIndex = 0;
        }
        catch (Exception ex) { Log(ex.Message); }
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
        ConnectInfo.Text = Usb ? "USB 디버깅 허용 후 케이블 연결. 태블릿 주소는 127.0.0.1입니다." : "PC IPv4를 선택하세요. 신뢰할 수 있는 LAN에서만 사용하세요(영상 암호화 없음).";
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
        if (busy || server != null) return;
        busy = true; StartButton.IsEnabled = false;
        try
        {
            var t = Selected ?? throw new InvalidOperationException("먼저 독립 가상 화면을 연결하세요.");
            var current = DisplayModes.Current(t.Source) ?? throw new InvalidOperationException("현재 모드 확인 실패");
            var desired = ModeBox.SelectedItem as DisplayModes.Mode ?? current;
            if (desired != current) throw new InvalidOperationException("선택한 해상도/주사율을 먼저 적용하세요.");
            if (current.Hz is < 30 or > 144) throw new InvalidOperationException("30~144Hz 모드를 사용하세요.");
            string bind = Usb ? "127.0.0.1" : IpBox.SelectedItem as string ?? throw new InvalidOperationException("PC IP를 선택하세요.");
            var serverPath = Path.Combine(AppContext.BaseDirectory, "server", "TabletDisplay.Server.exe");
            if (!File.Exists(serverPath)) throw new FileNotFoundException("서버가 없습니다. build.ps1로 함께 빌드하세요.", serverPath);
            if (Usb)
            {
                adb = new AdbService().Detect() ?? throw new InvalidOperationException("Android SDK platform-tools(adb)를 설치하세요.");
                var mapped = await ProcessRunner.RunAsync(adb, new[] { "-d", "reverse", "--no-rebind", Port, Port });
                if (!mapped.Success) throw new InvalidOperationException("USB 장치 하나를 연결하고 USB 디버깅을 승인하세요: " + mapped.Combined);
                usbMapped = true;
            }
            var token = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            var psi = new ProcessStartInfo(serverPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
            foreach (var arg in new[] { "--source", t.Source, "--fps", current.Hz.ToString(), "--bind", bind, "--bitrate", ((ComboBoxItem)BitrateBox.SelectedItem).Content.ToString()! }) psi.ArgumentList.Add(arg);
            if (LowLatencyBox.IsChecked != true) psi.ArgumentList.Add("--serial");
            psi.Environment["DISPLAYSC_TOKEN"] = token;
            server = new Process { StartInfo = psi, EnableRaisingEvents = true };
            server.OutputDataReceived += (_, a) => { if (a.Data != null) Log(a.Data); };
            server.ErrorDataReceived += (_, a) => { if (a.Data != null) Log(a.Data); };
            server.Exited += (_, _) => Dispatcher.BeginInvoke(new Action(async () => { if (server != null && server.HasExited) { StopServer(); await RemoveUsb(); Reset(); Log("서버 종료"); } }));
            if (!server.Start()) throw new InvalidOperationException("서버 시작 실패");
            server.BeginOutputReadLine(); server.BeginErrorReadLine();
            PairInfo.Text = $"태블릿 PC 주소: {bind}   연결 코드: {token}";
            StopButton.IsEnabled = true;
            Log("태블릿 앱에서 위 주소와 연결 코드를 입력하세요.");
        }
        catch (Exception ex) { Log(ex.Message); StopServer(); await RemoveUsb(); Reset(); }
        finally { busy = false; if (server == null) StartButton.IsEnabled = true; }
    }
    private void StopServer()
    {
        var p = server; server = null;
        if (p == null) return;
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
        p.Dispose();
    }
    private async Task RemoveUsb()
    {
        if (!usbMapped || adb == null) return;
        usbMapped = false; var result = await ProcessRunner.RunAsync(adb, new[] { "-d", "reverse", "--remove", Port });
        if (!result.Success) Log("USB reverse 해제 확인: " + result.Combined);
    }
    private void Reset() { PairInfo.Text = ""; StopButton.IsEnabled = false; StartButton.IsEnabled = !busy; }
    private async void StopClick(object sender, RoutedEventArgs e)
    {
        busy = true; StopServer(); await RemoveUsb(); busy = false; Reset();
    }
}
