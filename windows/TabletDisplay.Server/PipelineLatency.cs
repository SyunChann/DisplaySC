using System.Globalization;

// Owned exclusively by the encoder/send loop. PTS and observations share its monotonic clock.
// A missing output timestamp is not silently treated as a zero-latency sample.
internal sealed class PipelineLatency
{
    private const int Capacity = 512;
    private readonly Dictionary<long, long> _submitted = new();
    private readonly List<long> _encode = new(), _age = new(), _write = new();
    private int _missing, _evicted;
    public void Submitted(long pts, long at)
    {
        if (_submitted.Count >= Capacity && !_submitted.ContainsKey(pts))
        {
            _evicted += _submitted.Count;
            _submitted.Clear();
        }
        _submitted[pts] = at;
    }
    public void Output(long pts, long at)
    {
        if (_submitted.Remove(pts, out long submitted) && at >= submitted)
            _encode.Add(at - submitted);
        else _missing++;
    }
    public void Written(long pts, long at, long write)
    {
        if (at >= pts) _age.Add(at - pts);
        if (write >= 0) _write.Add(write);
    }
    internal static string Describe(List<long> samples)
    {
        if (samples.Count == 0) return "—";
        samples.Sort();
        var p95 = samples[(int)Math.Ceiling(samples.Count * 0.95) - 1];
        return string.Create(CultureInfo.InvariantCulture, $"평균 {samples.Average()/1000:F2} / P95 {p95/1000.0:F2}ms (n={samples.Count})");
    }
    public string Report()
    {
        string line = $"인코더 입력→출력 {Describe(_encode)} | 캡처→전송 호출 완료 {Describe(_age)} | 전송 호출 {Describe(_write)} | PTS 미매칭 {_missing}, 추적 만료 {_evicted}";
        _encode.Clear(); _age.Clear(); _write.Clear(); _missing = _evicted = 0;
        return line;
    }

    public static void SelfTest()
    {
        var tracker = new PipelineLatency();
        tracker.Submitted(1000, 2000);
        tracker.Output(1000, 5000);
        tracker.Written(1000, 7000, 500);
        tracker.Output(9000, 10000);
        var result = tracker.Report();
        if (!result.Contains("입력→출력 평균 3.00 / P95 3.00ms (n=1)") ||
            !result.Contains("완료 평균 6.00 / P95 6.00ms") ||
            !result.Contains("PTS 미매칭 1") || !tracker.Report().Contains("입력→출력 —"))
            throw new InvalidOperationException("Pipeline latency tracking test failed");
        if (!Describe(Enumerable.Range(1, 20).Select(i => i * 1000L).ToList()).Contains("P95 19.00ms"))
            throw new InvalidOperationException("P95 calculation test failed");
        for (int i = 0; i <= Capacity; i++) tracker.Submitted(i, i);
        if (!tracker.Report().Contains("추적 만료 512"))
            throw new InvalidOperationException("Pipeline latency capacity test failed");
        Console.WriteLine("Pipeline latency tests passed");
    }
}
