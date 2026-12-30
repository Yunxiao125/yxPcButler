package com.yunxiao.pcbutler;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.PorterDuff;
import android.graphics.PorterDuffXfermode;
import android.graphics.RectF;
import android.util.AttributeSet;
import android.view.View;

public class ScanOverlayView extends View {
    private final Paint maskPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint clearPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint borderPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint beamPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private float beamOffset = 0f;

    public ScanOverlayView(Context context) {
        super(context);
        init();
    }

    public ScanOverlayView(Context context, AttributeSet attrs) {
        super(context, attrs);
        init();
    }

    private void init() {
        setLayerType(LAYER_TYPE_SOFTWARE, null);
        maskPaint.setColor(Color.argb(145, 5, 16, 22));
        clearPaint.setXfermode(new PorterDuffXfermode(PorterDuff.Mode.CLEAR));

        borderPaint.setColor(Color.rgb(0, 178, 198));
        borderPaint.setStyle(Paint.Style.STROKE);
        borderPaint.setStrokeWidth(7f);
        borderPaint.setStrokeCap(Paint.Cap.ROUND);

        beamPaint.setColor(Color.argb(200, 0, 210, 228));
        beamPaint.setStrokeWidth(5f);
    }

    @Override
    protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        int w = getWidth();
        int h = getHeight();
        float boxSize = Math.min(w, h) * 0.64f;
        float left = (w - boxSize) / 2f;
        float top = (h - boxSize) * 0.43f;
        float right = left + boxSize;
        float bottom = top + boxSize;

        canvas.drawRect(0, 0, w, h, maskPaint);
        RectF hole = new RectF(left, top, right, bottom);
        canvas.drawRoundRect(hole, 24f, 24f, clearPaint);

        float corner = 42f;
        canvas.drawLine(left, top, left + corner, top, borderPaint);
        canvas.drawLine(left, top, left, top + corner, borderPaint);

        canvas.drawLine(right, top, right - corner, top, borderPaint);
        canvas.drawLine(right, top, right, top + corner, borderPaint);

        canvas.drawLine(left, bottom, left + corner, bottom, borderPaint);
        canvas.drawLine(left, bottom, left, bottom - corner, borderPaint);

        canvas.drawLine(right, bottom, right - corner, bottom, borderPaint);
        canvas.drawLine(right, bottom, right, bottom - corner, borderPaint);

        beamOffset = (beamOffset + 4.5f) % Math.max(1f, boxSize - 32f);
        float beamY = top + 16f + beamOffset;
        canvas.drawLine(left + 18f, beamY, right - 18f, beamY, beamPaint);
        postInvalidateDelayed(22);
    }
}
