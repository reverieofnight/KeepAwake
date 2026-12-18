using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    internal static class UiTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int _passed;
        private static int _failed;
        private static string _output;
        private static string _data;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _output = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "KeepAwakeTray-ui");
            Directory.CreateDirectory(_output);
            _data = Path.Combine(Path.GetTempPath(), "KeepAwakeTray-ui-data-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_data);
            Environment.SetEnvironmentVariable("KEEPAWAKE_DATA_DIR", _data);
            try
            {
                TestInputControls();
                TestImmediateApply();
            }
            catch (Exception ex)
            {
                Fail("unexpected UI harness failure: " + ex);
            }
            finally
            {
                try { Directory.Delete(_data, true); } catch { }
            }
            Console.WriteLine();
            Console.WriteLine("RESULT passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void TestInputControls()
        {
            using (Font font = new Font("Segoe UI", 18f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StepperInput stepper = new StepperInput(font))
            {
                stepper.SetBounds(0, 0, 64, 34);
                stepper.Minimum = 0;
                stepper.Maximum = 99;
                stepper.MinimumDigits = 2;
                int changes = 0;
                stepper.ValueChanged += delegate { changes++; };

                TypeText(stepper, "07");
                PressKey(stepper, Keys.Enter);
                Check(stepper.Value == 7, "stepper typed two-digit value commits on Enter");
                Check(changes == 1, "stepper raises one ValueChanged per committed value");
                PressKey(stepper, Keys.Up);
                Check(stepper.Value == 8, "stepper Up increments");
                PressKey(stepper, Keys.PageDown);
                Check(stepper.Value == 0, "stepper PageDown clamps at minimum");
                TypeText(stepper, "100");
                PressKey(stepper, Keys.Enter);
                Check(stepper.Value == 10, "stepper commits valid prefix within maximum");
                stepper.Value = 5;
                PressKey(stepper, '9');
                PressKey(stepper, '\b');
                PressKey(stepper, Keys.Enter);
                Check(stepper.Value == 5, "stepper Backspace cancels pending digits");
                Call(stepper, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
                Check(stepper.Value == 6, "stepper wheel increments immediately");
            }

            using (Font font = new Font("Segoe UI", 18f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (DateTimeInput date = new DateTimeInput(font, true))
            {
                date.SetBounds(0, 0, 146, 34);
                date.Value = new DateTime(2026, 12, 17);
                PressKey(date, Keys.Up);
                Check(date.Value == new DateTime(2026, 12, 18), "date input Up increments active day");
                PressKey(date, Keys.Left);
                PressKey(date, Keys.Up);
                Check(date.Value == new DateTime(2027, 1, 18), "date input rolls over month and year");
                PressKey(date, Keys.Right);
                TypeText(date, "25");
                Check(date.Value == new DateTime(2027, 1, 25), "date input accepts typed digits");
            }

            using (Font font = new Font("Segoe UI", 18f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (DateTimeInput time = new DateTimeInput(font, false))
            {
                time.SetBounds(0, 0, 90, 34);
                PressKey(time, Keys.Up);
                Check(time.Value.ToString("HH:mm") == "00:01", "time input Up increments minute");
                PressKey(time, Keys.Left);
                PressKey(time, Keys.Up);
                TypeText(time, "23");
                TypeText(time, "59");
                Check(time.Value.ToString("HH:mm") == "23:59", "time input accepts hour and minute");
                PressKey(time, Keys.Up);
                Check(time.Value.ToString("HH:mm") == "00:00", "time input rolls over midnight");
            }
            Console.WriteLine("PASS owner-drawn numeric and date/time input behavior");
        }

        private static void TestImmediateApply()
        {
            string settingsPath = Path.Combine(_data, "ui-settings.ini");
            AwakeController controller = new AwakeController(settingsPath);
            controller.SetLockStateForTesting(false);
            SettingsForm form = new SettingsForm(controller);
            try
            {
                Check(form.Text == "KeepAwake 设置", "window title");
                Check(GetStatic<string>(typeof(SettingsForm), "DisplayVersion") == "2.4.2",
                    "settings footer identifies the 2.4.2 release");
                Check(typeof(SettingsForm).GetField("DeveloperName", BindingFlags.NonPublic | BindingFlags.Static) == null,
                    "settings page does not display a developer credit");
                Check(controller.CurrentSettings.Enabled && controller.CurrentSettings.Mode == AwakeMode.Indefinite,
                    "initial state enabled indefinite");
                Check(controller.AppliedFlags == 0x80000001U, "initial request keeps system only");
                Check(!IsControlShown(Get<Control>(form, "_hours")) && !IsControlShown(Get<Control>(form, "_date")),
                    "schedule inputs hidden for indefinite mode");
                Check(typeof(SettingsForm).GetField("_applyRect", PrivateInstance) == null, "Apply button has been removed");
                Check(typeof(SettingsForm).GetMethod("DrawSidebar", PrivateInstance) == null
                    && typeof(SettingsForm).GetField("SidebarWidth", BindingFlags.NonPublic | BindingFlags.Static) == null,
                    "sidebar has been removed");
                RectangleF header = (RectangleF)typeof(SettingsForm).GetField("_headerRect", PrivateInstance).GetValue(form);
                Check(form.ClientSize.Width == 880 && form.ClientSize.Height == 804,
                    "settings window uses the compact 880 x 804 layout");
                Check(header.Width >= form.ClientSize.Width - 70 && header.X <= 36 && header.Height >= 86,
                    "brand header spans the full page width");
                RectangleF hint = (RectangleF)typeof(SettingsForm).GetField("_hintRect", PrivateInstance).GetValue(form);
                RectangleF close = (RectangleF)typeof(SettingsForm).GetField("_closeRect", PrivateInstance).GetValue(form);
                Check(hint.Height >= 54 && hint.Bottom < close.Top && close.Y > form.ClientSize.Height - 65,
                    "combined hint block sits above a bottom-aligned footer");
                RectangleF hero = (RectangleF)typeof(SettingsForm).GetField("_heroRect", PrivateInstance).GetValue(form);
                RectangleF modes = (RectangleF)typeof(SettingsForm).GetField("_modesRect", PrivateInstance).GetValue(form);
                RectangleF screenCard = (RectangleF)typeof(SettingsForm).GetField("_screenRect", PrivateInstance).GetValue(form);
                Check(header.Bottom < hero.Top && hero.Bottom < modes.Top && modes.Bottom < screenCard.Top
                    && screenCard.Bottom < hint.Top && hint.Bottom < close.Top,
                    "compact cards retain clear gaps without overlap");
                Check(Get<string>(form, "_notice") == "", "footer has no default promotional or how-to message");
                Check(ValidRect(form, "_closeRect"), "single Close button has a valid hit area");
                Render(form, "ui-01-initial-indefinite.png");

                // One click is enough: model, controller and OS request change together.
                Click(form, "_screenToggleRect");
                AwakeSettings screen = controller.CurrentSettings;
                Check(screen.KeepScreenOn, "screen toggle applies on first click");
                Check(controller.AppliedFlags == 0x80000003U, "screen click adds display request immediately");
                Check(Get<bool>(form, "_draft", "KeepScreenOn"), "displayed state follows applied state");
                Check(Get<string>(form, "_notice").Contains("已生效"), "immediate apply gives confirmation");
                Render(form, "ui-02-screen-enabled-immediate.png");
                Click(form, "_screenToggleRect");
                Check(!controller.CurrentSettings.KeepScreenOn && controller.AppliedFlags == 0x80000001U,
                    "second screen click turns display request off immediately");

                Click(form, "_modeRects", 2);
                Check(controller.CurrentSettings.Mode == AwakeMode.Timed, "timed mode applies on first click");
                Check(controller.ScheduledEnd.HasValue, "timed mode creates a countdown immediately");
                Check(IsControlShown(Get<Control>(form, "_hours")) && IsControlShown(Get<Control>(form, "_minutes"))
                    && !IsControlShown(Get<Control>(form, "_date")), "timed inputs shown exclusively");
                RectangleF schedule = (RectangleF)typeof(SettingsForm).GetField("_scheduleRect", PrivateInstance).GetValue(form);
                Check(schedule.Height == 72 && schedule.Bottom < ((RectangleF)typeof(SettingsForm)
                    .GetField("_screenRect", PrivateInstance).GetValue(form)).Top,
                    "compact schedule card opens without moving the footer");
                Render(form, "ui-03-timed-immediate.png");

                StepperInput hours = Get<StepperInput>(form, "_hours");
                StepperInput minutes = Get<StepperInput>(form, "_minutes");
                DateTime beforeDuration = DateTime.Now;
                hours.Value = 2;
                minutes.Value = 30;
                DateTime afterDuration = DateTime.Now;
                AwakeSettings timed = controller.CurrentSettings;
                Check(timed.Mode == AwakeMode.Timed && timed.IntervalTotalMinutes == 150, "duration commits without Apply");
                Check(controller.ScheduledEnd.HasValue
                    && controller.ScheduledEnd.Value >= beforeDuration.AddMinutes(150)
                    && controller.ScheduledEnd.Value <= afterDuration.AddMinutes(150), "duration update restarts countdown immediately");
                Render(form, "ui-04-timed-150-minutes.png");

                Click(form, "_modeRects", 3);
                Check(controller.CurrentSettings.Mode == AwakeMode.Expires, "expires mode applies on first click");
                AwakeSettings chosen = controller.CurrentSettings;
                Check(controller.ScheduledEnd.HasValue && controller.ScheduledEnd.Value == chosen.ExpireAt,
                    "choosing expires mode installs a valid future deadline");
                Check(IsControlShown(Get<Control>(form, "_date")) && IsControlShown(Get<Control>(form, "_time"))
                    && !IsControlShown(hours) && !IsControlShown(minutes), "expiry inputs shown exclusively");
                Render(form, "ui-05-expires-immediate.png");

                DateTime expiry = DateTime.Now.Date.AddDays(1).AddHours(12);
                DateTimeInput date = Get<DateTimeInput>(form, "_date");
                DateTimeInput time = Get<DateTimeInput>(form, "_time");
                date.Value = expiry.Date;
                time.Value = new DateTime(2000, 1, 1, expiry.Hour, expiry.Minute, 0);
                AwakeSettings expires = controller.CurrentSettings;
                Check(expires.Mode == AwakeMode.Expires && expires.ExpireAt == expiry, "expiry picker changes commit immediately");
                Check(controller.ScheduledEnd.HasValue && controller.ScheduledEnd.Value == expiry, "exact expiry deadline applied");
                Check(ControllerSnapshot(form).Headline.StartsWith("保持唤醒到 "), "hero reflects applied deadline");
                Render(form, "ui-06-expires-applied.png");

                Click(form, "_enabledToggleRect");
                Check(!controller.CurrentSettings.Enabled, "master switch off applies immediately");
                Check(controller.AppliedFlags == 0U, "off releases all wake requests immediately");
                Check(!IsControlShown(hours) && !IsControlShown(date) && !IsControlShown(time), "schedule inputs hide immediately");
                Render(form, "ui-07-disabled-immediate.png");
                Click(form, "_enabledToggleRect");
                Check(controller.CurrentSettings.Enabled && controller.CurrentSettings.Mode == AwakeMode.Expires,
                    "master switch on resumes last valid mode immediately");
                Click(form, "_screenToggleRect");
                Check(controller.CurrentSettings.KeepScreenOn && controller.AppliedFlags == 0x80000003U,
                    "display can be kept awake again with one click");

                // Invalid intermediate typed values never reach Windows power state.
                Click(form, "_modeRects", 2);
                hours.Value = 0;
                Check(controller.CurrentSettings.Enabled && controller.CurrentSettings.IntervalTotalMinutes == 30,
                    "0h30m valid intermediate commits immediately");
                minutes.Value = 0;
                Check(controller.CurrentSettings.Mode == AwakeMode.Timed && controller.CurrentSettings.IntervalTotalMinutes == 30,
                    "invalid 0h0m leaves last valid request untouched");
                Check(controller.AppliedFlags == 0x80000003U, "invalid value changes no power request");
                Check(Get<string>(form, "_notice") == "定时时长至少为 1 分钟。", "inline validation explains why input is not active");
                Render(form, "ui-08-invalid-duration.png");

                Click(form, "_modeRects", 1);
                Check(controller.CurrentSettings.Enabled && controller.CurrentSettings.Mode == AwakeMode.Indefinite,
                    "choosing a valid mode recovers immediately after invalid input");
                Check(controller.AppliedFlags == 0x80000003U, "recovered request remains active");
                Render(form, "ui-09-recovered-indefinite.png");

                // A click on the only remaining action closes without save/discard prompts.
                Click(form, "_closeRect");
                Application.DoEvents();
                Check(form.IsDisposed, "Close button closes immediately");
                Check(controller.CurrentSettings.Enabled && controller.CurrentSettings.KeepScreenOn
                    && controller.CurrentSettings.Mode == AwakeMode.Indefinite, "closing preserves applied settings");
                Check(controller.AppliedFlags == 0x80000003U, "closing does not release wake request");
            }
            finally
            {
                if (!form.IsDisposed)
                {
                    try { form.Close(); } catch { }
                    form.Dispose();
                }
                controller.Dispose();
            }

            // The very first click was persisted, not just held in memory.
            AwakeController reloaded = new AwakeController(settingsPath);
            try
            {
                AwakeSettings saved = reloaded.CurrentSettings;
                Check(saved.Enabled && saved.KeepScreenOn && saved.Mode == AwakeMode.Indefinite,
                    "immediate changes survive reload from disk");
            }
            finally
            {
                reloaded.Dispose();
            }
            Console.WriteLine("PASS all page edits apply immediately; no Apply or Cancel workflow remains");
        }

        private static void TypeText(Control control, string text)
        {
            foreach (char c in text) PressKey(control, c);
        }

        private static void PressKey(Control control, char character)
        {
            Call(control, "OnKeyPress", new KeyPressEventArgs(character));
        }

        private static void PressKey(Control control, Keys key)
        {
            Call(control, "OnKeyDown", new KeyEventArgs(key));
        }

        private static object Call(object target, string method, params object[] arguments)
        {
            MethodInfo info = target.GetType().GetMethod(method, PrivateInstance);
            return info.Invoke(target, arguments);
        }

        private static bool ValidRect(SettingsForm form, string field)
        {
            RectangleF r = (RectangleF)typeof(SettingsForm).GetField(field, PrivateInstance).GetValue(form);
            return r.Width > 0 && r.Height > 0 && r.X + r.Width <= form.ClientSize.Width && r.Y + r.Height <= form.ClientSize.Height;
        }

        private static bool IsControlShown(Control control)
        {
            MethodInfo state = typeof(Control).GetMethod("GetState", PrivateInstance);
            return (bool)state.Invoke(control, new object[] { 2 });
        }

        private static void Click(SettingsForm form, string field, int index = -1)
        {
            object value = typeof(SettingsForm).GetField(field, PrivateInstance).GetValue(form);
            RectangleF rect = value is RectangleF[] ? ((RectangleF[])value)[index] : (RectangleF)value;
            int x = (int)Math.Round(rect.X + rect.Width / 2f);
            int y = (int)Math.Round(rect.Y + rect.Height / 2f);
            MethodInfo click = typeof(SettingsForm).GetMethod("OnMouseClick", PrivateInstance);
            click.Invoke(form, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
            Application.DoEvents();
        }

        private static T Get<T>(SettingsForm form, string field, string property = null)
        {
            object value = typeof(SettingsForm).GetField(field, PrivateInstance).GetValue(form);
            if (property == null) return (T)value;
            FieldInfo p = value.GetType().GetField(property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return (T)p.GetValue(value);
        }

        private static T GetStatic<T>(Type type, string field)
        {
            return (T)type.GetField(field, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        }

        private static AwakeSnapshot ControllerSnapshot(SettingsForm form)
        {
            return Get<AwakeController>(form, "_controller").GetSnapshot();
        }

        private static void Render(SettingsForm form, string fileName)
        {
            form.PerformLayout();
            Application.DoEvents();
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
            {
                // Prime the child windows so the framework's parent capture
                // composites the owner-drawn inputs together with the form.
                foreach (Control child in form.Controls)
                {
                    if (child.Width <= 0 || child.Height <= 0 || !IsControlShown(child)) continue;
                    using (Bitmap priming = new Bitmap(child.Width, child.Height))
                    {
                        child.DrawToBitmap(priming, new Rectangle(0, 0, child.Width, child.Height));
                    }
                }
                Application.DoEvents();
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save(Path.Combine(_output, fileName), ImageFormat.Png);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("PASS " + message);
            }
            else
            {
                Fail(message);
            }
        }

        private static void Fail(string message)
        {
            _failed++;
            Console.WriteLine("FAIL " + message);
        }
    }
}
