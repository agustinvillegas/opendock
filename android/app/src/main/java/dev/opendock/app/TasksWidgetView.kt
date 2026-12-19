package dev.opendock.app

import android.app.AlertDialog
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Paint
import android.view.Gravity
import android.widget.CheckBox
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class TasksWidgetView(
    context: Context,
    widget: WidgetDto,
    tasks: List<TaskDto>,
    private val onSetDone: (String, Boolean) -> Unit,
    private val onDelete: (String) -> Unit
) : LinearLayout(context) {

    init {
        orientation = VERTICAL
        setBackgroundResource(R.drawable.panel_widget)
        setPadding(dp(12), dp(10), dp(12), dp(10))

        val filter = widget.taskFilter()
        val category = widget.taskCategory()
        val visible = tasks.filter { task ->
            (filter != "pending" || !task.done) &&
                (category.isNullOrBlank() || category.equals(task.category, ignoreCase = true))
        }

        addView(TextView(context).apply {
            text = widget.title("Tareas")
            textSize = 12f
            setTextColor(0xFF9AA3AD.toInt())
            maxLines = 1
        })

        if (visible.isEmpty()) {
            addView(TextView(context).apply {
                text = if (tasks.isEmpty()) "No hay tareas" else "Sin tareas"
                textSize = 14f
                setTextColor(0xFF6B7280.toInt())
                gravity = Gravity.CENTER
                layoutParams = LayoutParams(LayoutParams.MATCH_PARENT, 0, 1f)
            })
        } else {
            val list = LinearLayout(context).apply { orientation = VERTICAL }
            val scroll = ScrollView(context).apply {
                isFillViewport = true
                layoutParams = LayoutParams(LayoutParams.MATCH_PARENT, 0, 1f)
            }
            scroll.addView(list, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT))
            addView(scroll)
            for (task in visible) {
                list.addView(buildRow(task))
            }
        }
    }

    private fun buildRow(task: TaskDto): LinearLayout {
        val row = LinearLayout(context).apply {
            orientation = HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT).apply {
                topMargin = dp(2)
                bottomMargin = dp(2)
            }
        }

        row.addView(CheckBox(context).apply {
            isChecked = task.done
            buttonTintList = ColorStateList(
                arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()),
                intArrayOf(0xFF6EE7A8.toInt(), 0xFF9AA3AD.toInt())
            )
            setOnCheckedChangeListener { _, checked -> onSetDone(task.id, checked) }
        })

        val texts = LinearLayout(context).apply {
            orientation = VERTICAL
            layoutParams = LayoutParams(0, LayoutParams.WRAP_CONTENT, 1f)
        }
        texts.addView(TextView(context).apply {
            text = task.title
            textSize = 14f
            setTextColor(if (task.done) 0xFF8B95A1.toInt() else 0xFFE6E8EB.toInt())
            maxLines = 2
            if (task.done) {
                paintFlags = paintFlags or Paint.STRIKE_THRU_TEXT_FLAG
            }
        })
        val meta = buildMeta(task)
        if (meta.isNotEmpty()) {
            texts.addView(TextView(context).apply {
                text = meta
                textSize = 11f
                setTextColor(0xFF9AA3AD.toInt())
                maxLines = 1
            })
        }
        row.addView(texts)

        row.addView(TextView(context).apply {
            text = "×"
            textSize = 20f
            setTextColor(0xFF9AA3AD.toInt())
            gravity = Gravity.CENTER
            setPadding(dp(10), dp(2), dp(4), dp(2))
            contentDescription = "Eliminar tarea"
            setOnClickListener { confirmDelete(task) }
        })
        return row
    }

    private fun buildMeta(task: TaskDto): String {
        val parts = ArrayList<String>()
        val today = SimpleDateFormat("yyyy-MM-dd", Locale.US).format(Date())
        task.dueDate?.takeIf { it.isNotBlank() }?.let { due ->
            parts.add(if (due < today && !task.done) "Vencida ($due)" else "Vence $due")
        }
        when (task.priority) {
            "high" -> parts.add("Prioridad alta")
            "low" -> parts.add("Prioridad baja")
        }
        task.category?.takeIf { it.isNotBlank() }?.let { parts.add(it) }
        if (task.done) parts.add("Hecha")
        return parts.joinToString(" · ")
    }

    private fun confirmDelete(task: TaskDto) {
        AlertDialog.Builder(context)
            .setTitle("Eliminar tarea")
            .setMessage("¿Eliminar «${task.title}»?")
            .setPositiveButton("Eliminar") { _, _ -> onDelete(task.id) }
            .setNegativeButton("Cancelar", null)
            .show()
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()
}
