using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace FNBoost
{
    public sealed class RestoreMessage
    {
        public RestoreMessage(bool ok, string text)
        {
            Ok = ok;
            Text = text;
        }

        public bool Ok { get; }
        public string Text { get; }
    }

    /// <summary>Puts back every original value from the backup. Entries that cannot be restored yet stay in the backup.</summary>
    public static class Restorer
    {
        public static List<RestoreMessage> RestoreAll(Backup backup, Func<bool> gameRunning)
        {
            var messages = new List<RestoreMessage>();
            if (backup.IsEmpty)
            {
                messages.Add(new RestoreMessage(true, "откатывать нечего — FN Boost ещё ничего не менял."));
                return messages;
            }

            RestoreRegistry(backup, messages);
            RestoreIni(backup, gameRunning, messages);
            RestorePower(backup, messages);
            return messages;
        }

        private static void RestoreRegistry(Backup backup, List<RestoreMessage> messages)
        {
            var entries = backup.Entries.Where(e => e.Kind == BackupEntry.Reg).ToList();
            if (entries.Count == 0) return;

            int ok = 0;
            bool mouse = false;
            foreach (var e in entries)
            {
                try
                {
                    if (e.HasValue)
                    {
                        var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), e.ValueKind);
                        Reg.Set(e.Target, e.Name, Reg.FromText(e.Value, kind), kind);
                    }
                    else
                    {
                        Reg.Delete(e.Target, e.Name);
                    }
                    if (e.Target.EndsWith(@"Control Panel\Mouse", StringComparison.OrdinalIgnoreCase)) mouse = true;
                    backup.Remove(e);
                    ok++;
                }
                catch (Exception ex)
                {
                    messages.Add(new RestoreMessage(false, "реестр " + e.Target + "\\" + e.Name + ": " + ex.Message));
                }
            }

            if (mouse) Native.ApplyMouseFromRegistry();
            messages.Add(new RestoreMessage(true, "Windows: восстановлено значений — " + ok));
        }

        private static void RestoreIni(Backup backup, Func<bool> gameRunning, List<RestoreMessage> messages)
        {
            var groups = backup.Entries.Where(e => e.Kind == BackupEntry.Ini)
                .GroupBy(e => e.Target, StringComparer.OrdinalIgnoreCase).ToList();
            if (groups.Count == 0) return;

            if (gameRunning())
            {
                messages.Add(new RestoreMessage(false, "Fortnite запущен — закрой игру и нажми «Откатить всё» ещё раз, чтобы вернуть её настройки."));
                return;
            }

            foreach (var group in groups)
            {
                var entries = group.ToList();
                if (!File.Exists(group.Key))
                {
                    foreach (var e in entries) backup.Remove(e);
                    messages.Add(new RestoreMessage(true, "Fortnite: файла настроек больше нет, откатывать нечего."));
                    continue;
                }

                try
                {
                    var ini = IniFile.Load(group.Key);
                    foreach (var e in entries)
                    {
                        int bar = e.Name.IndexOf('|');
                        string section = e.Name.Substring(0, bar);
                        string key = e.Name.Substring(bar + 1);
                        if (e.HasValue) ini.Set(section, key, e.Value);
                        else ini.Remove(section, key);
                    }
                    ini.Save();
                    foreach (var e in entries) backup.Remove(e);
                    messages.Add(new RestoreMessage(true, "Fortnite: восстановлено настроек — " + entries.Count));
                }
                catch (Exception ex)
                {
                    messages.Add(new RestoreMessage(false, "Fortnite: не удалось вернуть настройки — " + ex.Message));
                }
            }
        }

        private static void RestorePower(Backup backup, List<RestoreMessage> messages)
        {
            var previous = backup.Find(BackupEntry.Power, "scheme", "previous");
            var created = backup.Find(BackupEntry.Power, "scheme", "created");
            if (previous == null && created == null) return;

            if (previous != null)
            {
                if (PowerCfg.Run("-setactive " + previous.Value, out string output) != 0)
                {
                    messages.Add(new RestoreMessage(false, "схема питания: не удалось вернуть прежнюю — " + output));
                    return;
                }
                backup.Remove(previous);
            }

            if (created != null)
            {
                if (PowerCfg.ListSchemes().Contains(created.Value))
                    PowerCfg.Run("-delete " + created.Value, out _);
                backup.Remove(created);
            }

            messages.Add(new RestoreMessage(true, "схема питания: возвращена прежняя"));
        }
    }
}
