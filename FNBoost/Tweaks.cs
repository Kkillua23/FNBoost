using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace FNBoost
{
    public enum TweakState { Applied, NotApplied, Unavailable }

    public sealed class TweakStatus
    {
        public TweakStatus(TweakState state, string text)
        {
            State = state;
            Text = text;
        }

        public TweakState State { get; }
        public string Text { get; }

        public static TweakStatus Applied(string text = "✔ уже стоит") => new TweakStatus(TweakState.Applied, text);
        public static TweakStatus NotApplied(string text = "не применено") => new TweakStatus(TweakState.NotApplied, text);
        public static TweakStatus Unavailable(string text) => new TweakStatus(TweakState.Unavailable, text);
    }

    /// <summary>A friendly, expected problem (game running, not found…) shown as a warning, not a crash.</summary>
    public sealed class TweakException : Exception
    {
        public TweakException(string message) : base(message) { }
    }

    public abstract class Tweak
    {
        public abstract string Title { get; }
        public abstract string Description { get; }
        public virtual bool DefaultOn => true;
        public abstract TweakStatus GetStatus();

        /// <summary>Applies the tweak, saving originals to the backup first. Returns a short log message.</summary>
        public abstract string Apply(Backup backup);
    }

    // ------------------------------------------------------------------ registry

    public sealed class RegValue
    {
        /// <param name="missingMeans">What Windows assumes when the value does not exist (null = no assumption).</param>
        public RegValue(string key, string name, object value, RegistryValueKind kind, object missingMeans = null)
        {
            Key = key;
            Name = name;
            Value = value;
            Kind = kind;
            MissingMeans = missingMeans;
        }

        public string Key { get; }
        public string Name { get; }
        public object Value { get; }
        public RegistryValueKind Kind { get; }
        public object MissingMeans { get; }

        public bool IsSet()
        {
            object current = Reg.Get(Key, Name) ?? MissingMeans;
            return Reg.SameValue(current, Value);
        }
    }

    public sealed class RegTweak : Tweak
    {
        private readonly string title;
        private readonly string description;
        private readonly RegValue[] values;
        private readonly Action afterApply;

        public RegTweak(string title, string description, RegValue[] values, Action afterApply = null)
        {
            this.title = title;
            this.description = description;
            this.values = values;
            this.afterApply = afterApply;
        }

        public override string Title => title;
        public override string Description => description;

        public override TweakStatus GetStatus()
        {
            return values.All(v => v.IsSet())
                ? TweakStatus.Applied()
                : TweakStatus.NotApplied();
        }

        public override string Apply(Backup backup)
        {
            if (GetStatus().State == TweakState.Applied) return "уже было включено";
            foreach (var v in values.Where(v => !v.IsSet()))
            {
                Reg.Remember(backup, v.Key, v.Name);
                Reg.Set(v.Key, v.Name, v.Value, v.Kind);
            }
            afterApply?.Invoke();
            return "готово";
        }
    }

    // ------------------------------------------------------------------ GPU preference

    /// <summary>Windows "Graphics settings → High performance" for the Fortnite exe (matters on laptops with two GPUs).</summary>
    public sealed class GpuPreferenceTweak : Tweak
    {
        public const string Key = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";
        private string exePath;
        private bool searched;

        public override string Title => "Fortnite на мощной видеокарте";

        public override string Description =>
            "Говорит Windows запускать Fortnite на дискретной видеокарте (NVIDIA / AMD), а не на встроенной. " +
            "Главное для ноутбуков: иначе игра может идти на слабой встройке. На ПК с одной видеокартой ничего не меняет.";

        public string ExePath
        {
            get
            {
                if (!searched)
                {
                    exePath = Fortnite.FindExe();
                    searched = true;
                }
                return exePath;
            }
        }

        public void SetExePath(string path)
        {
            exePath = path;
            searched = true;
        }

        public override TweakStatus GetStatus()
        {
            if (ExePath == null) return TweakStatus.Unavailable("Fortnite не найден");
            string current = Reg.Get(Key, ExePath) as string;
            return GetSetting(current, "GpuPreference") == "2" ? TweakStatus.Applied() : TweakStatus.NotApplied();
        }

        public override string Apply(Backup backup)
        {
            if (ExePath == null)
                throw new TweakException("не нашёл Fortnite — нажми «Указать путь к Fortnite» и выбери папку игры.");
            if (GetStatus().State == TweakState.Applied) return "уже было включено";
            Reg.Remember(backup, Key, ExePath);
            string merged = Merge(Reg.Get(Key, ExePath) as string, "GpuPreference", "2");
            Reg.Set(Key, ExePath, merged, RegistryValueKind.String);
            return "готово (" + ExePath + ")";
        }

        /// <summary>Sets one "Key=Value;" pair inside the Windows settings string, keeping the others.</summary>
        public static string Merge(string current, string key, string value)
        {
            var pairs = Parse(current);
            int i = pairs.FindIndex(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) pairs[i] = new KeyValuePair<string, string>(pairs[i].Key, value);
            else pairs.Add(new KeyValuePair<string, string>(key, value));
            return string.Concat(pairs.Select(p => p.Key + "=" + p.Value + ";"));
        }

        public static string GetSetting(string current, string key)
        {
            var hit = Parse(current).FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
            return hit.Key == null ? null : hit.Value;
        }

        private static List<KeyValuePair<string, string>> Parse(string s)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var part in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                list.Add(new KeyValuePair<string, string>(part.Substring(0, eq).Trim(), part.Substring(eq + 1).Trim()));
            }
            return list;
        }
    }

    // ------------------------------------------------------------------ power plan

    public sealed class PowerPlanTweak : Tweak
    {
        private readonly Backup backup;

        public PowerPlanTweak(Backup backup)
        {
            this.backup = backup;
        }

        public override string Title => "Схема питания «Максимальная производительность»";

        public override string Description =>
            "Процессор не сбрасывает частоты и не «засыпает» между кадрами — меньше просадок и микрофризов." +
            (Native.IsLaptop() ? " Ноутбук: играй от розетки — на батарее он сядет быстрее и будет теплее." : "");

        private string CreatedScheme => backup.Find(BackupEntry.Power, "scheme", "created")?.Value;

        private bool IsUltimate(string guid, string name)
        {
            if (guid == null) return false;
            if (guid == PowerCfg.Ultimate || guid == CreatedScheme) return true;
            return name.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Максимальн", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public override TweakStatus GetStatus()
        {
            string active = PowerCfg.Active(out string name);
            if (active == null) return TweakStatus.Unavailable("powercfg недоступен");
            if (IsUltimate(active, name)) return TweakStatus.Applied();
            return TweakStatus.NotApplied(string.IsNullOrEmpty(name) ? "не применено" : "сейчас: " + name);
        }

        public override string Apply(Backup b)
        {
            string active = PowerCfg.Active(out string name);
            if (active == null) throw new TweakException("powercfg не отвечает — схему питания поменять не получилось.");
            if (IsUltimate(active, name)) return "уже было включено";

            b.RememberOnce(BackupEntry.Power, "scheme", "previous", "", true, active);

            string target = CreatedScheme;
            if (target == null || !PowerCfg.ListSchemes().Contains(target))
            {
                target = null;
                int code = PowerCfg.Run("-duplicatescheme " + PowerCfg.Ultimate, out string output);
                string created = PowerCfg.FirstGuid(output);
                if (code == 0 && created != null && created != PowerCfg.Ultimate)
                {
                    target = created;
                    b.Put(BackupEntry.Power, "scheme", "created", created);
                }
            }

            if (target != null)
            {
                if (PowerCfg.Run("-setactive " + target, out _) == 0) return "включена «Максимальная производительность»";

                // Could not activate the copy: remove it so it does not clutter the power options.
                PowerCfg.Run("-delete " + target, out _);
                var entry = b.Find(BackupEntry.Power, "scheme", "created");
                if (entry != null) b.Remove(entry);
            }

            if (active == PowerCfg.High) return "«Максимальная» недоступна на этом ПК, «Высокая производительность» уже стоит";
            if (PowerCfg.Run("-setactive " + PowerCfg.High, out _) == 0)
                return "«Максимальная» недоступна на этом ПК, включена «Высокая производительность»";

            throw new TweakException("Windows не даёт сменить схему питания на этом ПК (часто на ноутбуках с Modern Standby). Пропускаем.");
        }
    }

    // ------------------------------------------------------------------ Fortnite settings

    public sealed class FortnitePresetTweak : Tweak
    {
        public const string Main = "/Script/FortniteGame.FortGameUserSettings";
        public const string Rhi = "D3DRHIPreference";
        public const string Scalability = "ScalabilityGroups";

        private sealed class IniValue
        {
            public IniValue(string section, string key, string value, bool onlyIfPresent = false)
            {
                Section = section;
                Key = key;
                Value = value;
                OnlyIfPresent = onlyIfPresent;
            }

            public string Section { get; }
            public string Key { get; }
            public string Value { get; }
            public bool OnlyIfPresent { get; }
        }

        private static readonly IniValue[] Values =
        {
            new IniValue(Rhi, "PreferredFeatureLevel", "es31"),            // render mode "Performance"
            new IniValue(Main, "bUseVSync", "False"),
            new IniValue(Main, "LatencyTweak2", "2"),                      // NVIDIA Reflex: On + Boost
            new IniValue(Main, "bMotionBlur", "False"),
            new IniValue(Main, "bShowGrass", "False"),
            new IniValue(Main, "bDisableMouseAcceleration", "True"),
            new IniValue(Main, "bUseNanite", "False"),
            new IniValue(Main, "DesiredGlobalIlluminationQuality", "0"),
            new IniValue(Main, "DesiredReflectionQuality", "0"),
            new IniValue(Main, "bUseGPUCrashDebugging", "False"),
            new IniValue(Rhi, "bUseGPUCrashDebugging", "False", onlyIfPresent: true),
            new IniValue(Scalability, "sg.ShadowQuality", "0"),
            new IniValue(Scalability, "sg.GlobalIlluminationQuality", "0"),
            new IniValue(Scalability, "sg.ReflectionQuality", "0"),
            new IniValue(Scalability, "sg.PostProcessQuality", "0"),
            new IniValue(Scalability, "sg.EffectsQuality", "0"),
            new IniValue(Scalability, "sg.FoliageQuality", "0"),
            new IniValue(Scalability, "sg.AntiAliasingQuality", "0"),
        };

        private readonly Func<string> iniPath;
        private readonly Func<bool> gameRunning;
        private readonly Func<int> refreshRate;

        public FortnitePresetTweak(Func<string> iniPath, Func<bool> gameRunning, Func<int> refreshRate)
        {
            this.iniPath = iniPath;
            this.gameRunning = gameRunning;
            this.refreshRate = refreshRate;
        }

        public override string Title => "Графика Fortnite «на FPS»";

        public override string Description =>
            "Режим рендера «Производительность», VSync выкл., Reflex On+Boost (NVIDIA), без теней, размытия, травы и пост-обработки. " +
            "Лимит кадров поднимается до частоты монитора. Дальность прорисовки, текстуры и разрешение не трогаем. " +
            "Главный прирост FPS, но картинка станет проще. Применяется только при закрытом Fortnite.";

        public override TweakStatus GetStatus()
        {
            string path = iniPath();
            if (path == null || !File.Exists(path))
                return TweakStatus.Unavailable("настройки не найдены — запусти Fortnite хотя бы раз");

            IniFile ini;
            try { ini = IniFile.Load(path); }
            catch { return TweakStatus.Unavailable("не удалось прочитать настройки"); }

            int differ = Pending(ini).Count + (ini.Get(Rhi, "PreferredRHI") != null ? 1 : 0);
            if (NewFrameRateLimit(ini) != null) differ++;
            return differ == 0 ? TweakStatus.Applied() : TweakStatus.NotApplied("не совпадает: " + differ);
        }

        public override string Apply(Backup backup)
        {
            string path = iniPath();
            if (path == null || !File.Exists(path))
                throw new TweakException("файл настроек не найден — запусти Fortnite хотя бы раз и закрой его.");
            if (gameRunning())
                throw new TweakException("закрой Fortnite и нажми ещё раз (игра перезаписывает настройки при выходе).");

            string copy = path + ".fnboost.bak";
            if (!File.Exists(copy)) File.Copy(path, copy);

            var ini = IniFile.Load(path);
            int changed = 0;

            foreach (var v in Pending(ini))
            {
                Remember(backup, ini, v.Section, v.Key);
                ini.Set(v.Section, v.Key, v.Value);
                changed++;
            }

            // Performance mode as the game itself saves it: feature level es31 and no forced RHI.
            if (ini.Get(Rhi, "PreferredRHI") != null)
            {
                Remember(backup, ini, Rhi, "PreferredRHI");
                ini.Remove(Rhi, "PreferredRHI");
                changed++;
            }

            string fps = NewFrameRateLimit(ini);
            if (fps != null)
            {
                Remember(backup, ini, Main, "FrameRateLimit");
                ini.Set(Main, "FrameRateLimit", fps);
                changed++;
            }

            if (changed == 0) return "всё уже настроено";
            ini.Save();
            return "изменено настроек: " + changed + " (копия: " + Path.GetFileName(copy) + ")";
        }

        private static List<IniValue> Pending(IniFile ini)
        {
            var list = new List<IniValue>();
            foreach (var v in Values)
            {
                string current = ini.Get(v.Section, v.Key);
                if (v.OnlyIfPresent && current == null) continue;
                if (!string.Equals(current, v.Value, StringComparison.OrdinalIgnoreCase)) list.Add(v);
            }
            return list;
        }

        /// <summary>New FrameRateLimit if the current cap is below the monitor refresh rate, otherwise null.</summary>
        private string NewFrameRateLimit(IniFile ini)
        {
            int hz = refreshRate();
            if (hz < 30) return null;
            string current = ini.Get(Main, "FrameRateLimit");
            if (current == null) return null;
            if (!double.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out double cap)) return null;
            if (cap <= 0 || cap >= hz - 0.5) return null; // 0 = unlimited
            return hz.ToString("0.000000", CultureInfo.InvariantCulture);
        }

        private static void Remember(Backup backup, IniFile ini, string section, string key)
        {
            string current = ini.Get(section, key);
            backup.RememberOnce(BackupEntry.Ini, ini.Path, section + "|" + key, "", current != null, current);
        }
    }

    // ------------------------------------------------------------------ the list shown in the app

    public static class TweakCatalog
    {
        public static List<Tweak> Create(Backup backup)
        {
            return new List<Tweak>
            {
                new PowerPlanTweak(backup),
                new RegTweak(
                    "Игровой режим Windows",
                    "Windows отдаёт игре приоритет: обновления и фоновые задачи не лезут во время катки.",
                    new[]
                    {
                        new RegValue(@"HKCU\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, RegistryValueKind.DWord, missingMeans: 1),
                        new RegValue(@"HKCU\Software\Microsoft\GameBar", "AllowAutoGameMode", 1, RegistryValueKind.DWord, missingMeans: 1),
                    }),
                new RegTweak(
                    "Выключить фоновую запись Xbox Game Bar",
                    "Game Bar постоянно пишет видео «последних 30 секунд» и ест FPS. " +
                    "Если записываешь клипы именно через Game Bar (Win+Alt+G) — сними галочку.",
                    new[]
                    {
                        new RegValue(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 0, RegistryValueKind.DWord),
                        new RegValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, RegistryValueKind.DWord),
                        new RegValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0, RegistryValueKind.DWord, missingMeans: 0),
                    }),
                new GpuPreferenceTweak(),
                new RegTweak(
                    "Выключить ускорение мыши Windows",
                    "Убирает «Повышенную точность указателя»: курсор двигается ровно на столько, на сколько двинул мышь. " +
                    "В меню и на рабочем столе прицел станет предсказуемым (в самом бою Fortnite читает мышь напрямую).",
                    new[]
                    {
                        new RegValue(@"HKCU\Control Panel\Mouse", "MouseSpeed", "0", RegistryValueKind.String),
                        new RegValue(@"HKCU\Control Panel\Mouse", "MouseThreshold1", "0", RegistryValueKind.String),
                        new RegValue(@"HKCU\Control Panel\Mouse", "MouseThreshold2", "0", RegistryValueKind.String),
                    },
                    () => Native.SetMouseAcceleration(0, 0, 0)),
                new FortnitePresetTweak(() => Fortnite.IniPath, Fortnite.IsRunning, Native.GetMaxRefreshRate),
            };
        }
    }
}
