package cn.cczu.wificonnect;

import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.drawable.Drawable;

/** 液态玻璃材质，色值与电脑版 App.xaml 的 GlassFill / GlassRim / AccentFill / AccentRim 一致。 */
final class GlassDrawable extends Drawable {
    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint rim = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint flat = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF box = new RectF();
    private final float radius, density;
    private final boolean accent;
    private boolean pressed, focused;
    private float hold;

    GlassDrawable(float density, float radiusDp, boolean accent) {
        this.density = density;
        this.radius = radiusDp * density;
        this.accent = accent;
        rim.setStyle(Paint.Style.STROKE);
        rim.setStrokeWidth(density);
    }

    /** 按住确认的红色进度，0 到 1。 */
    void setHold(float value) {
        hold = value;
        invalidateSelf();
    }

    @Override
    protected void onBoundsChange(android.graphics.Rect b) {
        box.set(b);
        box.inset(density / 2, density / 2);
        fill.setShader(accent
                ? new LinearGradient(0, box.top, 0, box.bottom, 0xFF2B86F5, 0xFF1D5FD6, Shader.TileMode.CLAMP)
                : new LinearGradient(box.left, box.top, box.left + box.width() * 0.35f, box.bottom,
                        new int[]{0x1CFFFFFF, 0x0DFFFFFF, 0x12FFFFFF}, new float[]{0f, 0.5f, 1f}, Shader.TileMode.CLAMP));
        rim.setShader(accent
                ? new LinearGradient(0, box.top, 0, box.bottom,
                        new int[]{0xB3FFFFFF, 0x1AFFFFFF, 0x55BFE0FF}, new float[]{0f, 0.45f, 1f}, Shader.TileMode.CLAMP)
                : new LinearGradient(box.left, box.top, box.left + box.width() * 0.4f, box.bottom,
                        new int[]{0x66FFFFFF, 0x14FFFFFF, 0x0FFFFFFF, 0x38FFFFFF}, new float[]{0f, 0.4f, 0.72f, 1f}, Shader.TileMode.CLAMP));
    }

    @Override
    public void draw(Canvas canvas) {
        float r = Math.min(radius, box.height() / 2);
        canvas.drawRoundRect(box, r, r, fill);
        if (hold > 0) {
            canvas.save();
            canvas.clipRect(box.left, box.top, box.left + box.width() * hold, box.bottom);
            flat.setStyle(Paint.Style.FILL);
            flat.setColor(0x73FB7185);
            canvas.drawRoundRect(box, r, r, flat);
            canvas.restore();
        }
        if (pressed) {
            flat.setStyle(Paint.Style.FILL);
            flat.setColor(0x1AFFFFFF);
            canvas.drawRoundRect(box, r, r, flat);
        }
        canvas.drawRoundRect(box, r, r, rim);
        if (focused) {
            flat.setStyle(Paint.Style.STROKE);
            flat.setStrokeWidth(2 * density);
            flat.setColor(0xFF7CC4FF);
            canvas.drawRoundRect(box, r, r, flat);
        }
    }

    @Override
    public boolean isStateful() {
        return true;
    }

    @Override
    protected boolean onStateChange(int[] states) {
        boolean p = false, f = false;
        for (int s : states) {
            if (s == android.R.attr.state_pressed) p = true;
            if (s == android.R.attr.state_focused) f = true;
        }
        if (p == pressed && f == focused) return false;
        pressed = p;
        focused = f;
        invalidateSelf();
        return true;
    }

    @Override
    public void setAlpha(int alpha) {
    }

    @Override
    public void setColorFilter(ColorFilter filter) {
    }

    @Override
    public int getOpacity() {
        return PixelFormat.TRANSLUCENT;
    }
}
