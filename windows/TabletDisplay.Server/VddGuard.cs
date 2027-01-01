// All streaming and cleanup operations take the same process-wide machine mutex.
// Main owns/releases it on a single synchronous thread; a crashed owner is recoverable.
internal sealed class VddGuard : IDisposable
{
    private readonly Mutex mutex;
    private VddGuard(Mutex mutex) => this.mutex = mutex;
    internal static VddGuard Acquire(string name = @"Global\DisplaySC.Server.Vdd")
    {
        var mutex = new Mutex(false, name);
        try
        {
            bool acquired;
            try { acquired = mutex.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new InvalidOperationException("다른 DisplaySC 서버/정리 작업이 실행 중입니다. 가상 모니터를 변경하지 않습니다.");
            return new VddGuard(mutex);
        }
        catch { mutex.Dispose(); throw; }
    }
    public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
    internal static void SelfTest()
    {
        string name = @"Local\DisplaySC.Test." + Guid.NewGuid().ToString("N");
        using (Acquire(name))
        {
            bool blocked = Task.Run(() =>
            {
                try { using var other = Acquire(name); return false; }
                catch (InvalidOperationException) { return true; }
            }).GetAwaiter().GetResult();
            if (!blocked) throw new InvalidOperationException("VDD mutual exclusion failed");
        }
        using (Acquire(name)) { }
        // An abandoned mutex must be reclaimable after a process/thread terminates.
        using var keepAlive = new Mutex(false, name);
        var thread = new Thread(() => { var abandoned = new Mutex(false, name); abandoned.WaitOne(); });
        thread.Start(); thread.Join();
        using (Acquire(name)) { }
        ServerLog.Info("VDD guard self-test passed: exclusive ownership, release, abandoned recovery.");
    }
}
