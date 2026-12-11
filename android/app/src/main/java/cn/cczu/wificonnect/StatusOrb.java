package cn.cczu.wificonnect;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PathMeasure;
import android.os.SystemClock;
import android.util.AttributeSet;
import android.view.View;

/** 呼吸光球（同电脑版）：连接中转圈、信号逐级亮起，成功时画出对勾，失败时显示叹号。 */
public final class StatusOrb extends View {
    enum State { IDLE, BUSY, OK, FAILED }

    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint line = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Path check = new Path(), drawn = new Path();
    private final PathMeasure measure;
    private final boolean motion = ValueAnimator.areAnimatorsEnabled();
    private State state = State.IDLE;
    private long since;

    public StatusOrb(Context context, AttributeSet attrs) {
        super(context, attrs);
        line.setStyle(Paint.Style.STROKE);
        line.setStrokeCap(Paint.Cap.ROUND);
        line.setStrokeJoin(Paint.Join.ROUND);
        // 图形都按 68×68 的坐标绘制
        check.moveTo(27, 34.5f);
        check.lineTo(31.7f, 39);
        check.lineTo(41, 29.5f);
        measure = new PathMeasure(check, false);
    }

    void setState(State next) {
        if (next == state) return;
        state = next;
        since = SystemClock.uptimeMillis();
        invalidate();
    }

    @Override
    protected void onDraw(Canvas canvas) {
        int color = getContext().getColor(state == State.OK ? R.color.ok
                : state == State.FAILED ? R.color.bad
                : state == State.BUSY ? R.color.busy : R.color.idle);
        long now = SystemClock.uptimeMillis();
        float size = Math.min(getWidth(), getHeight());
        canvas.scale(size / 68f, size / 68f);

        fill.setColor(color);
        fill.setAlpha(26);
        canvas.drawCircle(34, 34, 34 * breath(now, 0.78f, 0), fill);
        fill.setAlpha(41);
        canvas.drawCircle(34, 34, 27 * breath(now, 0.86f, 350), fill);
        fill.setColor(0xCC0B1222);
        canvas.drawCircle(34, 34, 21, fill);
        line.setStrokeWidth(1);
        line.setColor(0x33FFFFFF);
        canvas.drawCircle(34, 34, 21, line);

        line.setColor(color);
        fill.setColor(color);
        line.setStrokeWidth(2.5f);
        if (state == State.BUSY) {
            canvas.drawArc(11, 11, 57, 57, motion ? (now % 950) * 360f / 950 - 90 : -90, 90, false, line);
        }
        if (state == State.OK) {
            drawn.reset();
            float part = motion ? Math.min(1f, Math.max(0f, (now - since - 80) / 460f)) : 1f;
            measure.getSegment(0, measure.getLength() * part, drawn, true);
            canvas.drawPath(drawn, line);
        } else if (state == State.FAILED) {
            canvas.drawLine(34, 28, 34, 35.5f, line);
            canvas.drawCircle(34, 40, 1.6f, fill);
        } else {
            fill.setAlpha(wave(now, 0));
            canvas.drawCircle(34, 40.5f, 2, fill);
            line.setStrokeWidth(2.2f);
            line.setAlpha(wave(now, 1));
            canvas.drawArc(27, 33.5f, 41, 47.5f, 226, 88, false, line);
            line.setAlpha(wave(now, 2));
            canvas.drawArc(22.5f, 29, 45.5f, 52, 226, 88, false, line);
        }
        // 连接中和画对勾时逐帧刷新，其余时间 30 帧足够呼吸
        if (motion && isShown()) postInvalidateDelayed(state == State.BUSY || now - since < 600 ? 16 : 33);
    }

    private float breath(long now, float from, int delayMs) {
        if (!motion) return 1f;
        double t = (now - delayMs) % 4400 / 4400.0 * Math.PI * 2;
        return (float) (from + (1 - from) * (0.5 - 0.5 * Math.cos(t)));
    }

    private int wave(long now, int index) {
        if (state != State.BUSY || !motion) return 255;
        double t = (now - index * 170) % 1040 / 1040.0 * Math.PI * 2;
        return (int) (56 + 199 * (0.5 + 0.5 * Math.cos(t)));
    }
}
