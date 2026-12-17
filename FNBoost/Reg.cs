using System;
using System.Globalization;
using Microsoft.Win32;

namespace FNBoost
{
    /// <summary>Small registry helper working with "HKCU\..." / "HKLM\..." paths.</summary>
    internal static class Reg
    {
        private static RegistryKey Root(string fullPath, out string subKey)
        {
            int slash = fullPath.IndexOf('\\');
            string hive = slash < 0 ? fullPath : fullPath.Substring(0, slash);
            subKey = slash < 0 ? "" : fullPath.Substring(slash + 1);
            switch (hive.ToUpperInvariant())
            {
                case "HKCU": return Registry.CurrentUser;
                case "HKLM": return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                default: throw new ArgumentException("Unknown registry hive: " + hive);
            }
        }

        public static object Get(string fullPath, string name)
        {
            using (var key = Root(fullPath, out string sub).OpenSubKey(sub))
            {
                return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            }
        }

        public static void Set(string fullPath, string name, object value, RegistryValueKind kind)
        {
            using (var key = Root(fullPath, out string sub).CreateSubKey(sub))
            {
                key.SetValue(name, value, kind);
            }
        }

        public static void Delete(string fullPath, string name)
        {
            using (var key = Root(fullPath, out string sub).OpenSubKey(sub, true))
            {
                key?.DeleteValue(name, false);
            }
        }

        /// <summary>Records the current value (or its absence) in the backup before it is changed.</summary>
        public static void Remember(Backup backup, string fullPath, string name)
        {
            if (backup.Find(BackupEntry.Reg, fullPath, name) != null) return;
            using (var key = Root(fullPath, out string sub).OpenSubKey(sub))
            {
                object value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value == null)
                {
                    backup.RememberOnce(BackupEntry.Reg, fullPath, name, "", false, null);
                    return;
                }
                RegistryValueKind kind = key.GetValueKind(name);
                backup.RememberOnce(BackupEntry.Reg, fullPath, name, kind.ToString(), true, ToText(value, kind));
            }
        }

        public static string ToText(object value, RegistryValueKind kind)
        {
            switch (kind)
            {
                case RegistryValueKind.Binary: return Convert.ToBase64String((byte[])value);
                case RegistryValueKind.MultiString: return string.Join("\0", (string[])value);
                default: return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        public static object FromText(string text, RegistryValueKind kind)
        {
            switch (kind)
            {
                case RegistryValueKind.DWord: return int.Parse(text, CultureInfo.InvariantCulture);
                case RegistryValueKind.QWord: return long.Parse(text, CultureInfo.InvariantCulture);
                case RegistryValueKind.Binary: return Convert.FromBase64String(text);
                case RegistryValueKind.MultiString: return text.Split('\0');
                default: return text;
            }
        }

        public static bool SameValue(object current, object desired)
        {
            if (current == null) return false;
            return string.Equals(
                Convert.ToString(current, CultureInfo.InvariantCulture),
                Convert.ToString(desired, CultureInfo.InvariantCulture),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
