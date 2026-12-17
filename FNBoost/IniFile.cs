using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FNBoost
{
    /// <summary>
    /// Line-based ini editor: changes only the keys it is asked to change and writes everything
    /// else back byte-for-byte (same encoding, BOM, line endings and trailing newline).
    /// </summary>
    public sealed class IniFile
    {
        private readonly List<string> lines;
        private readonly Encoding encoding;
        private readonly byte[] preamble;
        private readonly string newline;
        private readonly bool trailingNewline;

        private IniFile(string path, List<string> lines, Encoding encoding, byte[] preamble, string newline, bool trailingNewline)
        {
            Path = path;
            this.lines = lines;
            this.encoding = encoding;
            this.preamble = preamble;
            this.newline = newline;
            this.trailingNewline = trailingNewline;
        }

        public string Path { get; }

        public static IniFile Load(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            Encoding enc;
            int bom;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) { enc = new UTF8Encoding(false); bom = 3; }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) { enc = new UnicodeEncoding(false, false); bom = 2; }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) { enc = new UnicodeEncoding(true, false); bom = 2; }
            else { enc = new UTF8Encoding(false); bom = 0; }

            byte[] pre = bytes.Take(bom).ToArray();
            string text = enc.GetString(bytes, bom, bytes.Length - bom);
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            bool trailing = text.EndsWith("\n", StringComparison.Ordinal);
            var list = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).ToList();
            if (trailing) list.RemoveAt(list.Count - 1);
            return new IniFile(path, list, enc, pre, nl, trailing);
        }

        public void Save()
        {
            string text = string.Join(newline, lines) + (trailingNewline ? newline : "");
            byte[] body = encoding.GetBytes(text);
            byte[] all = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, all, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, all, preamble.Length, body.Length);

            // Some players mark the file read-only; write anyway and keep their attribute.
            var attrs = File.GetAttributes(Path);
            bool readOnly = (attrs & FileAttributes.ReadOnly) != 0;
            if (readOnly) File.SetAttributes(Path, attrs & ~FileAttributes.ReadOnly);
            try
            {
                File.WriteAllBytes(Path, all);
            }
            finally
            {
                if (readOnly) File.SetAttributes(Path, attrs);
            }
        }

        public string Get(string section, string key)
        {
            int i = FindKey(section, key);
            return i < 0 ? null : lines[i].Substring(key.Length + 1);
        }

        public bool HasSection(string section) => FindSection(section) >= 0;

        public void Set(string section, string key, string value)
        {
            string line = key + "=" + value;
            int i = FindKey(section, key);
            if (i >= 0)
            {
                lines[i] = line;
                return;
            }

            int s = FindSection(section);
            if (s < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length != 0) lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(line);
                return;
            }

            int insertAt = SectionEnd(s);
            while (insertAt - 1 > s && lines[insertAt - 1].Trim().Length == 0) insertAt--;
            lines.Insert(insertAt, line);
        }

        public bool Remove(string section, string key)
        {
            int i = FindKey(section, key);
            if (i < 0) return false;
            lines.RemoveAt(i);
            return true;
        }

        private int FindSection(string section)
        {
            string header = "[" + section + "]";
            for (int i = 0; i < lines.Count; i++)
                if (string.Equals(lines[i].Trim(), header, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private int SectionEnd(int sectionLine)
        {
            for (int i = sectionLine + 1; i < lines.Count; i++)
                if (lines[i].TrimStart().StartsWith("[", StringComparison.Ordinal)) return i;
            return lines.Count;
        }

        private int FindKey(string section, string key)
        {
            int s = FindSection(section);
            if (s < 0) return -1;
            int end = SectionEnd(s);
            string prefix = key + "=";
            for (int i = s + 1; i < end; i++)
                if (lines[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }
}
