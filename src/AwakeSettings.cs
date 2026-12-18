using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace KeepAwakeTray
{
    /// <summary>Numeric values match the mode values used by PowerToys Awake.</summary>
    internal enum AwakeMode
    {
        Passive = 0,
        Indefinite = 1,
        Timed = 2,
        Expires = 3
    }

    internal sealed class AwakeSettings
    {
        internal const int MaximumHours = 99;
        internal const int MaximumMinutes = 59;

        public bool Enabled = true;
        public AwakeMode Mode = AwakeMode.Indefinite;
        public bool KeepScreenOn = false;
        public int IntervalHours = 1;
        public int IntervalMinutes = 0;
        public DateTime ExpireAt;

        internal AwakeSettings()
        {
            ExpireAt = DateTime.Now.AddHours(1);
        }

        internal int IntervalTotalMinutes
        {
            get { return (IntervalHours * 60) + IntervalMinutes; }
        }

        internal AwakeSettings Clone()
        {
            return (AwakeSettings)MemberwiseClone();
        }
    }

    /// <summary>
    /// Human-readable, dependency-free persistence for the settings page.
    /// The default location is %LOCALAPPDATA%\KeepAwake\settings.ini. The
    /// KEEPAWAKE_DATA_DIR override is only for automated tests and smoke runs.
    /// A custom path is accepted so tests never touch the user's real settings.
    /// </summary>
    internal sealed class SettingsStore
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss";

        internal static readonly string DefaultDirectory = ResolveDefaultDirectory();

        private static string ResolveDefaultDirectory()
        {
            string overrideDirectory = Environment.GetEnvironmentVariable("KEEPAWAKE_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                return overrideDirectory;
            }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KeepAwake");
        }

        internal static readonly string DefaultPath = Path.Combine(DefaultDirectory, "settings.ini");

        internal readonly string FilePath;

        internal SettingsStore(string filePath)
        {
            FilePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath;
        }

        internal static AwakeSettings CreateDefault()
        {
            return new AwakeSettings();
        }

        internal AwakeSettings Load()
        {
            AwakeSettings settings = CreateDefault();
            try
            {
                if (!File.Exists(FilePath))
                {
                    return settings;
                }

                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string rawLine in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1).Trim();
                    values[key] = value;
                }

                bool parsed;
                bool boolValue;
                string text;

                if (values.TryGetValue("enabled", out text)
                    && bool.TryParse(text, out boolValue))
                {
                    settings.Enabled = boolValue;
                }

                int modeValue;
                if (values.TryGetValue("mode", out text)
                    && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out modeValue)
                    && Enum.IsDefined(typeof(AwakeMode), modeValue))
                {
                    settings.Mode = (AwakeMode)modeValue;
                }

                if (values.TryGetValue("keepScreenOn", out text)
                    && bool.TryParse(text, out boolValue))
                {
                    settings.KeepScreenOn = boolValue;
                }

                int integerValue;
                if (values.TryGetValue("intervalHours", out text)
                    && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out integerValue))
                {
                    settings.IntervalHours = integerValue;
                }

                if (values.TryGetValue("intervalMinutes", out text)
                    && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out integerValue))
                {
                    settings.IntervalMinutes = integerValue;
                }

                if (values.TryGetValue("expireAt", out text))
                {
                    DateTime timestamp;
                    if (DateTime.TryParseExact(
                        text, TimestampFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal, out timestamp))
                    {
                        settings.ExpireAt = DateTime.SpecifyKind(timestamp, DateTimeKind.Local);
                    }
                }

                parsed = true;
                if (!parsed)
                {
                    return CreateDefault();
                }
                Normalize(settings, false);
                return settings;
            }
            catch (Exception ex)
            {
                ActivityLog.Write("Settings load failed; using defaults | " + ex.GetType().Name + ": " + ex.Message);
                return CreateDefault();
            }
        }

        internal void Save(AwakeSettings settings)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("# KeepAwake settings v2");
            text.AppendLine("version=2");
            text.AppendLine("enabled=" + (settings.Enabled ? "true" : "false"));
            text.AppendLine("mode=" + ((int)settings.Mode).ToString(CultureInfo.InvariantCulture));
            text.AppendLine("keepScreenOn=" + (settings.KeepScreenOn ? "true" : "false"));
            text.AppendLine("intervalHours=" + settings.IntervalHours.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("intervalMinutes=" + settings.IntervalMinutes.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("expireAt=" + settings.ExpireAt.ToString(TimestampFormat, CultureInfo.InvariantCulture));
            text.AppendLine();

            string directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            string temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, text.ToString(), Utf8NoBom);
            if (File.Exists(FilePath))
            {
                try
                {
                    File.Replace(temporary, FilePath, null);
                }
                catch (IOException)
                {
                    File.Copy(temporary, FilePath, true);
                    File.Delete(temporary);
                }
            }
            else
            {
                File.Move(temporary, FilePath);
            }
        }

        /// <summary>Coerces values into the range offered by the settings page.</summary>
        internal static void Normalize(AwakeSettings settings, bool repairExpiredClock)
        {
            if (!Enum.IsDefined(typeof(AwakeMode), settings.Mode))
            {
                settings.Mode = AwakeMode.Indefinite;
            }
            settings.IntervalHours = Math.Max(0, Math.Min(AwakeSettings.MaximumHours, settings.IntervalHours));
            settings.IntervalMinutes = Math.Max(0, Math.Min(AwakeSettings.MaximumMinutes, settings.IntervalMinutes));
            if (settings.IntervalTotalMinutes < 1)
            {
                settings.IntervalHours = 1;
                settings.IntervalMinutes = 0;
            }
            if (settings.ExpireAt == DateTime.MinValue)
            {
                settings.ExpireAt = DateTime.Now.AddHours(1);
            }
            settings.ExpireAt = DateTime.SpecifyKind(
                new DateTime(
                    settings.ExpireAt.Year, settings.ExpireAt.Month, settings.ExpireAt.Day,
                    settings.ExpireAt.Hour, settings.ExpireAt.Minute, 0),
                DateTimeKind.Local);
            if (repairExpiredClock && settings.ExpireAt <= DateTime.Now)
            {
                settings.ExpireAt = DateTime.Now.AddMinutes(1);
                settings.ExpireAt = new DateTime(
                    settings.ExpireAt.Year, settings.ExpireAt.Month, settings.ExpireAt.Day,
                    settings.ExpireAt.Hour, settings.ExpireAt.Minute, 0, DateTimeKind.Local);
            }
        }
    }
}
