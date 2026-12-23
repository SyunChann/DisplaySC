namespace TabletDisplay.Manager.Models;

/// <summary>가상 디스플레이 + 스트리밍 설정 프로파일.</summary>
public sealed record DisplayProfile(
    string Name,
    int Width,
    int Height,
    int RefreshRateHz,      // 최대 144
    int BitrateKbps,        // Moonlight 클라이언트에서 설정할 권장 비트레이트(안내용)
    string Codec)           // hevc / h264 / av1 (Sunshine hevc_mode/av1_mode 매핑)
{
    public override string ToString() =>
        $"{Name} — {Width}×{Height} @{RefreshRateHz}Hz, 권장 {BitrateKbps / 1000}Mbps, {Codec.ToUpperInvariant()}";

    /// <summary>대상 기기(레노버 샤오신 패드 프로 12.7 2025: 2944×1840, 최대 144Hz) 기준 프리셋.</summary>
    public static IReadOnlyList<DisplayProfile> Presets { get; } = new[]
    {
        new DisplayProfile("샤오신 패드 프로 12.7 네이티브 144Hz", 2944, 1840, 144, 80_000, "hevc"),
        new DisplayProfile("샤오신 패드 프로 12.7 네이티브 120Hz", 2944, 1840, 120, 60_000, "hevc"),
        new DisplayProfile("균형 2560×1600 120Hz", 2560, 1600, 120, 45_000, "hevc"),
        new DisplayProfile("균형 2560×1600 60Hz", 2560, 1600, 60, 30_000, "hevc"),
        new DisplayProfile("저지연 1920×1200 144Hz", 1920, 1200, 144, 40_000, "hevc"),
        new DisplayProfile("저지연 1920×1200 60Hz", 1920, 1200, 60, 20_000, "h264"),
    };
}
