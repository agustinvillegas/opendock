package dev.opendock.app

import android.content.Context
import android.os.Build
import java.util.UUID

class AppPrefs(context: Context) {
    private val prefs = context.getSharedPreferences("opendock", Context.MODE_PRIVATE)

    val installId: String
        get() {
            val existing = prefs.getString("install_id", null)
            if (existing != null) return existing
            val created = UUID.randomUUID().toString()
            prefs.edit().putString("install_id", created).apply()
            return created
        }

    val hostIp: String?
        get() = prefs.getString("host_ip", null)

    val hostPort: Int
        get() = prefs.getInt("host_port", DEFAULT_PORT)

    val token: String?
        get() = prefs.getString("token", null)

    val serverName: String?
        get() = prefs.getString("server_name", null)

    val deviceName: String
        get() = "${Build.MANUFACTURER} ${Build.MODEL}".trim().replaceFirstChar { it.uppercase() }

    fun savePairing(ip: String, port: Int, token: String, deviceId: String, serverName: String) {
        prefs.edit()
            .putString("host_ip", ip)
            .putInt("host_port", port)
            .putString("token", token)
            .putString("device_id", deviceId)
            .putString("server_name", serverName)
            .apply()
    }

    fun clearPairing() {
        prefs.edit()
            .remove("host_ip")
            .remove("host_port")
            .remove("token")
            .remove("device_id")
            .remove("server_name")
            .apply()
    }

    companion object {
        const val DEFAULT_PORT = 5123
    }
}
