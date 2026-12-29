using System.IO;
namespace TabletDisplay.Manager.Services;
public sealed class AdbService
{
    public string? Detect()
    {
        var extra = new List<string> {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools"),
            @"C:\platform-tools", Path.Combine(AppContext.BaseDirectory, "platform-tools")
        };
        foreach (string key in new[] { "ANDROID_HOME", "ANDROID_SDK_ROOT" })
        {
            var path = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(path)) extra.Add(Path.Combine(path, "platform-tools"));
        }
        return ProcessRunner.FindExecutable("adb.exe", extra);
    }
}
