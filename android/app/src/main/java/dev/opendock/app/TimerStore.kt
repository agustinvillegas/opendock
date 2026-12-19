package dev.opendock.app

import android.os.SystemClock

object TimerStore {
    class TimerState(var durationMs: Long, var remainingMs: Long) {
        var running: Boolean = false
        var endAt: Long = 0L
        var notified: Boolean = false
    }

    private val states = HashMap<String, TimerState>()

    fun stateFor(widgetId: String, durationMs: Long): TimerState {
        val existing = states[widgetId]
        if (existing != null) {
            if (existing.durationMs != durationMs) {
                existing.durationMs = durationMs
                if (!existing.running) {
                    existing.remainingMs = durationMs
                    existing.notified = false
                }
            }
            return existing
        }
        val created = TimerState(durationMs, durationMs)
        states[widgetId] = created
        return created
    }

    fun remaining(state: TimerState): Long {
        val value = if (state.running) state.endAt - SystemClock.elapsedRealtime() else state.remainingMs
        return value.coerceAtLeast(0L)
    }

    fun toggle(state: TimerState) {
        if (state.running) {
            state.remainingMs = remaining(state)
            state.running = false
        } else {
            if (remaining(state) <= 0L) {
                state.remainingMs = state.durationMs
                state.notified = false
            }
            state.endAt = SystemClock.elapsedRealtime() + state.remainingMs
            state.running = true
        }
    }

    fun reset(state: TimerState) {
        state.running = false
        state.remainingMs = state.durationMs
        state.notified = false
    }
}
