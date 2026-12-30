using System.Windows;
using System.Threading;

namespace TabletDisplay.Manager;

public partial class App : Application
{
    private Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--remove-startup"))
        {
            try { Services.StartupTask.Set(false); } catch { Shutdown(1); return; }
            Shutdown(); return;
        }
        instance = new Mutex(true, @"Local\DisplaySC.Manager", out bool first);
        if (!first)
        {
            if (!e.Args.Contains("--tray")) MessageBox.Show("DisplaySC가 이미 실행 중입니다. 작업 표시줄의 시스템 트레이 아이콘을 열어주세요.", "DisplaySC");
            instance.Dispose(); instance = null;
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        if (instance != null) { instance.ReleaseMutex(); instance.Dispose(); }
        base.OnExit(e);
    }
}
