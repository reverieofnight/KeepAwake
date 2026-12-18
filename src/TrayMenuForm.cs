using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    /// <summary>
    /// An opaque, owner-drawn tray menu. ContextMenuStrip relies on a layered
    /// window; on some DWM / mixed-DPI setups its transparent edges can leave a
    /// shadow rectangle on screen after the menu closes. This form is never
    /// transparent or layered and explicitly removes CS_DROPSHADOW, so there is
    /// no shadow surface to leave behind.
    /// </summary>
    internal sealed class TrayMenuForm : Form
    {
        internal event Action ToggleRequested;
        internal event Action SettingsRequested;
        internal event Action AutoStartRequested;
        internal event Action ExitRequested;

        private sealed class Entry
        {
            internal string Text;
            internal bool Separator;
            internal bool Enabled = true;
            internal bool Bold;
            internal bool Checked;
            internal Action Action;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Font _font;
        private readonly Font _bold;
        private readonly float _scale;
        private int _hover = -1;
        private bool _autoStartChecked;

        // Sizes below are in 96-DPI logical pixels. The menu is fully opaque.
        private const int LogicalWidth = 322;
        private const int PadY = 7;
        private const int RowHeight = 38;
        private const int SeparatorHeight = 9;

        internal TrayMenuForm()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                _scale = Math.Max(1f, screen.DpiX / 96f);
            }
            _font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            _bold = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(31, 42, 58);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
            UpdateContent("", "", false);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle &= ~0x00020000;       // CS_DROPSHADOW
                cp.ExStyle &= ~0x00080000;          // WS_EX_LAYERED
                cp.Style = unchecked((cp.Style & ~0x00C00000) | (int)0x80000000); // WS_POPUP, no caption
                return cp;
            }
        }

        internal bool AutoStartChecked
        {
            get { return _autoStartChecked; }
        }

        internal void SetAutoStartChecked(bool value)
        {
            _autoStartChecked = value;
            if (_entries.Count > 4)
            {
                _entries[4].Checked = value;
            }
            Invalidate();
        }

        internal void UpdateContent(string toggleText, string statusText, bool autoStartChecked)
        {
            _autoStartChecked = autoStartChecked;
            _entries.Clear();
            _entries.Add(new Entry
            {
                Text = string.IsNullOrEmpty(toggleText) ? "暂停保持唤醒（跟随电源计划）" : toggleText,
                Action = delegate { Action fire = ToggleRequested; if (fire != null) fire(); }
            });
            _entries.Add(new Entry
            {
                Text = "打开设置…",
                Bold = true,
                Action = delegate { Action fire = SettingsRequested; if (fire != null) fire(); }
            });
            _entries.Add(new Entry { Separator = true });
            _entries.Add(new Entry
            {
                Text = string.IsNullOrEmpty(statusText) ? "状态：正在读取…" : statusText,
                Enabled = false
            });
            _entries.Add(new Entry
            {
                Text = "登录 Windows 后自动启动",
                Checked = autoStartChecked,
                Action = delegate { Action fire = AutoStartRequested; if (fire != null) fire(); }
            });
            _entries.Add(new Entry { Separator = true });
            _entries.Add(new Entry
            {
                Text = "退出 KeepAwake（恢复电源计划）",
                Action = delegate { Action fire = ExitRequested; if (fire != null) fire(); }
            });

            int height = PadY * 2;
            foreach (Entry entry in _entries)
            {
                height += entry.Separator ? SeparatorHeight : RowHeight;
            }
            ClientSize = new Size(S(LogicalWidth), S(height));
            using (GraphicsPath path = RoundedRectangle(new RectangleF(0, 0, Width, Height), S(10)))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
            if (_hover >= _entries.Count) _hover = -1;
            Invalidate();
        }

        internal void SetTexts(string toggleText, string statusText)
        {
            if (_entries.Count < 4) return;
            if (_entries[0].Text != toggleText)
            {
                _entries[0].Text = toggleText;
                Invalidate();
            }
            string formatted = "状态：" + statusText;
            if (_entries[3].Text != formatted)
            {
                _entries[3].Text = formatted;
                Invalidate();
            }
        }

        private int S(float logical)
        {
            return (int)Math.Round(logical * _scale);
        }

        private static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal void ShowNear(Point cursor)
        {
            UpdateLocation(cursor);
            Show();
            Activate();
            BringToFront();
            Invalidate();
        }

        private void UpdateLocation(Point cursor)
        {
            Screen screen = Screen.FromPoint(cursor);
            Rectangle area = screen.WorkingArea;
            // Align near the notification icon, keeping the whole opaque menu
            // inside the working area of whichever monitor owns the tray icon.
            int left = cursor.X - Width + S(16);
            int top = cursor.Y - Height - S(8);
            if (left < area.Left) left = area.Left;
            if (left + Width > area.Right) left = area.Right - Width;
            if (top < area.Top) top = area.Top;
            // If the taskbar is at the top, the cursor is above the working area;
            // in that case open below it instead of covering the notification icon.
            if (cursor.Y < area.Top) top = cursor.Y + S(16);
            if (top + Height > area.Bottom) top = area.Bottom - Height;
            Location = new Point(left, top);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Hide();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1)
            {
                _hover = -1;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit < 0) return;
            Entry entry = _entries[hit];
            if (!entry.Enabled || entry.Separator) return;
            Hide();
            if (entry.Action != null)
            {
                entry.Action();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Hide();
                e.Handled = true;
                return;
            }
            if (e.KeyCode != Keys.Down && e.KeyCode != Keys.Up) return;
            int step = e.KeyCode == Keys.Down ? 1 : -1;
            int index = _hover;
            for (int i = 0; i < _entries.Count; i++)
            {
                index = (index + step + _entries.Count) % _entries.Count;
                if (_entries[index].Enabled && !_entries[index].Separator)
                {
                    _hover = index;
                    Invalidate();
                    break;
                }
            }
            e.Handled = true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.KeyChar == '\r' && _hover >= 0 && _hover < _entries.Count)
            {
                Entry entry = _entries[_hover];
                if (entry.Enabled && !entry.Separator)
                {
                    e.Handled = true;
                    Hide();
                    if (entry.Action != null) entry.Action();
                }
            }
        }

        private int HitTest(Point point)
        {
            int y = S(PadY);
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                int h = S(entry.Separator ? SeparatorHeight : RowHeight);
                if (point.Y >= y && point.Y < y + h)
                {
                    return entry.Separator ? -1 : i;
                }
                y += h;
            }
            return -1;
        }

        private int RowTop(int wanted)
        {
            int y = S(PadY);
            for (int i = 0; i < wanted && i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                y += S(entry.Separator ? SeparatorHeight : RowHeight);
            }
            return y;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);

            for (int i = 0; i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                int y = RowTop(i);
                int h = S(entry.Separator ? SeparatorHeight : RowHeight);
                if (entry.Separator)
                {
                    using (Pen line = new Pen(Color.FromArgb(228, 233, 240), 1f))
                    {
                        g.DrawLine(line, S(12), y + h / 2f, Width - S(12), y + h / 2f);
                    }
                    continue;
                }

                bool highlighted = entry.Enabled && _hover == i;
                if (highlighted)
                {
                    using (SolidBrush hover = new SolidBrush(Color.FromArgb(232, 241, 255)))
                    using (GraphicsPath path = RoundedRectangle(new RectangleF(S(5), y + S(2), Width - S(10), h - S(4)), S(6)))
                    {
                        g.FillPath(hover, path);
                    }
                }

                Color color = entry.Enabled ? Color.FromArgb(31, 42, 58) : Color.FromArgb(139, 150, 166);
                using (SolidBrush textBrush = new SolidBrush(color))
                using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
                {
                    format.LineAlignment = StringAlignment.Center;
                    format.Trimming = StringTrimming.EllipsisCharacter;
                    RectangleF textRect = new RectangleF(S(18), y, Width - S(36), h);
                    g.DrawString(entry.Text, entry.Bold ? _bold : _font, textBrush, textRect, format);
                }

                if (entry.Checked)
                {
                    // Small blue check mark, drawn on the right so labels stay
                    // aligned with every other row.
                    using (Pen check = new Pen(Color.FromArgb(26, 115, 232), S(1.8f)))
                    {
                        check.StartCap = LineCap.Round;
                        check.EndCap = LineCap.Round;
                        check.LineJoin = LineJoin.Round;
                        PointF a = new PointF(Width - S(35), y + h / 2f + S(1));
                        PointF b = new PointF(Width - S(30), y + h / 2f + S(6));
                        PointF c = new PointF(Width - S(21), y + h / 2f - S(5));
                        g.DrawLines(check, new PointF[] { a, b, c });
                    }
                }
            }

            using (GraphicsPath outline = RoundedRectangle(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), S(10)))
            using (Pen border = new Pen(Color.FromArgb(206, 214, 226), 1f))
            {
                g.DrawPath(border, outline);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
                _bold.Dispose();
                Region old = Region;
                Region = null;
                if (old != null) old.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
