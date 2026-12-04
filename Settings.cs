using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AudioBridge
{
    // User preferences in %LOCALAPPDATA%\AudioBridge\settings.ini (key=value lines).
    static class Settings
    {
        // Previews and tests: defaults only, nothing read from or written to disk.
#pragma warning disable 0649 // assigned only by preview and test builds
        public static bool Disabled;
#pragma warning restore 0649

        public static string ThemeName;      // "dark", "light" or null = follow Windows
        public static string Language;       // "ru", "en" or null = follow Windows
        public static string PhoneId;        // last phone the user chose to receive from
        public static int Volume = -1;       // last phone volume, -1 = not stored yet
        public static bool AutoConnect = true;
        public static bool Notifications = true;
        public static bool Hotkeys;
        public static bool Reconnect = true;
        public static bool LogCollapsed;

        public static event Action Changed;
        static bool dirty;

        static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioBridge"); }
        }

        static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }

        public static void Load()
        {
            if (Disabled) return;
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int split = line.IndexOf('=');
                        if (split <= 0) continue;
                        string key = line.Substring(0, split).Trim();
                        string value = line.Substring(split + 1).Trim();
                        int number;
                        switch (key)
                        {
                            case "theme": if (value == "dark" || value == "light") ThemeName = value; break;
                            case "language": if (value == "ru" || value == "en") Language = value; break;
                            case "phone": if (value.Length > 0) PhoneId = value; break;
                            case "volume": if (int.TryParse(value, out number) && number >= 0 && number <= 200) Volume = number; break;
                            case "autoconnect": AutoConnect = value == "1"; break;
                            case "notifications": Notifications = value == "1"; break;
                            case "hotkeys": Hotkeys = value == "1"; break;
                            case "reconnect": Reconnect = value == "1"; break;
                            case "logcollapsed": LogCollapsed = value == "1"; break;
                        }
                    }
                }
                else
                {
                    // Theme choice made before settings.ini existed.
                    string legacy = Path.Combine(Folder, "theme.txt");
                    if (File.Exists(legacy))
                    {
                        string value = File.ReadAllText(legacy).Trim().ToLowerInvariant();
                        if (value == "dark" || value == "light") ThemeName = value;
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            dirty = false;
            if (Disabled) return;
            try
            {
                var text = new StringBuilder();
                if (ThemeName != null) text.AppendLine("theme=" + ThemeName);
                if (Language != null) text.AppendLine("language=" + Language);
                if (PhoneId != null) text.AppendLine("phone=" + PhoneId);
                if (Volume >= 0) text.AppendLine("volume=" + Volume.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("autoconnect=" + (AutoConnect ? "1" : "0"));
                text.AppendLine("notifications=" + (Notifications ? "1" : "0"));
                text.AppendLine("hotkeys=" + (Hotkeys ? "1" : "0"));
                text.AppendLine("reconnect=" + (Reconnect ? "1" : "0"));
                text.AppendLine("logcollapsed=" + (LogCollapsed ? "1" : "0"));
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath, text.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        // Frequently changing values (volume) are written by the next Flush.
        public static void MarkDirty() { dirty = true; }
        public static void Flush() { if (dirty) Save(); }

        public static void Apply()
        {
            Save();
            var handler = Changed;
            if (handler != null) handler();
        }
    }

    // "Start with Windows": a per-user Run entry that launches hidden in the tray.
    static class Autostart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "AudioBridge";

        static string Command { get { return "\"" + Application.ExecutablePath + "\" --tray"; } }

        public static bool Enabled
        {
            get
            {
                if (Settings.Disabled) return false;
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(Key))
                    {
                        string value = key == null ? null : key.GetValue(Name) as string;
                        return value != null && String.Equals(value, Command, StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch { return false; }
            }
        }

        public static bool Set(bool enabled)
        {
            if (Settings.Disabled) return false;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (enabled) key.SetValue(Name, Command);
                    else key.DeleteValue(Name, false);
                }
                return true;
            }
            catch { return false; }
        }
    }

    // Russian text is the source; English comes from the table in Strings.cs.
    static partial class L
    {
        public static bool English;

        public static void Load()
        {
            string language = Settings.Language;
            if (language == null)
            {
                // Russian when either the Windows display language or the regional format is Russian.
                bool russian = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru"
                    || CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "ru";
                language = russian ? "ru" : "en";
            }
            English = language == "en";
        }

        public static string T(string russian)
        {
            if (!English || russian == null) return russian;
            string english;
            return Table.TryGetValue(russian, out english) ? english : russian;
        }
    }
}
