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
import java.net.ConnectException
import java.net.SocketTimeoutException
import java.io.EOFException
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
    private lateinit var pin: EditText
    private lateinit var rememberPc: CheckBox
    private lateinit var scanButton: Button
    private lateinit var status: TextView
    private lateinit var versionLabel: TextView
    private lateinit var themeButton: Button
    private lateinit var updateButton: Button
    private var darkMode = true
    private val appVersion by lazy { packageManager.getPackageInfo(packageName, 0).versionName ?: "0.0.0" }
    private lateinit var disconnect: TextView
    private lateinit var statsToggle: TextView
    private var statsExpanded = false
    private var hasVideo = false
    private lateinit var lowLatencyOutput: CheckBox
    private lateinit var autoReconnect: CheckBox
    private var foreground = false
    private var verificationSocket: Socket? = null
    private var verificationDialog: android.app.AlertDialog? = null
    private var retryTask: Runnable? = null
    private var retryCount = 0
    private val maxRetries = 3
    @Volatile private var active: Session? = null
    @Volatile private var surfaceReady = false
    private var videoWidth = 0
    private var videoHeight = 0
    private val prefs by lazy { getSharedPreferences("tabletdisplay", Context.MODE_PRIVATE) }

    private class Session(val socket: Socket = Socket()) {
        @Volatile var stopped = false
        @Volatile var stopReason: String? = null
        @Volatile var authSent = false
        val controlLock = Any()
        @Volatile var explicitStop = false
        @Volatile var tls: javax.net.ssl.SSLSocket? = null
        fun close() { stopped = true; try { socket.close() } catch (_: Exception) {}; try { tls?.close() } catch (_: Exception) {} }
    }
    private data class Packet(val data: ByteArray, val pts: Long, val key: Boolean, val receivedNs: Long)
    private fun dp(n: Int) = (n * resources.displayMetrics.density).toInt()
    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        darkMode = prefs.getBoolean("dark_mode", true)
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
        fun overlayButton(label: String, description: String, click: () -> Unit) = TextView(this).apply {
            text = label; textSize = 18f; gravity = Gravity.CENTER; setTextColor(Color.WHITE)
            contentDescription = description; isClickable = true; isFocusable = true
            background = android.graphics.drawable.GradientDrawable().apply {
                setColor(0x880B1627.toInt()); cornerRadius = dp(18).toFloat()
            }
            visibility = View.GONE; setOnClickListener { click() }
        }
        disconnect = overlayButton("×", "연결 종료") { stop("연결을 종료했습니다.") }
        root.addView(disconnect, FrameLayout.LayoutParams(dp(40), dp(40), Gravity.BOTTOM or Gravity.END).apply {
            setMargins(0,0,dp(8),dp(8))
        })
        statsToggle = overlayButton("≡", "성능 통계 표시 또는 숨기기") {
            statsExpanded = !statsExpanded
            stats.visibility = if (statsExpanded || !hasVideo) View.VISIBLE else View.GONE
        }
        root.addView(statsToggle, FrameLayout.LayoutParams(dp(36), dp(36), Gravity.BOTTOM or Gravity.END).apply {
            setMargins(0,0,dp(54),dp(10))
        })
        ip = EditText(this).apply { hint = "PC IPv4 주소"; setSingleLine(); setText(prefs.getString("pc_ip", "127.0.0.1")); setTextColor(Color.WHITE) }
        code = EditText(this).apply { hint = "연결 코드 6자리 (등록된 PC는 생략)"; inputType = InputType.TYPE_CLASS_NUMBER or InputType.TYPE_NUMBER_VARIATION_PASSWORD; setSingleLine(); setTextColor(Color.WHITE) }
        pin = EditText(this).apply {
            hint = "인증 지문 (선택 입력)"; setSingleLine()
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS
            setText(PairingStore.load(prefs)?.fingerprint?.take(16) ?: "")
        }
        rememberPc = CheckBox(this).apply { text = "이 PC 기억하기 (코드 없이 연결)"; isChecked = true }
        status = TextView(this).apply { setTextColor(Color.LTGRAY) }
        lowLatencyOutput = CheckBox(this).apply { text = "저지연 출력 (밀린 디코딩 화면만 교체)"; setTextColor(Color.WHITE); isChecked = prefs.getBoolean("low_latency_output", true) }
        autoReconnect = CheckBox(this).apply { text = "연결 끊김 시 자동 재연결"; setTextColor(Color.WHITE); isChecked = prefs.getBoolean("auto_reconnect", true) }
        panel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; setPadding(dp(24), dp(16), dp(24), dp(16)); setBackgroundColor(Color.rgb(16,24,39))
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
                addView(TextView(this@MainActivity).apply { text = "DisplaySC"; textSize = 30f; setTextColor(Color.WHITE) }, LinearLayout.LayoutParams(0, -2, 1f))
                themeButton = Button(this@MainActivity).apply { setOnClickListener { darkMode = !darkMode; prefs.edit().putBoolean("dark_mode", darkMode).apply(); applyTheme() } }
                addView(themeButton)
            })
            versionLabel = TextView(this@MainActivity).apply { text = "v$appVersion"; textSize = 12f }
            addView(versionLabel)
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                updateButton = Button(this@MainActivity).apply { text = "업데이트 확인"; setOnClickListener { checkUpdate() } }
                addView(updateButton, LinearLayout.LayoutParams(0, -2, 1f))
                addView(Button(this@MainActivity).apply { text = "다운로드"; setOnClickListener { openRelease() } }, LinearLayout.LayoutParams(0, -2, 1f))
            })
            addView(TextView(this@MainActivity).apply { text = "태블릿 전용 확장 모니터\nUSB: 127.0.0.1  /  Wi-Fi: PC 자동 검색"; setTextColor(Color.LTGRAY) })
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                scanButton = Button(this@MainActivity).apply { text = "PC 자동 검색"; setOnClickListener { scanPc() } }
                addView(scanButton, LinearLayout.LayoutParams(0, -2, 1f))
                addView(Button(this@MainActivity).apply {
                    text = "등록 삭제"; setOnClickListener {
                        PairingStore.clear(prefs); pin.setText(""); code.setText(""); status.text = "저장된 PC 등록을 삭제했습니다."
                    }
                }, LinearLayout.LayoutParams(0, -2, 1f))
            })
            addView(ip)
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                addView(code, LinearLayout.LayoutParams(0, -2, 1f))
                addView(pin, LinearLayout.LayoutParams(0, -2, 1f))
            })
            addView(TextView(this@MainActivity).apply { text = "지문을 비워 두면 PC 지문을 확인하는 창이 열립니다."; textSize = 12f })
            addView(rememberPc); addView(lowLatencyOutput); addView(autoReconnect)
            addView(Button(this@MainActivity).apply { text = "연결"; setOnClickListener { connect() } })
            addView(status)
        }
        val scroll = ScrollView(this).apply { addView(panel, FrameLayout.LayoutParams(-1,-2)); isFillViewport = false }
        root.addView(scroll, FrameLayout.LayoutParams(min(resources.displayMetrics.widthPixels, dp(620)), -2, Gravity.CENTER))
        root.addOnLayoutChangeListener { _, left, top, right, bottom, oldLeft, oldTop, oldRight, oldBottom ->
            if (right-left != oldRight-oldLeft || bottom-top != oldBottom-oldTop) fitVideo()
        }
        setContentView(root)
        applyTheme()
        setSystemBars(true)
        window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_HIDDEN or WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
        root.requestFocus()
    }
    private fun applyTheme() {
        val bg = if (darkMode) Color.rgb(16,24,39) else Color.rgb(239,245,248)
        val fg = if (darkMode) Color.WHITE else Color.rgb(21,47,66)
        val muted = if (darkMode) Color.LTGRAY else Color.rgb(77,98,114)
        val accent = if (darkMode) 0xFF62E6D0.toInt() else 0xFF087D70.toInt()
        panel.setBackgroundColor(bg)
        fun tint(view: View) {
            if (view is TextView) view.setTextColor(fg)
            if (view is EditText) {
                view.setHintTextColor(muted)
                view.backgroundTintList = android.content.res.ColorStateList.valueOf(accent)
            }
            if (view is CheckBox) view.buttonTintList = android.content.res.ColorStateList.valueOf(accent)
            if (view is Button && view !is CheckBox) {
                view.backgroundTintList = android.content.res.ColorStateList.valueOf(if (darkMode) 0xFF304A60.toInt() else 0xFFDCE8EF.toInt())
            }
            if (view is ViewGroup) for (i in 0 until view.childCount) tint(view.getChildAt(i))
        }
        tint(panel); versionLabel.setTextColor(muted); status.setTextColor(muted)
        themeButton.text = if (darkMode) "라이트 모드" else "다크 모드"
    }
    private fun openRelease() {
        try { startActivity(android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse("https://github.com/SyunChann/DisplaySC/releases/latest"))) }
        catch (_: Exception) { status.text = "브라우저를 열 수 없습니다." }
    }
    private fun checkUpdate() {
        updateButton.isEnabled = false
        versionLabel.text = "v$appVersion · 확인 중…"
        thread(name = "DisplaySC-update", isDaemon = true) {
            val message = try {
                val conn = java.net.URL("https://api.github.com/repos/SyunChann/DisplaySC/releases/latest").openConnection() as javax.net.ssl.HttpsURLConnection
                try {
                    conn.connectTimeout = 7000; conn.readTimeout = 7000
                    conn.setRequestProperty("User-Agent", "DisplaySC/$appVersion")
                    conn.setRequestProperty("Accept", "application/vnd.github+json")
                    if (conn.responseCode != 200) throw java.io.IOException("HTTP ${conn.responseCode}")
                    val tag = conn.inputStream.bufferedReader().use { org.json.JSONObject(it.readText()).getString("tag_name") }
                    if (!Regex("v[0-9]+[.][0-9]+[.][0-9]+").matches(tag)) throw java.io.IOException("버전 형식 오류")
                    val latest = tag.drop(1)
                    val a = latest.split(".").map { it.toInt() }
                    val b = appVersion.split(".").map { it.toInt() }
                    val newer = (0..2).firstOrNull { a[it] != b[it] }?.let { a[it] > b[it] } ?: false
                    if (newer) "v$appVersion · 새 버전 $tag 사용 가능" else "v$appVersion · 최신 버전"
                } finally { conn.disconnect() }
            } catch (_: Exception) { "v$appVersion · 확인 실패 (다운로드 페이지 확인)" }
            runOnUiThread { if (!isDestroyed) { versionLabel.text = message; updateButton.isEnabled = true } }
        }
    }
    override fun surfaceCreated(holder: SurfaceHolder) { surfaceReady = true }
    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {}
    override fun surfaceDestroyed(holder: SurfaceHolder) { surfaceReady = false; stop("화면 연결이 종료되었습니다.") }
    @Suppress("DEPRECATION")
    private fun setSystemBars(streaming: Boolean) {
        window.statusBarColor = Color.BLACK
        window.navigationBarColor = Color.BLACK
        if (Build.VERSION.SDK_INT >= 28) window.navigationBarDividerColor = Color.BLACK
        if (Build.VERSION.SDK_INT >= 29) window.isNavigationBarContrastEnforced = false
        if (Build.VERSION.SDK_INT >= 30) {
            window.insetsController?.let { controller ->
                controller.setSystemBarsAppearance(0, WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS or WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS)
                controller.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                if (streaming) controller.hide(WindowInsets.Type.systemBars()) else controller.show(WindowInsets.Type.systemBars())
            }
        } else {
            window.decorView.systemUiVisibility = if (streaming)
                View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
                else 0
        }
    }
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus && ::root.isInitialized) setSystemBars(true)
    }
    private fun hideKeyboard() {
        ip.clearFocus(); code.clearFocus(); pin.clearFocus(); root.requestFocus()
        (getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).hideSoftInputFromWindow(root.windowToken, 0)
        if (Build.VERSION.SDK_INT >= 30) window.insetsController?.hide(WindowInsets.Type.ime())
    }
    private fun fitVideo() {
        if (videoWidth <= 0 || videoHeight <= 0 || root.width <= 0 || root.height <= 0) return
        val scale = min(root.width.toFloat() / videoWidth, root.height.toFloat() / videoHeight)
        val w = (videoWidth * scale).toInt().coerceAtLeast(1)
        val h = (videoHeight * scale).toInt().coerceAtLeast(1)
        val params = surfaceView.layoutParams
        if (params.width != w || params.height != h)
            surfaceView.layoutParams = FrameLayout.LayoutParams(w, h, Gravity.CENTER)
    }
    private fun scanPc() {
        if (active != null || retryTask != null || verificationSocket != null || verificationDialog != null) return
        scanButton.isEnabled = false; status.text = "같은 LAN의 DisplaySC PC를 검색 중…"
        thread(name = "DisplaySC-discovery", isDaemon = true) {
            val pcs = try { PcDiscovery.find() } catch (_: Exception) { emptyList() }
            runOnUiThread {
                if (isDestroyed || !foreground) { if (!isDestroyed) scanButton.isEnabled = true; return@runOnUiThread }
                scanButton.isEnabled = true
                if (active != null || retryTask != null || verificationSocket != null || verificationDialog != null) return@runOnUiThread
                if (pcs.isEmpty()) {
                    status.text = "PC를 찾지 못했습니다. 서버와 UDP 47801 방화벽을 확인하거나 IP를 직접 입력하세요."
                    return@runOnUiThread
                }
                val saved = PairingStore.load(prefs)
                val labels = pcs.map { "${it.name} · ${it.address}" + if (it.fingerprint == saved?.fingerprint) " (등록됨)" else "" }.toTypedArray()
                android.app.AlertDialog.Builder(this).setTitle("연결할 PC 선택").setItems(labels) { _, index ->
                    val pc = pcs[index]; ip.setText(pc.address); code.setText("")
                    pin.setText(if (pc.fingerprint == saved?.fingerprint) saved?.fingerprint?.take(16) ?: "" else "")
                    status.text = if (pc.fingerprint == saved?.fingerprint) "등록된 PC입니다. 연결을 누르세요." else "PC 화면의 연결 코드만 입력하고 연결을 누르세요."
                }.setNegativeButton("취소", null).show()
            }
        }
    }
    @Suppress("DEPRECATION")
    private fun panelCaps(): PanelCaps? = try {
        val display = windowManager.defaultDisplay
        val modes = display.supportedModes
        val native = modes.maxByOrNull { it.physicalWidth.toLong() * it.physicalHeight } ?: display.mode
        val width = maxOf(native.physicalWidth, native.physicalHeight)
        val height = minOf(native.physicalWidth, native.physicalHeight)
        val maxHz = modes.filter { maxOf(it.physicalWidth,it.physicalHeight) == width && minOf(it.physicalWidth,it.physicalHeight) == height }
            .maxOfOrNull { it.refreshRate } ?: native.refreshRate
        // Round nominal 119.88/143.98 Hz rather than truncating to 119/143.
        val hz = kotlin.math.round(maxHz).toInt()
        if (width in 800..8192 && height in 600..8192 && hz in 30..240) PanelCaps(width,height,hz) else null
    } catch (_: Exception) { null }
    private fun connect() {
        if (active != null || retryTask != null || verificationSocket != null || verificationDialog != null) return
        if (!surfaceReady || !surfaceView.holder.surface.isValid) { status.text = "화면 준비 중입니다. 잠시 후 다시 연결하세요."; return }
        val address = ip.text.toString().trim(); val token = code.text.toString().trim()
        val fingerprint = pin.text.toString().trim().uppercase(java.util.Locale.ROOT).replace(" ", "").replace("-", "")
        val saved = PairingStore.load(prefs)
        val paired = if (token.isEmpty() && saved != null && fingerprint == saved.fingerprint.take(16)) saved else null
        if (address.split('.').let { it.size != 4 || it.any { x -> x.toIntOrNull()?.let { n -> n !in 0..255 } ?: true } } ||
            (fingerprint.isNotEmpty() && !fingerprint.matches(Regex("[A-F0-9]{16}"))) || (paired == null && !Regex("[0-9]{6}").matches(token))) {
            status.text = "IPv4 주소와 첫 연결 코드 6자리를 입력하세요. 지문은 비워 두어도 됩니다."; return
        }
        val remember = rememberPc.isChecked
        val caps = panelCaps()
        val lowLatency = lowLatencyOutput.isChecked
        val retry = autoReconnect.isChecked
        if (paired == null && fingerprint.isEmpty()) {
            verifyPc(address, token, remember, caps, lowLatency, retry)
        } else {
            val expected = if (saved != null && fingerprint == saved.fingerprint.take(16)) saved.fingerprint else fingerprint
            beginConnection(address, AuthConfig(token, expected, remember, paired, caps), lowLatency, retry)
        }
    }
    private fun beginConnection(address: String, auth: AuthConfig, lowLatency: Boolean, retry: Boolean) {
        if (!foreground || isDestroyed || active != null || retryTask != null || !surfaceReady || !surfaceView.holder.surface.isValid) return
        prefs.edit().putString("pc_ip", address).putBoolean("low_latency_output", lowLatency).putBoolean("auto_reconnect", retry).apply()
        retryCount = 0
        startSession(address, auth, lowLatency, retry)
    }
    private fun cancelVerification() {
        val socket = verificationSocket
        verificationSocket = null
        try { socket?.close() } catch (_: Exception) {}
        verificationDialog?.dismiss()
        verificationDialog = null
    }
    private fun verifyPc(address: String, token: String, remember: Boolean, caps: PanelCaps?, lowLatency: Boolean, retry: Boolean) {
        hideKeyboard()
        val socket = Socket()
        verificationSocket = socket
        status.text = "PC 인증 지문을 확인 중… (연결 코드는 아직 전송하지 않음)"
        thread(name = "DisplaySC-verification", isDaemon = true) {
            val result = runCatching {
                socket.use {
                    it.soTimeout = 5000
                    it.connect(InetSocketAddress(address, 47800), 5000)
                    SecureConnection.preview(it, address)
                }
            }
            runOnUiThread {
                if (verificationSocket !== socket) return@runOnUiThread
                verificationSocket = null
                if (isDestroyed || !foreground) return@runOnUiThread
                val actual = result.getOrElse {
                    status.text = "PC 지문 확인 실패: " + (it.message ?: "연결 오류") + "\nPC 서버와 연결 주소를 확인하세요."
                    return@runOnUiThread
                }
                val shown = actual.take(16).chunked(4).joinToString("  ")
                val dialog = android.app.AlertDialog.Builder(this)
                    .setTitle("PC 인증 지문 확인")
                    .setMessage("PC 관리 프로그램의 인증 지문 16자리를 모두 비교하세요.\n\n$shown\n\n주소: $address\n\n공백은 무시해도 됩니다. 실제 PC 화면과 일치할 때만 승인하세요.")
                    .setNegativeButton("취소") { _, _ -> status.text = "PC 인증을 취소했습니다." }
                    .setPositiveButton("일치함 · 연결") { _, _ ->
                        // Pin the entire observed TLS certificate, not a discovery response.
                        beginConnection(address, AuthConfig(token, actual, remember, null, caps), lowLatency, retry)
                    }.create()
                verificationDialog = dialog
                dialog.setOnDismissListener {
                    if (verificationDialog === dialog) verificationDialog = null
                    if (active == null && foreground) status.text = "PC 인증 확인이 종료되었습니다. 다시 연결할 수 있습니다."
                }
                dialog.show()
            }
        }
    }
    private fun startSession(address: String, auth: AuthConfig, lowLatency: Boolean, retry: Boolean) {
        val session = Session(); active = session
        hideKeyboard()
        videoCover.visibility = View.VISIBLE
        statsExpanded = false; hasVideo = false
        panel.visibility = View.GONE; stats.visibility = View.VISIBLE; stats.text = "연결 중…"; disconnect.visibility = View.VISIBLE
        statsToggle.visibility = View.VISIBLE
        setSystemBars(true)
        thread(name = "DisplaySC-decoder") { stream(session, address, auth, lowLatency, retry) }
    }
    private fun stop(message: String) {
        retryTask?.let {
            root.removeCallbacks(it); retryTask = null; retryCount = 0
            if (!isDestroyed) restore(message)
        }
        val session = active ?: return
        // Explicit stop must win even if the network worker already closed its socket.
        if (session.stopReason != null) return
        session.stopReason = message
        session.explicitStop = true
        videoCover.visibility = View.VISIBLE
        stats.text = message
        if (session.authSent && !session.stopped) {
            // Optional v2 control byte. Send off the UI thread; bound cleanup even on a broken link.
            thread(name = "DisplaySC-stop", isDaemon = true) {
                try {
                    val output = session.tls?.outputStream ?: throw java.io.IOException("TLS 종료됨")
                    synchronized(session.controlLock) { output.write('D'.code); output.flush() }
                    Thread.sleep(100)
                } catch (_: Exception) {} finally { session.close() }
            }
            Handler(android.os.Looper.getMainLooper()).postDelayed({ session.close() }, 500)
        } else session.close()
        // Wait for worker finalization before allowing another decoder on the same Surface.
    }
    private fun scheduleRetry(address: String, auth: AuthConfig, lowLatency: Boolean, retry: Boolean, message: String) {
        val attempt = ++retryCount
        android.util.Log.i("DisplaySC", "자동 재연결 $attempt/$maxRetries: $message")
        val delay = 2000L * (1L shl (attempt - 1))
        videoCover.visibility = View.VISIBLE
        hasVideo = false; statsExpanded = false
        panel.visibility = View.GONE; stats.visibility = View.VISIBLE
        stats.text = "$message\n자동 재연결 $attempt/$maxRetries · ${delay / 1000}초 후"
        disconnect.visibility = View.VISIBLE; statsToggle.visibility = View.GONE
        val task = Runnable {
            retryTask = null
            if (!foreground || isDestroyed || !surfaceReady || !surfaceView.holder.surface.isValid) {
                retryCount = 0
                if (!isDestroyed) restore("화면 준비가 되지 않아 재연결을 종료했습니다.")
            } else startSession(address, auth, lowLatency, retry)
        }
        retryTask = task
        root.postDelayed(task, delay)
    }
    @Suppress("DEPRECATION")
    private fun restore(message: String) {
        videoCover.visibility = View.VISIBLE
        hideKeyboard()
        hasVideo = false; statsExpanded = false
        panel.visibility = View.VISIBLE; status.text = message; stats.visibility = View.GONE; disconnect.visibility = View.GONE
        statsToggle.visibility = View.GONE
        setSystemBars(true)
        videoWidth = 0; videoHeight = 0
        surfaceView.layoutParams = FrameLayout.LayoutParams(-1, -1, Gravity.CENTER)
        window.attributes = window.attributes.apply { preferredDisplayModeId = 0 }
        if (Build.VERSION.SDK_INT >= 30 && surfaceView.holder.surface.isValid)
            try { surfaceView.holder.surface.setFrameRate(0f, Surface.FRAME_RATE_COMPATIBILITY_DEFAULT) } catch (_: Exception) {}
    }
    private fun firstVideoShown() {
        videoCover.visibility = View.GONE
        if (!hasVideo) {
            hasVideo = true
            stats.visibility = if (statsExpanded) View.VISIBLE else View.GONE
        }
    }
    @Suppress("DEPRECATION")
    private fun setMode(width: Int, height: Int, fps: Int) {
        val d = windowManager.defaultDisplay
        val current = d.mode
        val best = d.supportedModes.filter { it.physicalWidth == current.physicalWidth && it.physicalHeight == current.physicalHeight }.minByOrNull { abs(it.refreshRate - fps) }
        if (best != null) window.attributes = window.attributes.apply { preferredDisplayModeId = best.modeId }
        if (Build.VERSION.SDK_INT >= 30) try { surfaceView.holder.surface.setFrameRate(fps.toFloat(), Surface.FRAME_RATE_COMPATIBILITY_DEFAULT) } catch (_: Exception) {}
        videoWidth = width; videoHeight = height
        fitVideo()
    }
    private fun stream(s: Session, address: String, auth: AuthConfig, lowLatency: Boolean, retry: Boolean) {
        var codec: MediaCodec? = null
        var failure = "연결이 종료되었습니다."
        var stage = "PC 접속"
        var authenticated = false
        var playbackStartedNs = 0L
        var reader: Thread? = null
        var renderThread: HandlerThread? = null
        var clockThread: Thread? = null
        val queue = ArrayBlockingQueue<Packet>(4)
        val received = AtomicLong(); val bytes = AtomicLong()
        val readerError = java.util.concurrent.atomic.AtomicReference<String?>(null)
        try {
            if (lowLatency) try { android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_DISPLAY) } catch (_: Exception) {}
            s.socket.tcpNoDelay = true
            s.socket.keepAlive = true
            s.socket.connect(InetSocketAddress(address, 47800), 5000)
            stage = "인증 및 가상 모니터 준비"
            runOnUiThread { if (active === s && !s.stopped && s.stopReason == null) stats.text = "PC 접속 완료 · 가상 모니터 준비 중…" }
            s.socket.soTimeout = 8000
            val (tls, actualPin) = SecureConnection.open(s.socket, address, auth)
            s.tls = tls
            SecureConnection.authenticate(tls, actualPin, auth)?.let { paired ->
                auth.paired = paired
                try { PairingStore.save(prefs, paired) } catch (_: Exception) {
                    android.util.Log.w("DisplaySC", "신뢰 PC 저장 실패; 현재 세션만 사용")
                }
                runOnUiThread { if (active === s && !isDestroyed) { code.setText(""); pin.setText(paired.fingerprint.take(16)) } }
            }
            s.authSent = true
            tls.soTimeout = 45000
            val input = DataInputStream(tls.inputStream)
            val header = ByteArray(24); input.readFully(header)
            val h = ByteBuffer.wrap(header).order(ByteOrder.LITTLE_ENDIAN)
            require(String(header, 0, 4, Charsets.US_ASCII) == "TDSP") { "잘못된 서버" }
            val timingEnabled = SecureConnection.timingEnabled(tls)
            h.position(4); require(h.short.toInt() == (if (timingEnabled) 3 else 2) && h.short.toInt() == 1) { "서버/앱 버전 불일치" }
            val width = h.int; val height = h.int; val fps = h.int; val bitrate = h.int
            require(width in 2..3840 && height in 2..2160 && width % 2 == 0 && height % 2 == 0 && fps in 1..144 && bitrate in 1_000_000..200_000_000)
            val clock = if (timingEnabled) ClockSync(input.run { val origin = ByteArray(8); readFully(origin); ByteBuffer.wrap(origin).order(ByteOrder.LITTLE_ENDIAN).long }) else null
            authenticated = true
            tls.soTimeout = 0
            stage = "첫 영상 수신"
            runOnUiThread { if (active === s && !s.stopped && s.stopReason == null) setMode(width, height, fps) }
            if (clock != null) clockThread = thread(name = "DisplaySC-clock", isDaemon = true) {
                try {
                    var initial = 0
                    while (!s.stopped && !s.explicitStop) {
                        synchronized(s.controlLock) {
                            if (!s.stopped && !s.explicitStop) {
                                val request = clock.request()
                                tls.outputStream.write(request); tls.outputStream.flush()
                            }
                        }
                        Thread.sleep(if (initial++ < 4) 1000L else 5000L)
                    }
                } catch (_: Exception) { /* existing video/control path detects disconnects */ }
            }
            reader = thread(name = "DisplaySC-network") {
                try {
                    val frameHeader = ByteArray(13)
                    while (!s.stopped) {
                        input.readFully(frameHeader)
                        val f = ByteBuffer.wrap(frameHeader).order(ByteOrder.LITTLE_ENDIAN)
                        val length = f.int; val pts = f.long; val flags = f.get().toInt() and 255
                        if (clock != null && length == 0 && flags == 2) {
                            val reply = ByteArray(24); input.readFully(reply)
                            clock.accept(reply, System.nanoTime() / 1000)
                            continue
                        }
                        val key = flags != 0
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
            stage = "영상 디코더 초기화"
            val decoder = MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
            codec = decoder
            // Only decoded outputs are eligible for replacement; compressed H.264 is never discarded.
            data class InputTiming(val arrival: Long, val submitted: Long)
            data class SurfaceTiming(val arrival: Long, val submitted: Long)
            val receivedAt = LinkedHashMap<Long, InputTiming>()
            val waitingForSurface = ConcurrentHashMap<Long, SurfaceTiming>()
            val surfaceFrames = AtomicLong()
            val firstRender = java.util.concurrent.atomic.AtomicBoolean(false)
            val surfaceLock = Any()
            var surfaceSamples = 0L
            var surfaceNs = 0L
            var surfaceSubmitNs = 0L
            var surfaceMaxNs = 0L
            var endToEndUs = 0L; var endToEndSamples = 0L; var endToEndMaxUs = 0L
            val callbackThread = HandlerThread("DisplaySC-render-stats", if (lowLatency) android.os.Process.THREAD_PRIORITY_DISPLAY else android.os.Process.THREAD_PRIORITY_DEFAULT).apply { start() }
            renderThread = callbackThread
            decoder.configure(format, surfaceView.holder.surface, null, 0)
            decoder.setOnFrameRenderedListener({ _, pts, nanoTime ->
                surfaceFrames.incrementAndGet()
                if (firstRender.compareAndSet(false, true)) runOnUiThread {
                    if (active === s && !s.stopped && s.stopReason == null) firstVideoShown()
                }
                val timing = waitingForSurface.remove(pts)
                if (timing != null && nanoTime >= timing.submitted && timing.submitted >= timing.arrival) {
                    synchronized(surfaceLock) {
                        val total = nanoTime - timing.arrival
                        surfaceNs += total
                        surfaceSubmitNs += nanoTime - timing.submitted
                        surfaceMaxNs = maxOf(surfaceMaxNs, total)
                        surfaceSamples++
                        clock?.estimate(pts, nanoTime / 1000)?.let { age ->
                            endToEndUs += age; endToEndSamples++; endToEndMaxUs = maxOf(endToEndMaxUs, age)
                        }
                    }
                }
            }, Handler(callbackThread.looper))
            decoder.start()
            stage = "영상 재생"
            playbackStartedNs = System.nanoTime()
            val decoderName = decoder.name
            val info = MediaCodec.BufferInfo()
            var pending: Packet? = first
            var decoded = 0L; var presented = 0L; var dropped = 0L
            var lastDecoded = 0L; var lastPresented = 0L; var lastSurface = 0L; var lastDropped = 0L
            var lastReceived = 0L; var lastBytes = 0L; var last = System.nanoTime()
            var inputNs = 0L; var inputSamples = 0L; var outputNs = 0L; var outputSamples = 0L
            var lastSurfaceNs = 0L; var lastSurfaceSamples = 0L; var lastSurfaceSubmitNs = 0L
            var peakQueue = 0
            var captureReceiveUs = 0L; var captureReceiveSamples = 0L
            fun present(index: Int, pts: Long, arrival: Long?) {
                if (arrival != null) waitingForSurface[pts] = SurfaceTiming(arrival, System.nanoTime())
                // Use the tablet's monotonic clock, not the sender-relative PTS, for SurfaceView VSYNC.
                if (lowLatency) decoder.releaseOutputBuffer(index, System.nanoTime())
                else decoder.releaseOutputBuffer(index, true)
                presented++
                // Some codecs batch or omit frame callbacks. Uncover after a successful first submission
                // with a short grace period if no callback has arrived; never uncover an ended session.
                if (presented == 1L) root.postDelayed({
                    if (active === s && !s.stopped && s.stopReason == null) firstVideoShown()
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
                    val timing = receivedAt.remove(pts)
                    val arrival = timing?.arrival
                    decoded++
                    if (timing != null) {
                        outputNs += (System.nanoTime() - timing.submitted).coerceAtLeast(0)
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
                        val submitted = System.nanoTime()
                        receivedAt[packet.pts] = InputTiming(packet.receivedNs, submitted)
                        inputNs += (submitted - packet.receivedNs).coerceAtLeast(0)
                        inputSamples++
                        clock?.estimate(packet.pts, packet.receivedNs / 1000)?.let { age -> captureReceiveUs += age; captureReceiveSamples++ }
                        decoder.queueInputBuffer(index, 0, packet.data.size, packet.pts, 0)
                        pending = null
                    }
                }
                drain()
                val now = System.nanoTime(); val sec = (now - last) / 1e9
                if (sec >= 1.0) {
                    val r = received.get(); val b = bytes.get()
                    val sr = surfaceFrames.get()
                    val snapshot = synchronized(surfaceLock) {
                        val sample = longArrayOf(surfaceSamples, surfaceNs, surfaceSubmitNs, surfaceMaxNs, endToEndUs, endToEndSamples, endToEndMaxUs)
                        surfaceMaxNs = 0L; endToEndUs = 0L; endToEndSamples = 0L; endToEndMaxUs = 0L
                        sample
                    }
                    val ss = snapshot[0]; val sn = snapshot[1]; val submitTotal = snapshot[2]; val maxTotal = snapshot[3]
                    val capReceive = if (captureReceiveSamples > 0) "%.1fms".format(captureReceiveUs / 1000.0 / captureReceiveSamples) else "--"
                    val endToEnd = if (snapshot[5] > 0) "%.1f / %.1fms".format(snapshot[4] / 1000.0 / snapshot[5], snapshot[6] / 1000.0) else "--"
                    val timingLine = if (clock == null) "종단 간 계측 미지원 (PC/앱 업데이트 필요)" else
                        "캡처→수신 ~%s | 캡처→Surface ~%s\n동기화 RTT %s (추정, 평균/최대)".format(capReceive, endToEnd, clock.status())
                    val localSurface = if (ss > lastSurfaceSamples) "%.1fms".format((sn-lastSurfaceNs)/1e6/(ss-lastSurfaceSamples)) else "--"
                    val submitDelay = if (ss > lastSurfaceSamples) "%.1fms".format((submitTotal-lastSurfaceSubmitNs)/1e6/(ss-lastSurfaceSamples)) else "--"
                    val maxDelay = if (ss > lastSurfaceSamples) "%.1fms".format(maxTotal/1e6) else "--"
                    val inputDelay = if (inputSamples > 0) "%.1fms".format(inputNs/1e6/inputSamples) else "--"
                    val outputDelay = if (outputSamples > 0) "%.1fms".format(outputNs/1e6/outputSamples) else "--"
                    val line = "%dx%d @%d 목표 | 수신 %.1f / 디코드 %.1f / 제출 %.1f FPS\nSurface 콜백 %.1f FPS | %.1f Mbps | 대기 최대 %d | 출력 교체 %d\n수신→입력 %s / 입력→출력 %s / 제출→Surface %s\n수신→Surface 평균 %s / 최대 %s".format(width, height, fps, (r-lastReceived)/sec, (decoded-lastDecoded)/sec, (presented-lastPresented)/sec, (sr-lastSurface)/sec, (b-lastBytes)*8/sec/1e6, peakQueue, dropped-lastDropped, inputDelay, outputDelay, submitDelay, localSurface, maxDelay)
                    runOnUiThread {
                        if (active === s && !s.stopped && s.stopReason == null) {
                            @Suppress("DEPRECATION")
                            val hz = windowManager.defaultDisplay.refreshRate
                            stats.text = line + "\n" + timingLine + "\n패널 %.1fHz | %s".format(hz, decoderName)
                        }
                    }
                    // Bound metrics only; never evict actual queued frames.
                    receivedAt.entries.removeAll { now - it.value.arrival > 5_000_000_000L }
                    waitingForSurface.entries.removeIf { now - it.value.arrival > 5_000_000_000L }
                    last = now; lastReceived = r; lastBytes = b; lastDecoded = decoded; lastPresented = presented
                    lastSurface = sr; lastDropped = dropped; lastSurfaceNs = sn; lastSurfaceSamples = ss; lastSurfaceSubmitNs = submitTotal
                    inputNs = 0; inputSamples = 0; outputNs = 0; outputSamples = 0; peakQueue = 0
                    captureReceiveUs = 0; captureReceiveSamples = 0
                }
            }
            failure = readerError.get() ?: failure
        } catch (e: Exception) {
            failure = s.stopReason ?: readerError.get() ?: when {
                stage == "PC 접속" && (e is ConnectException || e is SocketTimeoutException) ->
                    if (address == "127.0.0.1") "USB 접속 실패: PC에서 USB 모드로 서버를 시작하고 ADB reverse 상태를 확인하세요."
                    else "Wi-Fi 접속 실패: PC의 서버 대기 상태, 주소, 같은 LAN/방화벽을 확인하세요."
                stage == "인증 및 가상 모니터 준비" && e is EOFException ->
                    "서버가 연결을 닫았습니다. PC의 연결 코드와 실행 로그를 확인하세요."
                else -> "${stage} 실패: ${e.message ?: e.javaClass.simpleName}"
            }
        }
        finally {
            s.close()
            clockThread?.interrupt()
            try { clockThread?.join(500) } catch (_: Exception) {}
            reader?.interrupt()
            try { reader?.join(500) } catch (_: Exception) {}
            try { codec?.stop() } catch (_: Exception) {}
            try { codec?.release() } catch (_: Exception) {}
            renderThread?.quitSafely()
            try { renderThread?.join(500) } catch (_: Exception) {}
            android.util.Log.i("DisplaySC", "세션 종료: ${s.stopReason ?: failure}")
            val stablePlayback = playbackStartedNs != 0L && System.nanoTime() - playbackStartedNs >= 30_000_000_000L
            runOnUiThread {
                if (active === s) {
                    active = null
                    if (!isDestroyed) {
                        val manual = s.stopReason
                        if (stablePlayback) retryCount = 0
                        // Retry only a previously authenticated connection, or an in-progress retry.
                        // Initial wrong pairing codes/addresses do not enter an automatic retry loop.
                        if (manual == null && retry && (authenticated || retryCount > 0) &&
                            foreground && surfaceReady && retryCount < maxRetries) {
                            scheduleRetry(address, auth, lowLatency, retry, failure)
                        } else {
                            val exhausted = retryCount >= maxRetries
                            retryCount = 0
                            restore(manual ?: if (exhausted) "$failure\n자동 재연결 횟수를 초과했습니다." else failure)
                        }
                    }
                }
            }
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
    override fun onResume() { super.onResume(); foreground = true }
    override fun onPause() { foreground = false; cancelVerification(); stop("앱이 백그라운드로 전환되었습니다."); super.onPause() }
    override fun onDestroy() {
        foreground = false
        retryTask?.let { root.removeCallbacks(it) }; retryTask = null
        active?.let { if (it.stopReason == null) { it.stopReason = "앱 종료"; it.close() } }
        super.onDestroy()
    }
    @Deprecated("Deprecated in Java") override fun onBackPressed() { if (active != null || retryTask != null) stop("연결 종료") else super.onBackPressed() }
}
