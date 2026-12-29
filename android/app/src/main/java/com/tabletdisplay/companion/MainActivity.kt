package com.tabletdisplay.companion

import android.app.Activity
import android.content.Context
import android.graphics.Color
import android.media.MediaCodec
import android.media.MediaFormat
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.text.InputType
import android.view.*
import android.view.inputmethod.InputMethodManager
import android.widget.*
import java.io.DataInputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.ArrayBlockingQueue
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicLong
import kotlin.concurrent.thread
import kotlin.math.abs
import kotlin.math.min

class MainActivity : Activity(), SurfaceHolder.Callback {
    private lateinit var surfaceView: SurfaceView
    private lateinit var videoCover: View
    private lateinit var root: FrameLayout
    private lateinit var stats: TextView
    private lateinit var panel: LinearLayout
    private lateinit var ip: EditText
    private lateinit var code: EditText
    private lateinit var status: TextView
    private lateinit var disconnect: Button
    private lateinit var lowLatencyOutput: CheckBox
    @Volatile private var active: Session? = null
    @Volatile private var surfaceReady = false
    private val prefs by lazy { getSharedPreferences("tabletdisplay", Context.MODE_PRIVATE) }

    private class Session(val socket: Socket = Socket()) {
        @Volatile var stopped = false
        fun close() { stopped = true; try { socket.close() } catch (_: Exception) {} }
    }
    private data class Packet(val data: ByteArray, val pts: Long, val key: Boolean, val receivedNs: Long)
    private fun dp(n: Int) = (n * resources.displayMetrics.density).toInt()
    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        root = FrameLayout(this).apply { setBackgroundColor(Color.BLACK); isFocusableInTouchMode = true }
        surfaceView = SurfaceView(this)
        surfaceView.holder.addCallback(this)
        root.addView(surfaceView, FrameLayout.LayoutParams(-1, -1, Gravity.CENTER))
        // SurfaceView may retain its last video buffer after the decoder stops.
        // Cover it while idle/connecting; do not destroy the Surface used by a live decoder.
        videoCover = View(this).apply { setBackgroundColor(Color.BLACK); visibility = View.VISIBLE }
        root.addView(videoCover, FrameLayout.LayoutParams(-1, -1))
        stats = TextView(this).apply { setTextColor(Color.WHITE); textSize = 14f; setBackgroundColor(0x99000000.toInt()); setPadding(dp(12), dp(8), dp(12), dp(8)); visibility = View.GONE }
        root.addView(stats, FrameLayout.LayoutParams(-2, -2, Gravity.TOP or Gravity.START))
        disconnect = Button(this).apply { text = "연결 종료"; visibility = View.GONE; setOnClickListener { stop("연결을 종료했습니다.") } }
        root.addView(disconnect, FrameLayout.LayoutParams(-2, -2, Gravity.TOP or Gravity.END))
        ip = EditText(this).apply { hint = "PC IPv4 주소"; setSingleLine(); setText(prefs.getString("pc_ip", "127.0.0.1")); setTextColor(Color.WHITE) }
        code = EditText(this).apply { hint = "PC 연결 코드 6자리"; inputType = InputType.TYPE_CLASS_NUMBER or InputType.TYPE_NUMBER_VARIATION_PASSWORD; setSingleLine(); setTextColor(Color.WHITE) }
        status = TextView(this).apply { setTextColor(Color.LTGRAY) }
        lowLatencyOutput = CheckBox(this).apply { text = "저지연 출력 (밀린 디코딩 화면만 교체)"; setTextColor(Color.WHITE); isChecked = prefs.getBoolean("low_latency_output", true) }
        panel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; setPadding(dp(24), dp(16), dp(24), dp(16)); setBackgroundColor(Color.rgb(16,24,39))
            addView(TextView(this@MainActivity).apply { text = "DisplaySC"; textSize = 30f; setTextColor(Color.WHITE) })
            addView(TextView(this@MainActivity).apply { text = "태블릿 전용 확장 모니터\nUSB: 127.0.0.1  /  Wi-Fi: PC에 표시된 주소"; setTextColor(Color.LTGRAY) })
            addView(ip); addView(code); addView(lowLatencyOutput)
            addView(Button(this@MainActivity).apply { text = "연결"; setOnClickListener { connect() } })
            addView(status)
        }
        root.addView(panel, FrameLayout.LayoutParams(min(resources.displayMetrics.widthPixels, dp(540)), -2, Gravity.CENTER))
        setContentView(root)
        window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_HIDDEN or WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
        root.requestFocus()
    }
    override fun surfaceCreated(holder: SurfaceHolder) { surfaceReady = true }
    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {}
    override fun surfaceDestroyed(holder: SurfaceHolder) { surfaceReady = false; stop("화면 연결이 종료되었습니다.") }
    private fun hideKeyboard() {
        (getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).hideSoftInputFromWindow(root.windowToken, 0)
        if (Build.VERSION.SDK_INT >= 30) window.insetsController?.hide(WindowInsets.Type.ime())
        ip.clearFocus(); code.clearFocus(); root.requestFocus()
    }
    private fun connect() {
        if (!surfaceReady || active != null) return
        val address = ip.text.toString().trim(); val token = code.text.toString().trim()
        if (address.split('.').let { it.size != 4 || it.any { x -> x.toIntOrNull()?.let { n -> n !in 0..255 } ?: true } } || !Regex("[0-9]{6}").matches(token)) { status.text = "IPv4 주소와 6자리 코드를 입력하세요."; return }
        val lowLatency = lowLatencyOutput.isChecked
        prefs.edit().putString("pc_ip", address).putBoolean("low_latency_output", lowLatency).apply()
        val session = Session(); active = session
        hideKeyboard()
        videoCover.visibility = View.VISIBLE
        panel.visibility = View.GONE; stats.visibility = View.VISIBLE; stats.text = "연결 중…"; disconnect.visibility = View.VISIBLE
        @Suppress("DEPRECATION")
        window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
        thread(name = "DisplaySC-decoder") { stream(session, address, token, lowLatency) }
    }
    private fun stop(message: String) {
        val session = active
        session?.close()
        if (session == null) return
        videoCover.visibility = View.VISIBLE
        stats.text = message
        // Wait for worker finalization before allowing another decoder on the same Surface.
    }
    @Suppress("DEPRECATION")
    private fun restore(message: String) {
        videoCover.visibility = View.VISIBLE
        hideKeyboard()
        panel.visibility = View.VISIBLE; status.text = message; stats.visibility = View.GONE; disconnect.visibility = View.GONE
        window.decorView.systemUiVisibility = 0
        window.attributes = window.attributes.apply { preferredDisplayModeId = 0 }
        if (Build.VERSION.SDK_INT >= 30 && surfaceView.holder.surface.isValid)
            try { surfaceView.holder.surface.setFrameRate(0f, Surface.FRAME_RATE_COMPATIBILITY_DEFAULT) } catch (_: Exception) {}
    }
    @Suppress("DEPRECATION")
    private fun setMode(width: Int, height: Int, fps: Int) {
        val d = windowManager.defaultDisplay
        val current = d.mode
        val best = d.supportedModes.filter { it.physicalWidth == current.physicalWidth && it.physicalHeight == current.physicalHeight }.minByOrNull { abs(it.refreshRate - fps) }
        if (best != null) window.attributes = window.attributes.apply { preferredDisplayModeId = best.modeId }
        if (Build.VERSION.SDK_INT >= 30) try { surfaceView.holder.surface.setFrameRate(fps.toFloat(), Surface.FRAME_RATE_COMPATIBILITY_DEFAULT) } catch (_: Exception) {}
        root.post {
            val scale = min(root.width.toFloat() / width, root.height.toFloat() / height)
            if (scale > 0) surfaceView.layoutParams = FrameLayout.LayoutParams((width * scale).toInt(), (height * scale).toInt(), Gravity.CENTER)
        }
    }
    private fun stream(s: Session, address: String, token: String, lowLatency: Boolean) {
        var codec: MediaCodec? = null
        var failure = "연결이 종료되었습니다."
        var reader: Thread? = null
        var renderThread: HandlerThread? = null
        val queue = ArrayBlockingQueue<Packet>(4)
        val received = AtomicLong(); val bytes = AtomicLong()
        val readerError = java.util.concurrent.atomic.AtomicReference<String?>(null)
        try {
            s.socket.tcpNoDelay = true
            s.socket.connect(InetSocketAddress(address, 47800), 5000)
            s.socket.soTimeout = 45000 // allow Windows to activate and configure virtual monitor
            s.socket.getOutputStream().write(token.toByteArray(Charsets.US_ASCII))
            val input = DataInputStream(s.socket.getInputStream())
            val header = ByteArray(24); input.readFully(header)
            val h = ByteBuffer.wrap(header).order(ByteOrder.LITTLE_ENDIAN)
            require(String(header, 0, 4, Charsets.US_ASCII) == "TDSP") { "잘못된 서버" }
            h.position(4); require(h.short.toInt() == 2 && h.short.toInt() == 1) { "서버/앱 버전 불일치" }
            val width = h.int; val height = h.int; val fps = h.int; val bitrate = h.int
            require(width in 2..3840 && height in 2..2160 && width % 2 == 0 && height % 2 == 0 && fps in 1..144 && bitrate in 1_000_000..200_000_000)
            s.socket.soTimeout = 0
            runOnUiThread { if (active === s && !s.stopped) setMode(width, height, fps) }
            reader = thread(name = "DisplaySC-network") {
                try {
                    val frameHeader = ByteArray(13)
                    while (!s.stopped) {
                        input.readFully(frameHeader)
                        val f = ByteBuffer.wrap(frameHeader).order(ByteOrder.LITTLE_ENDIAN)
                        val length = f.int; val pts = f.long; val key = f.get().toInt() != 0
                        require(length in 1..8_000_000 && pts >= 0) { "프레임 형식 오류" }
                        val data = ByteArray(length); input.readFully(data)
                        received.incrementAndGet(); bytes.addAndGet(13L + length)
                        // Do not discard H.264 predictive frames when the decoder is busy.
                        val packet = Packet(data, pts, key, System.nanoTime())
                        while (!s.stopped && !queue.offer(packet, 100, TimeUnit.MILLISECONDS)) {}
                    }
                } catch (e: Exception) { if (!s.stopped) readerError.set("네트워크 종료: " + e.message); s.close() }
            }
            val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height).apply {
                setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 8_000_000)
                setInteger(MediaFormat.KEY_FRAME_RATE, fps)
                if (lowLatency) {
                    setInteger(MediaFormat.KEY_PRIORITY, 0)
                    setFloat(MediaFormat.KEY_OPERATING_RATE, fps.toFloat())
                }
                if (Build.VERSION.SDK_INT >= 30) setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
            var first: Packet? = null
            val begin = System.nanoTime()
            while (!s.stopped && first == null) {
                val packet = queue.poll(100, TimeUnit.MILLISECONDS)
                if (packet?.key == true) first = packet
                require(System.nanoTime() - begin < 10_000_000_000L) { "첫 키프레임 시간 초과" }
            }
            if (first == null) throw IllegalStateException(readerError.get() ?: "연결 종료")
            val csd = parameterSets(first.data)
            csd[7]?.let { format.setByteBuffer("csd-0", ByteBuffer.wrap(it)) }
            csd[8]?.let { format.setByteBuffer("csd-1", ByteBuffer.wrap(it)) }
            val decoder = MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
            codec = decoder
            // Only decoded outputs are eligible for replacement; compressed H.264 is never discarded.
            val receivedAt = LinkedHashMap<Long, Long>()
            val waitingForSurface = ConcurrentHashMap<Long, Long>()
            val surfaceFrames = AtomicLong()
            val firstRender = java.util.concurrent.atomic.AtomicBoolean(false)
            val surfaceLock = Any()
            var surfaceSamples = 0L
            var surfaceNs = 0L
            val callbackThread = HandlerThread("DisplaySC-render-stats").apply { start() }
            renderThread = callbackThread
            decoder.configure(format, surfaceView.holder.surface, null, 0)
            decoder.setOnFrameRenderedListener({ _, pts, nanoTime ->
                surfaceFrames.incrementAndGet()
                if (firstRender.compareAndSet(false, true)) runOnUiThread {
                    if (active === s && !s.stopped) videoCover.visibility = View.GONE
                }
                val arrival = waitingForSurface.remove(pts)
                if (arrival != null && nanoTime >= arrival) {
                    synchronized(surfaceLock) { surfaceNs += nanoTime - arrival; surfaceSamples++ }
                }
            }, Handler(callbackThread.looper))
            decoder.start()
            val decoderName = decoder.name
            val info = MediaCodec.BufferInfo()
            var pending: Packet? = first
            var decoded = 0L; var presented = 0L; var dropped = 0L
            var lastDecoded = 0L; var lastPresented = 0L; var lastSurface = 0L; var lastDropped = 0L
            var lastReceived = 0L; var lastBytes = 0L; var last = System.nanoTime()
            var inputNs = 0L; var inputSamples = 0L; var outputNs = 0L; var outputSamples = 0L
            var lastSurfaceNs = 0L; var lastSurfaceSamples = 0L
            var peakQueue = 0
            fun present(index: Int, pts: Long, arrival: Long?) {
                if (arrival != null) waitingForSurface[pts] = arrival
                // Use the tablet's monotonic clock, not the sender-relative PTS, for SurfaceView VSYNC.
                if (lowLatency) decoder.releaseOutputBuffer(index, System.nanoTime())
                else decoder.releaseOutputBuffer(index, true)
                presented++
                // Some codecs batch or omit frame callbacks. Uncover after a successful first submission
                // with a short grace period if no callback has arrived; never uncover an ended session.
                if (presented == 1L) root.postDelayed({
                    if (active === s && !s.stopped) videoCover.visibility = View.GONE
                }, 250)
            }
            fun drain() {
                var newest = -1
                var newestPts = 0L
                var newestArrival: Long? = null
                while (true) {
                    val index = decoder.dequeueOutputBuffer(info, 0)
                    if (index == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) continue
                    if (index < 0) break
                    val render = info.size > 0 && info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG == 0
                    if (!render) { decoder.releaseOutputBuffer(index, false); continue }
                    val pts = info.presentationTimeUs
                    val arrival = receivedAt.remove(pts)
                    decoded++
                    if (arrival != null) {
                        outputNs += (System.nanoTime() - arrival).coerceAtLeast(0)
                        outputSamples++
                    }
                    if (!lowLatency) { present(index, pts, arrival); continue }
                    if (newest >= 0) {
                        // Decoder already decoded this frame; dropping only its presentation preserves references.
                        decoder.releaseOutputBuffer(newest, false)
                        dropped++
                    }
                    newest = index; newestPts = pts; newestArrival = arrival
                }
                if (newest >= 0) present(newest, newestPts, newestArrival)
            }
            while (!s.stopped) {
                if (lowLatency) drain()
                if (pending == null) pending = queue.poll(if (lowLatency) 1L else 2L, TimeUnit.MILLISECONDS)
                val packet = pending
                peakQueue = maxOf(peakQueue, queue.size + if (packet != null) 1 else 0)
                if (packet != null) {
                    val index = decoder.dequeueInputBuffer(1000)
                    if (index >= 0) {
                        val buffer = decoder.getInputBuffer(index) ?: error("디코더 입력 버퍼 없음")
                        buffer.clear(); require(buffer.remaining() >= packet.data.size) { "디코더 입력 용량 부족" }
                        buffer.put(packet.data)
                        receivedAt[packet.pts] = packet.receivedNs
                        inputNs += (System.nanoTime() - packet.receivedNs).coerceAtLeast(0)
                        inputSamples++
                        decoder.queueInputBuffer(index, 0, packet.data.size, packet.pts, 0)
                        pending = null
                    }
                }
                drain()
                val now = System.nanoTime(); val sec = (now - last) / 1e9
                if (sec >= 1.0) {
                    val r = received.get(); val b = bytes.get()
                    val sr = surfaceFrames.get(); val (ss, sn) = synchronized(surfaceLock) { surfaceSamples to surfaceNs }
                    val localSurface = if (ss > lastSurfaceSamples) "%.1fms".format((sn-lastSurfaceNs)/1e6/(ss-lastSurfaceSamples)) else "--"
                    val inputDelay = if (inputSamples > 0) "%.1fms".format(inputNs/1e6/inputSamples) else "--"
                    val outputDelay = if (outputSamples > 0) "%.1fms".format(outputNs/1e6/outputSamples) else "--"
                    val line = "%dx%d @%d 목표 | 수신 %.1f / 디코드 %.1f / 제출 %.1f FPS\nSurface 콜백 %.1f FPS | %.1f Mbps | 대기 최대 %d | 출력 교체 %d\n수신→입력 %s / 디코드 %s / Surface %s".format(width, height, fps, (r-lastReceived)/sec, (decoded-lastDecoded)/sec, (presented-lastPresented)/sec, (sr-lastSurface)/sec, (b-lastBytes)*8/sec/1e6, peakQueue, dropped-lastDropped, inputDelay, outputDelay, localSurface)
                    runOnUiThread {
                        if (active === s && !s.stopped) {
                            @Suppress("DEPRECATION")
                            val hz = windowManager.defaultDisplay.refreshRate
                            stats.text = line + "\n패널 %.1fHz | %s".format(hz, decoderName)
                        }
                    }
                    // Bound metrics only; never evict actual queued frames.
                    receivedAt.entries.removeAll { now - it.value > 5_000_000_000L }
                    waitingForSurface.entries.removeIf { now - it.value > 5_000_000_000L }
                    last = now; lastReceived = r; lastBytes = b; lastDecoded = decoded; lastPresented = presented
                    lastSurface = sr; lastDropped = dropped; lastSurfaceNs = sn; lastSurfaceSamples = ss
                    inputNs = 0; inputSamples = 0; outputNs = 0; outputSamples = 0; peakQueue = 0
                }
            }
            failure = readerError.get() ?: failure
        } catch (e: Exception) { failure = readerError.get() ?: ("연결 종료: " + e.message) }
        finally {
            s.close()
            reader?.interrupt()
            try { reader?.join(500) } catch (_: Exception) {}
            try { codec?.stop() } catch (_: Exception) {}
            try { codec?.release() } catch (_: Exception) {}
            renderThread?.quitSafely()
            try { renderThread?.join(500) } catch (_: Exception) {}
            runOnUiThread { if (active === s) { active = null; if (!isDestroyed) restore(failure) } }
        }
    }
    // Extract Annex-B SPS/PPS including their start codes for MediaCodec.
    private fun parameterSets(data: ByteArray): Map<Int, ByteArray> {
        val starts = mutableListOf<Pair<Int, Int>>(); var i = 0
        while (i + 3 < data.size) {
            val n = if (i + 4 < data.size && data[i] == 0.toByte() && data[i+1] == 0.toByte() && data[i+2] == 0.toByte() && data[i+3] == 1.toByte()) 4
                else if (data[i] == 0.toByte() && data[i+1] == 0.toByte() && data[i+2] == 1.toByte()) 3 else 0
            if (n > 0) { starts.add(i to n); i += n } else i++
        }
        return starts.mapIndexedNotNull { index, (at, len) ->
            val kind = data[at + len].toInt() and 31
            if (kind == 7 || kind == 8) kind to data.copyOfRange(at, starts.getOrNull(index+1)?.first ?: data.size) else null
        }.toMap()
    }
    override fun onPause() { stop("앱이 백그라운드로 전환되었습니다."); super.onPause() }
    override fun onDestroy() { active?.close(); super.onDestroy() }
    @Deprecated("Deprecated in Java") override fun onBackPressed() { if (active != null) stop("연결 종료") else super.onBackPressed() }
}
