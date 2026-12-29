using System.Diagnostics;
using System.Runtime.InteropServices;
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
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $matches = @(Get-PnpDevice -Class Display -PresentOnly | Where-Object {
            $ids = (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName 'DEVPKEY_Device_HardwareIds' -ErrorAction SilentlyContinue).Data
            $ids -contains 'Root\MttVDD' -or $ids -contains 'MttVDD'
        })
        if ($matches.Count -ne 1) { throw "Expected exactly one installed MTT VDD device; found $($matches.Count)." }
        $dev = $matches[0]
        """;
    private string? _deviceId;
    private const uint DnHasProblem = 0x00000400;
    private const uint CmProbDisabled = 22;
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint device, string instanceId, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint device, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Enable_DevNode(uint device, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Disable_DevNode(uint device, uint flags);

    private static void CheckConfigRet(uint cr, string name)
    {
        if (cr != 0) throw new InvalidOperationException($"MTT VDD {name} 실패: CONFIGRET=0x{cr:X8}");
    }

    private static uint GetProblem(uint device)
    {
        CheckConfigRet(CM_Get_DevNode_Status(out uint status, out uint problem, device, 0), "상태 조회");
        // Healthy devices need not expose DEVPKEY_Device_ProblemCode at all.
        return (status & DnHasProblem) != 0 ? problem : 0;
    }

    private static void SetDeviceState(string instanceId, string action)
    {
        CheckConfigRet(CM_Locate_DevNodeW(out uint device, instanceId, 0), "장치 조회");
        uint problem = GetProblem(device);
        ServerLog.Info($"MTT VDD 장치: {instanceId}, 문제 코드={problem}, 요청={action}");
        if (problem != 0 && problem != CmProbDisabled)
            throw new InvalidOperationException($"MTT VDD 장치 문제 코드: {problem}");
        if (action == "enable" && problem == CmProbDisabled)
            CheckConfigRet(CM_Enable_DevNode(device, 0), "활성화");
        else if (action == "disable" && problem == 0)
            // Non-persistent: normal reboot permits Windows to restore the device.
            CheckConfigRet(CM_Disable_DevNode(device, 0), "비활성화");
    }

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
        if (action is not ("probe" or "enable" or "disable"))
            throw new ArgumentException("Unknown device operation");
        // Check the exact hardware ID and also pin the same device instance each time.
        string guard = _deviceId == null ? "" : "if ($dev.InstanceId -ne '" + _deviceId.Replace("'", "''") + "') { throw 'MTT device instance changed' }";
        string script = DeviceScript + "\n" + guard + "\n[Console]::WriteLine($dev.InstanceId)";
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
        if (_deviceId != null && !string.Equals(_deviceId, result, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("MTT VDD 장치 인스턴스가 변경되었습니다.");
        // Device status and state transitions are handled through Configuration Manager.
        SetDeviceState(result, action);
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
