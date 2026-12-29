using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using TabletDisplay.Shared;
using TabletDisplay.Manager.Services;

// MTT's signed VDD is installed once. Only its exact hardware ID is eligible.
// No driver installation, removal, or physical GPU/display changes are performed.
internal sealed class AutoVirtualDisplay
{
    private const string DeviceScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $matches = @(Get-PnpDevice -Class Display -PresentOnly | Where-Object {
            $ids = (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName 'DEVPKEY_Device_HardwareIds' -ErrorAction SilentlyContinue).Data
            $ids -contains 'Root\MttVDD' -or $ids -contains 'MttVDD'
        })
        if ($matches.Count -ne 1) { throw "Expected exactly one installed MTT VDD device; found $($matches.Count)." }
        $dev = $matches[0]
        $problem = (Get-PnpDeviceProperty -InstanceId $dev.InstanceId -KeyName 'DEVPKEY_Device_ProblemCode').Data
        if ($problem -ne 0 -and $problem -ne 22) { throw "MTT VDD device problem code: $problem" }
        """;
    private string? _deviceId;

    public static void RequireAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("자동 가상 모니터 모드는 관리자 권한으로 DisplaySC를 실행해야 합니다.");
    }

    public async Task InitializeAsync()
    {
        RequireAdministrator();
        _deviceId = await CommandAsync("probe");
        await DisableAsync(); // idle: no VDD desktop, including a previously enabled MTT
    }

    private async Task<string> CommandAsync(string action)
    {
        string operation = action switch
        {
            "probe" => "",
            "enable" => "if ($problem -eq 22) { Enable-PnpDevice -InstanceId $dev.InstanceId -Confirm:$false -ErrorAction Stop | Out-Null }",
            "disable" => "if ($problem -eq 0) { Disable-PnpDevice -InstanceId $dev.InstanceId -Confirm:$false -ErrorAction Stop | Out-Null }",
            _ => throw new ArgumentException("Unknown device operation")
        };
        // Pin subsequent operations to the original device instance as well as hardware ID.
        string guard = _deviceId == null ? "" : "if ($dev.InstanceId -ne '" + _deviceId.Replace("'", "''") + "') { throw 'MTT device instance changed' }";
        string script = DeviceScript + "\n" + guard + "\n" + operation + "\n[Console]::WriteLine($dev.InstanceId)";
        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            psi.ArgumentList.Add(arg);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("PowerShell 실행 실패");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("MTT VDD 장치 제어 시간 초과");
        }
        string result = (await stdout).Trim();
        if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(result))
            throw new InvalidOperationException("MTT VDD 제어 실패: " + (await stderr).Trim());
        return result;
    }

    private static void CheckSafeTopology(bool cleanup = false)
    {
        var targets = DisplayTopology.GetActive();
        if (!targets.Any(t => !t.IsIndirect && !t.IsKnownVdd))
            throw new InvalidOperationException("실제 모니터가 활성화되어 있지 않아 VDD를 변경하지 않습니다.");
        var vdd = targets.Where(t => t.IsKnownVdd).ToArray();
        if ((!cleanup && vdd.Length > 1) || vdd.Any(t => DisplayModes.IsPrimary(t.Source) || (!cleanup && !t.Independent)))
            throw new InvalidOperationException("MTT VDD를 하나의 독립 보조 화면으로 설정해야 합니다. 복제/주 화면/여러 VDD는 변경하지 않습니다.");
        // Unknown active indirect monitor may belong to another product (e.g. SuperDisplay).
        if (!cleanup && targets.Any(t => t.IsIndirect && !t.IsKnownVdd))
            throw new InvalidOperationException("다른 가상 모니터 연결을 먼저 종료하세요.");
    }

    public async Task DisableAsync(bool cleanup = false)
    {
        CheckSafeTopology(cleanup);
        await CommandAsync("disable");
        for (int i = 0; i < 40; i++)
        {
            if (!DisplayTopology.GetActive().Any(t => t.IsKnownVdd))
            {
                ServerLog.Info("MTT 가상 모니터 비활성화 완료");
                return;
            }
            await Task.Delay(250);
        }
        throw new InvalidOperationException("MTT 가상 화면이 아직 활성 상태입니다. 장치 관리자에서 확인하세요.");
    }

    public async Task<DisplayTopology.Target> EnableAsync(int width, int height, int hz, CancellationToken ct)
    {
        CheckSafeTopology();
        ServerLog.Info("태블릿 인증 완료. 가상 모니터 활성화 중...");
        await CommandAsync("enable");
        bool triedAttach = false;
        for (int i = 0; i < 48; i++)
        {
            ct.ThrowIfCancellationRequested();
            var matches = DisplayTopology.GetActive().Where(t => t.IsKnownVdd).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("가상 모니터가 여러 개입니다. VDD 모니터 수는 1개로 설정하세요.");
            if (matches.Length == 1 && matches[0].Independent && !DisplayModes.IsPrimary(matches[0].Source))
            {
                var t = matches[0];
                var mode = new DisplayModes.Mode(width, height, hz);
                if (!DisplayModes.List(t.Source).Contains(mode))
                    throw new InvalidOperationException($"VDD가 {mode} 모드를 제공하지 않습니다. 지원 모드를 선택하세요.");
                if (DisplayModes.Current(t.Source) != mode) DisplayModes.Apply(t.Source, mode);
                for (int j = 0; j < 20; j++)
                {
                    ct.ThrowIfCancellationRequested();
                    var applied = DisplayTopology.GetActive().SingleOrDefault(x => x.IsKnownVdd && x.Independent);
                    if (applied != null && !DisplayModes.IsPrimary(applied.Source) && DisplayModes.Current(applied.Source) == mode)
                    {
                        ServerLog.Info($"가상 모니터 자동 활성화: {applied.Source} {mode}");
                        return applied;
                    }
                    await Task.Delay(250, ct);
                }
                throw new InvalidOperationException("가상 모니터 설정을 확인하지 못했습니다.");
            }
            if (i >= 8 && matches.Length == 0 && !triedAttach)
                triedAttach = DisplayModes.TryAttachMtt(_deviceId!, new(width, height, hz));
            await Task.Delay(250, ct);
        }
        throw new InvalidOperationException("VDD가 독립 확장 화면으로 올라오지 않았습니다. Windows에서 MTT의 확장 배치를 한 번 설정한 뒤 다시 시도하세요.");
    }
}
