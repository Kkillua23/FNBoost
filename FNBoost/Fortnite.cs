using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FNBoost
{
    /// <summary>Finds Fortnite's settings file and game exe on any PC.</summary>
    internal static class Fortnite
    {
        public const string ExeName = "FortniteClient-Win64-Shipping.exe";
        private const string BinRelative = @"FortniteGame\Binaries\Win64\" + ExeName;

        private static readonly string[] ProcessNames =
        {
            "FortniteClient-Win64-Shipping",
            "FortniteClient-Win64-Shipping_EAC_EOS",
            "FortniteClient-Win64-Shipping_EAC",
            "FortniteClient-Win64-Shipping_BE",
            "FortniteLauncher",
        };

        public static string IniPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini");

        private static string ManualPathFile => Path.Combine(Backup.DefaultDir, "fortnite_exe.txt");

        public static bool IsRunning()
        {
            foreach (var name in ProcessNames)
            {
                var procs = Process.GetProcessesByName(name);
                bool any = procs.Length > 0;
                foreach (var p in procs) p.Dispose();
                if (any) return true;
            }
            return false;
        }

        /// <summary>Path to FortniteClient-Win64-Shipping.exe, or null if not found.</summary>
        public static string FindExe()
        {
            foreach (var candidate in Candidates())
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                        return Path.GetFullPath(candidate);
                }
                catch
                {
                    // Bad path in some source: try the next one.
                }
            }
            return null;
        }

        /// <summary>Turns whatever the user picked (exe or folder) into the game exe path.</summary>
        public static string ResolvePicked(string picked)
        {
            if (string.IsNullOrEmpty(picked)) return null;
            if (File.Exists(picked) && string.Equals(Path.GetFileName(picked), ExeName, StringComparison.OrdinalIgnoreCase))
                return picked;

            string dir = File.Exists(picked) ? Path.GetDirectoryName(picked) : picked;
            for (int depth = 0; dir != null && depth < 6; depth++)
            {
                string direct = Path.Combine(dir, ExeName);
                if (File.Exists(direct)) return direct;
                string nested = Path.Combine(dir, BinRelative);
                if (File.Exists(nested)) return nested;
                dir = Path.GetDirectoryName(dir);
            }
            return null;
        }

        public static void SaveManualPath(string exe)
        {
            Directory.CreateDirectory(Backup.DefaultDir);
            File.WriteAllText(ManualPathFile, exe);
        }

        private static IEnumerable<string> Candidates()
        {
            // 1. Path the user picked earlier.
            if (File.Exists(ManualPathFile))
                yield return SafeRead(ManualPathFile).Trim();

            // 2. Game is running right now.
            foreach (var name in ProcessNames.Take(4))
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    string path = Native.GetProcessPath(p.Id);
                    p.Dispose();
                    if (path != null) yield return Path.Combine(Path.GetDirectoryName(path), ExeName);
                }
            }

            // 3. Epic Games Launcher install manifests.
            foreach (var loc in EpicInstallLocations())
                yield return Path.Combine(loc, BinRelative);

            // 4. Windows remembers exes that were launched (MuiCache).
            foreach (var path in MuiCachePaths())
                yield return path;

            // 5. Usual install folders on every drive.
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed) continue;
                string root = drive.RootDirectory.FullName;
                yield return Path.Combine(root, @"Program Files\Epic Games\Fortnite", BinRelative);
                yield return Path.Combine(root, @"Program Files\Fortnite", BinRelative);
                yield return Path.Combine(root, @"Epic Games\Fortnite", BinRelative);
                yield return Path.Combine(root, @"Games\Epic Games\Fortnite", BinRelative);
                yield return Path.Combine(root, @"Games\Fortnite", BinRelative);
                yield return Path.Combine(root, @"Fortnite", BinRelative);
            }
        }

        private static IEnumerable<string> EpicInstallLocations()
        {
            var result = new List<string>();
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var rx = new Regex("\"InstallLocation\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");

            var files = new List<string>();
            string manifests = Path.Combine(programData, @"Epic\EpicGamesLauncher\Data\Manifests");
            try
            {
                if (Directory.Exists(manifests)) files.AddRange(Directory.GetFiles(manifests, "*.item"));
            }
            catch
            {
                // No access: skip this source.
            }
            files.Add(Path.Combine(programData, @"Epic\UnrealEngineLauncher\LauncherInstalled.dat"));

            foreach (var file in files)
            {
                string text = File.Exists(file) ? SafeRead(file) : "";
                foreach (Match m in rx.Matches(text))
                    result.Add(m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\/", "/"));
            }
            return result;
        }

        private static IEnumerable<string> MuiCachePaths()
        {
            var result = new List<string>();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache"))
                {
                    if (key == null) return result;
                    foreach (var name in key.GetValueNames())
                    {
                        int idx = name.IndexOf(ExeName, StringComparison.OrdinalIgnoreCase);
                        if (idx < 0)
                        {
                            idx = name.IndexOf("FortniteClient-Win64-Shipping_", StringComparison.OrdinalIgnoreCase);
                            if (idx < 0) continue;
                        }
                        result.Add(Path.Combine(name.Substring(0, idx), ExeName));
                    }
                }
            }
            catch
            {
                // Registry not readable: skip this source.
            }
            return result.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static string SafeRead(string path)
        {
            try { return File.ReadAllText(path); }
            catch { return ""; }
        }
    }
}
