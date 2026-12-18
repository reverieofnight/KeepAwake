using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    /// <summary>
    /// Shared frame for the small, fully owner-drawn schedule inputs. Keeping the
    /// inputs in our own paint pipeline makes them crisp on light cards and
    /// available to the visual snapshot tests; all values still live in the same
    /// model applied immediately by the controller.
    /// </summary>
    internal abstract class DrawnInputBase : Control
    {
        protected static readonly Color InputInk = Color.FromArgb(24, 36, 54);
        protected static readonly Color InputMuted = Color.FromArgb(105, 120, 141);
        protected static readonly Color InputAccent = Color.FromArgb(24, 103, 224);
        protected static readonly Color InputBorder = Color.FromArgb(207, 219, 235);
        protected static readonly Color InputHoverBorder = Color.FromArgb(147, 177, 218);
        protected static readonly Color InputBack = Color.FromArgb(248, 250, 253);
        protected static readonly Color InputDisabledBack = Color.FromArgb(244, 247, 251);
        protected static readonly Color InputDisabledInk = Color.FromArgb(161, 174, 192);

        protected int _hoverButton; // -1 lower, 0 none, 1 upper.

        protected DrawnInputBase(Font font)
        {
            Font = font;
            TabStop = true;
            BackColor = Color.White;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            UpdateStyles();
        }

        protected bool IsButtonArea(Point point)
        {
            return point.X >= Width - 25 && point.X < Width - 1 && point.Y >= 1 && point.Y < Height - 1;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right
                || key == Keys.PageUp || key == Keys.PageDown || key == Keys.Home || key == Keys.End)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected bool IsUpperButton(Point point)
        {
            return point.Y < Height / 2;
        }

        protected void UpdateHover(Point point)
        {
            int next = 0;
            if (Enabled && IsButtonArea(point))
            {
                next = IsUpperButton(point) ? 1 : -1;
            }
            if (next != _hoverButton)
            {
                _hoverButton = next;
                Invalidate();
            }
            Cursor = Enabled && next != 0 ? Cursors.Hand : Cursors.IBeam;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverButton != 0)
            {
                _hoverButton = 0;
                Invalidate();
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _hoverButton = 0;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _hoverButton = 0;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            // OnPaint clears the slot with the white card colour before drawing.
        }

        protected void DrawFrame(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color back = Enabled ? InputBack : InputDisabledBack;
            Color border = !Enabled ? Color.FromArgb(222, 230, 240)
                : (Focused ? InputAccent : (_hoverButton != 0 ? InputHoverBorder : InputBorder));
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = RoundedRectangle(rect, Math.Min(8f, Height / 3f)))
            using (SolidBrush fill = new SolidBrush(back))
            using (Pen pen = new Pen(border, Focused ? 1.4f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            // Divider and spinner chevrons.
            float dividerX = Width - 25f;
            using (Pen divider = new Pen(Color.FromArgb(228, 235, 244), 1f))
            {
                g.DrawLine(divider, dividerX, 5f, dividerX, Height - 5f);
            }
            float half = (Height - 4f) / 2f;
            if (_hoverButton != 0 && Enabled)
            {
                RectangleF hot = _hoverButton > 0
                    ? new RectangleF(Width - 24f, 2.5f, 22f, half - 0.5f)
                    : new RectangleF(Width - 24f, 2f + half, 22f, half - 0.5f);
                using (GraphicsPath path = RoundedRectangle(hot, 4f))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(228, 239, 254)))
                {
                    g.FillPath(fill, path);
                }
            }
            Color arrow = !Enabled ? Color.FromArgb(185, 196, 212)
                : (_hoverButton != 0 ? InputAccent : Color.FromArgb(106, 127, 156));
            float cx = Width - 13f;
            float cy = Height / 2f;
            using (Pen pen = new Pen(arrow, 1.55f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 4f, cy - 4f), new PointF(cx, cy - 8f), new PointF(cx + 4f, cy - 4f)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 4f, cy + 4f), new PointF(cx, cy + 8f), new PointF(cx + 4f, cy + 4f)
                });
            }
        }

        protected static GraphicsPath RoundedRectangle(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (d <= 0.1f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>A rounded numeric field with spinner arrows, wheel and typed entry.</summary>
    internal sealed class StepperInput : DrawnInputBase
    {
        private int _minimum;
        private int _maximum = 99;
        private int _value;
        private bool _typing;
        private string _typed = string.Empty;
        private int _minDigits = 1;

        internal event EventHandler ValueChanged;

        internal StepperInput(Font font) : base(font)
        {
        }

        internal int Minimum
        {
            get { return _minimum; }
            set { _minimum = value; if (_value < value) Value = value; }
        }

        internal int Maximum
        {
            get { return _maximum; }
            set { _maximum = Math.Max(_minimum, value); if (_value > _maximum) Value = _maximum; }
        }

        internal int MinimumDigits
        {
            get { return _minDigits; }
            set { _minDigits = Math.Max(1, Math.Min(4, value)); Invalidate(); }
        }

        internal int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_minimum, Math.Min(_maximum, value));
                if (clamped == _value)
                {
                    return;
                }
                _value = clamped;
                _typing = false;
                _typed = string.Empty;
                Invalidate();
                EventHandler handler = ValueChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        private void ChangeBy(int delta)
        {
            _typing = false;
            _typed = string.Empty;
            Value = Math.Max(_minimum, Math.Min(_maximum, _value + delta));
            Invalidate();
        }

        private void CommitTyped()
        {
            if (!_typing)
            {
                return;
            }
            string text = _typed;
            _typing = false;
            _typed = string.Empty;
            if (text.Length > 0)
            {
                int parsed;
                if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out parsed))
                {
                    Value = Math.Max(_minimum, Math.Min(_maximum, parsed));
                }
            }
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left)
            {
                return;
            }
            Focus();
            if (IsButtonArea(e.Location))
            {
                ChangeBy(IsUpperButton(e.Location) ? 1 : -1);
            }
            else
            {
                // The first typed digit replaces the current value. Clicking the
                // field itself keeps a pending entry only when one is in progress.
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            UpdateHover(e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Enabled && e.Delta != 0)
            {
                ChangeBy(e.Delta > 0 ? 1 : -1);
            }
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!Enabled)
            {
                base.OnKeyPress(e);
                return;
            }
            if (char.IsDigit(e.KeyChar))
            {
                if (!_typing)
                {
                    _typed = string.Empty;
                    _typing = true;
                }
                string candidate = _typed + e.KeyChar;
                int parsed;
                int maxDigits = Math.Max(2, _maximum.ToString(CultureInfo.InvariantCulture).Length);
                if (candidate.Length <= maxDigits
                    && int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
                    && parsed <= _maximum)
                {
                    _typed = candidate;
                    Invalidate();
                }
                e.Handled = true;
                return;
            }
            if (e.KeyChar == '\b')
            {
                if (_typing && _typed.Length > 0)
                {
                    _typed = _typed.Substring(0, _typed.Length - 1);
                    if (_typed.Length == 0)
                    {
                        _typing = false;
                    }
                    Invalidate();
                }
                e.Handled = true;
                return;
            }
            base.OnKeyPress(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled)
            {
                base.OnKeyDown(e);
                return;
            }
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                CommitTyped();
                ChangeBy(e.KeyCode == Keys.Up ? 1 : -1);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown)
            {
                CommitTyped();
                ChangeBy(e.KeyCode == Keys.PageUp ? 10 : -10);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
            {
                CommitTyped();
                Value = e.KeyCode == Keys.Home ? _minimum : _maximum;
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                CommitTyped();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            CommitTyped();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            DrawFrame(g);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            string text = _typing && _typed.Length > 0
                ? _typed
                : _value.ToString(_minDigits == 2 ? "D2" : "D", CultureInfo.InvariantCulture);
            Rectangle textRect = new Rectangle(7, 0, Width - 25 - 8, Height);
            TextRenderer.DrawText(g, text, Font, textRect, Enabled ? InputInk : InputDisabledInk,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
                | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// A date or time field. Click a segment (or use Left/Right) and change it
    /// with the arrows, the mouse wheel, Up/Down, or typed digits.
    /// </summary>
    internal sealed class DateTimeInput : DrawnInputBase
    {
        private readonly bool _dateMode;
        private DateTime _value;
        private int _active;
        private bool _typing;
        private string _typed = string.Empty;
        private const int TextLeft = 11;
        private const int ButtonWidth = 25;

        internal event EventHandler ValueChanged;

        internal DateTimeInput(Font font, bool dateMode) : base(font)
        {
            _dateMode = dateMode;
            _active = dateMode ? 2 : 1;
            _value = dateMode ? DateTime.Today : new DateTime(2000, 1, 1, 0, 0, 0);
        }

        internal DateTime Value
        {
            get { return _value; }
            set
            {
                DateTime next = value;
                if (_dateMode)
                {
                    next = next.Date;
                }
                if (next == _value)
                {
                    return;
                }
                _value = next;
                _typing = false;
                _typed = string.Empty;
                Invalidate();
                EventHandler handler = ValueChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        private int SegmentCount { get { return _dateMode ? 3 : 2; } }

        private int MaxTypedLength
        {
            get { return _dateMode && _active == 0 ? 4 : 2; }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left)
            {
                return;
            }
            Focus();
            if (IsButtonArea(e.Location))
            {
                CommitTyped();
                Advance((IsUpperButton(e.Location) ? 1 : -1) * 1, false);
                return;
            }
            using (Graphics g = CreateGraphics())
            {
                int[] starts;
                int[] widths;
                LayoutTokens(g, out starts, out widths);
                int segment = -1;
                for (int i = 0; i < starts.Length; i++)
                {
                    if (e.X >= starts[i] && e.X < starts[i] + widths[i])
                    {
                        segment = i;
                        break;
                    }
                }
                if (segment >= 0)
                {
                    int mapped = MapTokenToSegment(segment);
                    if (mapped >= 0)
                    {
                        _active = mapped;
                    }
                    else if (segment > ActiveTokenIndex())
                    {
                        _active = Math.Min(SegmentCount - 1, _active + 1);
                    }
                    else if (segment < ActiveTokenIndex())
                    {
                        _active = Math.Max(0, _active - 1);
                    }
                }
                // A click in the padding keeps the last selected segment.
            }
            _typing = false;
            _typed = string.Empty;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            UpdateHover(e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Enabled && e.Delta != 0)
            {
                CommitTyped();
                Advance(e.Delta > 0 ? 1 : -1, false);
            }
        }

        private int ActiveTokenIndex()
        {
            return _active * 2;
        }

        private int MapTokenToSegment(int tokenIndex)
        {
            if ((tokenIndex & 1) == 0)
            {
                return Math.Min(SegmentCount - 1, tokenIndex / 2);
            }
            return -1;
        }

        private string[] TokenTexts()
        {
            if (_dateMode)
            {
                string year = _value.ToString("yyyy", CultureInfo.InvariantCulture);
                string month = _value.ToString("MM", CultureInfo.InvariantCulture);
                string day = _value.ToString("dd", CultureInfo.InvariantCulture);
                if (_typing)
                {
                    if (_active == 0) year = _typed;
                    else if (_active == 1) month = _typed;
                    else day = _typed;
                }
                return new[] { year, "-", month, "-", day };
            }
            string hour = _value.ToString("HH", CultureInfo.InvariantCulture);
            string minute = _value.ToString("mm", CultureInfo.InvariantCulture);
            if (_typing)
            {
                if (_active == 0) hour = _typed;
                else minute = _typed;
            }
            return new[] { hour, ":", minute };
        }

        private void LayoutTokens(Graphics g, out int[] starts, out int[] widths)
        {
            string[] tokens = TokenTexts();
            starts = new int[tokens.Length];
            widths = new int[tokens.Length];
            int x = TextLeft;
            for (int i = 0; i < tokens.Length; i++)
            {
                int width = TextRenderer.MeasureText(g, tokens[i], Font, new Size(1000, 100),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                starts[i] = x;
                widths[i] = Math.Max(width, tokens[i] == "-" || tokens[i] == ":" ? 5 : width);
                x += widths[i];
            }
        }

        private void Advance(int delta, bool moveSegment)
        {
            if (moveSegment)
            {
                _active = Math.Max(0, Math.Min(SegmentCount - 1, _active + delta));
                _typing = false;
                _typed = string.Empty;
                Invalidate();
                return;
            }
            try
            {
                DateTime next = _value;
                if (_dateMode)
                {
                    if (_active == 0) next = next.AddYears(delta);
                    else if (_active == 1) next = next.AddMonths(delta);
                    else next = next.AddDays(delta);
                }
                else
                {
                    if (_active == 0) next = next.AddHours(delta);
                    else next = next.AddMinutes(delta);
                }
                Value = next;
            }
            catch (ArgumentOutOfRangeException)
            {
                // Reaching the calendar limits simply stops further changes.
            }
        }

        private bool TryParseSegment(string text, out int number)
        {
            number = 0;
            return text.Length > 0 && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }

        private void CommitTyped()
        {
            if (!_typing)
            {
                return;
            }
            string text = _typed;
            _typing = false;
            _typed = string.Empty;
            int n;
            if (!TryParseSegment(text, out n))
            {
                Invalidate();
                return;
            }
            try
            {
                if (_dateMode)
                {
                    if (_active == 0)
                    {
                        if (n < 1 || n > 9999) return;
                        _active = 1;
                        Value = new DateTime(n, _value.Month, Math.Min(_value.Day, DateTime.DaysInMonth(n, _value.Month)),
                            _value.Hour, _value.Minute, 0, _value.Kind);
                    }
                    else if (_active == 1)
                    {
                        if (n < 1 || n > 12) return;
                        _active = 2;
                        Value = new DateTime(_value.Year, n, Math.Min(_value.Day, DateTime.DaysInMonth(_value.Year, n)),
                            _value.Hour, _value.Minute, 0, _value.Kind);
                    }
                    else
                    {
                        if (n < 1 || n > DateTime.DaysInMonth(_value.Year, _value.Month)) return;
                        Value = new DateTime(_value.Year, _value.Month, n, _value.Hour, _value.Minute, 0, _value.Kind);
                    }
                }
                else
                {
                    if (_active == 0)
                    {
                        if (n < 0 || n > 23) return;
                        _active = 1;
                        Value = new DateTime(_value.Year, _value.Month, _value.Day, n, _value.Minute, 0, _value.Kind);
                    }
                    else
                    {
                        if (n < 0 || n > 59) return;
                        Value = new DateTime(_value.Year, _value.Month, _value.Day, _value.Hour, n, 0, _value.Kind);
                    }
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                // Ignore a value the calendar cannot represent.
            }
            Invalidate();
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!Enabled)
            {
                base.OnKeyPress(e);
                return;
            }
            if (char.IsDigit(e.KeyChar))
            {
                if (!_typing)
                {
                    _typed = string.Empty;
                    _typing = true;
                }
                string candidate = _typed + e.KeyChar;
                int parsed;
                int limit = _dateMode && _active == 0 ? 9999 : (_dateMode && _active == 1 ? 12
                    : (_dateMode ? DateTime.DaysInMonth(_value.Year, _value.Month) : (_active == 0 ? 23 : 59)));
                if (candidate.Length <= MaxTypedLength
                    && int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
                    && parsed <= limit)
                {
                    _typed = candidate;
                    Invalidate();
                    if (_typed.Length == MaxTypedLength)
                    {
                        CommitTyped();
                    }
                }
                e.Handled = true;
                return;
            }
            if (e.KeyChar == '\b')
            {
                if (_typing && _typed.Length > 0)
                {
                    _typed = _typed.Substring(0, _typed.Length - 1);
                    if (_typed.Length == 0) _typing = false;
                    Invalidate();
                }
                e.Handled = true;
                return;
            }
            base.OnKeyPress(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled)
            {
                base.OnKeyDown(e);
                return;
            }
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                CommitTyped();
                Advance(e.KeyCode == Keys.Up ? 1 : -1, false);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                CommitTyped();
                Advance(e.KeyCode == Keys.Right ? 1 : -1, true);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                CommitTyped();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            CommitTyped();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            DrawFrame(g);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string[] tokens = TokenTexts();
            int[] starts;
            int[] widths;
            LayoutTokens(g, out starts, out widths);
            int activeToken = _active * 2;
            TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine
                | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            for (int i = 0; i < tokens.Length; i++)
            {
                bool digit = (i & 1) == 0;
                bool selected = digit && i == activeToken && Enabled && Focused;
                Color color = !Enabled ? InputDisabledInk
                    : (digit ? (selected ? InputAccent : InputInk) : InputMuted);
                Rectangle cell = new Rectangle(starts[i], 0, Math.Max(1, widths[i]), Height);
                if (selected)
                {
                    RectangleF highlight = new RectangleF(starts[i] - 2f, Height / 2f - 11f, widths[i] + 4f, 22f);
                    using (GraphicsPath path = RoundedRectangle(highlight, 5f))
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(225, 238, 255)))
                    {
                        g.FillPath(fill, path);
                    }
                }
                TextRenderer.DrawText(g, tokens[i], Font, cell, color, flags);
            }
        }
    }
}
