using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    internal static class ControllerTests
    {
        private static int _passed;
        private static int _failed;
        private static string _directory;

        [STAThread]
        private static int Main()
        {
            _directory = Path.Combine(Path.GetTempPath(), "KeepAwakeTray-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            try
            {
                Run("defaults: enabled indefinitely, system only", TestDefaults);
                Run("screen request and lock/unlock transition", TestScreenAndLock);
                Run("passive, pause and resume", TestPassiveAndPause);
                Run("timed countdown and restart rules", TestTimed);
                Run("expires-at, expiry event and restoration", TestExpires);
                Run("expired persisted session starts disabled", TestExpiredPersisted);
                Run("save, reload and shutdown cleanup", TestPersistenceAndShutdown);
                Run("input normalization and validation", TestNormalizationAndValidation);
                Run("activity log contains restoration evidence", TestActivityLog);
            }
            catch (Exception ex)
            {
                Fail("unexpected harness failure: " + ex);
            }
            finally
            {
                try { Directory.Delete(_directory, true); } catch { }
            }

            Console.WriteLine();
            Console.WriteLine("RESULT passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            int before = _failed;
            try
            {
                test();
                if (_failed == before) Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                Fail(name + ": " + ex);
            }
        }

        private static string NewPath(string name)
        {
            return Path.Combine(_directory, name + ".ini");
        }

        private static void Check(bool condition, string message)
        {
            if (condition)
            {
                _passed++;
            }
            else
            {
                Fail(message);
            }
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            Check(object.Equals(expected, actual), message + " (expected=" + expected + ", actual=" + actual + ")");
        }

        private static void Fail(string message)
        {
            _failed++;
            Console.WriteLine("FAIL " + message);
        }

        private static AwakeSettings Configure(bool enabled, AwakeMode mode, bool keepScreen)
        {
            AwakeSettings s = new AwakeSettings();
            s.Enabled = enabled;
            s.Mode = mode;
            s.KeepScreenOn = keepScreen;
            return s;
        }

        private static void TestDefaults()
        {
            using (AwakeController c = new AwakeController(NewPath("defaults")))
            {
                c.SetLockStateForTesting(false);
                AwakeSnapshot s = c.GetSnapshot();
                Check(s.Settings.Enabled, "enabled by default");
                Equal(AwakeMode.Indefinite, s.Settings.Mode, "indefinite default");
                Check(!s.Settings.KeepScreenOn, "screen sleep allowed by default");
                Check(s.IsActive, "active after startup");
                Equal(0x80000001U, c.AppliedFlags, "ES_CONTINUOUS|ES_SYSTEM_REQUIRED");
                Check(!s.DisplayRequired, "display request absent by default");
                Check(s.Headline.Contains("正在无限期保持唤醒"), "active headline");
                Check(s.TrayStatus.Contains("仅系统"), "tray reports system only");
                Check(File.Exists(NewPath("defaults")), "settings created on first run");
                string saved = File.ReadAllText(NewPath("defaults"));
                Check(saved.Contains("version=2") && saved.Contains("enabled=true") && saved.Contains("mode=1"),
                    "settings persisted as v2");
            }
        }

        private static void TestScreenAndLock()
        {
            using (AwakeController c = new AwakeController(NewPath("screen")))
            {
                c.SetLockStateForTesting(false);
                AwakeSettings desired = c.CurrentSettings;
                desired.KeepScreenOn = true;
                c.ApplySettings(desired);
                Equal(0x80000003U, c.AppliedFlags, "display request added");
                AwakeSnapshot active = c.GetSnapshot();
                Check(active.DisplayRequired, "snapshot reports display");
                Check(active.Detail.Contains("同时保持系统和屏幕唤醒"), "detail reports both");

                c.SetLockStateForTesting(true);
                Equal(0x80000001U, c.AppliedFlags, "locked drops display request only");
                AwakeSnapshot locked = c.GetSnapshot();
                Check(locked.IsLocked && !locked.DisplayRequired && locked.IsActive, "locked snapshot active system only");
                Check(locked.Detail.Contains("已锁屏"), "locked explanation shown");
                Check(!locked.TrayStatus.Contains("系统+屏幕"), "tray hides display while locked");

                c.SetLockStateForTesting(false);
                Equal(0x80000003U, c.AppliedFlags, "unlock restores display request");
                AwakeSnapshot unlocked = c.GetSnapshot();
                Check(!unlocked.IsLocked && unlocked.DisplayRequired, "unlocked snapshot restored");

                desired = c.CurrentSettings;
                desired.KeepScreenOn = false;
                c.ApplySettings(desired);
                Equal(0x80000001U, c.AppliedFlags, "screen off removes display request");
                Check(!c.GetSnapshot().DisplayRequired, "display flag cleared");
            }
        }

        private static void TestPassiveAndPause()
        {
            using (AwakeController c = new AwakeController(NewPath("passive")))
            {
                c.SetLockStateForTesting(false);
                AwakeSettings desired = Configure(true, AwakeMode.Passive, true);
                c.ApplySettings(desired);
                Equal(0U, c.AppliedFlags, "passive requests nothing");
                AwakeSnapshot passive = c.GetSnapshot();
                Check(!passive.IsActive && !passive.DisplayRequired, "passive snapshot inactive");
                Check(passive.TrayToggleText == "停用 Awake（继续遵循电源计划）", "passive tray wording");
                Check(passive.TrayStatus.Contains("不请求唤醒"), "passive status wording");

                c.SetEnabled(false);
                Equal(0U, c.AppliedFlags, "disabled requests nothing");
                Check(!c.CurrentSettings.Enabled, "disabled saved");
                Check(c.GetSnapshot().TrayToggleText == "恢复保持唤醒", "disabled tray action");
                c.SetEnabled(false);
                Check(!c.GetSnapshot().IsActive, "disabling twice remains inert");

                c.SetEnabled(true);
                Equal(AwakeMode.Indefinite, c.CurrentSettings.Mode, "resuming passive uses indefinite");
                Check(c.CurrentSettings.Enabled && c.CurrentSettings.KeepScreenOn, "resume keeps screen preference");
                Equal(0x80000003U, c.AppliedFlags, "resumed passive is active");

                c.SetEnabled(false);
                AwakeSettings restored = c.CurrentSettings;
                restored.Enabled = true;
                restored.Mode = AwakeMode.Indefinite;
                c.ApplySettings(restored);
                Equal(0x80000003U, c.AppliedFlags, "indefinite with retained screen preference");

                c.SetEnabled(false);
                c.SetEnabled(true);
                Equal(AwakeMode.Indefinite, c.CurrentSettings.Mode, "resuming indefinite preserves mode");
                Equal(0x80000003U, c.AppliedFlags, "resuming indefinite active with saved screen preference");
            }
        }

        private static void TestTimed()
        {
            using (AwakeController c = new AwakeController(NewPath("timed")))
            {
                c.SetLockStateForTesting(false);
                AwakeSettings desired = Configure(true, AwakeMode.Timed, true);
                desired.IntervalHours = 0;
                desired.IntervalMinutes = 2;
                DateTime before = DateTime.Now;
                c.ApplySettings(desired);
                DateTime after = DateTime.Now;
                DateTime? first = c.ScheduledEnd;
                Check(first.HasValue, "timed session gets end time");
                Check(first.Value >= before.AddMinutes(2) && first.Value <= after.AddMinutes(2),
                    "countdown begins at configured 2 minutes");
                Equal(0x80000003U, c.AppliedFlags, "timed request active");
                AwakeSnapshot timed = c.GetSnapshot();
                Check(timed.HasEndTime && timed.Headline.Contains("正在定时保持唤醒"), "timed headline");
                Check(timed.TrayStatus.Contains("定时") && timed.TrayStatus.Contains("系统+屏幕"), "timed tray status");

                desired = c.CurrentSettings;
                desired.KeepScreenOn = false;
                c.ApplySettings(desired);
                Check(c.ScheduledEnd.HasValue && c.ScheduledEnd.Value == first.Value, "display change keeps countdown");
                Equal(0x80000001U, c.AppliedFlags, "screen switch applies immediately");

                desired = c.CurrentSettings;
                desired.IntervalHours = 0;
                desired.IntervalMinutes = 3;
                DateTime beforeRestart = DateTime.Now;
                c.ApplySettings(desired);
                DateTime afterRestart = DateTime.Now;
                DateTime? second = c.ScheduledEnd;
                Check(second.HasValue && second.Value > first.Value, "interval change restarts countdown");
                Check(second.Value >= beforeRestart.AddMinutes(3) && second.Value <= afterRestart.AddMinutes(3),
                    "restarted countdown uses new 3 minute interval");

                desired = c.CurrentSettings;
                desired.Mode = AwakeMode.Indefinite;
                c.ApplySettings(desired);
                Check(!c.ScheduledEnd.HasValue, "leaving timed clears schedule");
                Check(!c.GetSnapshot().HasEndTime, "indefinite snapshot has no end time");
            }
        }

        private static void TestExpires()
        {
            AwakeController c = new AwakeController(NewPath("expires"));
            try
            {
                c.SetLockStateForTesting(false);
                AwakeSettings desired = Configure(true, AwakeMode.Expires, true);
                desired.ExpireAt = DateTime.Now.AddMinutes(30);
                desired.ExpireAt = new DateTime(desired.ExpireAt.Year, desired.ExpireAt.Month, desired.ExpireAt.Day,
                    desired.ExpireAt.Hour, desired.ExpireAt.Minute, 0, DateTimeKind.Local);
                DateTime expected = desired.ExpireAt;
                c.ApplySettings(desired);
                Equal(expected, c.ScheduledEnd.Value, "expiry stored as local whole minute");
                Equal(0x80000003U, c.AppliedFlags, "expires-at request active");
                AwakeSnapshot before = c.GetSnapshot();
                Check(before.HasEndTime && before.Headline.StartsWith("保持唤醒到 "), "expires headline");
                Check(before.Remaining > TimeSpan.Zero && before.Remaining <= TimeSpan.FromMinutes(30), "remaining positive");

                desired = c.CurrentSettings;
                desired.KeepScreenOn = false;
                c.ApplySettings(desired);
                Equal(expected, c.ScheduledEnd.Value, "display change keeps expiry time");
                desired = c.CurrentSettings;
                desired.KeepScreenOn = true;
                c.ApplySettings(desired);

                int expirations = 0;
                AwakeMode eventMode = AwakeMode.Passive;
                string eventMessage = null;
                c.Expired += delegate(object sender, AwakeExpiredEventArgs e)
                {
                    expirations++;
                    eventMode = e.Mode;
                    eventMessage = e.Message;
                };
                // White-box clock jump: avoid waiting for wall-clock time in a fast test.
                FieldInfo endsAt = typeof(AwakeController).GetField("_endsAt", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo privateSettings = typeof(AwakeController).GetField("_settings", BindingFlags.NonPublic | BindingFlags.Instance);
                endsAt.SetValue(c, DateTime.Now.AddMilliseconds(-1));
                ((AwakeSettings)privateSettings.GetValue(c)).ExpireAt = DateTime.Now.AddMinutes(-1);
                c.Poll();
                Equal(1, expirations, "expiry event raised once");
                Equal(AwakeMode.Expires, eventMode, "expiry event carries mode");
                Check(!string.IsNullOrEmpty(eventMessage) && eventMessage.Contains("恢复 Windows 电源计划"), "expiry message");
                AwakeSnapshot after = c.GetSnapshot();
                Check(!after.Settings.Enabled && !after.IsActive, "expiry disables and is inactive");
                Equal(0U, c.AppliedFlags, "expiry releases flags");
                Check(after.Headline == "Awake 未启用" && !after.HasEndTime, "expired snapshot paused");
                string saved = File.ReadAllText(NewPath("expires"));
                Check(saved.Contains("enabled=false") && saved.Contains("mode=3"), "expiration saved, mode retained");
                c.Poll();
                Equal(1, expirations, "no duplicate expiry event");

                bool rejected = false;
                try { c.SetEnabled(true); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, "tray resume rejects an already expired date");
                Check(!c.CurrentSettings.Enabled, "rejected resume leaves disabled state");

                AwakeSettings renewed = c.CurrentSettings;
                renewed.Enabled = true;
                renewed.ExpireAt = DateTime.Now.AddMinutes(10);
                c.ApplySettings(renewed);
                Equal(0x80000003U, c.AppliedFlags, "renewed expiry works");
            }
            finally
            {
                c.Dispose();
            }
        }

        private static void TestExpiredPersisted()
        {
            string path = NewPath("already-expired");
            SettingsStore store = new SettingsStore(path);
            AwakeSettings stale = Configure(true, AwakeMode.Expires, true);
            stale.ExpireAt = DateTime.Now.AddMinutes(-5);
            store.Save(stale);
            using (AwakeController c = new AwakeController(path))
            {
                c.SetLockStateForTesting(false);
                Check(!c.CurrentSettings.Enabled, "expired persisted session disabled on startup");
                Equal(AwakeMode.Expires, c.CurrentSettings.Mode, "expired mode retained for editing");
                Equal(0U, c.AppliedFlags, "expired startup requests nothing");
                AwakeSnapshot snapshot = c.GetSnapshot();
                Check(!snapshot.IsActive && !snapshot.ShowActiveIcon, "expired startup shows paused icon");
                string saved = File.ReadAllText(path);
                Check(saved.Contains("enabled=false"), "startup expiry correction persisted");
            }
        }

        private static void TestPersistenceAndShutdown()
        {
            string path = NewPath("reload");
            DateTime expiry;
            AwakeController c = new AwakeController(path);
            c.SetLockStateForTesting(false);
            AwakeSettings desired = Configure(true, AwakeMode.Timed, true);
            desired.IntervalHours = 4;
            desired.IntervalMinutes = 25;
            c.ApplySettings(desired);
            DateTime firstEnd = c.ScheduledEnd.Value;
            c.Shutdown("test-shutdown");
            Equal(0U, c.AppliedFlags, "shutdown releases flags");
            Check(!c.GetSnapshot().IsActive, "snapshot inactive after shutdown");
            c.Dispose();
            c.Dispose();

            using (AwakeController reloaded = new AwakeController(path))
            {
                reloaded.SetLockStateForTesting(false);
                AwakeSettings saved = reloaded.CurrentSettings;
                Check(saved.Enabled && saved.Mode == AwakeMode.Timed && saved.KeepScreenOn, "mode restored");
                Equal(4, saved.IntervalHours, "saved hours");
                Equal(25, saved.IntervalMinutes, "saved minutes");
                Check(reloaded.ScheduledEnd.HasValue && reloaded.ScheduledEnd.Value >= DateTime.Now.AddMinutes(25),
                    "timed countdown restarts on application start");
                Equal(0x80000003U, reloaded.AppliedFlags, "reloaded active");
                Check(reloaded.GetSnapshot().TrayStatus.Contains("定时"), "reloaded timed snapshot");
            }

            AwakeSettings exp = Configure(true, AwakeMode.Expires, false);
            exp.ExpireAt = DateTime.Now.AddHours(2);
            exp.ExpireAt = new DateTime(exp.ExpireAt.Year, exp.ExpireAt.Month, exp.ExpireAt.Day,
                exp.ExpireAt.Hour, exp.ExpireAt.Minute, 0, DateTimeKind.Local);
            expiry = exp.ExpireAt;
            using (AwakeController writer = new AwakeController(path))
            {
                writer.SetLockStateForTesting(false);
                writer.ApplySettings(exp);
            }
            using (AwakeController reloaded = new AwakeController(path))
            {
                reloaded.SetLockStateForTesting(false);
                Check(reloaded.CurrentSettings.Enabled && reloaded.CurrentSettings.Mode == AwakeMode.Expires, "expires restored enabled");
                Equal(expiry, reloaded.ScheduledEnd.Value, "expires restored timestamp");
                Equal(0x80000001U, reloaded.AppliedFlags, "saved screen-off preference restored");
            }
        }

        private static void TestNormalizationAndValidation()
        {
            AwakeSettings s = Configure(true, AwakeMode.Timed, false);
            s.IntervalHours = -7;
            s.IntervalMinutes = 500;
            SettingsStore.Normalize(s, false);
            Equal(0, s.IntervalHours, "negative hours clamped");
            Equal(59, s.IntervalMinutes, "minutes clamped to UI maximum");

            s.IntervalHours = 0;
            s.IntervalMinutes = 0;
            SettingsStore.Normalize(s, false);
            Equal(1, s.IntervalHours, "zero duration repaired to one hour");
            Equal(0, s.IntervalMinutes, "zero minutes repaired");

            using (AwakeController c = new AwakeController(NewPath("validation")))
            {
                c.SetLockStateForTesting(false);
                AwakeSettings desired = Configure(true, AwakeMode.Timed, false);
                desired.IntervalHours = 0;
                desired.IntervalMinutes = 0;
                bool rejected = false;
                try { c.ApplySettings(desired); }
                catch (ArgumentException) { rejected = true; }
                Check(rejected, "zero timed interval rejected by controller");
                Equal(AwakeMode.Indefinite, c.CurrentSettings.Mode, "rejected update leaves state untouched");

                desired = Configure(true, AwakeMode.Expires, false);
                desired.ExpireAt = DateTime.Now.AddMinutes(-1);
                rejected = false;
                try { c.ApplySettings(desired); }
                catch (ArgumentException) { rejected = true; }
                Check(rejected, "past expiry rejected");
                Equal(AwakeMode.Indefinite, c.CurrentSettings.Mode, "rejected expiry leaves state untouched");

                desired = Configure(true, AwakeMode.Timed, false);
                desired.IntervalHours = 99;
                desired.IntervalMinutes = 59;
                c.ApplySettings(desired);
                Check(c.CurrentSettings.IntervalTotalMinutes == 5999, "maximum interval accepted");

                bool disposedRejected = false;
                c.Dispose();
                try { c.SetEnabled(false); }
                catch (ObjectDisposedException) { disposedRejected = true; }
                Check(disposedRejected, "disposed controller rejects changes");
            }
        }

        private static void TestActivityLog()
        {
            string dataDirectory = Environment.GetEnvironmentVariable("KEEPAWAKE_DATA_DIR");
            Check(!string.IsNullOrEmpty(dataDirectory), "test activity log is redirected");
            if (string.IsNullOrEmpty(dataDirectory)) return;
            string log = Path.Combine(dataDirectory, "activity.log");
            Check(File.Exists(log), "activity log exists at " + log);
            if (!File.Exists(log)) return;
            string text = File.ReadAllText(log);
            Check(text.Contains("Application started"), "startup recorded");
            Check(text.Contains("locked=True") && text.Contains("reason=test-locked"), "lock transition recorded");
            Check(text.Contains("reason=test-unlocked"), "unlock transition recorded");
            Check(text.Contains("Awake EXPIRED"), "expiry recorded");
            Check(text.Contains("Awake RELEASED on exit"), "exit release recorded");
            Check(text.Contains("ES_CONTINUOUS|ES_SYSTEM_REQUIRED|ES_DISPLAY_REQUIRED"), "display request recorded");
            Check(text.Contains("previousState=0x"), "API return state recorded");
        }
    }
}
