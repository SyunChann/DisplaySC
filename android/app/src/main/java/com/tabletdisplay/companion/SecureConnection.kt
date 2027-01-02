package com.tabletdisplay.companion

import android.content.SharedPreferences
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import java.io.DataInputStream
import java.net.*
import java.security.KeyStore
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.X509Certificate
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec
import javax.net.ssl.*

internal data class Pairing(val fingerprint: String, val secret: ByteArray)
internal data class PanelCaps(val width: Int, val height: Int, val hz: Int) {
    fun bytes() = java.nio.ByteBuffer.allocate(12).order(java.nio.ByteOrder.LITTLE_ENDIAN).putInt(width).putInt(height).putInt(hz).array()
}
internal data class AuthConfig(val code: String, val pin: String, val remember: Boolean, var paired: Pairing?, val caps: PanelCaps?)
internal object PairingStore {
    private const val ALIAS = "DisplaySC-pairing-v1"
    private fun key(): SecretKey {
        val store = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (store.getKey(ALIAS, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").run {
            init(KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build())
            generateKey()
        }
    }
    fun load(prefs: SharedPreferences): Pairing? = try {
        val pin = prefs.getString("paired_pin", "") ?: ""
        val raw = Base64.decode(prefs.getString("paired_secret", "") ?: "", Base64.NO_WRAP)
        require(pin.matches(Regex("[A-F0-9]{64}")) && raw.size == 60)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, raw.copyOfRange(0,12)))
        cipher.updateAAD(pin.toByteArray(Charsets.US_ASCII))
        Pairing(pin, cipher.doFinal(raw.copyOfRange(12,raw.size)))
    } catch (_: Exception) { null }
    fun save(prefs: SharedPreferences, pairing: Pairing) {
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, key())
        cipher.updateAAD(pairing.fingerprint.toByteArray(Charsets.US_ASCII))
        val encrypted = cipher.iv + cipher.doFinal(pairing.secret)
        check(prefs.edit().putString("paired_pin", pairing.fingerprint)
            .putString("paired_secret", Base64.encodeToString(encrypted, Base64.NO_WRAP)).commit()) { "페어링 저장 실패" }
    }
    fun clear(prefs: SharedPreferences) { prefs.edit().remove("paired_pin").remove("paired_secret").apply() }
}
internal object SecureConnection {
    private const val TIMING_PROTOCOL = "displaysc-timing-v1"
    fun timingEnabled(tls: SSLSocket): Boolean = android.os.Build.VERSION.SDK_INT >= 29 && tls.applicationProtocol == TIMING_PROTOCOL
    fun hex(bytes: ByteArray): String = bytes.joinToString("") { "%02X".format(it.toInt() and 255) }
    fun open(socket: Socket, address: String, auth: AuthConfig): Pair<SSLSocket, String> {
        val expected = auth.paired?.fingerprint ?: auth.pin
        require(expected.matches(Regex("(?:[A-F0-9]{16}|[A-F0-9]{64})"))) { "PC 인증 지문 확인 필요" }
        return handshake(socket, address, expected)
    }
    // Preview is deliberately unauthenticated and NEVER sends a code or a saved token.
    // The caller must obtain explicit out-of-band confirmation before a second,
    // fully pinned TLS connection sends authentication credentials.
    fun preview(socket: Socket, address: String): String {
        val (tls, actual) = handshake(socket, address, null)
        tls.use {
            try { it.outputStream.write('I'.code); it.outputStream.flush(); it.inputStream.read() } catch (_: java.io.IOException) {}
        }
        return actual
    }
    private fun handshake(socket: Socket, address: String, expected: String?): Pair<SSLSocket, String> {
        var actual = ""
        val manager = object : X509TrustManager {
            override fun getAcceptedIssuers() = emptyArray<X509Certificate>()
            override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                throw java.security.cert.CertificateException("client certificate unsupported")
            }
            override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                val cert = chain?.firstOrNull() ?: throw java.security.cert.CertificateException("인증서 없음")
                cert.checkValidity()
                actual = hex(MessageDigest.getInstance("SHA-256").digest(cert.encoded))
                if (expected != null && !actual.startsWith(expected))
                    throw java.security.cert.CertificateException("PC 인증 지문 불일치. PC 화면의 지문을 확인하세요.")
            }
        }
        val context = SSLContext.getInstance("TLS")
        context.init(null, arrayOf<TrustManager>(manager), SecureRandom())
        val tls = context.socketFactory.createSocket(socket, address, 47800, true) as SSLSocket
        tls.enabledProtocols = tls.supportedProtocols.filter { it == "TLSv1.2" || it == "TLSv1.3" }.toTypedArray()
        try {
            if (expected != null && android.os.Build.VERSION.SDK_INT >= 29) {
                tls.sslParameters = tls.sslParameters.apply { applicationProtocols = arrayOf(TIMING_PROTOCOL) }
            }
            tls.startHandshake(); check(actual.length == 64); return tls to actual
        }
        catch (e: Exception) { try { tls.close() } catch (_: Exception) {}; throw e }
    }
    fun authenticate(tls: SSLSocket, actual: String, auth: AuthConfig): Pairing? {
        val expected = auth.paired?.fingerprint ?: auth.pin
        require(expected.matches(Regex("(?:[A-F0-9]{16}|[A-F0-9]{64})")) && actual.startsWith(expected)) { "확인되지 않은 PC에 인증 정보를 전송할 수 없습니다." }
        val out = tls.outputStream
        val saved = auth.paired
        val mode = if (saved != null) 'R' else if (auth.remember) 'P' else 'T'
        out.write(if (auth.caps != null) mode.lowercaseChar().code else mode.code)
        out.write(saved?.secret ?: auth.code.toByteArray(Charsets.US_ASCII))
        auth.caps?.let { out.write(it.bytes()) }
        out.flush()
        val input = DataInputStream(tls.inputStream)
        if (input.readUnsignedByte() != 1) throw java.io.IOException("등록 또는 연결 코드가 일치하지 않습니다. 기존 등록을 지우고 다시 연결하세요.")
        if (saved == null && auth.remember) {
            val secret = ByteArray(32); input.readFully(secret)
            return Pairing(actual, secret)
        }
        return null
    }
}

internal data class DiscoveredPc(val address: String, val name: String, val fingerprint: String)
internal object PcDiscovery {
    fun find(): List<DiscoveredPc> {
        val nonce = SecureConnection.hex(ByteArray(16).also { SecureRandom().nextBytes(it) })
        val query = "DSC_FIND:$nonce".toByteArray(Charsets.US_ASCII)
        val destinations = mutableSetOf(InetAddress.getByName("255.255.255.255"))
        try {
            java.util.Collections.list(NetworkInterface.getNetworkInterfaces()).filter { it.isUp && !it.isLoopback }
                .flatMap { it.interfaceAddresses }.mapNotNull { it.broadcast }.forEach { destinations.add(it) }
        } catch (_: Exception) {}
        val results = linkedMapOf<String, DiscoveredPc>()
        DatagramSocket().use { socket ->
            socket.broadcast = true
            socket.soTimeout = 250
            for (target in destinations) try { socket.send(DatagramPacket(query, query.size, target, 47801)) } catch (_: Exception) {}
            val deadline = System.nanoTime() + 2_000_000_000L
            while (System.nanoTime() < deadline && results.size < 24) {
                val packet = DatagramPacket(ByteArray(512), 512)
                try { socket.receive(packet) } catch (_: SocketTimeoutException) { continue }
                val fields = String(packet.data, 0, packet.length, Charsets.US_ASCII).split(":")
                if (fields.size != 5 || fields[0] != "DSC_PC" || fields[1] != nonce || fields[2] != "47800" ||
                    !fields[3].matches(Regex("[A-F0-9]{64}")) || packet.address !is Inet4Address) continue
                val name = try { String(Base64.decode(fields[4], Base64.DEFAULT), Charsets.UTF_8).filter { !it.isISOControl() }.take(60) } catch (_: Exception) { continue }
                val address = packet.address.hostAddress ?: continue
                results[address] = DiscoveredPc(address, name.ifBlank { "DisplaySC" }, fields[3])
            }
        }
        return results.values.toList()
    }
}
