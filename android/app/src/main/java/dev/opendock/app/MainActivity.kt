package dev.opendock.app

import android.app.Activity
import android.app.AlertDialog
import android.os.Bundle
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.viewpager.widget.PagerAdapter
import androidx.viewpager.widget.ViewPager

class MainActivity : Activity(), DockController.Callback {
    private lateinit var controller: DockController
    private lateinit var prefs: AppPrefs
    private lateinit var pairingContainer: View
    private lateinit var dockContainer: View
    private lateinit var statusText: TextView
    private lateinit var detailText: TextView
    private lateinit var unpairedActions: LinearLayout
    private lateinit var manualRow: LinearLayout
    private lateinit var ipInput: EditText
    private lateinit var unpairButton: Button
    private lateinit var dockStatusText: TextView
    private lateinit var pageIndicator: TextView
    private lateinit var dockEmptyText: TextView
    private lateinit var pager: ViewPager
    private lateinit var adapter: WorkspaceAdapter
    private var workspaces: List<WorkspaceDto> = emptyList()
    private var tasks: List<TaskDto> = emptyList()
    private var events: List<CalendarEventDto> = emptyList()
    private var lastState = DockController.State.UNPAIRED
    private var lastDetail: String? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        setContentView(R.layout.activity_main)

        prefs = AppPrefs(applicationContext)
        pairingContainer = findViewById(R.id.pairingContainer)
        dockContainer = findViewById(R.id.dockContainer)
        statusText = findViewById(R.id.statusText)
        detailText = findViewById(R.id.detailText)
        unpairedActions = findViewById(R.id.unpairedActions)
        manualRow = findViewById(R.id.manualRow)
        ipInput = findViewById(R.id.ipInput)
        unpairButton = findViewById(R.id.unpairButton)
        dockStatusText = findViewById(R.id.dockStatusText)
        pageIndicator = findViewById(R.id.pageIndicator)
        dockEmptyText = findViewById(R.id.dockEmptyText)
        pager = findViewById(R.id.workspacePager)

        findViewById<Button>(R.id.discoverButton).setOnClickListener { controller.discover() }
        findViewById<Button>(R.id.manualToggleButton).setOnClickListener {
            manualRow.visibility = if (manualRow.visibility == View.VISIBLE) View.GONE else View.VISIBLE
        }
        findViewById<Button>(R.id.connectButton).setOnClickListener { connectManual() }
        unpairButton.setOnClickListener { confirmUnpair() }
        findViewById<Button>(R.id.dockUnpairButton).setOnClickListener { confirmUnpair() }

        adapter = WorkspaceAdapter()
        pager.adapter = adapter
        pager.addOnPageChangeListener(object : ViewPager.SimpleOnPageChangeListener() {
            override fun onPageSelected(position: Int) {
                updateIndicator()
            }
        })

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

    override fun onWorkspaces(state: SyncState) {
        workspaces = state.workspaces.sortedBy { it.order }
        adapter.notifyDataSetChanged()
        val empty = workspaces.isEmpty()
        dockEmptyText.visibility = if (empty) View.VISIBLE else View.GONE
        pager.visibility = if (empty) View.GONE else View.VISIBLE
        updateIndicator()
    }

    override fun onTasks(tasks: List<TaskDto>) {
        this.tasks = tasks
        adapter.notifyDataSetChanged()
    }

    override fun onCalendar(events: List<CalendarEventDto>) {
        this.events = events
        adapter.notifyDataSetChanged()
    }

    override fun onActionResult(result: ActionResultDto) {
        val text = if (result.status == "success") {
            when {
                !result.output.isNullOrBlank() -> result.output
                !result.message.isNullOrBlank() -> result.message
                else -> getString(R.string.action_done)
            }
        } else {
            val base = result.message?.takeIf { it.isNotBlank() } ?: getString(R.string.action_error)
            if (!result.output.isNullOrBlank()) "$base\n${result.output}" else base
        }
        Toast.makeText(this, text, Toast.LENGTH_LONG).show()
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

    private fun updateIndicator() {
        pageIndicator.text = if (workspaces.isEmpty()) {
            ""
        } else {
            getString(R.string.page_indicator, pager.currentItem + 1, workspaces.size)
        }
    }

    private fun render() {
        val showDock = lastState == DockController.State.CONNECTED
        pairingContainer.visibility = if (showDock) View.GONE else View.VISIBLE
        dockContainer.visibility = if (showDock) View.VISIBLE else View.GONE
        if (showDock) {
            dockStatusText.text = getString(R.string.status_connected, prefs.serverName ?: "PC")
            return
        }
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

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()

    private fun createWidgetView(widget: WidgetDto, context: android.content.Context): View? {
        return when (widget.type) {
            "command_button" -> Button(context).apply {
                text = widget.label()
                textSize = 16f
                isAllCaps = false
                setTextColor(0xFFE6E8EB.toInt())
                setBackgroundResource(R.drawable.button_command)
                minWidth = 0
                minimumWidth = 0
                minHeight = 0
                minimumHeight = 0
                setPadding(dp(10), dp(10), dp(10), dp(10))
                setOnClickListener { controller.executeWidget(widget.id) }
            }

            "tasks" -> TasksWidgetView(
                context,
                widget,
                tasks,
                { id, done -> controller.setTaskDone(id, done) },
                { id -> controller.deleteTask(id) }
            )

            "calendar" -> CalendarWidgetView(context, widget, events, { id -> controller.deleteEvent(id) })

            "timer" -> TimerWidgetView(context, widget)

            else -> null
        }
    }

    private inner class WorkspaceAdapter : PagerAdapter() {
        override fun getCount(): Int = workspaces.size

        override fun isViewFromObject(view: View, obj: Any): Boolean = view === obj

        override fun instantiateItem(container: ViewGroup, position: Int): Any {
            val workspace = workspaces[position]
            val grid = WorkspaceGridView(container.context)
            val pad = dp(4)
            grid.setPadding(pad, pad, pad, pad)
            grid.setGrid(workspace.cols, workspace.rows)
            for (widget in workspace.widgets) {
                val view = createWidgetView(widget, container.context) ?: continue
                grid.addWidget(view, widget.col, widget.row, widget.colSpan, widget.rowSpan)
            }
            container.addView(grid)
            return grid
        }

        override fun destroyItem(container: ViewGroup, position: Int, obj: Any) {
            container.removeView(obj as View)
        }

        override fun getItemPosition(obj: Any): Int = POSITION_NONE
    }
}
