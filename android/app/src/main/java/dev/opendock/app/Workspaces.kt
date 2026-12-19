package dev.opendock.app

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.intOrNull

@Serializable
data class SyncState(val workspaces: List<WorkspaceDto> = emptyList())

@Serializable
data class WorkspaceDto(
    val id: String = "",
    val name: String = "",
    val order: Int = 0,
    val cols: Int = 4,
    val rows: Int = 4,
    val widgets: List<WidgetDto> = emptyList()
)

@Serializable
data class WidgetDto(
    val id: String = "",
    val type: String = "",
    val col: Int = 0,
    val row: Int = 0,
    val colSpan: Int = 1,
    val rowSpan: Int = 1,
    val config: JsonObject = JsonObject(emptyMap())
) {
    fun label(): String = configString("label") ?: "Botón"

    fun title(default: String): String = configString("title") ?: default

    fun taskFilter(): String = configString("filter") ?: "pending"

    fun taskCategory(): String? = configString("category")

    fun timerLabel(): String = configString("label") ?: "Temporizador"

    fun timerSeconds(): Int = (config["seconds"] as? JsonPrimitive)?.intOrNull ?: 300

    fun configString(key: String): String? {
        val value = config[key] as? JsonPrimitive ?: return null
        if (value is JsonNull || value.booleanOrNull != null) return null
        return value.content.takeIf { it.isNotBlank() }
    }
}

@Serializable
data class ActionResultDto(
    val widgetId: String = "",
    val status: String = "error",
    val message: String? = null,
    val output: String? = null,
    val exitCode: Int? = null
)

@Serializable
data class TaskDto(
    val id: String = "",
    val title: String = "",
    val notes: String? = null,
    val dueDate: String? = null,
    val priority: String = "normal",
    val category: String? = null,
    val done: Boolean = false,
    val completedAt: String? = null
)

@Serializable
data class TasksStateDto(val tasks: List<TaskDto> = emptyList())

@Serializable
data class CalendarEventDto(
    val id: String = "",
    val title: String = "",
    val date: String = "",
    val startTime: String? = null,
    val endTime: String? = null,
    val notes: String? = null
)

@Serializable
data class CalendarStateDto(val events: List<CalendarEventDto> = emptyList())
