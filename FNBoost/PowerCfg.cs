using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FNBoost
{
    /// <summary>Wrapper around powercfg.exe. Only GUIDs are parsed, so any Windows language works.</summary>
    internal static class PowerCfg
    {
        public const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        public const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

        private static readonly Regex GuidRx =
            new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

        public static int Run(string args, out string output)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = ConsoleEncoding(),
                StandardErrorEncoding = ConsoleEncoding(),
            };
            using (var p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                output = (stdout + "\n" + stderr).Trim();
                return p.HasExited ? p.ExitCode : -1;
            }
        }

        private static Encoding ConsoleEncoding()
        {
            try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        public static string FirstGuid(string text)
        {
            var m = GuidRx.Match(text ?? "");
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        /// <summary>Active scheme GUID and its display name (in the Windows language).</summary>
        public static string Active(out string name)
        {
            Run("/getactivescheme", out string output);
            var m = Regex.Match(output, @"\(([^)]*)\)\s*$");
            name = m.Success ? m.Groups[1].Value.Trim() : "";
            return FirstGuid(output);
        }

        public static List<string> ListSchemes()
        {
            Run("/list", out string output);
            return GuidRx.Matches(output).Cast<Match>().Select(m => m.Value.ToLowerInvariant()).ToList();
        }
    }
}
