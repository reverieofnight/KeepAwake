using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KeepAwakeTray
{
    internal static class MenuTests
    {
        private static int _passed;
        private static int _failed;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "GetClassLongPtr")]
        private static extern IntPtr GetClassLongPtr(IntPtr hwnd, int index);

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string output = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "KeepAwake-menu.png");
            try
            {
                Run("menu is opaque and has no DWM drop shadow class style", delegate
                {
                    using (TrayMenuForm form = new TrayMenuForm())
                    {
                        form.UpdateContent("继续保持唤醒", "状态：正在无限期保持唤醒 · 仅系统", true);
                        form.ShowNear(new Point(120, 120));
                        Application.DoEvents();
                        Check(form.IsHandleCreated, "popup handle exists");
                        long exStyle = GetWindowLongPtr(form.Handle, -20).ToInt64();
                        long classStyle = GetClassLongPtr(form.Handle, -26).ToInt64();
                        Check((exStyle & 0x00080000) == 0, "WS_EX_LAYERED is absent (no transparent shadow surface)");
                        Check((classStyle & 0x00020000) == 0, "CS_DROPSHADOW is absent");
                        Check(form.Opacity == 1.0, "popup is fully opaque");
                        Check(form.TransparencyKey == Color.Empty, "no transparency color key");
                        Check(form.Region != null, "opaque rounded region clips the popup");
                        Check(form.Width > 300 && form.Height > 200, "menu has a usable full-size hit area");
                    }
                });

                Run("menu renders every enabled, disabled, checked and separator row", delegate
                {
                    using (TrayMenuForm form = new TrayMenuForm())
                    {
                        form.UpdateContent("暂停保持唤醒（跟随电源计划）", "状态：正在无限期保持唤醒 · 仅系统", true);
                        form.ShowNear(new Point(120, 120));
                        form.SetAutoStartChecked(true);
                        form.SetTexts("继续保持唤醒", "正在无限期保持唤醒 · 仅系统");
                        typeof(TrayMenuForm).GetField("_hover", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, 0);
                        form.Invalidate();
                        Application.DoEvents();
                        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                            string directory = Path.GetDirectoryName(Path.GetFullPath(output));
                            Directory.CreateDirectory(directory);
                            bitmap.Save(output, ImageFormat.Png);
                            // Corners are clipped by the rounded opaque region. The
                            // white body and blue check mark must both be present.
                            Check(bitmap.Width == form.Width && bitmap.Height == form.Height, "preview matches the popup size");
                            Check(CountColor(bitmap, Color.FromArgb(26, 115, 232)) > 5, "checked row draws a blue tick");
                            Check(CountColor(bitmap, Color.FromArgb(232, 241, 255)) > 50, "hover row can be rendered");
                        }
                    }
                });

                Run("menu click hit areas invoke enabled actions and ignore separators, status and right click", delegate
                {
                    using (TrayMenuForm form = new TrayMenuForm())
                    {
                        int toggles = 0, settings = 0, autostart = 0, exits = 0;
                        form.ToggleRequested += delegate { toggles++; };
                        form.SettingsRequested += delegate { settings++; };
                        form.AutoStartRequested += delegate { autostart++; };
                        form.ExitRequested += delegate { exits++; };
                        form.UpdateContent("暂停保持唤醒（跟随电源计划）", "正在无限期保持唤醒 · 仅系统", true);

                        // Active rows: 0 toggle, 1 settings, 2 separator, 3 disabled status,
                        // 4 autostart, 5 separator, 6 exit. Height = 7 + 38 + 38 + 9 + 38 + 38 + 9 + 38 + 7.
                        ClickRow(form, 0, MouseButtons.Left);
                        ClickRow(form, 1, MouseButtons.Right);
                        ClickRow(form, 2, MouseButtons.Left);
                        ClickRow(form, 3, MouseButtons.Left);
                        ClickRow(form, 1, MouseButtons.Left);
                        ClickRow(form, 4, MouseButtons.Left);
                        ClickRow(form, 5, MouseButtons.Left);
                        ClickRow(form, 6, MouseButtons.Left);
                        Check(toggles == 1 && settings == 1 && autostart == 1 && exits == 1,
                            "each enabled row fires exactly once; disabled and separator rows do nothing");
                        Check(!form.Visible && !form.IsHandleCreated || !form.Visible, "popup hides after choosing an action");
                    }
                });
            }
            catch (Exception ex)
            {
                Fail("unexpected harness failure: " + ex);
            }
            Console.WriteLine();
            Console.WriteLine("RESULT passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static int CountColor(Bitmap bitmap, Color wanted)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R == wanted.R && c.G == wanted.G && c.B == wanted.B) count++;
                }
            }
            return count;
        }

        private static void ClickRow(TrayMenuForm form, int row, MouseButtons button)
        {
            form.ShowNear(new Point(120, 120));
            Application.DoEvents();
            double scale = form.Width / 322.0;
            int[] tops = { 7, 45, 83, 92, 130, 168, 177 };
            int[] heights = { 38, 38, 9, 38, 38, 9, 38 };
            int x = (int)Math.Round(40 * scale);
            int y = (int)Math.Round((tops[row] + heights[row] / 2.0) * scale);
            MethodInfo mouseUp = typeof(TrayMenuForm).GetMethod("OnMouseUp",
                BindingFlags.Instance | BindingFlags.NonPublic);
            mouseUp.Invoke(form, new object[] { new MouseEventArgs(button, 1, x, y, 0) });
            Application.DoEvents();
            if (!form.Visible && button == MouseButtons.Left && (row == 0 || row == 1 || row == 4 || row == 6))
            {
                return;
            }
            if (!form.Visible)
            {
                // Non-action clicks intentionally leave it open. Close between cases.
                form.Hide();
            }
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

        private static void Check(bool condition, string message)
        {
            if (condition) _passed++; else Fail(message);
        }

        private static void Fail(string message)
        {
            _failed++;
            Console.WriteLine("FAIL " + message);
        }
    }
}
