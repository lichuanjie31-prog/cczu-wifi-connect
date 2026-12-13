using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows.Forms;

namespace XzitWifiConnect
{
    internal static class UiColors
    {
        public static readonly Color Page = Color.FromArgb(9, 15, 29);
        public static readonly Color Ink = Color.FromArgb(242, 246, 255);
        public static readonly Color Muted = Color.FromArgb(153, 170, 194);
        public static readonly Color Faint = Color.FromArgb(116, 133, 157);
        public static readonly Color Line = Color.FromArgb(55, 70, 95);
        public static readonly Color Teal = Color.FromArgb(37, 111, 231);
        public static readonly Color TealDark = Color.FromArgb(24, 83, 182);
        public static readonly Color TealSoft = Color.FromArgb(24, 43, 67);
        public static readonly Color Green = Color.FromArgb(65, 211, 154);
        public static readonly Color Red = Color.FromArgb(255, 130, 147);
        public static readonly Color Surface = Color.FromArgb(17, 26, 43);
        public static readonly Color Field = Color.FromArgb(8, 15, 30);
        public static readonly Color Blue = Color.FromArgb(44, 126, 242);
        public static readonly Color Cyan = Color.FromArgb(73, 202, 255);
        public static readonly Color SurfaceAlt = Color.FromArgb(25, 34, 53);
        public static readonly Color StatusSurface = Color.FromArgb(27, 43, 62);
        public static readonly Color CardLine = Color.FromArgb(59, 75, 99);
        public static readonly Color LogInk = Color.FromArgb(190, 205, 225);
    }

    internal static class UiDrawing
    {
        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            int diameter = Math.Max(2, radius * 2);
            GraphicsPath path = new GraphicsPath();
            Rectangle arc = new Rectangle(bounds.Left, bounds.Top, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class SurfacePanel : Panel
    {
        private int _cornerRadius = 18;
        private Color _fillColor = UiColors.Surface;
        private Color _borderColor = UiColors.Line;
        private Color _gradientEndColor;

        public SurfacePanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(0, value); UpdateRegion(); Invalidate(); }
        }

        public Color FillColor
        {
            get { return _fillColor; }
            set { _fillColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public Color GradientEndColor
        {
            get { return _gradientEndColor; }
            set { _gradientEndColor = value; Invalidate(); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width < 2 || Height < 2) return;
            using (GraphicsPath path = UiDrawing.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), _cornerRadius))
                Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = UiDrawing.RoundedRectangle(bounds, _cornerRadius))
            using (Pen border = new Pen(_borderColor, 1f))
            {
                if (_gradientEndColor.A > 0)
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(bounds, _fillColor, _gradientEndColor, 0f))
                        e.Graphics.FillPath(fill, path);
                }
                else
                {
                    using (SolidBrush fill = new SolidBrush(_fillColor)) e.Graphics.FillPath(fill, path);
                }
                e.Graphics.DrawPath(border, path);
            }

            if (_cornerRadius > 4 && Width > 40)
            {
                using (Pen highlight = new Pen(Color.FromArgb(118, 255, 255, 255), 1f))
                    e.Graphics.DrawLine(highlight, _cornerRadius, 1, Width - _cornerRadius - 1, 1);
            }
        }
    }

    internal sealed class ModernButton : Button
    {
        private bool _hover;
        private bool _pressing;
        private bool _primary;
        private bool _textOnly;
        private int _cornerRadius = 23;

        public ModernButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = UiColors.Surface;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Primary
        {
            get { return _primary; }
            set { _primary = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public bool TextOnly
        {
            get { return _textOnly; }
            set { _textOnly = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressing = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) _pressing = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressing = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            Color fill = _primary ? UiColors.Teal : UiColors.SurfaceAlt;
            Color endFill = _primary ? Color.FromArgb(28, 105, 222) : UiColors.SurfaceAlt;
            if (!Enabled) { fill = _primary ? Color.FromArgb(59, 94, 145) : Color.FromArgb(32, 41, 57); endFill = fill; }
            else if (_pressing) { fill = _primary ? UiColors.TealDark : UiColors.TealSoft; endFill = fill; }
            else if (_hover) { fill = _primary ? Color.FromArgb(56, 142, 251) : UiColors.TealSoft; endFill = fill; }
            Color text = _primary ? Color.White : ForeColor;
            if (!Enabled) text = Color.FromArgb(156, 170, 175);

            using (GraphicsPath path = UiDrawing.RoundedRectangle(bounds, _cornerRadius))
            using (Pen border = new Pen(_primary ? Color.FromArgb(0, 0, 0, 0) : UiColors.Line, 1f))
            {
                if (!_textOnly && _primary && !_pressing && Enabled)
                {
                    using (LinearGradientBrush brush = new LinearGradientBrush(bounds, Color.FromArgb(53, 143, 255), endFill, 90f))
                        e.Graphics.FillPath(brush, path);
                }
                else if (!_textOnly)
                {
                    using (SolidBrush brush = new SolidBrush(fill)) e.Graphics.FillPath(brush, path);
                }
                if (!_textOnly && !_primary) e.Graphics.DrawPath(border, path);
                if (_primary && _hover && Enabled)
                {
                    using (Pen shine = new Pen(Color.FromArgb(105, 255, 255, 255), 1f))
                        e.Graphics.DrawLine(shine, 13, 1, Width - 14, 1);
                }
            }

            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            if (Focused && TabStop)
            {
                Rectangle focusBounds = new Rectangle(4, 4, Math.Max(1, Width - 9), Math.Max(1, Height - 9));
                using (GraphicsPath focusPath = UiDrawing.RoundedRectangle(focusBounds, 10))
                using (Pen focusPen = new Pen(_primary ? Color.FromArgb(180, 255, 255, 255) : UiColors.Teal, 1f))
                    e.Graphics.DrawPath(focusPen, focusPath);
            }
        }
    }

    internal sealed class StatusDot : Control
    {
        private Color _dotColor = UiColors.Teal;

        public StatusDot()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
        }

        public Color DotColor
        {
            get { return _dotColor; }
            set { _dotColor = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int size = Math.Min(Width, Height) - 4;
            if (size < 12) return;
            int left = (Width - size) / 2;
            int top = (Height - size) / 2;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(24, _dotColor)))
            using (SolidBrush center = new SolidBrush(UiColors.Surface))
            using (Pen ring = new Pen(Color.FromArgb(72, _dotColor), 5f))
            using (Pen arc = new Pen(_dotColor, 3f))
            using (Pen wifi = new Pen(_dotColor, 2.5f))
            using (SolidBrush dot = new SolidBrush(_dotColor))
            {
                e.Graphics.FillEllipse(halo, left, top, size, size);
                e.Graphics.FillEllipse(center, left + 7, top + 7, size - 14, size - 14);
                e.Graphics.DrawEllipse(ring, left + 5, top + 5, size - 10, size - 10);
                e.Graphics.DrawArc(arc, left + 2, top + 2, size - 4, size - 4, 205f, 245f);
                int cx = Width / 2;
                e.Graphics.DrawArc(wifi, cx - 13, top + size / 2 - 1, 26, 17, 205f, 130f);
                e.Graphics.DrawArc(wifi, cx - 8, top + size / 2 + 2, 16, 11, 205f, 130f);
                e.Graphics.FillEllipse(dot, cx - 2.5f, top + size / 2 + 14, 5f, 5f);
            }
        }
    }

    internal sealed class LogoBadge : Control
    {
        public LogoBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiDrawing.RoundedRectangle(bounds, 13))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds, Color.FromArgb(55, 145, 255), Color.FromArgb(24, 91, 213), 90f))
            using (Pen glyph = new Pen(Color.White, 1.8f))
            {
                e.Graphics.FillPath(fill, path);
                glyph.StartCap = LineCap.Round; glyph.EndCap = LineCap.Round;
                e.Graphics.DrawArc(glyph, 12, 12, 19, 15, 213, 114);
                e.Graphics.DrawArc(glyph, 15, 15, 13, 11, 213, 114);
                e.Graphics.FillEllipse(Brushes.White, 19, 26, 4, 4);
            }
        }
    }

    internal sealed class CueTextBox : TextBox
    {
        private const int EmSetCueBanner = 0x1501;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, string lParam);
        private string _cue;

        public string Cue
        {
            get { return _cue; }
            set { _cue = value; if (IsHandleCreated) SendMessage(Handle, EmSetCueBanner, new IntPtr(1), _cue); }
        }

        protected override void OnHandleCreated(System.EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!String.IsNullOrEmpty(_cue)) SendMessage(Handle, EmSetCueBanner, new IntPtr(1), _cue);
        }
    }

    internal sealed class CarrierPicker : Control
    {
        internal sealed class ItemCollection
        {
            private readonly List<object> _items = new List<object>();
            public int Count { get { return _items.Count; } }
            public object this[int index] { get { return _items[index]; } }
            public void AddRange(object[] items) { if (items != null) _items.AddRange(items); }
        }

        private int _selectedIndex = -1;
        private bool _hover;
        public readonly ItemCollection Items = new ItemCollection();

        public CarrierPicker()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = UiColors.Field;
            ForeColor = UiColors.Ink;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = "运营商";
            Font = new Font("Microsoft YaHei UI", 10f);
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int next = value < -1 || value >= Items.Count ? -1 : value;
                if (_selectedIndex == next) return;
                _selectedIndex = next;
                Invalidate();
                RaiseSelectedIndexChanged(EventArgs.Empty);
            }
        }

        public event EventHandler SelectedIndexChanged;

        private void RaiseSelectedIndexChanged(EventArgs e)
        {
            EventHandler handler = SelectedIndexChanged;
            if (handler != null) handler(this, e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); ShowChoices(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int count = Math.Max(1, Items.Count - 1);
                int current = _selectedIndex <= 0 ? (e.KeyCode == Keys.Down ? -1 : 0) : _selectedIndex - 1;
                current = (current + (e.KeyCode == Keys.Down ? 1 : count - 1)) % count;
                SelectedIndex = current + 1;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter || (e.Alt && e.KeyCode == Keys.Down))
            {
                ShowChoices(); e.Handled = true;
            }
        }

        private void ShowChoices()
        {
            if (!Enabled || Items.Count <= 1) return;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.BackColor = UiColors.SurfaceAlt;
            menu.ForeColor = UiColors.Ink;
            menu.Font = Font;
            menu.ShowImageMargin = false;
            for (int i = 1; i < Items.Count; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(Convert.ToString(Items[i]));
                item.Checked = index == _selectedIndex;
                item.Click += delegate { SelectedIndex = index; };
                menu.Items.Add(item);
            }
            menu.Closed += delegate
            {
                if (IsDisposed || Disposing || !IsHandleCreated)
                {
                    if (!menu.IsDisposed) menu.Dispose();
                    return;
                }

                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (!menu.IsDisposed) menu.Dispose();
                    });
                }
                catch (InvalidOperationException)
                {
                    if (!menu.IsDisposed) menu.Dispose();
                }
            };
            menu.Show(this, new Point(0, Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiDrawing.RoundedRectangle(bounds, 12))
            using (SolidBrush fill = new SolidBrush(Enabled ? BackColor : Color.FromArgb(24, 31, 45)))
            using (Pen border = new Pen(_hover ? UiColors.Teal : UiColors.Line, 1f))
            using (Pen chevron = new Pen(Enabled ? UiColors.Muted : UiColors.Faint, 1.6f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
                int mid = Width - 19;
                chevron.StartCap = LineCap.Round; chevron.EndCap = LineCap.Round;
                e.Graphics.DrawLine(chevron, mid - 4, Height / 2 - 2, mid, Height / 2 + 2);
                e.Graphics.DrawLine(chevron, mid, Height / 2 + 2, mid + 4, Height / 2 - 2);
            }
            string text = _selectedIndex >= 0 && _selectedIndex < Items.Count ? Convert.ToString(Items[_selectedIndex]) : "";
            TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(14, 1, Math.Max(1, Width - 45), Height - 2), Enabled ? ForeColor : UiColors.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (Focused)
            {
                using (GraphicsPath focus = UiDrawing.RoundedRectangle(new Rectangle(3, 3, Width - 7, Height - 7), 9))
                using (Pen pen = new Pen(UiColors.Cyan, 1f)) e.Graphics.DrawPath(pen, focus);
            }
        }
    }
}
