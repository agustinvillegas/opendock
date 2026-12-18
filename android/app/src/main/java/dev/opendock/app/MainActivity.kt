package dev.opendock.app

import android.app.Activity
import android.app.AlertDialog
import android.os.Bundle
import android.view.View
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView

class MainActivity : Activity(), DockController.Callback {
    private lateinit var controller: DockController
    private lateinit var prefs: AppPrefs
    private lateinit var statusText: TextView
    private lateinit var detailText: TextView
    private lateinit var unpairedActions: LinearLayout
    private lateinit var manualRow: LinearLayout
    private lateinit var ipInput: EditText
    private lateinit var unpairButton: Button
    private var lastState = DockController.State.UNPAIRED
    private var lastDetail: String? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        setContentView(R.layout.activity_main)

        prefs = AppPrefs(applicationContext)
        statusText = findViewById(R.id.statusText)
        detailText = findViewById(R.id.detailText)
        unpairedActions = findViewById(R.id.unpairedActions)
        manualRow = findViewById(R.id.manualRow)
        ipInput = findViewById(R.id.ipInput)
        unpairButton = findViewById(R.id.unpairButton)

        findViewById<Button>(R.id.discoverButton).setOnClickListener { controller.discover() }
        findViewById<Button>(R.id.manualToggleButton).setOnClickListener {
            manualRow.visibility = if (manualRow.visibility == View.VISIBLE) View.GONE else View.VISIBLE
        }
        findViewById<Button>(R.id.connectButton).setOnClickListener { connectManual() }
        unpairButton.setOnClickListener { confirmUnpair() }

        controller = DockController(applicationContext, this)
        controller.start()
    }

    override fun onDestroy() {
        if (::controller.isInitialized) controller.stop()
        super.onDestroy()
    }

    override fun onState(state: DockController.State, detail: String?) {
        lastState = state
        lastDetail = detail
        render()
    }

    override fun onPairingPrompt(serverName: String) {
        AlertDialog.Builder(this)
            .setTitle(R.string.pairing_title)
            .setMessage(getString(R.string.pairing_message, serverName))
            .setPositiveButton(R.string.accept) { _, _ -> controller.confirmPairing(true) }
            .setNegativeButton(R.string.reject) { _, _ -> controller.confirmPairing(false) }
            .setCancelable(false)
            .show()
    }

    override fun onHosts(hosts: List<HostDiscovery.Host>) {
        if (hosts.isEmpty()) {
            detailText.text = getString(R.string.no_hosts)
            return
        }
        if (hosts.size == 1) {
            controller.pair(hosts[0])
            return
        }
        val labels = hosts.map { "${it.name} (${it.ip}:${it.port})" }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle(R.string.pick_host)
            .setItems(labels) { _, index -> controller.pair(hosts[index]) }
            .setNegativeButton(R.string.cancel, null)
            .show()
    }

    private fun connectManual() {
        val raw = ipInput.text.toString().trim()
        if (raw.isEmpty()) return
        val parts = raw.split(":", limit = 2)
        val ip = parts[0].trim()
        if (ip.isEmpty()) return
        val port = parts.getOrNull(1)?.trim()?.toIntOrNull() ?: AppPrefs.DEFAULT_PORT
        if (port !in 1..65535) return
        manualRow.visibility = View.GONE
        controller.pair(HostDiscovery.Host(name = ip, ip = ip, port = port))
    }

    private fun confirmUnpair() {
        AlertDialog.Builder(this)
            .setTitle(R.string.unpair)
            .setMessage(R.string.unpair_confirm)
            .setPositiveButton(R.string.yes) { _, _ -> controller.unpair() }
            .setNegativeButton(R.string.no, null)
            .show()
    }

    private fun render() {
        val paired = prefs.token != null
        statusText.text = when (lastState) {
            DockController.State.UNPAIRED -> getString(R.string.status_unpaired)
            DockController.State.CONNECTING -> getString(R.string.status_connecting)
            DockController.State.WAITING_PC -> getString(R.string.status_waiting_pc)
            DockController.State.PROMPT -> getString(R.string.status_prompt)
            DockController.State.CONNECTED -> getString(R.string.status_connected, prefs.serverName ?: "PC")
            DockController.State.RECONNECTING -> getString(R.string.status_reconnecting)
        }
        detailText.text = lastDetail ?: ""
        unpairedActions.visibility = if (lastState == DockController.State.UNPAIRED) View.VISIBLE else View.GONE
        if (lastState != DockController.State.UNPAIRED) manualRow.visibility = View.GONE
        unpairButton.visibility = if (paired || lastState != DockController.State.UNPAIRED) View.VISIBLE else View.GONE
    }
}
