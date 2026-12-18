package dev.opendock.app

import android.os.Handler
import android.os.Looper
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.SocketTimeoutException

object HostDiscovery {
    data class Host(val name: String, val ip: String, val port: Int)

    private const val QUERY = "OPENDOCK_DISCOVER_V1"
    private const val DISCOVERY_PORT = 5124

    fun discover(timeoutMs: Long = 3000, onDone: (List<Host>) -> Unit) {
        Thread {
            val found = LinkedHashMap<String, Host>()
            var socket: DatagramSocket? = null
            try {
                socket = DatagramSocket()
                socket.broadcast = true
                socket.soTimeout = 500
                val message = QUERY.toByteArray(Charsets.UTF_8)
                val targets = listOf(
                    InetAddress.getByName("255.255.255.255"),
                    InetAddress.getByName("127.0.0.1")
                )
                for (target in targets) {
                    try {
                        socket.send(DatagramPacket(message, message.size, target, DISCOVERY_PORT))
                    } catch (_: Exception) {
                    }
                }

                val deadline = System.currentTimeMillis() + timeoutMs
                val buffer = ByteArray(1024)
                while (System.currentTimeMillis() < deadline) {
                    val packet = DatagramPacket(buffer, buffer.size)
                    try {
                        socket.receive(packet)
                    } catch (_: SocketTimeoutException) {
                        continue
                    }
                    val text = String(packet.data, 0, packet.length, Charsets.UTF_8)
                    try {
                        val json = JSONObject(text)
                        if (json.optString("type") != "opendock_host") continue
                        val ip = packet.address.hostAddress ?: continue
                        val port = json.optInt("port", AppPrefs.DEFAULT_PORT)
                        val name = json.optString("name", ip)
                        found["$ip:$port"] = Host(name, ip, port)
                    } catch (_: Exception) {
                    }
                }
            } catch (_: Exception) {
            } finally {
                try {
                    socket?.close()
                } catch (_: Exception) {
                }
            }
            Handler(Looper.getMainLooper()).post { onDone(found.values.toList()) }
        }.start()
    }
}
