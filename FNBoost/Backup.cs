using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FNBoost
{
    /// <summary>One original value saved before FN Boost changed it.</summary>
    public sealed class BackupEntry
    {
        public const string Reg = "REG";
        public const string Ini = "INI";
        public const string Power = "POWER";

        public string Kind;      // REG / INI / POWER
        public string Target;    // REG: "HKCU\sub\key"; INI: file path; POWER: "scheme"
        public string Name;      // REG: value name; INI: "section|key"; POWER: "previous" / "created"
        public string ValueKind; // REG: RegistryValueKind name, otherwise empty
        public bool HasValue;    // false = the value did not exist before (restore deletes it)
        public string Value;
    }

    /// <summary>
    /// Stores original values in %LOCALAPPDATA%\FNBoost\backup.tsv.
    /// An original is recorded only the first time a target is touched, so "Restore all"
    /// always goes back to the state before FN Boost was ever used.
    /// </summary>
    public sealed class Backup
    {
        private readonly List<BackupEntry> entries = new List<BackupEntry>();

        public Backup(string filePath)
        {
            FilePath = filePath;
            Load();
        }

        public static string DefaultDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FNBoost");

        public static string DefaultPath => Path.Combine(DefaultDir, "backup.tsv");

        public string FilePath { get; }

        public IReadOnlyList<BackupEntry> Entries => entries;

        public bool IsEmpty => entries.Count == 0;

        public BackupEntry Find(string kind, string target, string name)
        {
            return entries.FirstOrDefault(e =>
                e.Kind == kind &&
                string.Equals(e.Target, target, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Saves the original value unless one is already stored for this target.</summary>
        public void RememberOnce(string kind, string target, string name, string valueKind, bool hasValue, string value)
        {
            if (Find(kind, target, name) != null) return;
            entries.Add(new BackupEntry
            {
                Kind = kind,
                Target = target,
                Name = name,
                ValueKind = valueKind ?? "",
                HasValue = hasValue,
                Value = hasValue ? value ?? "" : "",
            });
            Save();
        }

        /// <summary>Stores or overwrites a value (used for bookkeeping such as the created power scheme).</summary>
        public void Put(string kind, string target, string name, string value)
        {
            var existing = Find(kind, target, name);
            if (existing != null) entries.Remove(existing);
            entries.Add(new BackupEntry { Kind = kind, Target = target, Name = name, ValueKind = "", HasValue = true, Value = value });
            Save();
        }

        public void Remove(BackupEntry entry)
        {
            if (entries.Remove(entry)) Save();
        }

        private void Load()
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                if (line.Length == 0) continue;
                var parts = line.Split('\t');
                if (parts.Length != 6) continue;
                entries.Add(new BackupEntry
                {
                    Kind = Unescape(parts[0]),
                    Target = Unescape(parts[1]),
                    Name = Unescape(parts[2]),
                    ValueKind = Unescape(parts[3]),
                    HasValue = parts[4] == "1",
                    Value = Unescape(parts[5]),
                });
            }
        }

        private void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var sb = new StringBuilder();
            foreach (var e in entries)
            {
                sb.Append(Escape(e.Kind)).Append('\t')
                  .Append(Escape(e.Target)).Append('\t')
                  .Append(Escape(e.Name)).Append('\t')
                  .Append(Escape(e.ValueKind)).Append('\t')
                  .Append(e.HasValue ? "1" : "0").Append('\t')
                  .Append(Escape(e.Value)).Append("\r\n");
            }
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\0': sb.Append("\\0"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length)
                {
                    sb.Append(c);
                    continue;
                }
                char n = s[++i];
                switch (n)
                {
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'n': sb.Append('\n'); break;
                    case '0': sb.Append('\0'); break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }
    }
}
