using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KeepAwakeTray
{
    internal static class NativePower
    {
        internal const uint ES_CONTINUOUS = 0x80000000U;
        internal const uint ES_SYSTEM_REQUIRED = 0x00000001U;
        internal const uint ES_DISPLAY_REQUIRED = 0x00000002U;

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint SetThreadExecutionState(uint esFlags);
    }

    /// <summary>
    /// Detects whether the input desktop is the normal "Default" desktop.
    /// The lock screen and other secure desktops have a different name or
    /// cannot be opened by a normal desktop process.
    /// </summary>
    internal static class NativeDesktop
    {
        private const uint DESKTOP_READOBJECTS = 0x0001U;
        private const int UOI_NAME = 2;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetUserObjectInformation(
            IntPtr hObj, int nIndex, StringBuilder pvInfo, uint nLength, out uint lpnLengthNeeded);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseDesktop(IntPtr hDesktop);

        internal static bool IsWorkstationLocked()
        {
            IntPtr desktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
            if (desktop == IntPtr.Zero)
            {
                return true;
            }
            try
            {
                StringBuilder name = new StringBuilder(256);
                uint needed;
                if (!GetUserObjectInformation(
                    desktop, UOI_NAME, name, (uint)(name.Capacity * sizeof(char)), out needed))
                {
                    return true;
                }
                return !string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                CloseDesktop(desktop);
            }
        }
    }

    /// <summary>
    /// Tiny append-only activity log. It records state changes and the result of
    /// SetThreadExecutionState so the power request can be verified later.
    /// </summary>
    internal static class ActivityLog
    {
        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly string LogDir = ResolveLogDirectory();
        private static string ResolveLogDirectory()
        {
            // Automated tests redirect the activity log so they never mix
            // synthetic lock/expiry entries into the user's real history.
            string overrideDirectory = Environment.GetEnvironmentVariable("KEEPAWAKE_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                return overrideDirectory;
            }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KeepAwake");
        }
        private static readonly string LogFile = Path.Combine(LogDir, "activity.log");

        internal static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(LogDir);
                    string line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz")
                        + " [PID " + Process.GetCurrentProcess().Id + "] " + message
                        + Environment.NewLine;
                    File.AppendAllText(LogFile, line, Utf8NoBom);
                }
            }
            catch
            {
                // A logging failure must never interrupt the power request or tray UI.
            }
        }
    }
}
