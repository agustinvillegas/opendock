package dev.opendock.app

import android.content.Context
import android.graphics.Typeface
import android.os.Handler
import android.os.Looper
import android.os.Vibrator
import android.view.Gravity
import android.widget.LinearLayout
import android.widget.TextView
import java.util.Locale

class TimerWidgetView(context: Context, widget: WidgetDto) : LinearLayout(context) {

    private val state = TimerStore.stateFor(widget.id, widget.timerSeconds().coerceAtLeast(1) * 1000L)
    private val timeView: TextView
    private val hintView: TextView
    private val handler = Handler(Looper.getMainLooper())

    private val ticker = object : Runnable {
        override fun run() {
            val remaining = TimerStore.remaining(state)
            if (state.running && remaining <= 0L) {
                state.running = false
                state.remainingMs = 0L
                if (!state.notified) {
                    state.notified = true
                    vibrate()
                }
            }
            updateText()
            if (state.running) {
                handler.postDelayed(this, 200L)
            }
        }
    }

    init {
        orientation = VERTICAL
        gravity = Gravity.CENTER
        setBackgroundResource(R.drawable.panel_widget)
        setPadding(dp(10), dp(8), dp(10), dp(8))

        addView(TextView(context).apply {
            text = widget.timerLabel()
            textSize = 11f
            setTextColor(0xFF9AA3AD.toInt())
            gravity = Gravity.CENTER
            maxLines = 1
        })
        timeView = TextView(context).apply {
            textSize = 32f
            setTextColor(0xFFE6E8EB.toInt())
            typeface = Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
            includeFontPadding = false
        }
        addView(timeView)
        hintView = TextView(context).apply {
            textSize = 10f
            setTextColor(0xFF6B7280.toInt())
            gravity = Gravity.CENTER
            maxLines = 1
        }
        addView(hintView)

        setOnClickListener {
            TimerStore.toggle(state)
            refresh()
        }
        setOnLongClickListener {
            TimerStore.reset(state)
            refresh()
            true
        }
    }

    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        refresh()
    }

    override fun onDetachedFromWindow() {
        handler.removeCallbacks(ticker)
        super.onDetachedFromWindow()
    }

    private fun refresh() {
        handler.removeCallbacks(ticker)
        updateText()
        if (state.running) {
            handler.post(ticker)
        }
    }

    private fun updateText() {
        val remaining = TimerStore.remaining(state)
        val seconds = (remaining + 999L) / 1000L
        timeView.text = formatTime(seconds)
        val finished = seconds <= 0L
        hintView.text = when {
            state.running -> "Tocá para pausar"
            finished -> "¡Tiempo! Tocá para reiniciar"
            remaining >= state.durationMs -> "Tocá para iniciar"
            else -> "Tocá para continuar"
        }
        timeView.setTextColor(if (finished) 0xFF6EE7A8.toInt() else 0xFFE6E8EB.toInt())
    }

    private fun formatTime(totalSeconds: Long): String {
        val hours = totalSeconds / 3600
        val minutes = (totalSeconds % 3600) / 60
        val seconds = totalSeconds % 60
        return if (hours > 0) {
            String.format(Locale.US, "%d:%02d:%02d", hours, minutes, seconds)
        } else {
            String.format(Locale.US, "%02d:%02d", minutes, seconds)
        }
    }

    private fun vibrate() {
        val vibrator = context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator ?: return
        @Suppress("DEPRECATION")
        vibrator.vibrate(600L)
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()
}
