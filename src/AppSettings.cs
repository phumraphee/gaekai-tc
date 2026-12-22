using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GaeKai
{
    /// <summary>
    /// การตั้งค่า เก็บเป็นไฟล์ข้อความแบบ key=value ที่ %APPDATA%\GaeKai\settings.ini
    /// (ส่วน "เริ่มทำงานพร้อม Windows" เก็บใน Registry ดู <see cref="StartupManager"/>)
    /// </summary>
    internal sealed class AppSettings
    {
        public Hotkey Hotkey = Hotkey.Default;
        public bool SwitchKeyboardLayout = true;
        public bool RestoreClipboard = true;
        public bool Paused;

        // GaeKai-TC: Trigger=DoubleCtrl (default) | Hotkey
        public bool DoubleCtrl = true;
        public CtrlSide CtrlSide = CtrlSide.Both;
        public uint DoubleCtrlIntervalMs = 300;
        public uint DoubleCtrlMaxHoldMs = 250;
        public bool AcceptInjectedKeys; // true only for PCs used through remote-desktop tools

        public static string FolderPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Program.AppName);
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(FolderPath, "settings.ini"); }
        }

        public static bool Exists
        {
            get { return File.Exists(FilePath); }
        }

        public static AppSettings Load()
        {
            AppSettings settings = new AppSettings();
            if (!Exists) return settings;

            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed[0] == '#' || trimmed[0] == ';') continue;
                    int eq = trimmed.IndexOf('=');
                    if (eq <= 0) continue;
                    values[trimmed.Substring(0, eq).Trim()] = trimmed.Substring(eq + 1).Trim();
                }
            }
            catch (IOException)
            {
                return settings;
            }
            catch (UnauthorizedAccessException)
            {
                return settings;
            }

            string value;
            if (values.TryGetValue("Hotkey", out value))
            {
                Hotkey hotkey = Hotkey.Parse(value);
                if (hotkey != null) settings.Hotkey = hotkey;
            }
            settings.SwitchKeyboardLayout = ReadBool(values, "SwitchKeyboardLayout", settings.SwitchKeyboardLayout);
            settings.RestoreClipboard = ReadBool(values, "RestoreClipboard", settings.RestoreClipboard);
            settings.Paused = ReadBool(values, "Paused", settings.Paused);
            if (values.TryGetValue("Trigger", out value))
                settings.DoubleCtrl = !string.Equals(value, "Hotkey", StringComparison.OrdinalIgnoreCase);
            CtrlSide side;
            if (values.TryGetValue("CtrlSide", out value) && Enum.TryParse(value, true, out side) &&
                Enum.IsDefined(typeof(CtrlSide), side))
                settings.CtrlSide = side;
            settings.DoubleCtrlIntervalMs = ReadMs(values, "DoubleCtrlIntervalMs", settings.DoubleCtrlIntervalMs);
            settings.DoubleCtrlMaxHoldMs = ReadMs(values, "DoubleCtrlMaxHoldMs", settings.DoubleCtrlMaxHoldMs);
            settings.AcceptInjectedKeys = ReadBool(values, "AcceptInjectedKeys", settings.AcceptInjectedKeys);
            return settings;
        }

        public void Save()
        {
            Directory.CreateDirectory(FolderPath);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# GaeKai settings");
            sb.AppendLine("Hotkey=" + Hotkey);
            sb.AppendLine("SwitchKeyboardLayout=" + SwitchKeyboardLayout.ToString().ToLowerInvariant());
            sb.AppendLine("RestoreClipboard=" + RestoreClipboard.ToString().ToLowerInvariant());
            sb.AppendLine("Paused=" + Paused.ToString().ToLowerInvariant());
            sb.AppendLine("Trigger=" + (DoubleCtrl ? "DoubleCtrl" : "Hotkey"));
            sb.AppendLine("CtrlSide=" + CtrlSide);
            sb.AppendLine("DoubleCtrlIntervalMs=" + DoubleCtrlIntervalMs);
            sb.AppendLine("DoubleCtrlMaxHoldMs=" + DoubleCtrlMaxHoldMs);
            sb.AppendLine("AcceptInjectedKeys=" + AcceptInjectedKeys.ToString().ToLowerInvariant());
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Milliseconds, kept to 100–1000 so a typo cannot make it fire on normal typing.</summary>
        private static uint ReadMs(Dictionary<string, string> values, string key, uint fallback)
        {
            string value;
            uint result;
            if (values.TryGetValue(key, out value) && uint.TryParse(value, out result))
                return Math.Max(100u, Math.Min(1000u, result));
            return fallback;
        }

        /// <summary>What to show for the trigger, e.g. "Ctrl สองครั้ง".</summary>
        public string TriggerText
        {
            get
            {
                if (!DoubleCtrl) return Hotkey.ToString();
                string side = CtrlSide == CtrlSide.Left ? " ซ้าย" : CtrlSide == CtrlSide.Right ? " ขวา" : "";
                return "Ctrl" + side + " สองครั้ง";
            }
        }

        private static bool ReadBool(Dictionary<string, string> values, string key, bool fallback)
        {
            string value;
            bool result;
            if (values.TryGetValue(key, out value) && bool.TryParse(value, out result)) return result;
            return fallback;
        }
    }
}
