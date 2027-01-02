using System.Diagnostics;

internal sealed record ClockProbe(long ClientSentUs, long ServerReceivedUs);
internal static class ClockTelemetry
{
    // Avoid overflow for long uptime by splitting quotient and remainder.
    public static long TicksToUs(long ticks) =>
        ticks / Stopwatch.Frequency * 1_000_000 + ticks % Stopwatch.Frequency * 1_000_000 / Stopwatch.Frequency;
    public static long NowUs() => TicksToUs(Stopwatch.GetTimestamp());

    public static byte[] Response(ClockProbe probe, long sent)
    {
        var result = new byte[37]; // length=0, reserved PTS=0, flags=2, 3 int64s
        result[12] = 2;
        BitConverter.TryWriteBytes(result.AsSpan(13), probe.ClientSentUs);
        BitConverter.TryWriteBytes(result.AsSpan(21), probe.ServerReceivedUs);
        BitConverter.TryWriteBytes(result.AsSpan(29), sent);
        return result;
    }
    public static void SelfTest()
    {
        var response = Response(new ClockProbe(123, 456), 789);
        if (response.Length != 37 || response[12] != 2 || BitConverter.ToInt32(response) != 0 ||
            BitConverter.ToInt64(response, 13) != 123 || BitConverter.ToInt64(response, 21) != 456 ||
            BitConverter.ToInt64(response, 29) != 789 || TicksToUs(Stopwatch.Frequency * 100_000L) != 100_000_000_000L)
            throw new InvalidOperationException("Clock telemetry test failed");
        Console.WriteLine("Clock telemetry tests passed");
    }
}
internal static partial class Program
{
    private static async Task SendClockProbeAsync(Stream stream, PeerMonitor peer, CancellationToken token)
    {
        var probe = peer.TakeClockProbe();
        if (probe != null)
            await WritePacketAsync(stream, ClockTelemetry.Response(probe, ClockTelemetry.NowUs()), ReadOnlyMemory<byte>.Empty, token);
    }
}
