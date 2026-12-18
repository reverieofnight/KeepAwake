using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("KeepAwake")]
[assembly: AssemblyDescription("KeepAwake：中文托盘保持唤醒工具，支持无限期、定时、到期时间和屏幕常亮设置。开发者：RainyNight")]
[assembly: AssemblyProduct("KeepAwake")]
[assembly: AssemblyCompany("RainyNight")]
[assembly: AssemblyCopyright("Copyright © 2026 RainyNight")]
[assembly: AssemblyVersion("2.4.2.0")]
[assembly: AssemblyFileVersion("2.4.2.0")]

namespace KeepAwakeTray
{
    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "KeepAwake";
        private const string LegacyRunValueName = "KeepAwakeTray";
        private const string ResourcePrefix = "KeepAwakeTray.Resources.";

        private readonly AwakeController _controller;
        private readonly NotifyIcon _notifyIcon;
        private readonly TrayMenuForm _menu;
        private readonly Icon _activeIcon;
        private readonly Icon _pausedIcon;
        private readonly Timer _testTimer;
        private SettingsForm _settingsForm;
        private string _lastTooltip = string.Empty;
        private bool _lastActiveIcon;
        private bool _hasIconState;
        private bool _exiting;

        internal TrayApplicationContext(bool startedByAutostart, int exitAfterSeconds, bool openSettings)
        {
            MigrateLegacyDataDirectory();
            _activeIcon = LoadIcon(ResourcePrefix + "awake.ico");
            _pausedIcon = LoadIcon(ResourcePrefix + "paused.ico");
            _controller = new AwakeController(SettingsStore.DefaultPath);
            _controller.StateChanged += delegate { RefreshVisualState(); };
            _controller.Expired += OnAwakeExpired;

            _menu = new TrayMenuForm();
            _menu.ToggleRequested += delegate
            {
                if (!_exiting) ToggleFromTray();
            };
            _menu.SettingsRequested += delegate
            {
                if (!_exiting) ShowSettings();
            };
            _menu.AutoStartRequested += delegate
            {
                if (!_exiting) SetAutoStart(!_menu.AutoStartChecked);
            };
            _menu.ExitRequested += delegate { ExitApplication("tray-menu"); };
            MigrateLegacyAutoStart();

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _activeIcon;
            _notifyIcon.Text = "KeepAwake";
            _notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _menu.Hide();
                    ShowSettings();
                }
                else if (e.Button == MouseButtons.Right)
                {
                    ShowTrayMenu();
                }
            };
            _notifyIcon.Visible = true;
            RefreshVisualState();

            if (openSettings)
            {
                Timer openingTimer = new Timer();
                openingTimer.Interval = 180;
                openingTimer.Tick += delegate
                {
                    openingTimer.Stop();
                    openingTimer.Dispose();
                    if (!_exiting)
                    {
                        ShowSettings();
                    }
                };
                openingTimer.Start();
            }
            else if (!startedByAutostart && exitAfterSeconds <= 0)
            {
                _notifyIcon.ShowBalloonTip(
                    4500,
                    "KeepAwake 已启动",
                    "点击托盘图标或右键选择“打开设置”，可切换唤醒模式与显示选项。",
                    ToolTipIcon.Info);
            }

            if (exitAfterSeconds > 0)
            {
                _testTimer = new Timer();
                _testTimer.Interval = checked(exitAfterSeconds * 1000);
                _testTimer.Tick += delegate
                {
                    _testTimer.Stop();
                    ExitApplication("exit-after-timer");
                };
                _testTimer.Start();
            }
        }

        private static Icon LoadIcon(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("Missing embedded icon resource: " + resourceName);
                }
                return new Icon(stream);
            }
        }

        private void ToggleFromTray()
        {
            try
            {
                AwakeSettings settings = _controller.CurrentSettings;
                _controller.SetEnabled(!settings.Enabled);
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Tray toggle failed | " + ex);
                _notifyIcon.ShowBalloonTip(
                    5000,
                    "KeepAwake 无法更改状态",
                    ex.Message,
                    ToolTipIcon.Warning);
            }
            RefreshVisualState();
        }

        private void RefreshVisualState()
        {
            if (_exiting)
            {
                return;
            }
            AwakeSnapshot snapshot = _controller.GetSnapshot();
            _menu.SetTexts(snapshot.TrayToggleText, snapshot.TrayStatus);
            bool activeIcon = snapshot.ShowActiveIcon;
            if (!_hasIconState || _lastActiveIcon != activeIcon)
            {
                _notifyIcon.Icon = activeIcon ? _activeIcon : _pausedIcon;
                _lastActiveIcon = activeIcon;
                _hasIconState = true;
            }
            string tooltip = snapshot.TrayTooltip ?? "KeepAwake";
            if (tooltip.Length > 63)
            {
                tooltip = tooltip.Substring(0, 62) + "…";
            }
            if (!string.Equals(tooltip, _lastTooltip, StringComparison.Ordinal))
            {
                _notifyIcon.Text = tooltip;
                _lastTooltip = tooltip;
            }
        }

        private void OnAwakeExpired(object sender, AwakeExpiredEventArgs e)
        {
            if (_exiting)
            {
                return;
            }
            RefreshVisualState();
            _notifyIcon.ShowBalloonTip(5000, "KeepAwake 已恢复电源计划", e.Message, ToolTipIcon.Info);
        }

        private void ShowTrayMenu()
        {
            if (_exiting)
            {
                return;
            }
            RefreshVisualState();
            _menu.SetAutoStartChecked(IsAutoStartEnabled());
            _menu.ShowNear(Cursor.Position);
        }

        private void ShowSettings()
        {
            if (_exiting)
            {
                return;
            }
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                if (_settingsForm.WindowState == FormWindowState.Minimized)
                {
                    _settingsForm.WindowState = FormWindowState.Normal;
                }
                _settingsForm.Show();
                _settingsForm.Activate();
                _settingsForm.BringToFront();
                return;
            }
            SettingsForm form = new SettingsForm(_controller);
            _settingsForm = form;
            form.FormClosed += delegate
            {
                if (ReferenceEquals(_settingsForm, form))
                {
                    _settingsForm = null;
                }
            };
            form.Show();
            form.Activate();
            form.BringToFront();
        }

        private string AutostartCommand()
        {
            return "\"" + Application.ExecutablePath + "\" --autostart";
        }

        /// <summary>
        /// Copies the settings and history written by the former KeepAwakeTray
        /// name into the new KeepAwake data directory. Existing files in the
        /// new directory always win; the old directory is kept as a backup.
        /// Redirected test/smoke runs never touch either real directory.
        /// </summary>
        private static void MigrateLegacyDataDirectory()
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("KEEPAWAKE_DATA_DIR")))
            {
                return;
            }
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string legacy = Path.Combine(local, "KeepAwakeTray");
                string current = Path.Combine(local, "KeepAwake");
                if (!Directory.Exists(legacy)) return;
                string[] names = { "settings.ini", "activity.log" };
                foreach (string name in names)
                {
                    string source = Path.Combine(legacy, name);
                    string destination = Path.Combine(current, name);
                    if (File.Exists(source) && !File.Exists(destination))
                    {
                        Directory.CreateDirectory(current);
                        if (name == "settings.ini")
                        {
                            // Refresh only the comment header; all saved choices
                            // and timestamps stay byte-for-byte equivalent.
                            string content = File.ReadAllText(source, Encoding.UTF8);
                            content = content.Replace("# KeepAwakeTray settings v2", "# KeepAwake settings v2");
                            File.WriteAllText(destination, content, new UTF8Encoding(false));
                        }
                        else
                        {
                            File.Copy(source, destination, false);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Data migration warning | " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        /// <summary>
        /// Keeps existing installations autostarting after the product was renamed
        /// from KeepAwakeTray to KeepAwake. Only a value written by the old build
        /// is moved; any unrelated startup entry is left untouched.
        /// </summary>
        private void MigrateLegacyAutoStart()
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("KEEPAWAKE_DATA_DIR")))
            {
                return;
            }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null)
                    {
                        return;
                    }
                    string legacy = key.GetValue(LegacyRunValueName) as string;
                    if (legacy == null)
                    {
                        return;
                    }
                    bool isOurLegacyEntry = legacy.IndexOf("KeepAwakeTray.exe", StringComparison.OrdinalIgnoreCase) >= 0
                        || legacy.IndexOf("KeepAwake.exe", StringComparison.OrdinalIgnoreCase) >= 0;
                    string current = key.GetValue(RunValueName) as string;
                    if (isOurLegacyEntry)
                    {
                        if (string.IsNullOrEmpty(current))
                        {
                            key.SetValue(RunValueName, AutostartCommand(), RegistryValueKind.String);
                            ActivityLog.Write("Autostart migrated from " + LegacyRunValueName + " to " + RunValueName);
                        }
                        key.DeleteValue(LegacyRunValueName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Autostart migration warning | " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    string value = key.GetValue(RunValueName) as string;
                    return value != null
                        && string.Equals(value.Trim(), AutostartCommand(), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Autostart check failed | " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        private void SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        throw new InvalidOperationException("无法打开当前用户的启动项注册表键。");
                    }
                    if (enable)
                    {
                        key.SetValue(RunValueName, AutostartCommand(), RegistryValueKind.String);
                        key.DeleteValue(LegacyRunValueName, false);
                        ActivityLog.Write("Autostart ENABLED | HKCU\\" + RunKeyPath + "\\" + RunValueName
                            + "=" + AutostartCommand());
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                        key.DeleteValue(LegacyRunValueName, false);
                        ActivityLog.Write("Autostart DISABLED");
                    }
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Autostart change failed | " + ex.GetType().Name + ": " + ex.Message);
                _notifyIcon.ShowBalloonTip(
                    6000,
                    "KeepAwake 无法修改登录启动项",
                    ex.Message,
                    ToolTipIcon.Warning);
            }
            if (!_exiting)
            {
                _menu.SetAutoStartChecked(IsAutoStartEnabled());
            }
        }

        private void ExitApplication(string reason)
        {
            if (_exiting)
            {
                return;
            }
            _exiting = true;
            try
            {
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.CloseWithoutPrompt();
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Settings close warning | " + ex.Message);
            }
            try
            {
                _controller.Shutdown(reason);
                _controller.Dispose();
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Controller cleanup warning | " + ex.Message);
            }

            try
            {
                if (_testTimer != null)
                {
                    _testTimer.Stop();
                    _testTimer.Dispose();
                }
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _menu.Dispose();
                _activeIcon.Dispose();
                _pausedIcon.Dispose();
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Tray cleanup warning | " + ex.Message);
            }
            ExitThread();
        }
    }

    internal static class Program
    {
        private const string InstanceMutexName = @"Local\KeepAwakeTray.Instance.8f9fdc2f";

        [STAThread]
        private static void Main(string[] args)
        {
            bool startedByAutostart = false;
            bool openSettings = false;
            int exitAfterSeconds = 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--autostart", StringComparison.OrdinalIgnoreCase))
                {
                    startedByAutostart = true;
                }
                else if (string.Equals(args[i], "--settings", StringComparison.OrdinalIgnoreCase))
                {
                    openSettings = true;
                }
                else if (string.Equals(args[i], "--exit-after", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < args.Length)
                {
                    int parsed;
                    if (int.TryParse(args[++i], out parsed) && parsed > 0)
                    {
                        exitAfterSeconds = parsed;
                    }
                }
            }

            bool createdNew;
            using (Mutex instanceMutex = new Mutex(true, InstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.ApplicationExit += delegate
                    {
                        NativePower.SetThreadExecutionState(NativePower.ES_CONTINUOUS);
                        ActivityLog.Write("Application exiting | final release of ES_CONTINUOUS");
                    };
                    Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                    {
                        ActivityLog.Write("Unhandled UI exception | " + e.Exception);
                    };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        ActivityLog.Write("Unhandled exception | " + e.ExceptionObject);
                    };

                    using (TrayApplicationContext context =
                        new TrayApplicationContext(startedByAutostart, exitAfterSeconds, openSettings))
                    {
                        Application.Run(context);
                    }
                }
                finally
                {
                    instanceMutex.ReleaseMutex();
                }
            }
        }
    }
}
