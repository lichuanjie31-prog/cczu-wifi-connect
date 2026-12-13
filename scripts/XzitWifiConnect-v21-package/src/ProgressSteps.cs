using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XzitWifiConnect
{
    internal sealed class ProgressSteps : Control
    {
        private int _completed;
        private int _active = -1;
        private int _failed = -1;
        private readonly string[] _captions = { "连接 Wi-Fi", "获取 IP", "检测联网" };

        public ProgressSteps()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
        }

        public void SetProgress(int completed, int active, int failed)
        {
            _completed = completed;
            _active = active;
            _failed = failed;
            Invalidate();
        }

        public void SetThirdCaption(string caption)
        {
            _captions[2] = caption;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float[] centers = { Width * 0.15f, Width * 0.50f, Width * 0.85f };
            float cy = 24f;
            using (Pen doneLine = new Pen(UiColors.Green, 3f))
            using (Pen idleLine = new Pen(UiColors.Line, 3f))
            using (SolidBrush doneBrush = new SolidBrush(UiColors.Green))
            using (SolidBrush activeBrush = new SolidBrush(UiColors.Blue))
            using (SolidBrush failedBrush = new SolidBrush(UiColors.Red))
            using (SolidBrush idleBrush = new SolidBrush(UiColors.Surface))
            using (SolidBrush whiteBrush = new SolidBrush(Color.White))
            using (Pen idleCircle = new Pen(UiColors.Line, 2f))
            using (Font captionFont = new Font("Microsoft YaHei UI", 9f))
            using (SolidBrush doneText = new SolidBrush(UiColors.Green))
            using (SolidBrush idleText = new SolidBrush(UiColors.Muted))
            using (SolidBrush failText = new SolidBrush(UiColors.Red))
            using (Font symbolFont = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (Font numberFont = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (StringFormat centered = new StringFormat { Alignment = StringAlignment.Center })
            {
                for (int i = 0; i < 2; i++)
                {
                    bool complete = i < _completed;
                    e.Graphics.DrawLine(complete ? doneLine : idleLine, centers[i] + 19f, cy, centers[i + 1] - 19f, cy);
                }
                for (int i = 0; i < 3; i++)
                {
                    RectangleF circle = new RectangleF(centers[i] - 18f, cy - 18f, 36f, 36f);
                    bool complete = i < _completed;
                    bool failed = i == _failed;
                    bool active = i == _active;
                    if (active && !complete)
                    {
                        using (SolidBrush halo = new SolidBrush(Color.FromArgb(34, UiColors.Cyan)))
                            e.Graphics.FillEllipse(halo, centers[i] - 24f, cy - 24f, 48f, 48f);
                    }
                    if (complete) e.Graphics.FillEllipse(doneBrush, circle);
                    else if (failed) e.Graphics.FillEllipse(failedBrush, circle);
                    else if (active) e.Graphics.FillEllipse(activeBrush, circle);
                    else
                    {
                        e.Graphics.FillEllipse(idleBrush, circle);
                        e.Graphics.DrawEllipse(idleCircle, circle);
                    }
                    if (complete) e.Graphics.DrawString("✓", symbolFont, whiteBrush, centers[i], cy - 8f, centered);
                    else if (failed) e.Graphics.DrawString("!", symbolFont, whiteBrush, centers[i], cy - 8f, centered);
                    else e.Graphics.DrawString((i + 1).ToString(), numberFont, active ? whiteBrush : idleText, centers[i], cy - 8f, centered);

                    Brush textBrush = failed ? failText : (complete || active ? doneText : idleText);
                    e.Graphics.DrawString(_captions[i], captionFont, textBrush,
                        new RectangleF(centers[i] - 62f, 48f, 124f, 22f), centered);
                }
            }
        }
    }
}
