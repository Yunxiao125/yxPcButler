package com.yunxiao.pcbutler;

import android.content.Intent;
import android.hardware.Camera;
import android.os.Bundle;
import android.os.Vibrator;
import android.view.Surface;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.View;
import android.widget.Button;
import android.widget.Toast;
import androidx.appcompat.app.AppCompatActivity;
import com.google.zxing.BarcodeFormat;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.DecodeHintType;
import com.google.zxing.MultiFormatReader;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.Result;
import com.google.zxing.common.HybridBinarizer;
import java.util.Collections;
import java.util.EnumMap;
import java.util.List;
import java.util.Map;

@SuppressWarnings("deprecation")
public class QrScanActivity extends AppCompatActivity implements SurfaceHolder.Callback, Camera.PreviewCallback {
    public static final String EXTRA_QR_URL = "qr_url";

    private SurfaceView surfaceView;
    private Camera camera;
    private MultiFormatReader qrReader;
    private boolean torchOn = false;
    private boolean found = false;
    private long lastDecodeMs = 0L;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_qr_scan);

        qrReader = new MultiFormatReader();
        Map<DecodeHintType, Object> hints = new EnumMap<>(DecodeHintType.class);
        hints.put(DecodeHintType.POSSIBLE_FORMATS, Collections.singletonList(BarcodeFormat.QR_CODE));
        qrReader.setHints(hints);

        surfaceView = findViewById(R.id.svCamera);
        surfaceView.getHolder().addCallback(this);

        Button btnBack = findViewById(R.id.btnScanBack);
        btnBack.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { finish(); }
        });

        final Button btnTorch = findViewById(R.id.btnTorch);
        btnTorch.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                toggleTorch(btnTorch);
            }
        });
    }

    private void toggleTorch(Button btn) {
        if (camera == null) return;
        try {
            Camera.Parameters p = camera.getParameters();
            List<String> modes = p.getSupportedFlashModes();
            if (modes == null) return;
            if (!torchOn && modes.contains(Camera.Parameters.FLASH_MODE_TORCH)) {
                p.setFlashMode(Camera.Parameters.FLASH_MODE_TORCH);
                torchOn = true;
                btn.setText("关灯");
            } else if (modes.contains(Camera.Parameters.FLASH_MODE_OFF)) {
                p.setFlashMode(Camera.Parameters.FLASH_MODE_OFF);
                torchOn = false;
                btn.setText("补光灯");
            }
            camera.setParameters(p);
        } catch (Exception ignored) { }
    }

    @Override
    public void surfaceCreated(SurfaceHolder holder) {
        openCamera(holder);
    }

    @Override
    public void surfaceChanged(SurfaceHolder holder, int format, int width, int height) {
        if (camera == null || holder.getSurface() == null) return;
        try {
            camera.stopPreview();
            camera.setPreviewDisplay(holder);
            camera.setPreviewCallback(this);
            camera.startPreview();
        } catch (Exception ignored) { }
    }

    @Override
    public void surfaceDestroyed(SurfaceHolder holder) {
        releaseCamera();
    }

    @Override
    protected void onPause() {
        super.onPause();
        releaseCamera();
    }

    private void openCamera(SurfaceHolder holder) {
        try {
            camera = Camera.open();
            Camera.CameraInfo info = new Camera.CameraInfo();
            Camera.getCameraInfo(0, info);
            int rot = getWindowManager().getDefaultDisplay().getRotation();
            int deg = rot == Surface.ROTATION_90 ? 90 : (rot == Surface.ROTATION_180 ? 180 : (rot == Surface.ROTATION_270 ? 270 : 0));
            int displayOri = (info.facing == Camera.CameraInfo.CAMERA_FACING_FRONT)
                    ? (360 - (info.orientation + deg) % 360) % 360
                    : (info.orientation - deg + 360) % 360;
            camera.setDisplayOrientation(displayOri);

            Camera.Parameters params = camera.getParameters();
            List<String> focusModes = params.getSupportedFocusModes();
            if (focusModes != null) {
                if (focusModes.contains(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE)) {
                    params.setFocusMode(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE);
                } else if (focusModes.contains(Camera.Parameters.FOCUS_MODE_AUTO)) {
                    params.setFocusMode(Camera.Parameters.FOCUS_MODE_AUTO);
                }
            }
            Camera.Size best = choosePreviewSize(params.getSupportedPreviewSizes());
            if (best != null) params.setPreviewSize(best.width, best.height);
            camera.setParameters(params);
            camera.setPreviewDisplay(holder);
            camera.setPreviewCallback(this);
            camera.startPreview();
        } catch (Exception e) {
            Toast.makeText(this, "无法打开相机，请检查相机权限", Toast.LENGTH_LONG).show();
            finish();
        }
    }

    private Camera.Size choosePreviewSize(List<Camera.Size> list) {
        if (list == null || list.isEmpty()) return null;
        Camera.Size best = list.get(0);
        int bestScore = Integer.MAX_VALUE;
        for (Camera.Size s : list) {
            int score = Math.abs(s.width - 1280) + Math.abs(s.height - 720);
            if (score < bestScore) { bestScore = score; best = s; }
        }
        return best;
    }

    private void releaseCamera() {
        if (camera != null) {
            try { camera.setPreviewCallback(null); } catch (Exception ignored) { }
            try { camera.stopPreview(); } catch (Exception ignored) { }
            try { camera.release(); } catch (Exception ignored) { }
            camera = null;
        }
    }

    @Override
    public void onPreviewFrame(byte[] data, Camera cam) {
        if (found || data == null || cam == null) return;
        long now = System.currentTimeMillis();
        if (now - lastDecodeMs < 130) return;
        lastDecodeMs = now;

        try {
            Camera.Size sz = cam.getParameters().getPreviewSize();
            int w = sz.width;
            int h = sz.height;
            int cropW = Math.min(w, h) * 7 / 10;
            int left = (w - cropW) / 2;
            int top = (h - cropW) / 2;

            PlanarYUVLuminanceSource source = new PlanarYUVLuminanceSource(
                    data, w, h, left, top, cropW, cropW, false);
            BinaryBitmap bitmap = new BinaryBitmap(new HybridBinarizer(source));
            Result raw = qrReader.decodeWithState(bitmap);
            if (raw != null && raw.getText() != null) {
                String txt = raw.getText().trim();
                if (txt.startsWith("http://") || txt.startsWith("https://")) {
                    found = true;
                    try {
                        Vibrator vib = (Vibrator) getSystemService(VIBRATOR_SERVICE);
                        if (vib != null) vib.vibrate(45);
                    } catch (Exception ignored) { }
                    Intent out = new Intent();
                    out.putExtra(EXTRA_QR_URL, txt);
                    setResult(RESULT_OK, out);
                    finish();
                } else {
                    runOnUiThread(new Runnable() {
                        @Override public void run() {
                            Toast.makeText(QrScanActivity.this, "请扫描云霄电脑管家中的配对二维码", Toast.LENGTH_SHORT).show();
                        }
                    });
                }
            }
        } catch (Exception ignored) {
        } finally {
            try { qrReader.reset(); } catch (Exception ignored) { }
        }
    }
}
