using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    internal sealed class AwakeSnapshot
    {
        internal AwakeSettings Settings;
        internal bool IsActive;
        internal bool DisplayRequired;
        internal bool IsLocked;
        internal bool HasEndTime;
        internal DateTime EndTime;
        internal TimeSpan Remaining;
        internal string Headline;
        internal string Detail;
        internal string TrayStatus;
        internal string TrayTooltip;
        internal string TrayToggleText;
        internal bool ShowActiveIcon;
    }

    internal sealed class AwakeExpiredEventArgs : EventArgs
    {
        internal AwakeMode Mode;
        internal string Message;
    }

    /// <summary>
    /// Owns the keep-awake state machine. All calls into SetThreadExecutionState
    /// happen on the UI thread. Only this controller changes or releases state.
    /// </summary>
    internal sealed class AwakeController : IDisposable
    {
        private readonly SettingsStore _store;
        private readonly Timer _timer;
        private AwakeSettings _settings;
        private DateTime? _endsAt;
        private bool _locked;
        private bool _active;
        private bool _displayRequired;
        private uint _appliedFlags;
        private int _lastError;
        private bool _shutDown;
        private bool _disposed;

        internal event EventHandler StateChanged;
        internal event EventHandler<AwakeExpiredEventArgs> Expired;

        internal AwakeController(string settingsPath)
        {
            _store = new SettingsStore(settingsPath);
            _settings = _store.Load();
            SettingsStore.Normalize(_settings, false);

            bool changed = false;
            if (_settings.Enabled && _settings.Mode == AwakeMode.Expires
                && _settings.ExpireAt <= DateTime.Now)
            {
                _settings.Enabled = false;
                changed = true;
                ActivityLog.Write("Expired while not running | scheduled="
                    + _settings.ExpireAt.ToString("yyyy-MM-dd HH:mm:ss") + " | Awake disabled");
            }
            if (!System.IO.File.Exists(_store.FilePath) || changed)
            {
                try
                {
                    _store.Save(_settings);
                }
                catch (Exception ex)
                {
                    ActivityLog.Write("Initial settings save failed | " + ex.Message);
                }
            }

            _locked = NativeDesktop.IsWorkstationLocked();
            ActivityLog.Write("Application started | settings=" + _store.FilePath
                + " | locked=" + _locked + " | " + DescribeSettings(_settings));

            _timer = new Timer();
            _timer.Interval = 500;
            _timer.Tick += delegate { Poll(); };
            BeginSession("startup");
            SaveQuietly("startup");
            _timer.Start();
        }

        internal AwakeSettings CurrentSettings
        {
            get { return _settings.Clone(); }
        }

        internal uint AppliedFlags
        {
            get { return _appliedFlags; }
        }

        internal bool IsLocked
        {
            get { return _locked; }
        }

        internal DateTime? ScheduledEnd
        {
            get { return _endsAt; }
        }

        private void BeginSession(string reason)
        {
            _endsAt = null;
            if (_settings.Enabled && _settings.Mode == AwakeMode.Timed)
            {
                _endsAt = DateTime.Now.AddMinutes(_settings.IntervalTotalMinutes);
            }
            else if (_settings.Enabled && _settings.Mode == AwakeMode.Expires)
            {
                _endsAt = _settings.ExpireAt;
            }
            UpdatePowerState(reason);
        }

        private uint ComputeDesiredFlags()
        {
            if (!_settings.Enabled || _settings.Mode == AwakeMode.Passive)
            {
                return 0;
            }
            uint flags = NativePower.ES_CONTINUOUS | NativePower.ES_SYSTEM_REQUIRED;
            if (_settings.KeepScreenOn && !_locked)
            {
                flags |= NativePower.ES_DISPLAY_REQUIRED;
            }
            return flags;
        }

        private void UpdatePowerState(string reason)
        {
            uint desired = ComputeDesiredFlags();
            if (desired == _appliedFlags)
            {
                return;
            }

            if (desired == 0)
            {
                uint previous = NativePower.SetThreadExecutionState(NativePower.ES_CONTINUOUS);
                int error = Marshal.GetLastWin32Error();
                _active = false;
                _displayRequired = false;
                _appliedFlags = 0;
                if (previous == 0)
                {
                    ActivityLog.Write("Awake OFF | reason=" + reason
                        + " | release returned 0 | Win32Error=" + error);
                }
                else
                {
                    ActivityLog.Write("Awake OFF | reason=" + reason
                        + " | released to ES_CONTINUOUS | previousState=0x" + previous.ToString("X8"));
                }
                return;
            }

            uint result = NativePower.SetThreadExecutionState(desired);
            if (result == 0)
            {
                _lastError = Marshal.GetLastWin32Error();
                _active = false;
                _displayRequired = false;
                _appliedFlags = 0;
                ActivityLog.Write("FAILED to set keep-awake | reason=" + reason
                    + " | requested=0x" + desired.ToString("X8")
                    + " | Win32Error=" + _lastError);
                return;
            }

            uint oldFlags = _appliedFlags;
            _lastError = 0;
            _active = true;
            _displayRequired = (desired & NativePower.ES_DISPLAY_REQUIRED) != 0;
            _appliedFlags = desired;
            string displayRequired = _displayRequired ? "true" : "false";
            string request = _displayRequired
                ? "ES_CONTINUOUS|ES_SYSTEM_REQUIRED|ES_DISPLAY_REQUIRED"
                : "ES_CONTINUOUS|ES_SYSTEM_REQUIRED";
            ActivityLog.Write((oldFlags == 0 ? "Awake ON" : "Awake UPDATE")
                + " | reason=" + reason
                + " | request=" + request
                + " | displayRequired=" + displayRequired
                + " | locked=" + _locked
                + " | previousState=0x" + result.ToString("X8"));
        }

        internal void Poll()
        {
            if (_disposed || _shutDown)
            {
                return;
            }

            bool nowLocked = NativeDesktop.IsWorkstationLocked();
            if (nowLocked != _locked)
            {
                _locked = nowLocked;
                ActivityLog.Write("Workstation " + (_locked ? "LOCKED" : "UNLOCKED"));
                UpdatePowerState(_locked ? "workstation-locked" : "workstation-unlocked");
            }

            if (_settings.Enabled && _endsAt.HasValue
                && (_settings.Mode == AwakeMode.Timed || _settings.Mode == AwakeMode.Expires)
                && DateTime.Now >= _endsAt.Value)
            {
                DateTime scheduled = _endsAt.Value;
                AwakeMode expiredMode = _settings.Mode;
                _settings.Enabled = false;
                _endsAt = null;
                ActivityLog.Write("Awake EXPIRED | mode=" + expiredMode
                    + " | scheduled=" + scheduled.ToString("yyyy-MM-dd HH:mm:ss.fff")
                    + " | Awake disabled");
                UpdatePowerState("expired");
                SaveQuietly("expired");
                string message = expiredMode == AwakeMode.Timed
                    ? "定时结束，已恢复 Windows 电源计划。"
                    : "已到设定时间，已恢复 Windows 电源计划。";
                EventHandler<AwakeExpiredEventArgs> expired = Expired;
                if (expired != null)
                {
                    AwakeExpiredEventArgs args = new AwakeExpiredEventArgs();
                    args.Mode = expiredMode;
                    args.Message = message;
                    expired(this, args);
                }
            }

            EventHandler changed = StateChanged;
            if (changed != null)
            {
                changed(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Applies a settings-page snapshot. A running timed session keeps its
        /// end time when only other options change and restarts its countdown
        /// when the interval itself changes.
        /// </summary>
        internal void ApplySettings(AwakeSettings desired)
        {
            if (_disposed || _shutDown)
            {
                throw new ObjectDisposedException("AwakeController");
            }
            if (desired == null)
            {
                throw new ArgumentNullException("desired");
            }
            desired = desired.Clone();
            if (desired.Enabled && desired.Mode == AwakeMode.Timed
                && ((desired.IntervalHours < 0 || desired.IntervalHours > AwakeSettings.MaximumHours)
                    || (desired.IntervalMinutes < 0 || desired.IntervalMinutes > AwakeSettings.MaximumMinutes)
                    || desired.IntervalTotalMinutes < 1))
            {
                throw new ArgumentException("定时时长必须在 1 分钟到 99 小时 59 分钟之间。");
            }
            if (desired.Enabled && desired.Mode == AwakeMode.Expires
                && desired.ExpireAt <= DateTime.Now)
            {
                throw new ArgumentException("到期时间必须晚于当前时间。");
            }
            if (!Enum.IsDefined(typeof(AwakeMode), desired.Mode))
            {
                throw new ArgumentException("未知的唤醒模式。");
            }

            desired.ExpireAt = DateTime.SpecifyKind(desired.ExpireAt, DateTimeKind.Local);
            SettingsStore.Normalize(desired, false);

            AwakeSettings previous = _settings;
            bool wasTimedActive = previous.Enabled && previous.Mode == AwakeMode.Timed
                && _endsAt.HasValue;
            bool intervalChanged = previous.IntervalHours != desired.IntervalHours
                || previous.IntervalMinutes != desired.IntervalMinutes;
            bool sessionIdentityChanged = previous.Enabled != desired.Enabled
                || previous.Mode != desired.Mode;

            _settings = desired;
            if (desired.Enabled && desired.Mode == AwakeMode.Timed)
            {
                if (sessionIdentityChanged || !wasTimedActive || intervalChanged || !_endsAt.HasValue)
                {
                    _endsAt = DateTime.Now.AddMinutes(desired.IntervalTotalMinutes);
                }
                // Otherwise (for example only Keep screen on changed) keep the
                // existing countdown untouched.
            }
            else if (desired.Enabled && desired.Mode == AwakeMode.Expires)
            {
                _endsAt = desired.ExpireAt;
            }
            else
            {
                _endsAt = null;
            }

            UpdatePowerState("settings-applied");
            _store.Save(_settings);
            ActivityLog.Write("Settings applied | " + DescribeSettings(_settings)
                + (desired.Enabled && desired.Mode == AwakeMode.Timed
                    ? " | intervalEndsAt=" + _endsAt.Value.ToString("yyyy-MM-dd HH:mm:ss.fff") : string.Empty));

            EventHandler changed = StateChanged;
            if (changed != null)
            {
                changed(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Quick toggle from the tray. Resuming a passive configuration uses
        /// indefinite mode; all other modes keep their saved configuration.
        /// </summary>
        internal void SetEnabled(bool enable)
        {
            AwakeSettings desired = _settings.Clone();
            if (enable)
            {
                if (desired.Mode == AwakeMode.Passive)
                {
                    desired.Mode = AwakeMode.Indefinite;
                }
                desired.Enabled = true;
                if (desired.Mode == AwakeMode.Expires && desired.ExpireAt <= DateTime.Now)
                {
                    throw new InvalidOperationException("上次设置的到期时间已经过去。请打开设置并选择新的时间。");
                }
            }
            else
            {
                desired.Enabled = false;
            }
            ApplySettings(desired);
        }

        private void SaveQuietly(string reason)
        {
            try
            {
                _store.Save(_settings);
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Settings save failed | reason=" + reason + " | " + ex.Message);
            }
        }

        private static string DescribeSettings(AwakeSettings settings)
        {
            string mode = settings.Mode.ToString();
            string detail = "enabled=" + settings.Enabled + " | mode=" + mode
                + " | keepScreenOn=" + settings.KeepScreenOn;
            if (settings.Mode == AwakeMode.Timed)
            {
                detail += " | interval=" + settings.IntervalHours + "h" + settings.IntervalMinutes + "m";
            }
            else if (settings.Mode == AwakeMode.Expires)
            {
                detail += " | expireAt=" + settings.ExpireAt.ToString("yyyy-MM-dd HH:mm:ss");
            }
            return detail;
        }

        private static string FormatRemaining(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }
            long totalSeconds = (long)Math.Ceiling(remaining.TotalSeconds);
            long days = totalSeconds / 86400;
            long hours = (totalSeconds % 86400) / 3600;
            long minutes = (totalSeconds % 3600) / 60;
            long seconds = totalSeconds % 60;
            if (days > 0)
            {
                return days + "天 " + hours.ToString("00") + ":" + minutes.ToString("00")
                    + ":" + seconds.ToString("00");
            }
            return hours.ToString("00") + ":" + minutes.ToString("00") + ":" + seconds.ToString("00");
        }

        internal AwakeSnapshot GetSnapshot()
        {
            DateTime now = DateTime.Now;
            AwakeSnapshot snapshot = new AwakeSnapshot();
            snapshot.Settings = _settings.Clone();
            snapshot.IsActive = _active;
            snapshot.DisplayRequired = _displayRequired;
            snapshot.IsLocked = _locked;
            snapshot.HasEndTime = _endsAt.HasValue && _settings.Enabled
                && (_settings.Mode == AwakeMode.Timed || _settings.Mode == AwakeMode.Expires);
            if (snapshot.HasEndTime)
            {
                snapshot.EndTime = _endsAt.Value;
                snapshot.Remaining = _endsAt.Value > now ? _endsAt.Value - now : TimeSpan.Zero;
            }
            snapshot.ShowActiveIcon = _active;

            string screenPart;
            if (!_settings.KeepScreenOn)
            {
                screenPart = "仅保持系统唤醒，允许显示器按电源计划关闭";
            }
            else if (_locked)
            {
                screenPart = "已锁屏：暂停保持屏幕常亮，仅保持系统唤醒，显示器仍可关闭";
            }
            else if (_displayRequired)
            {
                screenPart = "同时保持系统和屏幕唤醒";
            }
            else
            {
                screenPart = "仅保持系统唤醒，允许显示器按电源计划关闭";
            }

            if (!_settings.Enabled)
            {
                snapshot.Headline = "Awake 未启用";
                snapshot.Detail = "未请求任何电源状态，Windows 使用当前电源计划。";
                snapshot.TrayStatus = "未启用 · 使用当前电源计划";
                snapshot.TrayTooltip = "KeepAwake：未启用";
                snapshot.TrayToggleText = "恢复保持唤醒";
                return snapshot;
            }

            if (_settings.Mode == AwakeMode.Passive)
            {
                snapshot.Headline = "使用所选电源计划";
                snapshot.Detail = "Awake 已启用，但不请求任何电源状态，完全遵循 Windows 电源计划。";
                snapshot.TrayStatus = "使用所选电源计划 · 不请求唤醒";
                snapshot.TrayTooltip = "KeepAwake：使用所选电源计划";
                snapshot.TrayToggleText = "停用 Awake（继续遵循电源计划）";
                return snapshot;
            }

            if (!_active)
            {
                snapshot.Headline = "电源请求未生效";
                snapshot.Detail = "Windows 未接受保持唤醒请求"
                    + (_lastError != 0 ? "（Win32 错误 " + _lastError + "）" : string.Empty)
                    + "。可尝试再次应用设置。";
                snapshot.TrayStatus = "电源请求未生效";
                snapshot.TrayTooltip = "KeepAwake：电源请求未生效";
                snapshot.TrayToggleText = "重试保持唤醒";
                return snapshot;
            }

            string screenShort = _displayRequired ? "系统+屏幕" : "仅系统";
            string trayMode;
            switch (_settings.Mode)
            {
                case AwakeMode.Timed:
                {
                    string countdown = FormatRemaining(snapshot.Remaining);
                    snapshot.Headline = "正在定时保持唤醒 · 剩余 " + countdown;
                    snapshot.Detail = screenPart + "。倒计时结束后自动恢复电源计划。";
                    snapshot.TrayStatus = "定时保持唤醒 · 剩余 " + countdown + " · " + screenShort;
                    snapshot.TrayTooltip = "KeepAwake：定时 · 剩" + countdown + " · " + screenShort;
                    snapshot.TrayToggleText = "暂停保持唤醒（跟随电源计划）";
                    break;
                }
                case AwakeMode.Expires:
                {
                    string countdown = FormatRemaining(snapshot.Remaining);
                    string expires = _endsAt.Value.ToString("yyyy-MM-dd HH:mm");
                    snapshot.Headline = "保持唤醒到 " + expires;
                    snapshot.Detail = screenPart + "。剩余 " + countdown + "，到期后自动恢复电源计划。";
                    snapshot.TrayStatus = snapshot.Headline + " · 剩余 " + countdown + " · " + screenShort;
                    snapshot.TrayTooltip = "KeepAwake：到期 " + expires + " · " + screenShort;
                    snapshot.TrayToggleText = "暂停保持唤醒（跟随电源计划）";
                    break;
                }
                default:
                {
                    if (_displayRequired)
                    {
                        snapshot.Headline = _locked
                            ? "正在无限期保持唤醒（锁屏中）"
                            : "正在无限期保持唤醒";
                    }
                    else
                    {
                        snapshot.Headline = "正在无限期保持唤醒";
                    }
                    snapshot.Detail = screenPart + "。";
                    trayMode = "无限期";
                    snapshot.TrayStatus = "无限期保持唤醒 · " + screenShort;
                    snapshot.TrayTooltip = "KeepAwake：" + trayMode + " · " + screenShort;
                    snapshot.TrayToggleText = "暂停保持唤醒（跟随电源计划）";
                    break;
                }
            }
            return snapshot;
        }

        internal void SetLockStateForTesting(bool locked)
        {
            if (_locked == locked)
            {
                return;
            }
            _locked = locked;
            UpdatePowerState(locked ? "test-locked" : "test-unlocked");
            EventHandler changed = StateChanged;
            if (changed != null)
            {
                changed(this, EventArgs.Empty);
            }
        }

        internal void Shutdown(string reason)
        {
            if (_shutDown || _disposed)
            {
                return;
            }
            _shutDown = true;
            _timer.Stop();
            ActivityLog.Write("Exit requested | reason=" + reason);
            uint previous = NativePower.SetThreadExecutionState(NativePower.ES_CONTINUOUS);
            ActivityLog.Write("Awake RELEASED on exit | previousState=0x" + previous.ToString("X8"));
            _active = false;
            _displayRequired = false;
            _appliedFlags = 0;
            _endsAt = null;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            Shutdown("dispose");
            _timer.Dispose();
            _disposed = true;
        }
    }
}
