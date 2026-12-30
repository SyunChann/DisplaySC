using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace TabletDisplay.Manager.Services;

// A logon task is needed because the manager requires elevation. Don't register
// elevated execution from a Downloads folder, source checkout or portable copy.
internal static class StartupTask
{
    private static string Sid => WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("로그인 계정 확인 실패");
    private static string Name => "DisplaySC-Startup-" + Sid;
    private static dynamic Service()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("작업 스케줄러를 사용할 수 없습니다.");
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service;
    }
    internal static bool IsEnabled()
    {
        dynamic folder = Service().GetFolder("\\");
        try { dynamic task = folder.GetTask(Name); return (bool)task.Enabled; }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070002)) { return false; }
    }
    internal static void Set(bool enabled)
    {
        dynamic service = Service();
        dynamic folder = service.GetFolder("\\");
        if (!enabled)
        {
            try { folder.DeleteTask(Name, 0); }
            catch (COMException ex) when (ex.HResult == unchecked((int)0x80070002)) { }
            return;
        }
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("실행 파일 확인 실패");
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DisplaySC", "TabletDisplay.exe");
        if (!string.Equals(Path.GetFullPath(exe), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("자동 실행은 기본 Program Files 설치본에서만 지원합니다.");
        // Refuse junctions/symlinks for the elevated launch path.
        for (string? path = exe; path != null; path = Path.GetDirectoryName(path))
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("연결된 경로에는 자동 실행을 등록하지 않습니다.");
        dynamic definition = service.NewTask(0);
        definition.RegistrationInfo.Description = "DisplaySC · 현재 사용자 로그인 시 트레이 실행 (연결은 수동)";
        definition.Principal.UserId = Sid;
        definition.Principal.LogonType = 3; // interactive token only
        definition.Principal.RunLevel = 1; // highest available, current admin
        definition.Settings.Enabled = true;
        definition.Settings.DisallowStartIfOnBatteries = false;
        definition.Settings.StopIfGoingOnBatteries = false;
        definition.Settings.ExecutionTimeLimit = "PT0S";
        definition.Settings.MultipleInstances = 2; // ignore new
        dynamic trigger = definition.Triggers.Create(9); // logon
        trigger.UserId = Sid;
        dynamic action = definition.Actions.Create(0);
        action.Path = exe;
        action.Arguments = "--tray";
        action.WorkingDirectory = Path.GetDirectoryName(exe);
        folder.RegisterTaskDefinition(Name, definition, 6, Sid, null, 3, null);
    }
}
