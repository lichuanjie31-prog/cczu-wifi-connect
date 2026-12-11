package cn.cczu.wificonnect;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.util.AttributeSet;
import android.util.TypedValue;
import android.view.View;
import android.view.animation.DecelerateInterpolator;

/** 三步进度条：连接 Wi-Fi → 获取 IP → 校园网认证。配色同电脑版。 */
public final class StepTrack extends View {
    private static final String[] LABELS = {"连接 Wi-Fi", "获取 IP", "校园网认证"};

    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final float dp;
    private int active;
    private boolean failed, done;
    private float progress;
    private ValueAnimator slide;

    public StepTrack(Context context, AttributeSet attrs) {
        super(context, attrs);
        dp = getResources().getDisplayMetrics().density;
        describe();
    }

    /** active 是当前步骤 1~3，0 表示都未开始；done 表示全部完成。 */
    void set(int active, boolean failed, boolean done) {
        this.active = active;
        this.failed = failed;
        this.done = done;
        float target = done ? 1f : Math.max(0f, Math.min(1f, (active - 1) / 2f));
        if (slide != null) slide.cancel();
        slide = ValueAnimator.ofFloat(progress, target);
        slide.setDuration(520);
        slide.setInterpolator(new DecelerateInterpolator(1.5f));
        slide.addUpdateListener(a -> {
            progress = (float) a.getAnimatedValue();
            invalidate();
        });
        slide.start();
        describe();
        invalidate();
    }

    private void describe() {
        String text = done ? "三个步骤均已完成"
                : active == 0 ? "尚未开始"
                : "第 " + active + " 步 " + LABELS[active - 1] + (failed ? "失败" : "进行中");
        setContentDescription(text);
    }

    @Override
    protected void onMeasure(int widthSpec, int heightSpec) {
        float text = sp(11);
        setMeasuredDimension(MeasureSpec.getSize(widthSpec), (int) Math.ceil(24 * dp + 8 * dp + text * 1.5f));
    }

    private float sp(float value) {
        return TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP, value, getResources().getDisplayMetrics());
    }

    @Override
    protected void onDraw(Canvas canvas) {
        float column = getWidth() / 3f, r = 12 * dp, y = r;
        float first = column / 2, last = getWidth() - column / 2;

        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeCap(Paint.Cap.ROUND);
        paint.setStrokeWidth(2 * dp);
        paint.setColor(0x1FFFFFFF);
        canvas.drawLine(first, y, last, y, paint);
        if (progress > 0) {
            paint.setColor(getContext().getColor(done ? R.color.ok : failed ? R.color.bad : R.color.busy));
            canvas.drawLine(first, y, first + (last - first) * progress, y, paint);
        }

        paint.setTextAlign(Paint.Align.CENTER);
        for (int i = 0; i < 3; i++) {
            int step = i + 1;
            boolean passed = done || step < active;
            boolean current = !passed && step == active;
            int bg = passed ? 0xFF123A30 : current ? (failed ? 0xFF3D1826 : 0xFF13355C) : 0xFF151D2F;
            int border = passed ? 0xFF34D399 : current ? (failed ? 0xFFFB7185 : 0xFF38BDF8) : 0xFF33415A;
            int glyph = passed ? 0xFFB6F5D8 : current ? (failed ? 0xFFFFD5DC : 0xFFE0F2FE) : 0xFF8391A8;
            int label = passed ? 0xFFA7F3D0 : current ? (failed ? 0xFFFECDD3 : 0xFFE0F2FE) : 0xFF8391A8;
            float x = column * i + column / 2;

            paint.setStyle(Paint.Style.FILL);
            paint.setColor(bg);
            canvas.drawCircle(x, y, r, paint);
            paint.setStyle(Paint.Style.STROKE);
            paint.setStrokeWidth(dp);
            paint.setColor(border);
            canvas.drawCircle(x, y, r - dp / 2, paint);

            paint.setStyle(Paint.Style.FILL);
            paint.setColor(glyph);
            paint.setTextSize(sp(11));
            paint.setTypeface(Typeface.DEFAULT_BOLD);
            String mark = passed ? "✓" : current && failed ? "!" : String.valueOf(step);
            canvas.drawText(mark, x, y - (paint.ascent() + paint.descent()) / 2, paint);

            paint.setColor(label);
            paint.setTypeface(current ? Typeface.DEFAULT_BOLD : Typeface.DEFAULT);
            canvas.drawText(LABELS[i], x, 2 * r + 8 * dp - paint.ascent(), paint);
        }
    }
}
