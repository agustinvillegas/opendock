package dev.opendock.app

import android.content.Context
import android.util.AttributeSet
import android.view.ViewGroup

class WorkspaceGridView @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null
) : ViewGroup(context, attrs) {

    class CellParams(
        val col: Int,
        val row: Int,
        val colSpan: Int,
        val rowSpan: Int
    ) : LayoutParams(MATCH_PARENT, MATCH_PARENT)

    private var cols = 4
    private var rows = 4
    private val gap = dp(10)

    fun setGrid(newCols: Int, newRows: Int) {
        cols = maxOf(1, newCols)
        rows = maxOf(1, newRows)
        requestLayout()
    }

    fun addWidget(child: android.view.View, col: Int, row: Int, colSpan: Int, rowSpan: Int) {
        val safeCol = col.coerceIn(0, cols - 1)
        val safeRow = row.coerceIn(0, rows - 1)
        val safeColSpan = colSpan.coerceIn(1, cols - safeCol)
        val safeRowSpan = rowSpan.coerceIn(1, rows - safeRow)
        child.layoutParams = CellParams(safeCol, safeRow, safeColSpan, safeRowSpan)
        addView(child)
    }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val width = MeasureSpec.getSize(widthMeasureSpec)
        val height = MeasureSpec.getSize(heightMeasureSpec)
        setMeasuredDimension(width, height)
        val cellW = cellWidth(width)
        val cellH = cellHeight(height)
        for (i in 0 until childCount) {
            val child = getChildAt(i)
            val lp = child.layoutParams as CellParams
            val w = maxOf(0, cellW * lp.colSpan + gap * (lp.colSpan - 1))
            val h = maxOf(0, cellH * lp.rowSpan + gap * (lp.rowSpan - 1))
            child.measure(
                MeasureSpec.makeMeasureSpec(w, MeasureSpec.EXACTLY),
                MeasureSpec.makeMeasureSpec(h, MeasureSpec.EXACTLY)
            )
        }
    }

    override fun onLayout(changed: Boolean, l: Int, t: Int, r: Int, b: Int) {
        val width = r - l
        val height = b - t
        val cellW = cellWidth(width)
        val cellH = cellHeight(height)
        for (i in 0 until childCount) {
            val child = getChildAt(i)
            val lp = child.layoutParams as CellParams
            val x = paddingLeft + lp.col * (cellW + gap)
            val y = paddingTop + lp.row * (cellH + gap)
            child.layout(x, y, x + child.measuredWidth, y + child.measuredHeight)
        }
    }

    private fun cellWidth(width: Int): Int =
        maxOf(0, (width - paddingLeft - paddingRight - gap * (cols - 1)) / cols)

    private fun cellHeight(height: Int): Int =
        maxOf(0, (height - paddingTop - paddingBottom - gap * (rows - 1)) / rows)

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()
}
