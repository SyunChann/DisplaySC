using System.IO;
using System.Diagnostics;

namespace TabletDisplay.Manager.Services;

/// <summary>외부 프로세스(adb 등) 실행 헬퍼. 셸을 거치지 않고 인자를 그대로 전달한다.</summary>
public static class ProcessRunner
{
    public sealed record Result(int ExitCode, string StdOut, string StdErr)
    {
        public bool Success => ExitCode == 0;
        public string Combined => (StdOut + StdErr).Trim();
    }

    public static async Task<Result> RunAsync(string fileName, IEnumerable<string> args, int timeoutMs = 15000, bool utf8 = false)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (utf8) psi.StandardOutputEncoding = psi.StandardErrorEncoding = System.Text.Encoding.UTF8;
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        try
        {
            proc.Start();
        }
        catch (Exception ex)
        {
            return new Result(-1, "", $"실행 실패: {ex.Message}");
        }

        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            await proc.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { /* 무시 */ }
            return new Result(-2, await stdout, "시간 초과로 중단했습니다.");
        }
        return new Result(proc.ExitCode, await stdout, await stderr);
    }

    /// <summary>PATH와 흔한 설치 경로에서 실행 파일을 찾는다.</summary>
    public static string? FindExecutable(string exeName, IEnumerable<string>? extraDirs = null)
    {
        var dirs = new List<string>();
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        dirs.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        if (extraDirs != null) dirs.AddRange(extraDirs);
        foreach (var dir in dirs)
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate)) return candidate;
            }
            catch { /* 잘못된 PATH 항목 무시 */ }
        }
        return null;
    }
}
