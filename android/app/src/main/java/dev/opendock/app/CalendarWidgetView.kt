package dev.opendock.app

import android.app.AlertDialog
import android.content.Context
import android.view.Gravity
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import java.util.Calendar
import java.util.Locale

class CalendarWidgetView(
    context: Context,
    private val widget: WidgetDto,
    private val events: List<CalendarEventDto>,
    private val onDelete: (String) -> Unit
) : LinearLayout(context) {

    private val widgetId = widget.id
    private var year: Int
    private var month: Int
    private var selectedDate: String?
    private val body: LinearLayout
    private val monthTitle: TextView

    init {
        orientation = VERTICAL
        setBackgroundResource(R.drawable.panel_widget)
        setPadding(dp(10), dp(8), dp(10), dp(8))

        val now = Calendar.getInstance()
        year = now.get(Calendar.YEAR)
        month = now.get(Calendar.MONTH)
        val savedMonth = WidgetMemory.calendarMonth(widgetId)
        if (savedMonth != null) {
            val parts = savedMonth.split("-")
            val savedYear = parts.getOrNull(0)?.toIntOrNull()
            val savedMonthIndex = parts.getOrNull(1)?.toIntOrNull()?.minus(1)
            if (savedYear != null && savedMonthIndex != null && savedMonthIndex in 0..11) {
                year = savedYear
                month = savedMonthIndex
            }
        }
        selectedDate = WidgetMemory.calendarDay(widgetId)

        val header = LinearLayout(context).apply {
            orientation = HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        monthTitle = TextView(context).apply {
            textSize = 14f
            setTextColor(0xFFE6E8EB.toInt())
            maxLines = 1
            layoutParams = LayoutParams(0, LayoutParams.WRAP_CONTENT, 1f)
        }
        header.addView(monthTitle)
        header.addView(navButton("‹") { shiftMonth(-1) })
        header.addView(navButton("›") { shiftMonth(1) })
        addView(header)

        body = LinearLayout(context).apply {
            orientation = VERTICAL
            layoutParams = LayoutParams(LayoutParams.MATCH_PARENT, 0, 1f)
        }
        addView(body)

        renderBody()
    }

    private fun navButton(text: String, onClick: () -> Unit): TextView {
        return TextView(context).apply {
            this.text = text
            textSize = 20f
            setTextColor(0xFF9AA3AD.toInt())
            gravity = Gravity.CENTER
            setPadding(dp(12), 0, dp(12), dp(2))
            isClickable = true
            setOnClickListener { onClick() }
        }
    }

    private fun shiftMonth(delta: Int) {
        month += delta
        if (month < 0) {
            month = 11
            year--
        } else if (month > 11) {
            month = 0
            year++
        }
        selectedDate = null
        WidgetMemory.setCalendarMonth(widgetId, String.format(Locale.US, "%04d-%02d", year, month + 1))
        WidgetMemory.setCalendarDay(widgetId, null)
        renderBody()
    }

    private fun renderBody() {
        body.removeAllViews()
        monthTitle.text = "${widget.title("Calendario")} · ${MONTHS[month].replaceFirstChar { it.uppercase() }} $year"

        val eventsByDate = events.groupBy { it.date }

        val weekdays = LinearLayout(context).apply { orientation = HORIZONTAL }
        for (letter in WEEKDAY_LETTERS) {
            weekdays.addView(TextView(context).apply {
                text = letter
                textSize = 10f
                setTextColor(0xFF6B7280.toInt())
                gravity = Gravity.CENTER
                layoutParams = LayoutParams(0, LayoutParams.WRAP_CONTENT, 1f)
            })
        }
        body.addView(weekdays)

        val calendar = Calendar.getInstance()
        calendar.clear()
        calendar.set(year, month, 1)
        val offset = (calendar.get(Calendar.DAY_OF_WEEK) + 5) % 7
        val daysInMonth = calendar.getActualMaximum(Calendar.DAY_OF_MONTH)
        val totalCells = ((offset + daysInMonth + 6) / 7) * 7
        val today = String.format(Locale.US, "%04d-%02d-%02d",
            Calendar.getInstance().get(Calendar.YEAR),
            Calendar.getInstance().get(Calendar.MONTH) + 1,
            Calendar.getInstance().get(Calendar.DAY_OF_MONTH))

        var index = 0
        while (index < totalCells) {
            val week = LinearLayout(context).apply { orientation = HORIZONTAL }
            for (column in 0 until 7) {
                val cellIndex = index + column
                val dayNumber = cellIndex - offset + 1
                val cell = TextView(context).apply {
                    layoutParams = LayoutParams(0, LayoutParams.WRAP_CONTENT, 1f)
                    gravity = Gravity.CENTER
                    textSize = 12f
                    setPadding(0, dp(3), 0, dp(3))
                }
                if (dayNumber in 1..daysInMonth) {
                    val date = String.format(Locale.US, "%04d-%02d-%02d", year, month + 1, dayNumber)
                    val hasEvents = eventsByDate.containsKey(date)
                    cell.text = dayNumber.toString()
                    cell.setTextColor(
                        when {
                            date == selectedDate -> 0xFFFFFFFF.toInt()
                            hasEvents -> 0xFF6EE7A8.toInt()
                            date == today -> 0xFFE6E8EB.toInt()
                            else -> 0xFFC3CAD2.toInt()
                        }
                    )
                    if (date == today || hasEvents) {
                        cell.typeface = android.graphics.Typeface.DEFAULT_BOLD
                    }
                    if (date == selectedDate) {
                        cell.setBackgroundResource(R.drawable.day_selected)
                    }
                    cell.setOnClickListener {
                        selectedDate = date
                        WidgetMemory.setCalendarDay(widgetId, date)
                        renderBody()
                        showDay(date, eventsByDate[date].orEmpty())
                    }
                }
                week.addView(cell)
            }
            body.addView(week)
            index += 7
        }

        body.addView(TextView(context).apply {
            text = "Tocá un día para ver actividades"
            textSize = 11f
            setTextColor(0xFF6B7280.toInt())
            maxLines = 1
            layoutParams = LayoutParams(LayoutParams.MATCH_PARENT, 0, 1f).apply {
                gravity = Gravity.BOTTOM
            }
        })
    }

    private fun showDay(date: String, dayEvents: List<CalendarEventDto>) {
        if (dayEvents.isEmpty()) {
            Toast.makeText(context, "Sin actividades", Toast.LENGTH_SHORT).show()
            return
        }
        val labels = dayEvents.map { event ->
            val time = listOfNotNull(event.startTime?.takeIf { it.isNotBlank() }, event.endTime?.takeIf { it.isNotBlank() })
                .joinToString("–")
            if (time.isNotEmpty()) "$time  ${event.title}" else event.title
        }.toTypedArray()
        AlertDialog.Builder(context)
            .setTitle("Actividades · ${date.substring(8)}/${date.substring(5, 7)}")
            .setItems(labels) { _, which -> confirmDelete(dayEvents[which]) }
            .setNegativeButton("Cerrar", null)
            .show()
    }

    private fun confirmDelete(event: CalendarEventDto) {
        val whenText = listOfNotNull(event.date, event.startTime?.takeIf { it.isNotBlank() }).joinToString(" ")
        AlertDialog.Builder(context)
            .setTitle("Quitar actividad")
            .setMessage("¿Quitar «${event.title}» ($whenText)?")
            .setPositiveButton("Quitar") { _, _ -> onDelete(event.id) }
            .setNegativeButton("Cancelar", null)
            .show()
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()

    companion object {
        private val MONTHS = arrayOf(
            "enero", "febrero", "marzo", "abril", "mayo", "junio",
            "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
        )
        private val WEEKDAY_LETTERS = arrayOf("L", "M", "X", "J", "V", "S", "D")
    }
}
