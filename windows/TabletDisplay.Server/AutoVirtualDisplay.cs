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
        """;
    private readonly bool _preserveWindows;
    private readonly bool _rememberPlacement;
    private bool _placementOwned;
    public AutoVirtualDisplay(bool preserveWindows, bool rememberPlacement) { _preserveWindows = preserveWindows; _rememberPlacement = rememberPlacement; }
    private string? _deviceId;
    private const uint DnHasProblem = 0x00000400;
    private const uint CmProbDisabled = 22;
    private const uint CmDrpHardwareId = 0x00000002;
    private const uint CmDrpConfigFlags = 0x0000000B;
    private const uint CmDisablePersist = 0x00000008; // CM_DISABLE_PERSIST (Windows 10+)
    private const uint ConfigFlagDisabled = 0x00000001;
    private const uint CrNoSuchValue = 0x00000025;
    private const uint RegDword = 4;
    private const uint RegMultiSz = 7;
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint device, uint property, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);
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

    // Read-only check: let Configuration Manager manage the persistent PnP flag.
    private static bool IsPersistentlyDisabled(uint device)
    {
        var buffer = new byte[sizeof(uint)];
        uint length = (uint)buffer.Length;
        uint cr = CM_Get_DevNode_Registry_PropertyW(device, CmDrpConfigFlags, out uint type, buffer, ref length, 0);
        if (cr == CrNoSuchValue) return false;
        CheckConfigRet(cr, "비활성화 유지 설정 조회");
        if (type != RegDword || length != sizeof(uint))
            throw new InvalidOperationException("MTT VDD ConfigFlags 형식 오류");
        return (BitConverter.ToUInt32(buffer, 0) & ConfigFlagDisabled) != 0;
    }

    private static void SetDeviceState(string instanceId, string action)
    {
        CheckConfigRet(CM_Locate_DevNodeW(out uint device, instanceId, 0), "장치 조회");
        // Revalidate the pinned device via native Configuration Manager before every state change.
        // A stale instance ID, unknown hardware ID or property error must never affect another device.
        var idsBuffer = new byte[65536];
        uint length = (uint)idsBuffer.Length;
        CheckConfigRet(CM_Get_DevNode_Registry_PropertyW(device, CmDrpHardwareId, out uint type, idsBuffer, ref length, 0), "하드웨어 ID 조회");
        if (type != RegMultiSz || length == 0 || length > idsBuffer.Length || (length & 1) != 0 ||
            !Encoding.Unicode.GetString(idsBuffer, 0, (int)length).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Any(id => id.Equals(@"Root\MttVDD", StringComparison.OrdinalIgnoreCase) || id.Equals("MttVDD", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("MTT VDD 하드웨어 ID 불일치. 장치를 변경하지 않습니다.");
        uint problem = GetProblem(device);
        ServerLog.Info($"MTT VDD 장치: {instanceId}, 문제 코드={problem}, 요청={action}");
        if (problem != 0 && problem != CmProbDisabled)
            throw new InvalidOperationException($"MTT VDD 장치 문제 코드: {problem}");
        if (action == "enable" && problem == CmProbDisabled)
            CheckConfigRet(CM_Enable_DevNode(device, 0), "활성화");
        else if (action == "disable")
        {
            // Persist across reboot, including migration from a previous temporary disable.
            if (problem == 0 || !IsPersistentlyDisabled(device))
                CheckConfigRet(CM_Disable_DevNode(device, CmDisablePersist), "지속 비활성화");
            if (!IsPersistentlyDisabled(device))
                throw new InvalidOperationException("MTT VDD 재부팅 후 비활성화 유지 설정을 확인하지 못했습니다.");
            ServerLog.Info("MTT VDD 비활성화 유지 설정 확인 (재부팅 후에도 적용)");
        }
    }

    public static void RequireAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("자동 가상 모니터 모드는 관리자 권한으로 DisplaySC를 실행해야 합니다.");
    }

    public async Task<bool> InitializeAsync(bool allowMissing = false)
    {
        RequireAdministrator();
        var id = await CommandAsync("probe", allowMissing);
        if (id == "DISPLAYSC_NO_MTT")
        {
            // A genuinely absent driver is not a startup error; never hide a visible unclassified VDD.
            if (DisplayTopology.GetActive().Any(t => t.IsKnownVdd))
                throw new InvalidOperationException("MTT 가상 화면이 있으나 장치를 식별하지 못했습니다.");
            ServerLog.Info("MTT VDD 미설치: 대기 화면 정리 생략");
            return false;
        }
        _deviceId = id;
        await DisableAsync(); // idle: no VDD desktop, including a previously enabled MTT
        return true;
    }

    private async Task<string> CommandAsync(string action, bool allowMissing = false)
    {
        if (action is not ("probe" or "enable" or "disable"))
            throw new ArgumentException("Unknown device operation");
        // Only enumerate once during startup. Subsequent enable/disable calls use the
        // cached instance ID and revalidate its exact hardware ID via cfgmgr32.
        if (action != "probe")
        {
            string instanceId = _deviceId ?? throw new InvalidOperationException("MTT VDD 장치가 초기화되지 않았습니다.");
            SetDeviceState(instanceId, action);
            return instanceId;
        }
        string script = DeviceScript + (allowMissing ? "\nif ($matches.Count -eq 0) { [Console]::WriteLine('DISPLAYSC_NO_MTT'); exit 0 }" : "") +
            "\nif ($matches.Count -ne 1) { throw \"Expected exactly one installed MTT VDD device; found $($matches.Count).\" }\n[Console]::WriteLine($matches[0].InstanceId)";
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
        if (allowMissing && result == "DISPLAYSC_NO_MTT") return result;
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
        if (_rememberPlacement && _placementOwned)
        {
            try { VirtualPlacement.Save(); }
            catch (Exception ex) { ServerLog.Warn("가상 화면 배치 저장 실패, 정리 계속: " + ex.Message); }
        }
        _placementOwned = false;
        // Startup cleanup only takes a snapshot when a VDD is actually present.
        // Do not let a diagnostic/optional feature interfere with device cleanup.
        WindowPlacementSnapshot? snapshot = null;
        if (_preserveWindows)
        {
            try
            {
                if (DisplayTopology.GetActive().Any(t => t.IsKnownVdd))
                    snapshot = WindowPlacementSnapshot.TryCapture("가상 화면 제거");
            }
            catch (Exception ex) { ServerLog.Warn("창 위치 보존 준비 실패: " + ex.Message); }
        }
        try { await DisableCoreAsync(); }
        finally { if (snapshot != null) await snapshot.RestoreAsync("가상 화면 제거"); }
    }

    private async Task DisableCoreAsync()
    {
        var elapsed = Stopwatch.StartNew();
        await CommandAsync("disable");
        for (int i = 0; i < 100; i++)
        {
            CheckConfigRet(CM_Locate_DevNodeW(out uint device, _deviceId!, 0), "비활성화 상태 확인");
            if (GetProblem(device) == CmProbDisabled && IsPersistentlyDisabled(device) &&
                !DisplayTopology.GetActive().Any(t => t.IsKnownVdd))
            {
                ServerLog.Info($"MTT 가상 모니터 비활성화 완료 ({elapsed.Elapsed.TotalMilliseconds:F0}ms)");
                return;
            }
            await Task.Delay(100);
        }
        throw new InvalidOperationException("MTT 장치 비활성화 또는 가상 화면 제거를 확인하지 못했습니다. 장치 관리자에서 확인하세요.");
    }

    // Reuse only the exact previously authenticated VDD, still independent and
    // unchanged in mode. No physical monitor/driver settings are modified.
    public DisplayTopology.Target? ReuseActive(DisplayTopology.Target previous, int width, int height, int hz)
    {
        CheckSafeTopology();
        var target = DisplayTopology.GetActive().SingleOrDefault(t => t.IsKnownVdd && t.Independent);
        if (target == null || !target.Source.Equals(previous.Source, StringComparison.OrdinalIgnoreCase) ||
            !target.DevicePath.Equals(previous.DevicePath, StringComparison.OrdinalIgnoreCase) ||
            DisplayModes.IsPrimary(target.Source) || DisplayModes.Current(target.Source) != new DisplayModes.Mode(width, height, hz))
            return null;
        return target;
    }

    public async Task<DisplayTopology.Target> EnableAsync(int width, int height, int hz, CancellationToken ct, TabletCapabilities? caps = null)
    {
        CheckSafeTopology();
        var snapshot = _preserveWindows ? WindowPlacementSnapshot.TryCapture("가상 화면 연결") : null;
        try { return await EnableCoreAsync(width, height, hz, ct, caps); }
        finally { if (snapshot != null) await snapshot.RestoreAsync("가상 화면 연결"); }
    }

    private async Task<DisplayTopology.Target> EnableCoreAsync(int width, int height, int hz, CancellationToken ct, TabletCapabilities? caps)
    {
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
                var ceiling = new DisplayModes.Mode(width, height, hz);
                var supported = DisplayModes.List(t.Source);
                var mode = caps == null ? ceiling : TabletModePolicy.Choose(supported, ceiling, caps)
                    ?? throw new InvalidOperationException("태블릿 화면과 선택한 상한에 맞는 VDD 모드가 없습니다. 수동 해상도 설정을 사용하세요.");
                if (caps != null) ServerLog.Info($"태블릿 자동 해상도: 패널 {caps.Width}x{caps.Height} 최대 {caps.MaxHz}Hz / 상한 {ceiling} / 선택 {mode}");
                if (!supported.Contains(mode))
                    throw new InvalidOperationException($"VDD가 {mode} 모드를 제공하지 않습니다. 지원 모드를 선택하세요.");
                if (DisplayModes.Current(t.Source) != mode) DisplayModes.Apply(t.Source, mode);
                for (int j = 0; j < 20; j++)
                {
                    ct.ThrowIfCancellationRequested();
                    var applied = DisplayTopology.GetActive().SingleOrDefault(x => x.IsKnownVdd && x.Independent);
                    if (applied != null && !DisplayModes.IsPrimary(applied.Source) && DisplayModes.Current(applied.Source) == mode)
                    {
                        if (_rememberPlacement) VirtualPlacement.Restore(applied);
                        _placementOwned = true;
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
