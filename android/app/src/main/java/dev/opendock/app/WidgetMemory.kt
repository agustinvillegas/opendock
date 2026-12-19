package dev.opendock.app

object WidgetMemory {
    private val calendarMonths = HashMap<String, String>()
    private val calendarDays = HashMap<String, String>()

    fun calendarMonth(widgetId: String): String? = calendarMonths[widgetId]

    fun setCalendarMonth(widgetId: String, month: String) {
        calendarMonths[widgetId] = month
    }

    fun calendarDay(widgetId: String): String? = calendarDays[widgetId]

    fun setCalendarDay(widgetId: String, day: String?) {
        if (day == null) calendarDays.remove(widgetId) else calendarDays[widgetId] = day
    }
}
