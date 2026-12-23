package com.tabletdisplay.companion

import android.app.Activity
import android.content.Context
import android.graphics.Color
import android.media.MediaCodec
import android.media.MediaFormat
import android.os.Bundle
import android.view.Gravity
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import java.io.DataInputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.concurrent.thread

/**
 * TabletDisplay 자체 클라이언트.
 * PC 서버(TabletDisplay.Server)에서 TCP로 H.264(Annex B)를 받아 MediaCodec으로 디코딩해 전체화면 표시한다.
 * 외부 스트리밍 앱을 사용하지 않는다. 프로토콜: docs/PROTOCOL.md
 */
class MainActivity : Activity(), SurfaceHolder.Callback {
    private lateinit var surfaceView: SurfaceView
    private lateinit var statsView: TextView
    private lateinit var connectPanel: LinearLayout
    private lateinit var ipInput: EditText
    private lateinit var statusView: TextView
    @Volatile private var running = false
    @Volatile private var surfaceReady = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)

        val root = FrameLayout(this).apply { setBackgroundColor(Color.BLACK) }
        surfaceView = SurfaceView(this)
        surfaceView.holder.addCallback(this)
        root.addView(surfaceView, FrameLayout.LayoutParams(-1, -1))

        statsView = TextView(this).apply {
            setTextColor(Color.WHITE); textSize = 13f
            setBackgroundColor(0x66000000)
            setPadding(16, 8, 16, 8)
            visibility = View.GONE
        }
        root.addView(statsView, FrameLayout.LayoutParams(-2, -2, Gravity.TOP or Gravity.START))

        val prefs = getSharedPreferences("tabletdisplay", Context.MODE_PRIVATE)
        ipInput = EditText(this).apply {
            hint = "PC IP (예: 192.168.0.10)"
            setText(prefs.getString("pc_ip", ""))
            setTextColor(Color.WHITE); setHintTextColor(Color.GRAY)
        }
        statusView = TextView(this).apply { setTextColor(Color.LTGRAY) }
        val connectBtn = Button(this).apply {
            text = "연결"
            setOnClickListener {
                val ip = ipInput.text.toString().trim()
                if (ip.isEmpty()) { statusView.text = "PC IP를 입력하세요."; return@setOnClickListener }
                prefs.edit().putString("pc_ip", ip).apply()
                startStreaming(ip)
            }
        }
        connectPanel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 48, 48, 48)
            addView(TextView(this@MainActivity).apply {
                text = "TabletDisplay"; textSize = 24f; setTextColor(Color.WHITE)
            })
            addView(TextView(this@MainActivity).apply {
                text = "PC에서 TabletDisplay.Server를 실행한 뒤 IP를 입력하세요.\nUSB 테더링이면 테더링 어댑터의 IP를 입력하세요."
                setTextColor(Color.LTGRAY)
            })
            addView(ipInput)
            addView(connectBtn)
            addView(statusView)
        }
        root.addView(connectPanel, FrameLayout.LayoutParams(-1, -2, Gravity.CENTER))
        setContentView(root)
    }

    override fun surfaceCreated(holder: SurfaceHolder) { surfaceReady = true }
    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {}
    override fun surfaceDestroyed(holder: SurfaceHolder) { surfaceReady = false; running = false }

    private fun setStatus(msg: String) = runOnUiThread { statusView.text = msg }

    private fun startStreaming(ip: String) {
        if (!surfaceReady) { setStatus("화면 준비 중입니다. 잠시 후 다시 눌러주세요."); return }
        running = true
        connectPanel.visibility = View.GONE
        statsView.visibility = View.VISIBLE
        thread(name = "td-stream") { streamLoop(ip) }
    }

    private fun streamLoop(ip: String) {
        var codec: MediaCodec? = null
        try {
            setStatus("연결 중: $ip:47800")
            val socket = Socket()
            socket.tcpNoDelay = true
            socket.connect(InetSocketAddress(ip, 47800), 5000)
            val input = DataInputStream(socket.getInputStream())

            val header = ByteArray(24)
            input.readFully(header)
            val hb = ByteBuffer.wrap(header).order(ByteOrder.LITTLE_ENDIAN)
            val magic = String(header, 0, 4, Charsets.US_ASCII)
            require(magic == "TDSP") { "서버가 아닙니다 (magic=$magic)" }
            hb.position(8)
            val width = hb.int; val height = hb.int; val fps = hb.int
            runOnUiThread { statsView.text = "연결됨 ${width}x${height} @${fps}fps(목표)" }

            val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height).apply {
                setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, width * height)
                try { setInteger("low-latency", 1) } catch (_: Exception) {}
            }
            codec = MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
            codec.configure(format, surfaceView.holder.surface, null, 0)
            codec.start()

            val info = MediaCodec.BufferInfo()
            var frames = 0L; var bytes = 0L
            var lastReport = System.nanoTime()
            var lastFrames = 0L; var lastBytes = 0L
            var firstPtsUs = -1L; var firstWallUs = 0L

            while (running) {
                val fh = ByteArray(13)
                input.readFully(fh)
                val fb = ByteBuffer.wrap(fh).order(ByteOrder.LITTLE_ENDIAN)
                val len = fb.int; val ptsUs = fb.long
                require(len in 1..8_000_000) { "잘못된 프레임 길이: $len" }
                val data = ByteArray(len)
                input.readFully(data)
                bytes += 13L + len
                if (firstPtsUs < 0) { firstPtsUs = ptsUs; firstWallUs = System.nanoTime() / 1000 }

                val inIndex = codec.dequeueInputBuffer(10_000)
                if (inIndex >= 0) {
                    val buf = codec.getInputBuffer(inIndex)!!
                    buf.clear(); buf.put(data)
                    codec.queueInputBuffer(inIndex, 0, len, ptsUs, 0)
                }
                while (true) {
                    val outIndex = codec.dequeueOutputBuffer(info, 0)
                    if (outIndex < 0) break
                    codec.releaseOutputBuffer(outIndex, true)
                    frames++
                }

                val now = System.nanoTime()
                val sec = (now - lastReport) / 1e9
                if (sec >= 1.0) {
                    val fpsMeas = (frames - lastFrames) / sec
                    val mbps = (bytes - lastBytes) * 8 / sec / 1_000_000.0
                    val driftMs = ((now / 1000 - firstWallUs) - (ptsUs - firstPtsUs)) / 1000.0
                    runOnUiThread {
                        statsView.text = "수신 ${"%.1f".format(fpsMeas)}fps · ${"%.1f".format(mbps)}Mbps · 지연 추정 ${"%.0f".format(driftMs)}ms (근사)"
                    }
                    lastReport = now; lastFrames = frames; lastBytes = bytes
                }
            }
            socket.close()
        } catch (e: Exception) {
            setStatus("연결 종료/오류: ${e.message}")
            runOnUiThread {
                connectPanel.visibility = View.VISIBLE
                statsView.visibility = View.GONE
            }
        } finally {
            try { codec?.stop(); codec?.release() } catch (_: Exception) {}
            running = false
        }
    }

    override fun onDestroy() {
        running = false
        super.onDestroy()
    }
}
