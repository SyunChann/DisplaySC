using System.IO;
using System.Text.Json;

namespace TabletDisplay.Manager.Services;

internal sealed record ConnectionSettings
{
    public ConnectionSettings() { }
    public bool Automatic { get; init; } = true;
    public bool Usb { get; init; } = true;
    public string? Ip { get; init; }
    public string? ManualSource { get; init; }
    public int Width { get; init; } = 1920;
    public int Height { get; init; } = 1200;
    public int Hz { get; init; } = 60;
    public int ManualWidth { get; init; }
    public int ManualHeight { get; init; }
    public int ManualHz { get; init; }
    public int Bitrate { get; init; } = 40;
    public bool LowLatency { get; init; } = true;
    public bool KeepAwake { get; init; } = true;
    public bool PreserveWindows { get; init; } = true;
    public bool ReconnectGrace { get; init; } = true;
    public string Conversion { get; init; } = "auto";
}

internal static class ConnectionSettingsStore
{
    internal static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplaySC", "settings.json");

    internal static ConnectionSettings Load()
        => File.Exists(FilePath)
            ? JsonSerializer.Deserialize<ConnectionSettings>(File.ReadAllText(FilePath)) ?? new()
            : new();

    internal static void Save(ConnectionSettings value)
    {
        var path = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
