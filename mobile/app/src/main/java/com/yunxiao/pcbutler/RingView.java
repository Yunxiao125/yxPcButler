package com.yunxiao.pcbutler;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.RectF;
import android.util.AttributeSet;
import android.view.View;

public class RingView extends View {
    private final Paint trackPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint arcPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint textPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint subPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF oval = new RectF();

    private float percent = 0f;
    private String valueText = "--";
    private String subText = "";
    private boolean spinning = false;
    private float spinAngle = -90f;
    private int accentColor = Color.rgb(0, 143, 160);

    public RingView(Context context) {
        super(context);
        init();
    }

    public RingView(Context context, AttributeSet attrs) {
        super(context, attrs);
        init();
    }

    private void init() {
        trackPaint.setStyle(Paint.Style.STROKE);
        trackPaint.setColor(Color.rgb(228, 240, 245));

        arcPaint.setStyle(Paint.Style.STROKE);
        arcPaint.setStrokeCap(Paint.Cap.ROUND);
        arcPaint.setColor(accentColor);

        textPaint.setColor(Color.rgb(8, 27, 34));
        textPaint.setTextAlign(Paint.Align.CENTER);
        textPaint.setFakeBoldText(true);

        subPaint.setColor(Color.rgb(90, 118, 128));
        subPaint.setTextAlign(Paint.Align.CENTER);
    }

    public void setData(float pct, String val, String sub, boolean highIsGood) {
        percent = Math.max(0f, Math.min(100f, pct));
        valueText = val != null ? val : "--";
        subText = sub != null ? sub : "";
        if (highIsGood) {
            accentColor = percent >= 80 ? Color.rgb(14, 159, 116)
                    : (percent >= 55 ? Color.rgb(217, 138, 24) : Color.rgb(220, 76, 76));
        } else {
            accentColor = percent >= 90 ? Color.rgb(220, 76, 76)
                    : (percent >= 75 ? Color.rgb(217, 138, 24) : Color.rgb(0, 143, 160));
        }
        arcPaint.setColor(accentColor);
        invalidate();
    }

    public void setSpinning(boolean spin) {
        spinning = spin;
        invalidate();
    }

    @Override
    protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        int w = getWidth();
        int h = getHeight();
        int size = Math.min(w, h);
        if (size <= 10) return;

        float stroke = size * 0.105f;
        trackPaint.setStrokeWidth(stroke);
        arcPaint.setStrokeWidth(stroke);
        float pad = stroke / 2f + 3f;
        float cx = w / 2f;
        float cy = h / 2f;
        float r = size / 2f - pad;
        oval.set(cx - r, cy - r, cx + r, cy + r);

        canvas.drawOval(oval, trackPaint);

        if (spinning) {
            spinAngle = (spinAngle + 11f) % 360f;
            canvas.drawArc(oval, spinAngle, 115f, false, arcPaint);
            canvas.drawArc(oval, spinAngle + 180f, 80f, false, arcPaint);
            postInvalidateDelayed(20);
        } else if (percent > 0.2f) {
            float sweep = (percent >= 99.8f) ? 359.4f : (percent * 3.6f);
            canvas.drawArc(oval, -90f, sweep, false, arcPaint);
        }

        textPaint.setTextSize(size * 0.23f);
        subPaint.setTextSize(size * 0.135f);
        if (subText.isEmpty()) {
            canvas.drawText(valueText, cx, cy + textPaint.getTextSize() * 0.35f, textPaint);
        } else {
            canvas.drawText(valueText, cx, cy + textPaint.getTextSize() * 0.08f, textPaint);
            canvas.drawText(subText, cx, cy + textPaint.getTextSize() * 0.85f, subPaint);
        }
    }
}
