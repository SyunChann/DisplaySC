package com.tabletdisplay.companion

import android.app.Activity
import android.content.Intent
import android.content.pm.PackageManager
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.ViewGroup
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import java.net.InetSocketAddress
import java.net.Socket
import kotlin.concurrent.thread

/**
 * TabletDisplay 안드로이드 동반 앱 (MVP).
 *
 * 실제 화면 스트리밍 디코딩은 이 앱이 하지 않는다. 별도로 설치되는
 * Moonlight(com.limelight, GPL-3.0)가 담당하며, 이 앱은
 *  - Moonlight 설치 확인 및 실행 인텐트
 *  - PC(Sunshine) 연결 가능 여부 확인(TCP 47989 접속 시도, 실측)
 *  - 기기 디스플레이 주사율·Wi-Fi 링크 속도 등 실측 통계 표시
 *  - 권장 설정 안내
 * 만 제공한다. 가짜 FPS/지연 수치는 표시하지 않는다.
 */
class MainActivity : Activity() {

    private lateinit var statusText: TextView
    private lateinit var statsText: TextView
    private lateinit var ipInput: EditText
    private val handler = Handler(Looper.getMainLooper())
    private var statsRunning = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 48, 48, 48)
        }

        root.addView(TextView(this).apply {
            text = "TabletDisplay"
            textSize = 28f
        })
        root.addView(TextView(this).apply {
            text = "태블릿 확장 모니터 동반 앱\n스트리밍은 Moonlight 앱이 담당합니다."
            textSize = 16f
            setPadding(0, 8, 0, 24)
        })

        statusText = TextView(this).apply { textSize = 16f }
        root.addView(statusText)

        root.addView(Button(this).apply {
            text = "Moonlight 실행"
            setOnClickListener { launchMoonlight() }
        })
        root.addView(Button(this).apply {
            text = "Moonlight 설치 (Play 스토어)"
            setOnClickListener { openPlayStore() }
        })

        root.addView(TextView(this).apply {
            text = "\nPC IP 주소 (Sunshine 실행 중인 PC)"
            textSize = 16f
        })
        ipInput = EditText(this).apply {
            hint = "예: 192.168.0.10"
            inputType = android.text.InputType.TYPE_CLASS_TEXT
        }
        root.addView(ipInput)
        root.addView(Button(this).apply {
            text = "Sunshine 연결 확인 (TCP 47989)"
            setOnClickListener { checkSunshine() }
        })

        root.addView(TextView(this).apply {
            text = "\n권장 설정 (샤오신 패드 프로 12.7 2025 기준)\n" +
                "· 해상도 2944×1840, FPS 최대 144 (Moonlight 설정에서 선택)\n" +
                "· 코덱 HEVC, 비트레이트 60~80Mbps (Wi-Fi 6 이상 권장)\n" +
                "· USB 사용 시: USB 테더링을 켜고 PC IP로 연결 (adb reverse는 UDP 불가)\n" +
                "· 실제 FPS/지연은 Moonlight의 성능 통계 오버레이로 확인"
            textSize = 15f
        })

        root.addView(TextView(this).apply {
            text = "\n실시간 통계 (실측)"
            textSize = 18f
        })
        statsText = TextView(this).apply { textSize = 16f }
        root.addView(statsText)

        setContentView(ScrollView(this).apply {
            addView(root, ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            ))
        })

        updateMoonlightStatus()
    }

    override fun onResume() {
        super.onResume()
        updateMoonlightStatus()
        statsRunning = true
        handler.post(statsTick)
    }

    override fun onPause() {
        super.onPause()
        statsRunning = false
        handler.removeCallbacks(statsTick)
    }

    private fun isMoonlightInstalled(): Boolean = try {
        packageManager.getPackageInfo(MOONLIGHT_PACKAGE, 0)
        true
    } catch (e: PackageManager.NameNotFoundException) {
        false
    }

    private fun updateMoonlightStatus() {
        statusText.text = if (isMoonlightInstalled()) {
            "Moonlight: 설치됨\n"
        } else {
            "Moonlight: 설치되어 있지 않습니다. 아래 버튼으로 설치하세요.\n"
        }
    }

    private fun launchMoonlight() {
        val intent = packageManager.getLaunchIntentForPackage(MOONLIGHT_PACKAGE)
        if (intent != null) {
            intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            startActivity(intent)
        } else {
            statusText.text = "Moonlight를 찾지 못했습니다. 먼저 설치하세요.\n"
        }
    }

    private fun openPlayStore() {
        val market = Intent(Intent.ACTION_VIEW, Uri.parse("market://details?id=$MOONLIGHT_PACKAGE"))
        try {
            startActivity(market)
        } catch (e: Exception) {
            startActivity(Intent(
                Intent.ACTION_VIEW,
                Uri.parse("https://play.google.com/store/apps/details?id=$MOONLIGHT_PACKAGE")
            ))
        }
    }

    /** Sunshine HTTP 포트(47989)에 실제로 TCP 접속을 시도해 도달 가능 여부를 측정한다. */
    private fun checkSunshine() {
        val ip = ipInput.text.toString().trim()
        if (ip.isEmpty()) {
            statusText.text = "PC IP를 입력하세요.\n"
            return
        }
        statusText.text = "$ip:47989 접속 확인 중…\n"
        thread {
            val started = System.currentTimeMillis()
            val result = try {
                Socket().use { socket ->
                    socket.connect(InetSocketAddress(ip, 47989), 3000)
                }
                val ms = System.currentTimeMillis() - started
                "연결 가능: $ip:47989 응답 (${ms}ms). Moonlight에서 이 PC를 추가하세요."
            } catch (e: Exception) {
                "연결 실패: ${e.message}\n같은 네트워크인지, Sunshine이 실행 중인지, 방화벽을 확인하세요."
            }
            handler.post { statusText.text = result + "\n" }
        }
    }

    private val statsTick = object : Runnable {
        override fun run() {
            if (!statsRunning) return
            statsText.text = buildStats()
            handler.postDelayed(this, 1000)
        }
    }

    private fun buildStats(): String {
        val sb = StringBuilder()

        // 디스플레이 실측 주사율/해상도
        @Suppress("DEPRECATION")
        val display = windowManager.defaultDisplay
        val mode = display.mode
        sb.append("디스플레이: ${mode.physicalWidth}×${mode.physicalHeight} @ ${"%.1f".format(mode.refreshRate)}Hz\n")
        val rates = display.supportedModes.map { it.refreshRate }.distinct().sorted()
        sb.append("지원 주사율: ${rates.joinToString(", ") { "%.0fHz".format(it) }}\n")

        // 네트워크 종류와 Wi-Fi 링크 속도(실측)
        val cm = getSystemService(ConnectivityManager::class.java)
        val caps = cm?.getNetworkCapabilities(cm.activeNetwork)
        val transport = when {
            caps == null -> "연결 없음"
            caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> "Wi-Fi"
            caps.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> "이더넷/USB 테더링"
            caps.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> "모바일 데이터"
            else -> "기타"
        }
        sb.append("네트워크: $transport\n")
        if (caps?.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) == true) {
            val wifi = applicationContext.getSystemService(WifiManager::class.java)
            @Suppress("DEPRECATION")
            val info = wifi?.connectionInfo
            if (info != null) {
                sb.append("Wi-Fi 링크 속도: ${info.linkSpeed} Mbps, 신호: ${info.rssi} dBm\n")
            }
        }
        sb.append("\n스트림 FPS/지연은 Moonlight 성능 오버레이에서 확인하세요.")
        return sb.toString()
    }

    companion object {
        private const val MOONLIGHT_PACKAGE = "com.limelight"
    }
}
