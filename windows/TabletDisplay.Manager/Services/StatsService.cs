using System.Diagnostics;
using System.Net.NetworkInformation;

namespace TabletDisplay.Manager.Services;

/// <summary>
/// 실제로 측정 가능한 값만 수집한다.
/// - Sunshine 프로세스의 CPU 사용률(프로세서 시간 차이), 메모리, 가동 시간
/// - 네트워크 인터페이스 송수신 바이트 차이로 계산한 실제 처리량
/// 프레임레이트/지연시간 같은 스트림 내부 수치는 Sunshine/Moonlight가 외부 API로
/// 제공하지 않으므로 여기서 추정하거나 가짜로 만들지 않는다. Moonlight 앱의
/// 성능 오버레이(설정 > 성능 통계 표시)에서 확인해야 한다.
/// </summary>
public sealed class StatsService
{
    private DateTime _lastSample = DateTime.UtcNow;
    private TimeSpan _lastCpu = TimeSpan.Zero;
    private long _lastSent;
    private long _lastReceived;
    private bool _hasBaseline;

    public sealed record Snapshot(
        bool SunshineRunning,
        double? SunshineCpuPercent,
        double? SunshineMemoryMb,
        TimeSpan? SunshineUptime,
        double NetworkSendMbps,
        double NetworkReceiveMbps);

    public Snapshot Sample()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastSample).TotalSeconds;
        if (elapsed <= 0) elapsed = 1;

        bool running = false;
        double? cpu = null, mem = null;
        TimeSpan? uptime = null;

        var procs = Process.GetProcessesByName("sunshine");
        if (procs.Length > 0)
        {
            running = true;
            var totalCpu = TimeSpan.Zero;
            long totalMem = 0;
            foreach (var p in procs)
            {
                try
                {
                    totalCpu += p.TotalProcessorTime;
                    totalMem += p.WorkingSet64;
                    var up = now.ToLocalTime() - p.StartTime;
                    if (uptime == null || up > uptime) uptime = up;
                }
                catch { /* 프로세스가 종료 중이면 무시 */ }
                p.Dispose();
            }
            mem = totalMem / 1024.0 / 1024.0;
            if (_hasBaseline)
            {
                var cpuDelta = (totalCpu - _lastCpu).TotalSeconds;
                cpu = Math.Clamp(cpuDelta / elapsed / Environment.ProcessorCount * 100.0, 0, 100);
            }
            _lastCpu = totalCpu;
        }

        long sent = 0, received = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            try
            {
                var stats = nic.GetIPv4Statistics();
                sent += stats.BytesSent;
                received += stats.BytesReceived;
            }
            catch { /* 일부 가상 어댑터는 통계 미지원 */ }
        }

        double sendMbps = 0, recvMbps = 0;
        if (_hasBaseline)
        {
            sendMbps = Math.Max(0, (sent - _lastSent) * 8.0 / elapsed / 1_000_000.0);
            recvMbps = Math.Max(0, (received - _lastReceived) * 8.0 / elapsed / 1_000_000.0);
        }

        _lastSent = sent;
        _lastReceived = received;
        _lastSample = now;
        _hasBaseline = true;

        return new Snapshot(running, cpu, mem, uptime, sendMbps, recvMbps);
    }
}
