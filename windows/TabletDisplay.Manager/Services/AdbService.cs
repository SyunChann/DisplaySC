using System.IO;
namespace TabletDisplay.Manager.Services;

/// <summary>
/// USB 연결용 adb 도우미.
/// 주의: adb reverse는 TCP만 포워딩한다. Sunshine/Moonlight 스트리밍은 UDP(47998~48000)도
/// 필요하므로 adb reverse만으로는 영상 스트림이 오지 않을 수 있다.
/// USB로 완전한 연결을 하려면 태블릿의 USB 테더링(또는 이더넷 테더링)으로
/// PC와 같은 네트워크에 붙이는 방법이 현실적이며, 이 앱은 그 안내와 TCP 포트 포워딩을 제공한다.
/// </summary>
public sealed class AdbService
{
    // Sunshine TCP 포트: 47984(HTTPS), 47989(HTTP), 48010(RTSP)
    public static readonly int[] SunshineTcpPorts = { 47984, 47989, 48010 };

    public string? AdbPath { get; private set; }
    public bool IsAvailable => AdbPath != null;

    public string? Detect()
    {
        var extra = new string[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Android", "Sdk", "platform-tools"),
            @"C:\platform-tools",
            Path.Combine(AppContext.BaseDirectory, "platform-tools"),
        };
        AdbPath = ProcessRunner.FindExecutable("adb.exe", extra);
        return AdbPath;
    }

    private Task<ProcessRunner.Result> Adb(params string[] args) =>
        AdbPath == null
            ? Task.FromResult(new ProcessRunner.Result(-1, "", "adb를 찾지 못했습니다. Android SDK platform-tools를 설치하세요."))
            : ProcessRunner.RunAsync(AdbPath, args);

    public Task<ProcessRunner.Result> DevicesAsync() => Adb("devices");

    public async Task<string> ReverseSunshinePortsAsync()
    {
        var lines = new List<string>();
        foreach (var port in SunshineTcpPorts)
        {
            var r = await Adb("reverse", $"tcp:{port}", $"tcp:{port}");
            lines.Add(r.Success
                ? $"tcp:{port} 포워딩 완료"
                : $"tcp:{port} 포워딩 실패: {r.Combined}");
        }
        lines.Add("주의: adb reverse는 TCP만 됩니다. 영상 UDP 포트는 포워딩되지 않으므로,");
        lines.Add("실제 스트리밍은 USB 테더링으로 같은 네트워크에 연결하는 방식을 권장합니다.");
        return string.Join(Environment.NewLine, lines);
    }

    public async Task<string> RemoveReverseAsync()
    {
        var r = await Adb("reverse", "--remove-all");
        return r.Success ? "모든 adb reverse 포워딩을 해제했습니다." : $"해제 실패: {r.Combined}";
    }
}
