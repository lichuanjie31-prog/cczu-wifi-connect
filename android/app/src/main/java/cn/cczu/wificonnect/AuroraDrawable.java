package cn.cczu.wificonnect;

import android.animation.ArgbEvaluator;
import android.animation.ValueAnimator;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.RadialGradient;
import android.graphics.Rect;
import android.graphics.Shader;
import android.graphics.drawable.Drawable;

/** 玻璃背后的环境光：左上角随连接状态变色，右侧固定一团紫光（同电脑版）。 */
final class AuroraDrawable extends Drawable {
    private final Paint tonePaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint violetPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private int tone = 0x3291FF;
    private ValueAnimator fade;

    void setTone(int color) {
        int next = color & 0xFFFFFF;
        if (fade != null) fade.cancel();
        fade = ValueAnimator.ofObject(new ArgbEvaluator(), 0xFF000000 | tone, 0xFF000000 | next);
        fade.setDuration(700);
        fade.addUpdateListener(a -> {
            tone = (int) a.getAnimatedValue() & 0xFFFFFF;
            shadeTone(getBounds());
            invalidateSelf();
        });
        fade.start();
    }

    @Override
    protected void onBoundsChange(Rect b) {
        shadeTone(b);
        violetPaint.setShader(ellipse(b.width(), b.height() * 0.45f, b.width() * 0.9f, b.height() * 0.34f, 0x3D7C5CFF));
    }

    private void shadeTone(Rect b) {
        if (b.isEmpty()) return;
        tonePaint.setShader(ellipse(b.width() * 0.1f, b.height() * 0.08f, b.width() * 1.1f, b.height() * 0.42f, 0x66000000 | tone));
    }

    private static Shader ellipse(float x, float y, float rx, float ry, int color) {
        RadialGradient g = new RadialGradient(x, y, Math.max(1f, rx), color, color & 0xFFFFFF, Shader.TileMode.CLAMP);
        Matrix m = new Matrix();
        m.setScale(1f, ry / Math.max(1f, rx), x, y);
        g.setLocalMatrix(m);
        return g;
    }

    @Override
    public void draw(Canvas canvas) {
        canvas.drawColor(0xFF0A0F1C);
        canvas.drawRect(getBounds(), tonePaint);
        canvas.drawRect(getBounds(), violetPaint);
    }

    @Override
    public void setAlpha(int alpha) {
    }

    @Override
    public void setColorFilter(ColorFilter filter) {
    }

    @Override
    public int getOpacity() {
        return PixelFormat.OPAQUE;
    }
}
