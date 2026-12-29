// 콘솔 + exe 옆 server.log 동시 기록. 창이 닫혀도 원인이 파일에 남게 한다.
internal static class ServerLog
{
    private static readonly object Gate = new();
    private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplaySC", "server.log");
    private static bool _fileFailed;

    public static string FilePath => LogPath;

    public static void Info(string message) => Write("INFO", message, error: false);
    public static void Warn(string message) => Write("WARN", message, error: false);
    public static void Error(string message) => Write("ERROR", message, error: true);

    public static void Exception(string context, Exception ex) =>
        Write("ERROR", $"{context}: {ex.GetType().Name}: {ex.Message}\n{ex}", error: true);

    private static void Write(string level, string message, bool error)
    {
        string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}";
        lock (Gate)
        {
            try { (error ? Console.Error : Console.Out).WriteLine(line); } catch { /* 콘솔 없음 */ }
            if (_fileFailed) return;
            try { Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!); File.AppendAllText(LogPath, line + Environment.NewLine); }
            catch
            {
                _fileFailed = true;
                try { Console.Error.WriteLine($"[경고] 로그 파일 기록 실패: {LogPath}"); } catch { }
            }
        }
    }
}
