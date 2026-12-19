package dev.opendock.app

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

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
    fun label(): String = (config["label"] as? JsonPrimitive)?.content?.takeIf { it.isNotBlank() } ?: "Botón"
}

@Serializable
data class ActionResultDto(
    val widgetId: String = "",
    val status: String = "error",
    val message: String? = null,
    val output: String? = null,
    val exitCode: Int? = null
)
