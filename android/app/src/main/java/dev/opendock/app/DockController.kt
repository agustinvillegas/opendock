package dev.opendock.app

import android.content.Context
import android.os.Build
import android.os.Handler
import android.os.Looper
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import java.util.UUID
import java.util.concurrent.TimeUnit

@Serializable
data class Envelope(val type: String, val id: String? = null, val payload: JsonObject? = null)

class DockController(private val context: Context, private val callback: Callback) {

    enum class State { UNPAIRED, CONNECTING, WAITING_PC, PROMPT, CONNECTED, RECONNECTING }

    interface Callback {
        fun onState(state: State, detail: String?)
        fun onPairingPrompt(serverName: String)
        fun onHosts(hosts: List<HostDiscovery.Host>)
        fun onWorkspaces(state: SyncState)
        fun onActionResult(result: ActionResultDto)
        fun onTasks(tasks: List<TaskDto>)
        fun onCalendar(events: List<CalendarEventDto>)
    }

    private enum class Mode { NONE, AUTH, PAIRING }

    private val main = Handler(Looper.getMainLooper())
    private val prefs = AppPrefs(context)
    private val json = Json { ignoreUnknownKeys = true }
    private val client = OkHttpClient.Builder()
        .connectTimeout(5, TimeUnit.SECONDS)
        .pingInterval(20, TimeUnit.SECONDS)
        .build()

    private var socket: WebSocket? = null
    private var mode = Mode.NONE
    private var pairingIp: String? = null
    private var pairingPort = AppPrefs.DEFAULT_PORT
    private var pendingRequestId: String? = null
    private var reconnectAttempt = 0
    private var reconnectTask: Runnable? = null
    private var stopped = false

    fun start() {
        stopped = false
        if (prefs.token != null) connectAuth() else callback.onState(State.UNPAIRED, null)
    }

    fun stop() {
        stopped = true
        cancelReconnect()
        mode = Mode.NONE
        val current = socket
        socket = null
        current?.close(1000, "bye")
    }

    fun discover() {
        callback.onState(State.UNPAIRED, "Buscando PCs en la red…")
        HostDiscovery.discover { hosts -> callback.onHosts(hosts) }
    }

    fun pair(host: HostDiscovery.Host) {
        cancelReconnect()
        if (prefs.token != null) prefs.clearPairing()
        pairingIp = host.ip
        pairingPort = host.port
        pendingRequestId = null
        reconnectAttempt = 0
        callback.onState(State.CONNECTING, "Conectando a ${host.name}…")
        openSocket(host.ip, host.port, Mode.PAIRING)
    }

    fun confirmPairing(accept: Boolean) {
        val requestId = pendingRequestId ?: return
        send("pairing_confirm", UUID.randomUUID().toString(), buildJsonObject {
            put("requestId", requestId)
            put("accept", accept)
        })
    }

    private fun requestAll() {
        send("sync_request", UUID.randomUUID().toString(), buildJsonObject { })
        send("tasks_request", UUID.randomUUID().toString(), buildJsonObject { })
        send("calendar_request", UUID.randomUUID().toString(), buildJsonObject { })
    }

    fun executeWidget(widgetId: String) {
        send("execute_action", UUID.randomUUID().toString(), buildJsonObject {
            put("widgetId", widgetId)
        })
    }

    fun setTaskDone(taskId: String, done: Boolean) {
        send("task_set_done", UUID.randomUUID().toString(), buildJsonObject {
            put("taskId", taskId)
            put("done", done)
        })
    }

    fun deleteTask(taskId: String) {
        send("task_delete", UUID.randomUUID().toString(), buildJsonObject {
            put("taskId", taskId)
        })
    }

    fun deleteEvent(eventId: String) {
        send("event_delete", UUID.randomUUID().toString(), buildJsonObject {
            put("eventId", eventId)
        })
    }

    fun unpair() {
        cancelReconnect()
        prefs.clearPairing()
        pendingRequestId = null
        mode = Mode.NONE
        val current = socket
        socket = null
        current?.close(1000, "unpair")
        callback.onState(State.UNPAIRED, null)
    }

    private fun connectAuth() {
        val ip = prefs.hostIp
        if (ip == null || prefs.token == null) {
            callback.onState(State.UNPAIRED, null)
            return
        }
        cancelReconnect()
        openSocket(ip, prefs.hostPort, Mode.AUTH)
    }

    private fun openSocket(ip: String, port: Int, newMode: Mode) {
        val previous = socket
        socket = null
        previous?.close(1000, "switch")
        mode = newMode
        if (newMode == Mode.AUTH) {
            callback.onState(if (reconnectAttempt == 0) State.CONNECTING else State.RECONNECTING, "Intento $reconnectAttempt")
        }
        val request = Request.Builder().url("ws://$ip:$port/ws").build()
        val newSocket = client.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                main.post { if (webSocket === socket) handleOpen() }
            }

            override fun onMessage(webSocket: WebSocket, text: String) {
                main.post { if (webSocket === socket) handleMessage(text) }
            }

            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) {
                webSocket.close(1000, null)
            }

            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
                main.post { if (webSocket === socket) handleDisconnect() }
            }

            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                main.post { if (webSocket === socket) handleDisconnect() }
            }
        })
        socket = newSocket
    }

    private fun handleOpen() {
        when (mode) {
            Mode.AUTH -> send("auth", UUID.randomUUID().toString(), buildJsonObject {
                put("token", prefs.token ?: "")
            })

            Mode.PAIRING -> send("pairing_request", UUID.randomUUID().toString(), buildJsonObject {
                put("installId", prefs.installId)
                put("deviceName", prefs.deviceName)
                put("deviceModel", Build.MODEL ?: "Android")
                put("androidVersion", Build.VERSION.RELEASE ?: "")
                put("appVersion", appVersion())
            })

            Mode.NONE -> Unit
        }
    }

    private fun handleMessage(text: String) {
        val envelope = try {
            json.decodeFromString<Envelope>(text)
        } catch (_: Exception) {
            return
        }
        val payload = envelope.payload
        when (envelope.type) {
            "pairing_pending" -> {
                pendingRequestId = payload?.get("requestId")?.jsonPrimitive?.content
                callback.onState(State.WAITING_PC, "Autorizá esta tablet desde el panel de OpenDock en la PC.")
            }

            "pairing_prompt" -> {
                pendingRequestId = payload?.get("requestId")?.jsonPrimitive?.content
                callback.onState(State.PROMPT, null)
                callback.onPairingPrompt(payload?.get("serverName")?.jsonPrimitive?.content ?: "PC")
            }

            "pairing_accepted" -> {
                val token = payload?.get("token")?.jsonPrimitive?.content ?: return
                val deviceId = payload?.get("deviceId")?.jsonPrimitive?.content ?: ""
                val serverName = payload?.get("serverName")?.jsonPrimitive?.content ?: "PC"
                val ip = pairingIp ?: prefs.hostIp ?: return
                val port = if (pairingIp != null) pairingPort else prefs.hostPort
                prefs.savePairing(ip, port, token, deviceId, serverName)
                pendingRequestId = null
                mode = Mode.AUTH
                reconnectAttempt = 0
                callback.onState(State.CONNECTED, "$ip:$port")
                requestAll()
            }

            "pairing_rejected" -> {
                pendingRequestId = null
                mode = Mode.NONE
                val current = socket
                socket = null
                current?.close(1000, "rejected")
                callback.onState(State.UNPAIRED, "El emparejamiento fue rechazado.")
            }

            "auth_ok" -> {
                mode = Mode.AUTH
                reconnectAttempt = 0
                callback.onState(State.CONNECTED, "${prefs.hostIp}:${prefs.hostPort}")
                requestAll()
            }

            "tasks_state" -> {
                if (payload == null) return
                try {
                    callback.onTasks(json.decodeFromJsonElement(TasksStateDto.serializer(), payload).tasks)
                } catch (_: Exception) {
                }
            }

            "calendar_state" -> {
                if (payload == null) return
                try {
                    callback.onCalendar(json.decodeFromJsonElement(CalendarStateDto.serializer(), payload).events)
                } catch (_: Exception) {
                }
            }

            "sync_state" -> {
                if (payload == null) return
                try {
                    callback.onWorkspaces(json.decodeFromJsonElement(SyncState.serializer(), payload))
                } catch (_: Exception) {
                }
            }

            "action_result" -> {
                if (payload == null) return
                try {
                    callback.onActionResult(json.decodeFromJsonElement(ActionResultDto.serializer(), payload))
                } catch (_: Exception) {
                }
            }

            "auth_error" -> {
                val reason = payload?.get("reason")?.jsonPrimitive?.content
                clearPairingAndReport(
                    if (reason == "revoked") "El emparejamiento fue revocado en la PC."
                    else "El emparejamiento ya no es válido. Emparejá de nuevo."
                )
            }

            "revoked" -> clearPairingAndReport("Esta tablet fue revocada desde la PC.")

            "error" -> {
                if (mode == Mode.PAIRING) {
                    val message = payload?.get("message")?.jsonPrimitive?.content ?: "Error de emparejamiento"
                    mode = Mode.NONE
                    val current = socket
                    socket = null
                    current?.close(1000, "error")
                    callback.onState(State.UNPAIRED, message)
                }
            }

            "pong" -> Unit
        }
    }

    private fun clearPairingAndReport(message: String) {
        cancelReconnect()
        prefs.clearPairing()
        pendingRequestId = null
        mode = Mode.NONE
        val current = socket
        socket = null
        current?.close(1000, "unpaired")
        callback.onState(State.UNPAIRED, message)
    }

    private fun handleDisconnect() {
        if (stopped) return
        if (mode == Mode.AUTH && prefs.token != null) {
            scheduleReconnect()
            return
        }
        val wasPairing = mode == Mode.PAIRING
        mode = Mode.NONE
        socket = null
        pendingRequestId = null
        callback.onState(State.UNPAIRED, if (wasPairing) "No se pudo conectar con la PC." else "Conexión cerrada.")
    }

    private fun scheduleReconnect() {
        cancelReconnect()
        val delay = minOf(30000L, 1000L shl minOf(reconnectAttempt, 5))
        reconnectAttempt++
        callback.onState(State.RECONNECTING, "Reintentando en ${delay / 1000}s… (intento $reconnectAttempt)")
        val task = Runnable {
            reconnectTask = null
            if (!stopped) connectAuth()
        }
        reconnectTask = task
        main.postDelayed(task, delay)
    }

    private fun cancelReconnect() {
        reconnectTask?.let { main.removeCallbacks(it) }
        reconnectTask = null
    }

    private fun send(type: String, id: String?, payload: JsonObject?) {
        val current = socket ?: return
        val encoded = json.encodeToString(Envelope(type, id, payload))
        current.send(encoded)
    }

    private fun appVersion(): String {
        return try {
            context.packageManager.getPackageInfo(context.packageName, 0).versionName ?: "0"
        } catch (_: Exception) {
            "0"
        }
    }
}
