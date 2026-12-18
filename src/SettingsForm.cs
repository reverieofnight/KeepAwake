using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    /// <summary>
    /// Self-drawn settings window. Every valid click or committed value is applied
    /// immediately through the same controller used by the tray menu; there is no
    /// separate draft that must be saved.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private const int LogicalWidth = 880;
        private const int LogicalHeight = 804;
        private const string DisplayVersion = "2.4.2";

        private static readonly Color PageBack = Color.FromArgb(245, 248, 252);
        private static readonly Color Ink = Color.FromArgb(24, 36, 54);
        private static readonly Color SubInk = Color.FromArgb(96, 111, 132);
        private static readonly Color Accent = Color.FromArgb(24, 103, 224);
        private static readonly Color AccentHover = Color.FromArgb(19, 89, 203);
        private static readonly Color CardBorder = Color.FromArgb(224, 232, 241);
        private static readonly Color Divider = Color.FromArgb(232, 238, 246);
        private static readonly Color SwitchOff = Color.FromArgb(195, 205, 218);
        private static readonly Color Teal = Color.FromArgb(15, 137, 111);
        private static readonly Color ErrorRed = Color.FromArgb(190, 48, 54);

        private readonly AwakeController _controller;
        private readonly float _s;
        private readonly Font _fontTitle;
        private readonly Font _fontSubtitle;
        private readonly Font _fontVersion;
        private readonly Font _fontHeroTitle;
        private readonly Font _fontHeroBody;
        private readonly Font _fontBadge;
        private readonly Font _fontCardTitle;
        private readonly Font _fontCardDesc;
        private readonly Font _fontModeTitle;
        private readonly Font _fontModeDesc;
        private readonly Font _fontPill;
        private readonly Font _fontButton;
        private readonly Font _fontFooter;
        private readonly Font _fontControl;

        private readonly StepperInput _hours;
        private readonly StepperInput _minutes;
        private readonly DateTimeInput _date;
        private readonly DateTimeInput _time;
        private readonly ToolTip _toolTip;
        private readonly Timer _noticeTimer;

        private AwakeSettings _draft;
        private AwakeSettings _controllerSettings;
        private bool _syncing;
        private bool _applying;
        private int _hoverMode = -1;
        private bool _hoverEnabled;
        private bool _hoverScreen;
        private bool _hoverClose;
        private string _notice = string.Empty;
        private Color _noticeColor = SubInk;

        private RectangleF _headerRect;
        private RectangleF _heroRect;
        private RectangleF _modesRect;
        private RectangleF _scheduleRect;
        private RectangleF _screenRect;
        private RectangleF _hintRect;
        private RectangleF _enabledToggleRect;
        private RectangleF _screenToggleRect;
        private RectangleF _closeRect;
        private readonly RectangleF[] _modeRects = new RectangleF[4];

        internal SettingsForm(AwakeController controller)
        {
            if (controller == null)
            {
                throw new ArgumentNullException("controller");
            }
            _controller = controller;
            _draft = controller.CurrentSettings;
            _controllerSettings = _draft.Clone();
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                _s = Math.Max(1f, screen.DpiX / 96f);
            }

            _fontTitle = CreateFont(34f, FontStyle.Bold);
            _fontSubtitle = CreateFont(14.6f, FontStyle.Regular);
            _fontVersion = CreateFont(12.8f, FontStyle.Regular);
            _fontHeroTitle = CreateFont(19.5f, FontStyle.Bold);
            _fontHeroBody = CreateFont(14.5f, FontStyle.Regular);
            _fontBadge = CreateFont(12.5f, FontStyle.Bold);
            _fontCardTitle = CreateFont(17.2f, FontStyle.Bold);
            _fontCardDesc = CreateFont(14.2f, FontStyle.Regular);
            _fontModeTitle = CreateFont(15.8f, FontStyle.Bold);
            _fontModeDesc = CreateFont(13.8f, FontStyle.Regular);
            _fontPill = CreateFont(12.5f, FontStyle.Regular);
            _fontButton = CreateFont(15.2f, FontStyle.Bold);
            _fontFooter = CreateFont(13.5f, FontStyle.Regular);
            _fontControl = new Font("Segoe UI", 18f * _s, FontStyle.Regular, GraphicsUnit.Pixel);

            Text = "KeepAwake 设置";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = PageBack;
            ForeColor = Ink;
            Font = _fontFooter;
            ClientSize = new Size(S(LogicalWidth), S(LogicalHeight));
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
            try
            {
                Icon = new Icon(GetType().Assembly.GetManifestResourceStream("KeepAwakeTray.Resources.awake.ico"));
            }
            catch
            {
                // The window icon is cosmetic; the embedded tray icon remains available.
            }

            _hours = new StepperInput(_fontControl);
            _hours.Minimum = 0;
            _hours.Maximum = AwakeSettings.MaximumHours;
            _hours.MinimumDigits = 2;
            _hours.Name = "HoursInput";
            _hours.AccessibleName = "保持时长的小时数";
            _hours.ValueChanged += delegate { OnDurationChanged(); };

            _minutes = new StepperInput(_fontControl);
            _minutes.Minimum = 0;
            _minutes.Maximum = AwakeSettings.MaximumMinutes;
            _minutes.MinimumDigits = 2;
            _minutes.Name = "MinutesInput";
            _minutes.AccessibleName = "保持时长的分钟数";
            _minutes.ValueChanged += delegate { OnDurationChanged(); };

            _date = new DateTimeInput(_fontControl, true);
            _date.Name = "ExpiryDateInput";
            _date.AccessibleName = "到期日期";
            _date.ValueChanged += delegate { OnExpiryPickersChanged(); };

            _time = new DateTimeInput(_fontControl, false);
            _time.Name = "ExpiryTimeInput";
            _time.AccessibleName = "到期时间";
            _time.ValueChanged += delegate { OnExpiryPickersChanged(); };

            Controls.Add(_hours);
            Controls.Add(_minutes);
            Controls.Add(_date);
            Controls.Add(_time);

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 450;
            _toolTip.ReshowDelay = 100;
            _toolTip.SetToolTip(_hours, "点击右侧上下箭头、滚动鼠标滚轮或按上下方向键调整；也可直接输入数字。");
            _toolTip.SetToolTip(_minutes, "点击右侧上下箭头、滚动鼠标滚轮或按上下方向键调整；也可直接输入数字。");
            _toolTip.SetToolTip(_date, "点击年、月或日，再用右侧箭头、鼠标滚轮或方向键调整；也可直接输入数字。");
            _toolTip.SetToolTip(_time, "点击小时或分钟，再用右侧箭头、鼠标滚轮或方向键调整；也可直接输入数字。");

            _noticeTimer = new Timer();
            _noticeTimer.Interval = 3500;
            _noticeTimer.Tick += delegate
            {
                _noticeTimer.Stop();
                _notice = string.Empty;
                InvalidateFooter();
            };

            _controller.StateChanged += OnControllerStateChanged;
            _controller.Expired += OnControllerExpired;

            SyncControlsFromDraft();
            UpdateLayout();
            UpdateValidationAndFooter();
        }

        private int S(float logicalPixels)
        {
            return (int)Math.Round(logicalPixels * _s);
        }

        private Font CreateFont(float logicalPixels, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", logicalPixels * _s, style, GraphicsUnit.Pixel);
        }

        private int MainX { get { return S(32); } }
        private int MainWidth { get { return ClientSize.Width - MainX - S(32); } }
        private int FooterY { get { return ClientSize.Height - S(16) - S(40); } }

        private bool ShowSchedule
        {
            get { return _draft.Enabled && (_draft.Mode == AwakeMode.Timed || _draft.Mode == AwakeMode.Expires); }
        }

        private void UpdateLayout()
        {
            int mainX = MainX;
            int width = MainWidth;
            _headerRect = new RectangleF(mainX, S(20), width, S(90));
            _heroRect = new RectangleF(mainX, _headerRect.Bottom + S(10), width, S(82));
            _modesRect = new RectangleF(mainX, _heroRect.Bottom + S(10), width, S(282));
            _enabledToggleRect = new RectangleF(mainX + width - S(24) - S(48), _modesRect.Y + S(18), S(48), S(28));

            int rowTop = (int)_modesRect.Y + S(80);
            for (int i = 0; i < 4; i++)
            {
                _modeRects[i] = new RectangleF(mainX + S(12), rowTop + S(48) * i, width - S(24), S(48));
            }

            float nextTop = _modesRect.Bottom + S(8);
            if (ShowSchedule)
            {
                _scheduleRect = new RectangleF(mainX, nextTop, width, S(72));
                nextTop = _scheduleRect.Bottom + S(8);
            }
            else
            {
                _scheduleRect = RectangleF.Empty;
            }
            _screenRect = new RectangleF(mainX, nextTop, width, S(78));
            _screenToggleRect = new RectangleF(mainX + width - S(24) - S(48), nextTop + S(21), S(48), S(28));
            _hintRect = new RectangleF(mainX, _screenRect.Bottom + S(10), width, S(56));

            _closeRect = new RectangleF(ClientSize.Width - S(32) - S(90), FooterY, S(90), S(40));

            LayoutScheduleControls();
            Invalidate();
        }

        private void LayoutScheduleControls()
        {
            if (_hours == null)
            {
                return;
            }
            bool isTimed = ShowSchedule && _draft.Mode == AwakeMode.Timed;
            bool isExpires = ShowSchedule && _draft.Mode == AwakeMode.Expires;
            _hours.Visible = isTimed;
            _minutes.Visible = isTimed;
            _date.Visible = isExpires;
            _time.Visible = isExpires;
            if (!ShowSchedule)
            {
                return;
            }

            int top = (int)_scheduleRect.Y;
            int height = S(34);
            int y = top + (S(72) - height) / 2;
            if (isTimed)
            {
                int hoursWidth = S(64);
                int minutesWidth = S(64);
                int labelGap = S(8);
                int groupGap = S(16);
                int groupWidth = hoursWidth + labelGap + S(32) + groupGap + minutesWidth + labelGap + S(38);
                int start = (int)_scheduleRect.Right - S(24) - groupWidth;
                _hours.SetBounds(start, y, hoursWidth, height);
                _minutes.SetBounds(start + hoursWidth + labelGap + S(32) + groupGap, y, minutesWidth, height);
            }
            else if (isExpires)
            {
                int labelWidth = S(32);
                int labelGap = S(6);
                int dateWidth = S(146);
                int timeWidth = S(90);
                int groupGap = S(16);
                int groupWidth = labelWidth + labelGap + dateWidth + groupGap + labelWidth + labelGap + timeWidth;
                int start = (int)_scheduleRect.Right - S(24) - groupWidth;
                _date.SetBounds(start + labelWidth + labelGap, y, dateWidth, height);
                _time.SetBounds(start + labelWidth + labelGap + dateWidth + groupGap + labelWidth + labelGap,
                    y, timeWidth, height);
            }
            bool controlsEnabled = _draft.Enabled;
            _hours.Enabled = controlsEnabled;
            _minutes.Enabled = controlsEnabled;
            _date.Enabled = controlsEnabled;
            _time.Enabled = controlsEnabled;
        }

        private void SyncControlsFromDraft()
        {
            _syncing = true;
            try
            {
                _hours.Value = Math.Max(_hours.Minimum, Math.Min(_hours.Maximum, _draft.IntervalHours));
                _minutes.Value = Math.Max(_minutes.Minimum, Math.Min(_minutes.Maximum, _draft.IntervalMinutes));
                if (_draft.ExpireAt.Year < 2)
                {
                    _draft.ExpireAt = DateTime.Now.AddHours(1);
                }
                _date.Value = _draft.ExpireAt.Date;
                _time.Value = new DateTime(2000, 1, 1, _draft.ExpireAt.Hour, _draft.ExpireAt.Minute, 0, DateTimeKind.Local);
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Settings controls sync warning | " + ex.Message);
            }
            finally
            {
                _syncing = false;
            }
        }

        private static DateTime RoundedFutureExpiry()
        {
            DateTime value = DateTime.Now.AddHours(1).AddSeconds(1);
            int remainder = value.Minute % 5;
            if (remainder != 0)
            {
                value = value.AddMinutes(5 - remainder);
            }
            return new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, DateTimeKind.Local);
        }

        private string ValidationMessage()
        {
            if (!_draft.Enabled)
            {
                return string.Empty;
            }
            if (_draft.Mode == AwakeMode.Timed && _draft.IntervalTotalMinutes < 1)
            {
                return "定时时长至少为 1 分钟。";
            }
            if (_draft.Mode == AwakeMode.Expires && _draft.ExpireAt <= DateTime.Now)
            {
                return "到期时间必须晚于当前时间。";
            }
            return string.Empty;
        }

        private void UpdateValidationAndFooter()
        {
            string validation = ValidationMessage();
            if (validation.Length > 0)
            {
                _notice = validation;
                _noticeColor = ErrorRed;
            }
            InvalidateFooter();
        }

        private void InvalidateFooter()
        {
            if (!IsDisposed)
            {
                int top = FooterY - S(8);
                Invalidate(new Rectangle(0, top, ClientSize.Width, ClientSize.Height - top));
            }
        }

        private void InvalidateSchedule()
        {
                Invalidate(new Rectangle(MainX, S(198), MainWidth, S(530)));
        }

        private void OnDurationChanged()
        {
            if (_syncing)
            {
                return;
            }
            _draft.IntervalHours = _hours.Value;
            _draft.IntervalMinutes = _minutes.Value;
            CommitDraft();
        }

        private void OnExpiryPickersChanged()
        {
            if (_syncing)
            {
                return;
            }
            _draft.ExpireAt = DateTime.SpecifyKind(
                _date.Value.Date + _time.Value.TimeOfDay, DateTimeKind.Local);
            CommitDraft();
        }

        private void OnControllerStateChanged(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                return;
            }
            if (!_applying)
            {
                AwakeSettings current = _controller.CurrentSettings;
                if (!SameSettings(_controllerSettings, current))
                {
                    _controllerSettings = current.Clone();
                    _draft = current;
                    _notice = string.Empty;
                    _noticeTimer.Stop();
                    SyncControlsFromDraft();
                    UpdateLayout();
                    UpdateValidationAndFooter();
                }
            }
            Invalidate();
        }

        private void OnControllerExpired(object sender, AwakeExpiredEventArgs e)
        {
            if (IsDisposed)
            {
                return;
            }
            _controllerSettings = _controller.CurrentSettings;
            _draft = _controllerSettings.Clone();
            SyncControlsFromDraft();
            UpdateLayout();
            _notice = e.Message;
            _noticeColor = Teal;
            _noticeTimer.Stop();
            _noticeTimer.Start();
            InvalidateFooter();
            Invalidate();
        }

        private static bool SameSettings(AwakeSettings a, AwakeSettings b)
        {
            return a.Enabled == b.Enabled && a.Mode == b.Mode
                && a.KeepScreenOn == b.KeepScreenOn
                && a.IntervalHours == b.IntervalHours && a.IntervalMinutes == b.IntervalMinutes
                && a.ExpireAt == b.ExpireAt;
        }

        private void ToggleEnabled()
        {
            if (!_draft.Enabled)
            {
                if (_draft.Mode == AwakeMode.Expires && _draft.ExpireAt <= DateTime.Now)
                {
                    _draft.ExpireAt = RoundedFutureExpiry();
                    SyncControlsFromDraft();
                }
                if (_draft.Mode == AwakeMode.Timed && _draft.IntervalTotalMinutes < 1)
                {
                    _draft.IntervalHours = 1;
                    _draft.IntervalMinutes = 0;
                    SyncControlsFromDraft();
                }
                _draft.Enabled = true;
            }
            else
            {
                _draft.Enabled = false;
            }
            CommitDraft();
        }

        private void SelectMode(int index)
        {
            if (!_draft.Enabled || index < 0 || index > 3)
            {
                return;
            }
            AwakeMode mode = (AwakeMode)index;
            if (_draft.Mode == mode)
            {
                return;
            }
            if (mode == AwakeMode.Expires && _draft.ExpireAt <= DateTime.Now)
            {
                _draft.ExpireAt = RoundedFutureExpiry();
            }
            _draft.Mode = mode;
            CommitDraft();
        }

        private void ToggleScreen()
        {
            if (!_draft.Enabled)
            {
                return;
            }
            _draft.KeepScreenOn = !_draft.KeepScreenOn;
            CommitDraft();
        }

        /// <summary>
        /// Persists and activates the edited settings at once. An invalid
        /// intermediate value (for example 0h 0m while editing) stays visible
        /// with an inline explanation and never replaces the last valid state.
        /// </summary>
        private bool CommitDraft()
        {
            string validation = ValidationMessage();
            _noticeTimer.Stop();
            if (validation.Length > 0)
            {
                _notice = validation;
                _noticeColor = ErrorRed;
                InvalidateFooter();
                Invalidate();
                return false;
            }
            _applying = true;
            try
            {
                _controller.ApplySettings(_draft);
                AwakeSettings current = _controller.CurrentSettings;
                _draft = current;
                _controllerSettings = current.Clone();
                _notice = "已生效并自动保存。";
                _noticeColor = Teal;
                SyncControlsFromDraft();
                UpdateLayout();
                _noticeTimer.Start();
                return true;
            }
            catch (Exception ex)
            {
                _notice = "无法应用设置：" + ex.Message;
                _noticeColor = ErrorRed;
                ActivityLog.Write("Settings apply failed | " + ex);
                AwakeSettings actual = _controller.CurrentSettings;
                if (!SameSettings(actual, _controllerSettings))
                {
                    _controllerSettings = actual.Clone();
                    _draft = actual;
                    SyncControlsFromDraft();
                    UpdateLayout();
                }
                return false;
            }
            finally
            {
                _applying = false;
                InvalidateFooter();
                Invalidate();
            }
        }

        internal void CloseWithoutPrompt()
        {
            Close();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int newMode = HitMode(e.Location);
            bool newEnabled = _enabledToggleRect.Contains(e.Location);
            bool newScreen = _draft.Enabled && _screenToggleRect.Contains(e.Location);
            bool newClose = _closeRect.Contains(e.Location);
            if (newMode != _hoverMode || newEnabled != _hoverEnabled || newScreen != _hoverScreen
                || newClose != _hoverClose)
            {
                _hoverMode = newMode;
                _hoverEnabled = newEnabled;
                _hoverScreen = newScreen;
                _hoverClose = newClose;
                Cursor = (newEnabled || newScreen || newMode >= 0 || newClose)
                    ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverMode = -1;
            _hoverEnabled = false;
            _hoverScreen = false;
            _hoverClose = false;
            Cursor = Cursors.Default;
            Invalidate();
        }

        private int HitMode(Point point)
        {
            if (!_draft.Enabled)
            {
                return -1;
            }
            for (int i = 0; i < _modeRects.Length; i++)
            {
                if (_modeRects[i].Contains(point))
                {
                    return i;
                }
            }
            return -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (_enabledToggleRect.Contains(e.Location))
            {
                ToggleEnabled();
                return;
            }
            int mode = HitMode(e.Location);
            if (mode >= 0)
            {
                SelectMode(mode);
                return;
            }
            if (_screenToggleRect.Contains(e.Location))
            {
                ToggleScreen();
                return;
            }
            if (_closeRect.Contains(e.Location))
            {
                Close();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (SolidBrush page = new SolidBrush(PageBack))
            {
                g.FillRectangle(page, ClientRectangle);
            }
            DrawHeader(g);
            AwakeSnapshot snapshot = _controller.GetSnapshot();
            DrawHero(g, snapshot);
            DrawModesCard(g, snapshot);
            if (ShowSchedule)
            {
                DrawScheduleCard(g);
            }
            DrawScreenCard(g, snapshot);
            DrawHint(g);
            DrawFooter(g);
        }

        private void DrawHeader(Graphics g)
        {
            // The former sidebar's brand treatment now serves as the page header.
            using (GraphicsPath path = RoundedRectangle(_headerRect, S(18)))
            using (LinearGradientBrush brush = new LinearGradientBrush(
                Rectangle.Round(_headerRect), Color.FromArgb(12, 27, 49), Color.FromArgb(21, 49, 86), 12f))
            {
                g.FillPath(brush, path);
            }

            float logoX = _headerRect.X + S(28);
            float logoY = _headerRect.Y + S(19);
            RectangleF logo = new RectangleF(logoX, logoY, S(52), S(52));
            using (LinearGradientBrush brush = new LinearGradientBrush(
                logo, Color.FromArgb(70, 184, 255), Color.FromArgb(22, 103, 232), 45f))
            {
                g.FillEllipse(brush, logo);
            }
            DrawBolt(g, logoX + S(26), logoY + S(26), S(27), Color.White);
            DrawText(g, "KeepAwake", _fontTitle, Color.White,
                _headerRect.X + S(97), _headerRect.Y + S(10), S(260), S(46));
            DrawText(g, "保持唤醒 · 由你掌控", _fontSubtitle, Color.FromArgb(166, 193, 225),
                _headerRect.X + S(98), _headerRect.Y + S(54), S(310), S(25));
            DrawText(g, "决定电脑何时进入睡眠，以及是否允许关闭显示器。", _fontSubtitle, Color.FromArgb(214, 228, 246),
                _headerRect.X + S(412), _headerRect.Y + S(31), _headerRect.Width - S(412) - S(28), S(28),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
                | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        }

        private void DrawHero(Graphics g, AwakeSnapshot snapshot)
        {
            bool passive = snapshot.Settings.Enabled && snapshot.Settings.Mode == AwakeMode.Passive;
            bool failed = snapshot.Settings.Enabled && snapshot.Settings.Mode != AwakeMode.Passive && !snapshot.IsActive;
            Color top = Color.FromArgb(234, 244, 255);
            Color bottom = Color.FromArgb(246, 250, 255);
            Color border = Color.FromArgb(197, 221, 250);
            Color accent = Accent;
            if (failed)
            {
                top = Color.FromArgb(255, 237, 237);
                bottom = Color.FromArgb(255, 248, 248);
                border = Color.FromArgb(249, 203, 203);
                accent = ErrorRed;
            }
            else if (!snapshot.IsActive)
            {
                top = Color.FromArgb(238, 243, 249);
                bottom = Color.FromArgb(248, 250, 253);
                border = Color.FromArgb(220, 228, 238);
                accent = Color.FromArgb(106, 124, 150);
            }

            using (GraphicsPath path = RoundedRectangle(_heroRect, S(16)))
            using (LinearGradientBrush brush = new LinearGradientBrush(
                Rectangle.Round(_heroRect), top, bottom, 0f))
            {
                g.FillPath(brush, path);
            }
            using (GraphicsPath path = RoundedRectangle(_heroRect, S(16)))
            using (Pen pen = new Pen(border, S(1)))
            {
                g.DrawPath(pen, path);
            }

            float cx = _heroRect.X + S(46);
            float cy = _heroRect.Y + S(41);
            RectangleF icon = new RectangleF(cx - S(23), cy - S(23), S(46), S(46));
            using (LinearGradientBrush brush = new LinearGradientBrush(
                icon, Lighten(accent, 0.22f), accent, 45f))
            {
                g.FillEllipse(brush, icon);
            }
            if (failed)
            {
                DrawText(g, "!", _fontCardTitle, Color.White, icon.X, icon.Y - S(1), icon.Width, icon.Height,
                    TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            else
            {
                DrawBolt(g, cx, cy, S(24), Color.White);
            }

            float textX = _heroRect.X + S(84);
            float textW = _heroRect.Width - S(84) - S(124);
            DrawText(g, snapshot.Headline, _fontHeroTitle,
                failed ? Color.FromArgb(135, 31, 37)
                    : (snapshot.IsActive ? Color.FromArgb(13, 61, 132) : Color.FromArgb(55, 69, 88)),
                textX, _heroRect.Y + S(13), textW, S(27));
            DrawText(g, snapshot.Detail, _fontHeroBody,
                failed ? Color.FromArgb(143, 55, 61) : Color.FromArgb(64, 91, 126),
                textX, _heroRect.Y + S(42), _heroRect.Width - S(84) - S(22), S(23));

            string badgeText = failed ? "未生效" : (snapshot.IsActive ? "运行中" : (passive ? "仅遵循计划" : "已暂停"));
            float badgeW = failed || snapshot.IsActive ? S(72) : S(98);
            RectangleF badge = new RectangleF(_heroRect.Right - S(22) - badgeW, _heroRect.Y + S(16), badgeW, S(27));
            Color badgeFill = failed ? Color.FromArgb(253, 222, 222)
                : (snapshot.IsActive ? Color.FromArgb(211, 232, 255) : Color.FromArgb(223, 231, 241));
            Color badgeInk = failed ? Color.FromArgb(158, 38, 45)
                : (snapshot.IsActive ? Color.FromArgb(14, 75, 165) : Color.FromArgb(76, 93, 117));
            using (GraphicsPath path = RoundedRectangle(badge, S(13.5f)))
            using (SolidBrush fill = new SolidBrush(badgeFill))
            {
                g.FillPath(fill, path);
            }
            DrawText(g, badgeText, _fontBadge, badgeInk, badge.X, badge.Y, badge.Width, badge.Height,
                TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private void DrawCard(Graphics g, RectangleF rect, float radius)
        {
            using (GraphicsPath path = RoundedRectangle(rect, radius))
            using (SolidBrush fill = new SolidBrush(Color.White))
            {
                g.FillPath(fill, path);
            }
            using (GraphicsPath path = RoundedRectangle(rect, radius))
            using (Pen pen = new Pen(CardBorder, S(1)))
            {
                g.DrawPath(pen, path);
            }
        }

        private void DrawModesCard(Graphics g, AwakeSnapshot snapshot)
        {
            DrawCard(g, _modesRect, S(16));

            float titleX = _modesRect.X + S(24);
            DrawText(g, "启用保持唤醒", _fontCardTitle, Ink, titleX, _modesRect.Y + S(12), S(480), S(26));
            string enabledSub;
            if (!_draft.Enabled)
            {
                enabledSub = "已关闭：Windows 将按当前电源计划自动熄屏或睡眠。";
            }
            else if (ValidationMessage().Length > 0)
            {
                enabledSub = "当前输入暂未生效，修正后会自动保存。";
            }
            else if (snapshot.IsActive)
            {
                enabledSub = "当前请求已生效。";
            }
            else
            {
                enabledSub = _draft.Mode == AwakeMode.Passive
                    ? "正在遵循 Windows 电源计划。"
                    : "当前设置已保存并生效。";
            }
            DrawText(g, enabledSub, _fontCardDesc, SubInk, titleX, _modesRect.Y + S(37), S(580), S(23));
            DrawToggle(g, _enabledToggleRect, _draft.Enabled, _hoverEnabled);

            using (Pen pen = new Pen(Divider, S(1)))
            {
                g.DrawLine(pen, _modesRect.X + S(24), _modesRect.Y + S(69), _modesRect.Right - S(24), _modesRect.Y + S(69));
            }

            string[] titles =
            {
                "使用所选电源计划",
                "无限期保持唤醒",
                "定时保持唤醒",
                "保持到指定时间"
            };
            string[] descriptions =
            {
                "不请求保持唤醒，完全遵循 Windows 电源计划。",
                "持续保持系统唤醒，直到你手动暂停。",
                "保持一段指定时间，到期后自动恢复电源计划。",
                "到设定的日期和时间自动恢复电源计划。"
            };
            bool faded = !_draft.Enabled;
            for (int i = 0; i < 4; i++)
            {
                RectangleF row = _modeRects[i];
                bool selected = (int)_draft.Mode == i;
                if (!faded && (selected || _hoverMode == i))
                {
                    Color fillColor = selected ? Color.FromArgb(240, 247, 255) : Color.FromArgb(247, 250, 254);
                    using (GraphicsPath path = RoundedRectangle(row, S(9)))
                    using (SolidBrush fill = new SolidBrush(fillColor))
                    {
                        g.FillPath(fill, path);
                    }
                }
                float cx = row.X + S(20);
                float cy = row.Y + row.Height / 2f;
                float radius = S(9);
                RectangleF outer = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
                Color radioInk = faded ? Color.FromArgb(185, 196, 210) : Accent;
                if (selected)
                {
                    using (SolidBrush fill = new SolidBrush(radioInk))
                    {
                        g.FillEllipse(fill, outer);
                    }
                    float innerR = S(3.6f);
                    using (SolidBrush fill = new SolidBrush(faded ? Color.FromArgb(246, 248, 251) : Color.White))
                    {
                        g.FillEllipse(fill, cx - innerR, cy - innerR, innerR * 2, innerR * 2);
                    }
                }
                else
                {
                    Color ring = faded ? Color.FromArgb(208, 217, 229)
                        : (_hoverMode == i ? Accent : Color.FromArgb(169, 184, 203));
                    using (SolidBrush fill = new SolidBrush(faded ? Color.FromArgb(246, 248, 251) : Color.White))
                    {
                        g.FillEllipse(fill, outer);
                    }
                    using (Pen pen = new Pen(ring, S(1.5f)))
                    {
                        g.DrawEllipse(pen, outer.X, outer.Y, outer.Width, outer.Height);
                    }
                }
                float textX = row.X + S(44);
                Color titleColor = faded ? Color.FromArgb(151, 164, 184) : Ink;
                Color descColor = faded ? Color.FromArgb(177, 188, 204) : SubInk;
                DrawText(g, titles[i], _fontModeTitle, titleColor, textX, row.Y + S(3), row.Width - S(54), S(22));
                DrawText(g, descriptions[i], _fontModeDesc, descColor, textX, row.Y + S(24), row.Width - S(54), S(20));
            }
        }

        private void DrawScheduleCard(Graphics g)
        {
            DrawCard(g, _scheduleRect, S(16));
            bool timed = _draft.Mode == AwakeMode.Timed;
            bool faded = !_draft.Enabled;
            string title = timed ? "保持时长" : "到期时间";
            string desc = timed ? "到期后自动恢复电源计划。" : "到点自动恢复 Windows 电源计划。";
            DrawText(g, title, _fontCardTitle, faded ? Color.FromArgb(140, 153, 172) : Ink,
                _scheduleRect.X + S(24), _scheduleRect.Y + S(11), S(300), S(25));
            DrawText(g, desc, _fontCardDesc, SubInk,
                _scheduleRect.X + S(24), _scheduleRect.Y + S(37), S(410), S(22));

            if (timed)
            {
                float hLabelX = _hours.Right + S(8);
                float mLabelX = _minutes.Right + S(8);
                DrawText(g, "小时", _fontPill, faded ? Color.FromArgb(160, 171, 187) : SubInk,
                    hLabelX, _scheduleRect.Y + S(24), S(32), S(24));
                DrawText(g, "分钟", _fontPill, faded ? Color.FromArgb(160, 171, 187) : SubInk,
                    mLabelX, _scheduleRect.Y + S(24), S(38), S(24));
            }
            else
            {
                DrawText(g, "日期", _fontPill, faded ? Color.FromArgb(160, 171, 187) : SubInk,
                    _date.Left - S(38), _scheduleRect.Y + S(24), S(32), S(24));
                DrawText(g, "时间", _fontPill, faded ? Color.FromArgb(160, 171, 187) : SubInk,
                    _time.Left - S(38), _scheduleRect.Y + S(24), S(32), S(24));
            }
        }

        private void DrawScreenCard(Graphics g, AwakeSnapshot snapshot)
        {
            DrawCard(g, _screenRect, S(16));
            bool enabled = _draft.Enabled;
            Color titleInk = enabled ? Ink : Color.FromArgb(140, 153, 172);
            DrawText(g, "保持屏幕常亮", _fontCardTitle, titleInk,
                _screenRect.X + S(24), _screenRect.Y + S(13), S(480), S(26));
            string description;
            Color descInk = SubInk;
            if (!enabled)
            {
                description = "Awake 已关闭，屏幕是否常亮完全由电源计划决定。";
            }
            else if (_draft.KeepScreenOn && snapshot.IsLocked)
            {
                description = "当前已锁屏：屏幕常亮请求已暂停，仅保持系统唤醒；解锁后自动恢复。";
                descInk = Color.FromArgb(166, 99, 20);
            }
            else if (_draft.KeepScreenOn)
            {
                description = "同时请求系统和屏幕保持唤醒；锁屏时自动暂停，解锁后恢复。";
            }
            else
            {
                description = "允许显示器按电源计划关闭，仅保持系统在后台唤醒。";
            }
            DrawText(g, description, _fontCardDesc, enabled ? descInk : Color.FromArgb(164, 176, 192),
                _screenRect.X + S(24), _screenRect.Y + S(40), _screenRect.Width - S(110), S(22));
            DrawToggle(g, _screenToggleRect, _draft.KeepScreenOn && enabled,
                _hoverScreen && enabled, enabled);
        }

        private void DrawToggle(Graphics g, RectangleF rect, bool on, bool hover, bool enabled = true)
        {
            float radius = rect.Height / 2f;
            Color track;
            if (!enabled)
            {
                track = on ? Color.FromArgb(151, 188, 236) : Color.FromArgb(214, 222, 232);
            }
            else if (on)
            {
                track = hover ? AccentHover : Accent;
            }
            else
            {
                track = hover ? Color.FromArgb(169, 183, 201) : SwitchOff;
            }
            using (GraphicsPath path = RoundedRectangle(rect, radius))
            using (SolidBrush fill = new SolidBrush(track))
            {
                g.FillPath(fill, path);
            }
            float knob = rect.Height - S(6);
            float knobX = on ? rect.Right - S(3) - knob : rect.X + S(3);
            float knobY = rect.Y + S(3);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(28, 20, 42, 72)))
            {
                g.FillEllipse(shadow, knobX, knobY + S(1.2f), knob, knob);
            }
            using (SolidBrush fill = new SolidBrush(enabled ? Color.White : Color.FromArgb(244, 247, 251)))
            {
                g.FillEllipse(fill, knobX, knobY, knob, knob);
            }
        }

        private void DrawHint(Graphics g)
        {
            Color hintBack = Color.FromArgb(237, 243, 250);
            using (GraphicsPath path = RoundedRectangle(_hintRect, S(14)))
            using (SolidBrush fill = new SolidBrush(hintBack))
            {
                g.FillPath(fill, path);
            }
            using (GraphicsPath path = RoundedRectangle(_hintRect, S(14)))
            using (Pen pen = new Pen(Color.FromArgb(214, 225, 238), S(1)))
            {
                g.DrawPath(pen, path);
            }
            string[] lines =
            {
                "关闭窗口后继续运行：关闭此窗口不会退出 KeepAwake，可在系统托盘右键图标重新打开设置或彻底退出。",
                "保持唤醒只影响自动熄屏和睡眠，不会修改你的电源计划或合盖设置。"
            };
            float textX = _hintRect.X + S(39);
            float textWidth = _hintRect.Width - S(60);
            for (int i = 0; i < lines.Length; i++)
            {
                float lineY = _hintRect.Y + S(6) + S(22) * i;
                using (SolidBrush dot = new SolidBrush(i == 0 ? Accent : Color.FromArgb(114, 137, 164)))
                {
                    g.FillEllipse(dot, _hintRect.X + S(21), lineY + S(9), S(4.5f), S(4.5f));
                }
                DrawText(g, lines[i], _fontFooter, i == 0 ? Ink : SubInk,
                    textX, lineY, textWidth, S(22));
            }
        }

        private void DrawFooter(Graphics g)
        {
            string validation = ValidationMessage();
            string message = _notice;
            Color messageColor = _noticeColor;
            if (validation.Length > 0)
            {
                message = validation;
                messageColor = ErrorRed;
            }
            // Keep the lower-left corner for the version; the default footer is
            // intentionally quiet. Only validation or a transient confirmation
            // appears beside it.
            DrawText(g, "KeepAwake " + DisplayVersion, _fontVersion, Color.FromArgb(104, 122, 148),
                MainX, FooterY, S(180), S(40));
            if (message.Length > 0)
            {
                DrawText(g, message, _fontFooter, messageColor,
                    MainX + S(148), FooterY, _closeRect.X - MainX - S(148) - S(16), S(40));
            }

            Color closeFill = _hoverClose ? AccentHover : Accent;
            using (GraphicsPath path = RoundedRectangle(_closeRect, S(9)))
            using (SolidBrush fill = new SolidBrush(closeFill))
            {
                g.FillPath(fill, path);
            }
            DrawText(g, "关闭", _fontButton, Color.White, _closeRect.X, _closeRect.Y + S(1), _closeRect.Width, _closeRect.Height,
                TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private static Color Lighten(Color color, float amount)
        {
            int r = (int)Math.Round(color.R + (255 - color.R) * amount);
            int gr = (int)Math.Round(color.G + (255 - color.G) * amount);
            int b = (int)Math.Round(color.B + (255 - color.B) * amount);
            return Color.FromArgb(Math.Min(255, r), Math.Min(255, gr), Math.Min(255, b));
        }

        private void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h,
            TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis)
        {
            Rectangle bounds = new Rectangle((int)Math.Round(x), (int)Math.Round(y), Math.Max(1, (int)Math.Round(w)), Math.Max(1, (int)Math.Round(h)));
            TextRenderer.DrawText(g, text ?? string.Empty, font, bounds, color, flags);
        }

        private static void DrawBolt(Graphics g, float centerX, float centerY, float size, Color color)
        {
            float half = size / 2f;
            PointF[] points =
            {
                new PointF(centerX + 0.16f * size, centerY - half),
                new PointF(centerX - 0.42f * size, centerY + 0.08f * size),
                new PointF(centerX - 0.04f * size, centerY + 0.08f * size),
                new PointF(centerX - 0.2f * size, centerY + half),
                new PointF(centerX + 0.44f * size, centerY - 0.13f * size),
                new PointF(centerX + 0.06f * size, centerY - 0.13f * size)
            };
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPolygon(brush, points);
            }
        }

        private static GraphicsPath RoundedRectangle(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return path;
            }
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _controller.StateChanged -= OnControllerStateChanged;
                _controller.Expired -= OnControllerExpired;
                _toolTip.Dispose();
                _noticeTimer.Stop();
                _noticeTimer.Dispose();
                Font[] fonts =
                {
                    _fontTitle, _fontSubtitle, _fontVersion, _fontHeroTitle, _fontHeroBody, _fontBadge,
                    _fontCardTitle, _fontCardDesc, _fontModeTitle, _fontModeDesc, _fontPill,
                    _fontButton, _fontFooter, _fontControl
                };
                for (int i = 0; i < fonts.Length; i++)
                {
                    if (fonts[i] != null)
                    {
                        fonts[i].Dispose();
                    }
                }
            }
            base.Dispose(disposing);
        }
    }
}
