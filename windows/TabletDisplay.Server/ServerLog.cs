// 콘솔 + LocalAppData server.log 동시 기록. 창이 닫혀도 원인이 파일에 남게 한다.
using System.Text;
internal static class ServerLog
{
    private static readonly object Gate = new();
    private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplaySC", "server.log");
    private static bool _fileFailed;
    private static bool _prepared;
    private static readonly Encoding Utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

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
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                if (!_prepared)
                {
                    // Keep the entire old log intact; never insert a BOM into an existing file.
                    if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 0)
                    {
                        bool hasBom;
                        using (var read = File.OpenRead(LogPath))
                            hasBom = read.ReadByte() == 0xEF && read.ReadByte() == 0xBB && read.ReadByte() == 0xBF;
                        if (!hasBom)
                        {
                            var archive = Path.Combine(Path.GetDirectoryName(LogPath)!,
                                $"server.pre-v033-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.log");
                            File.Move(LogPath, archive);
                        }
                    }
                    _prepared = true;
                }
                File.AppendAllText(LogPath, line + Environment.NewLine, Utf8Bom);
            }
            catch
            {
                _fileFailed = true;
                try { Console.Error.WriteLine($"[경고] 로그 파일 기록 실패: {LogPath}"); } catch { }
            }
        }
    }
}
