package com.tabletdisplay.companion

import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.atomic.AtomicLong

// All quantities are monotonic microseconds; no wall-clock assumptions.
// Offset maps server timestamps into the client clock domain. The minimum RTT
// in a short window reduces queueing error; asymmetric transit is still unknown.
internal class ClockSync(private val originUs: Long) {
    private data class Sample(val offsetUs: Long, val rttUs: Long, val observedUs: Long)
    @Volatile private var best: Sample? = null
    private val pending = AtomicLong(Long.MIN_VALUE)
    init { require(originUs >= 0) { "서버 시간 형식 오류" } }
    fun request(): ByteArray {
        val t0 = System.nanoTime() / 1000
        pending.set(t0)
        return ByteBuffer.allocate(9).order(ByteOrder.LITTLE_ENDIAN).put('C'.code.toByte()).putLong(t0).array()
    }
    fun accept(reply: ByteArray, t3: Long) {
        if (reply.size != 24) return
        val b = ByteBuffer.wrap(reply).order(ByteOrder.LITTLE_ENDIAN)
        val t0 = b.long; val t1 = b.long; val t2 = b.long
        if (!pending.compareAndSet(t0, Long.MIN_VALUE) || t3 < t0 || t1 < 0 || t2 < t1) return
        val local = t3 - t0
        if (local > 1_000_000 || t2 - t1 > local) return
        val rtt = local - (t2 - t1)
        if (rtt > 100_000) return
        // t0/t3 use the client clock; t1/t2 use the server clock.
        val sample = Sample(((t0 - t1) + (t3 - t2)) / 2, rtt, t3)
        val previous = best
        if (previous == null || t3 - previous.observedUs > 20_000_000 || rtt <= previous.rttUs) best = sample
    }
    private fun fresh(): Sample? = best?.takeIf { System.nanoTime() / 1000 - it.observedUs in 0L..30_000_000L }
    fun estimate(ptsUs: Long, clientUs: Long): Long? {
        val s = fresh() ?: return null
        if (ptsUs !in 0L..2_592_000_000_000L) return null
        val delay = clientUs - (originUs + ptsUs + s.offsetUs)
        return delay.takeIf { it in 0L..5_000_000L }
    }
    fun status(): String = fresh()?.let { "%.1fms".format(it.rttUs / 1000.0) } ?: "동기화 대기"
}
