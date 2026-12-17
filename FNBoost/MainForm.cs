using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FNBoost
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(14, 16, 20);
        public static readonly Color Card = Color.FromArgb(23, 26, 33);
        public static readonly Color CardHover = Color.FromArgb(31, 35, 44);
        public static readonly Color Border = Color.FromArgb(38, 43, 54);
        public static readonly Color Text = Color.FromArgb(233, 236, 242);
        public static readonly Color Muted = Color.FromArgb(152, 162, 179);
        public static readonly Color Accent = Color.FromArgb(109, 93, 252);
        public static readonly Color AccentHover = Color.FromArgb(127, 113, 255);
        public static readonly Color Green = Color.FromArgb(61, 214, 140);
        public static readonly Color Yellow = Color.FromArgb(245, 181, 68);
        public static readonly Color Red = Color.FromArgb(255, 107, 107);
        public static readonly Color LogBg = Color.FromArgb(10, 12, 15);
    }

    /// <summary>One tweak card: checkbox, description, live status.</summary>
    internal sealed class TweakRow : Panel
    {
        private readonly Label status;
        private readonly Label desc;
        private readonly float s;
        private bool wasAvailable = true;

        public TweakRow(Tweak tweak, float scale)
        {
            Tweak = tweak;
            s = scale;
            BackColor = Theme.Card;
            DoubleBuffered = true;

            Check = new CheckBox
            {
                Text = tweak.Title,
                AutoSize = true,
                Checked = tweak.DefaultOn,
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Font = new Font("Segoe UI Semibold", 10.5f),
                Cursor = Cursors.Hand,
            };
            status = new Label { AutoSize = true, BackColor = Theme.Card, Font = new Font("Segoe UI", 9f), ForeColor = Theme.Muted, Text = "проверяю…" };
            desc = new Label { AutoSize = true, BackColor = Theme.Card, Font = new Font("Segoe UI", 9f), ForeColor = Theme.Muted, Text = tweak.Description };
            Controls.Add(Check);
            Controls.Add(status);
            Controls.Add(desc);

            Paint += (o, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };
        }

        public Tweak Tweak { get; }
        public CheckBox Check { get; }
        public LinkLabel Extra { get; private set; }

        public void SetExtra(LinkLabel link)
        {
            Extra = link;
            link.BackColor = Theme.Card;
            Controls.Add(link);
        }

        public void SetStatus(TweakStatus st)
        {
            status.Text = st.Text;
            status.ForeColor = st.State == TweakState.Applied ? Theme.Green
                : st.State == TweakState.NotApplied ? Theme.Yellow
                : Theme.Muted;

            bool available = st.State != TweakState.Unavailable;
            Check.Enabled = available;
            if (!available) Check.Checked = false;
            else if (!wasAvailable) Check.Checked = Tweak.DefaultOn;
            wasAvailable = available;
        }

        public int LayoutTo(int width)
        {
            int pad = (int)(14 * s);
            Width = width;
            status.Location = new Point(width - status.PreferredWidth - pad, pad + (int)(3 * s));
            Check.MaximumSize = new Size(Math.Max((int)(120 * s), status.Left - pad * 2), 0);
            Check.Location = new Point(pad, pad);

            int textLeft = pad + (int)(19 * s);
            desc.MaximumSize = new Size(Math.Max(50, width - textLeft - pad), 0);
            desc.Location = new Point(textLeft, Check.Bottom + (int)(3 * s));
            int bottom = desc.Bottom;

            if (Extra != null)
            {
                Extra.MaximumSize = new Size(Math.Max(50, width - textLeft - pad), 0);
                Extra.Location = new Point(textLeft, bottom + (int)(6 * s));
                bottom = Extra.Bottom;
            }

            Height = bottom + pad;
            Invalidate();
            return Height;
        }
    }

    public sealed class MainForm : Form
    {
        private readonly Backup backup;
        private readonly List<Tweak> tweaks;
        private readonly List<TweakRow> rows = new List<TweakRow>();
        private readonly float s;

        private Panel list;
        private Label subtitle;
        private Label footer;
        private RichTextBox log;
        private Button btnApply;
        private Button btnRestore;
        private Button btnPing;
        private LinkLabel gpuLink;
        private GpuPreferenceTweak gpuTweak;

        public MainForm() : this(new Backup(Backup.DefaultPath))
        {
        }

        public MainForm(Backup backup)
        {
            this.backup = backup;
            tweaks = TweakCatalog.Create(backup);

            using (var g = CreateGraphics()) s = g.DpiX / 96f;

            Text = "FN Boost";
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            StartPosition = FormStartPosition.CenterScreen;
            var work = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min((int)(880 * s), work.Width - 40), Math.Min((int)(960 * s), work.Height - 60));
            MinimumSize = new Size((int)(640 * s), (int)(560 * s));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { /* default icon */ }

            BuildUi();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
        }

        // ------------------------------------------------------------------ UI

        private void BuildUi()
        {
            int pad = (int)(18 * s);
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(pad),
                BackColor = Theme.Bg,
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, (int)(170 * s)));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Header
            var header = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, (int)(12 * s)),
                BackColor = Theme.Bg,
            };
            var titleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = Theme.Bg };
            titleRow.Controls.Add(new Label
            {
                Text = "FN Boost",
                AutoSize = true,
                Font = new Font("Segoe UI", 22f, FontStyle.Bold),
                ForeColor = Theme.Text,
                Margin = new Padding(0),
            });
            titleRow.Controls.Add(new Label
            {
                Text = "для Fortnite",
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10.5f),
                ForeColor = Theme.Accent,
                Margin = new Padding((int)(4 * s), (int)(17 * s), 0, 0),
            });
            header.Controls.Add(titleRow);
            subtitle = new Label
            {
                Text = "Только безопасные твики, которые реально работают: больше FPS, меньше input lag. " +
                       "Перед каждым изменением сохраняется бэкап — «Откатить всё» вернёт как было.",
                AutoSize = true,
                ForeColor = Theme.Muted,
                Margin = new Padding((int)(2 * s), (int)(2 * s), 0, 0),
            };
            header.Controls.Add(subtitle);
            root.Controls.Add(header, 0, 0);

            // Tweak list
            list = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Margin = new Padding(0) };
            foreach (var tweak in tweaks)
            {
                var row = new TweakRow(tweak, s);
                if (tweak is GpuPreferenceTweak gpu)
                {
                    gpuTweak = gpu;
                    gpuLink = new LinkLabel
                    {
                        AutoSize = true,
                        Text = "Указать путь к Fortnite…",
                        LinkColor = Theme.Accent,
                        ActiveLinkColor = Theme.AccentHover,
                        VisitedLinkColor = Theme.Accent,
                        Font = new Font("Segoe UI", 9f),
                    };
                    gpuLink.LinkClicked += (o, e) => PickFortnite();
                    row.SetExtra(gpuLink);
                }
                rows.Add(row);
                list.Controls.Add(row);
            }
            list.Resize += (o, e) => LayoutRows();
            root.Controls.Add(list, 0, 1);

            // Buttons
            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, (int)(12 * s), 0, (int)(12 * s)),
                BackColor = Theme.Bg,
            };
            btnApply = MakeButton("Применить выбранное", true);
            btnRestore = MakeButton("Откатить всё", false);
            btnPing = MakeButton("Проверить пинг", false);
            btnApply.Click += async (o, e) => await ApplySelectedAsync();
            btnRestore.Click += async (o, e) => await RestoreAllAsync();
            btnPing.Click += async (o, e) => await PingAsync();
            buttons.Controls.Add(btnApply);
            buttons.Controls.Add(btnRestore);
            buttons.Controls.Add(btnPing);
            root.Controls.Add(buttons, 0, 2);

            // Log
            var logHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.LogBg,
                Padding = new Padding((int)(12 * s), (int)(10 * s), (int)(6 * s), (int)(6 * s)),
                Margin = new Padding(0),
            };
            log = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.LogBg,
                ForeColor = Theme.Text,
                Font = new Font("Consolas", 10f),
                DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                TabStop = false,
            };
            logHost.Controls.Add(log);
            root.Controls.Add(logHost, 0, 3);

            footer = new Label
            {
                Text = "Пинг зависит от расстояния до сервера и провайдера: кабель и ближайший регион дают больше любого твика. " +
                       "FN Boost не трогает файлы игры и античит.",
                AutoSize = true,
                ForeColor = Theme.Muted,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(0, (int)(10 * s), 0, 0),
            };
            root.Controls.Add(footer, 0, 4);

            Controls.Add(root);
            Resize += (o, e) => UpdateWrapWidths();
            UpdateWrapWidths();
        }

        private Button MakeButton(string text, bool primary)
        {
            var font = new Font("Segoe UI Semibold", 10.5f);
            var b = new Button
            {
                Text = text,
                Font = font,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Theme.Accent : Theme.Card,
                ForeColor = primary ? Color.White : Theme.Text,
                Height = (int)(42 * s),
                Width = TextRenderer.MeasureText(text, font).Width + (int)(44 * s),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, (int)(10 * s), (int)(6 * s)),
                UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Theme.Border;
            b.FlatAppearance.MouseOverBackColor = primary ? Theme.AccentHover : Theme.CardHover;
            b.FlatAppearance.MouseDownBackColor = primary ? Theme.Accent : Theme.Border;
            return b;
        }

        private void UpdateWrapWidths()
        {
            int w = ClientSize.Width - (int)(40 * s);
            if (w <= 0) return;
            subtitle.MaximumSize = new Size(w, 0);
            footer.MaximumSize = new Size(w, 0);
        }

        private void LayoutRows()
        {
            if (list == null || list.ClientSize.Width <= 0) return;
            int width = list.Width - SystemInformation.VerticalScrollBarWidth - (int)(4 * s);
            int gap = (int)(8 * s);
            int y = list.AutoScrollPosition.Y;
            list.SuspendLayout();
            foreach (var row in rows)
            {
                row.LayoutTo(width);
                row.Location = new Point(0, y);
                y += row.Height + gap;
            }
            list.ResumeLayout();
        }

        // ------------------------------------------------------------------ startup

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutRows();

            LogInfo("FN Boost: проверяю систему…");
            await RefreshStatusesAsync();

            var (wifi, cable, _) = NetCheck.ConnectionType();
            if (cable) LogOk("Интернет по кабелю — для пинга это лучший вариант.");
            else if (wifi) LogWarn("Ты на Wi-Fi. Кабель (Ethernet) даст пинг стабильнее и без скачков — это сильнее любого твика.");
            else LogInfo("Тип подключения определить не удалось.");

            if (Native.IsLaptop())
                LogWarn("Ноутбук: играй от розетки — от батареи видеокарта и процессор режут частоты.");

            if (!backup.IsEmpty)
                LogInfo("Есть сохранённый бэкап — «Откатить всё» вернёт настройки, которые были до FN Boost.");

            LogInfo("Отметь нужное и нажми «Применить выбранное». Статус справа показывает, что уже стоит.");
        }

        private async Task RefreshStatusesAsync()
        {
            var statuses = await Task.Run(() => tweaks.Select(SafeStatus).ToList());
            for (int i = 0; i < rows.Count; i++) rows[i].SetStatus(statuses[i]);

            if (gpuLink != null)
            {
                gpuLink.Text = gpuTweak.ExePath != null
                    ? "Fortnite: " + gpuTweak.ExePath + "   (изменить)"
                    : "Fortnite не найден автоматически — указать путь…";
            }
            LayoutRows();
        }

        private static TweakStatus SafeStatus(Tweak t)
        {
            try { return t.GetStatus(); }
            catch (Exception ex) { return TweakStatus.Unavailable("ошибка проверки: " + ex.Message); }
        }

        // ------------------------------------------------------------------ actions

        private async Task ApplySelectedAsync()
        {
            var selected = rows.Where(r => r.Check.Checked && r.Check.Enabled).ToList();
            if (selected.Count == 0)
            {
                LogWarn("Ничего не выбрано.");
                return;
            }

            SetBusy(true);
            LogHeader("Применяю твики…");
            foreach (var row in selected)
            {
                string msg = null;
                Exception error = null;
                try { msg = await Task.Run(() => row.Tweak.Apply(backup)); }
                catch (Exception ex) { error = ex; }

                if (error == null) LogOk(row.Tweak.Title + " — " + msg);
                else if (error is TweakException) LogWarn(row.Tweak.Title + " — " + error.Message);
                else LogError(row.Tweak.Title + " — ошибка: " + error.Message);
            }
            await RefreshStatusesAsync();
            LogInfo("Готово. Перезапусти Fortnite, чтобы всё подхватилось. Вернуть как было — кнопка «Откатить всё».");
            SetBusy(false);
        }

        private async Task RestoreAllAsync()
        {
            if (backup.IsEmpty)
            {
                LogInfo("Откатывать нечего — FN Boost ещё ничего не менял.");
                return;
            }

            var answer = MessageBox.Show(this,
                "Вернуть все настройки, которые менял FN Boost, к исходным?",
                "FN Boost", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            SetBusy(true);
            LogHeader("Откатываю изменения…");
            List<RestoreMessage> messages;
            try
            {
                messages = await Task.Run(() => Restorer.RestoreAll(backup, Fortnite.IsRunning));
            }
            catch (Exception ex)
            {
                messages = new List<RestoreMessage> { new RestoreMessage(false, "ошибка: " + ex.Message) };
            }
            foreach (var m in messages)
            {
                if (m.Ok) LogOk(m.Text);
                else LogWarn(m.Text);
            }
            await RefreshStatusesAsync();
            SetBusy(false);
        }

        private async Task PingAsync()
        {
            SetBusy(true);
            LogHeader("Пингую сервера Fortnite (несколько секунд)…");
            PingResult[] results;
            try
            {
                results = await NetCheck.PingAllAsync();
            }
            catch (Exception ex)
            {
                LogError("Не удалось проверить пинг: " + ex.Message);
                SetBusy(false);
                return;
            }

            var ordered = results.OrderBy(r => r.Responded ? r.Avg : long.MaxValue).ToList();
            var best = ordered.FirstOrDefault(r => r.Responded);
            foreach (var r in ordered)
            {
                string value = r.Responded ? r.Avg + " мс" : "нет ответа";
                string loss = r.Responded && r.LossPercent > 0 ? "   потери " + r.LossPercent + "%" : "";
                string line = "  " + (r.Name + " (" + r.Code + ")").PadRight(22) + value.PadLeft(11) + loss;
                Color color = r == best ? Theme.Green : r.Responded && r.Avg < 100 ? Theme.Text : Theme.Muted;
                Log(line, color);
            }

            if (best == null)
            {
                LogWarn("Ни один сервер не ответил — проверь интернет или фаервол.");
            }
            else
            {
                LogOk("Ближайший регион: " + best.Name + " (" + best.Avg + " мс). В Fortnite выбери его в настройках " +
                      "(Игра → Регион матчмейкинга / Matchmaking Region) вместо «Авто».");
                if (best.LossPercent > 0)
                    LogWarn("Есть потери пакетов — проверь Wi-Fi/роутер, закрой закачки, торренты и стримы.");
            }
            SetBusy(false);
        }

        private void PickFortnite()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Выбери FortniteClient-Win64-Shipping.exe (папка игры → FortniteGame\\Binaries\\Win64)",
                Filter = "Fortnite|FortniteClient-Win64-Shipping*.exe;FortniteLauncher.exe|Все программы (*.exe)|*.exe",
                CheckFileExists = true,
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string exe = Fortnite.ResolvePicked(dlg.FileName);
                if (exe == null)
                {
                    LogWarn("Это не папка Fortnite. Нужен FortniteClient-Win64-Shipping.exe из FortniteGame\\Binaries\\Win64.");
                    return;
                }
                Fortnite.SaveManualPath(exe);
                gpuTweak.SetExePath(exe);
                LogOk("Путь к Fortnite сохранён: " + exe);
                _ = RefreshStatusesAsync();
            }
        }

        private void SetBusy(bool busy)
        {
            btnApply.Enabled = !busy;
            btnRestore.Enabled = !busy;
            btnPing.Enabled = !busy;
            UseWaitCursor = busy;
        }

        // ------------------------------------------------------------------ log

        private void Log(string text, Color color, bool bold = false)
        {
            log.SelectionStart = log.TextLength;
            log.SelectionLength = 0;
            log.SelectionColor = color;
            log.SelectionFont = bold ? new Font(log.Font, FontStyle.Bold) : log.Font;
            log.AppendText(text + Environment.NewLine);
            log.SelectionColor = log.ForeColor;
            log.ScrollToCaret();
        }

        private void LogHeader(string text) => Log("» " + text, Theme.Text, true);
        private void LogOk(string text) => Log("✔ " + text, Theme.Green);
        private void LogWarn(string text) => Log("⚠ " + text, Theme.Yellow);
        private void LogError(string text) => Log("✖ " + text, Theme.Red);
        private void LogInfo(string text) => Log("· " + text, Theme.Muted);
    }
}
