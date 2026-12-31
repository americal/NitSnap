using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace NitSnap;

static class About
{
    public const string Author = "Michael Shapar", Site = "https://github.com/americal/NitSnap";
    public static string Version => new Version(Application.ProductVersion).ToString(3);
    public static void Open(string what) { try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); } catch (Exception ex) { Program.Log("open: " + ex.Message); } }
}

/// A window in the colors of the theme that scales with the monitor. Sizes in it are written for 100 %.
class ThemedForm : Form
{
    protected int S(int v) => v * DeviceDpi / 96;
    protected static Font F(float size, bool bold = false) => new("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
    protected ThemedForm(string title)
    {
        Text = title; Font = F(10); BackColor = Theme.Back; ForeColor = Theme.Ink; KeyPreview = true; ShowIcon = false; AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = false;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { if (!SelfTest.Active) Activate(); };
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Title(this); }
    protected Label Txt(Control to, string text, int x, int y, int w, int h, Font f = null, Color? c = null, ContentAlignment a = ContentAlignment.MiddleLeft)
    {
        var l = new Label { Text = text, AutoSize = false, Bounds = new Rectangle(S(x), S(y), S(w), S(h)), Font = f ?? Font, ForeColor = c ?? Theme.Ink, TextAlign = a, UseMnemonic = false };
        to.Controls.Add(l); return l;
    }
    protected Button Btn(Control to, string text, bool main, int x, int y, int w, int h, Action act)
    {
        var b = Theme.Btn(text, main, act); b.AutoSize = false; b.Padding = Padding.Empty; b.Margin = Padding.Empty; b.Bounds = new Rectangle(S(x), S(y), S(w), S(h)); b.UseMnemonic = false;
        to.Controls.Add(b); return b;
    }
}

class AboutWindow : ThemedForm
{
    public AboutWindow() : base(L.T("About NitSnap", "О программе NitSnap"))
    {
        ClientSize = new Size(S(440), S(232)); TopMost = true;
        Controls.Add(new PictureBox { Bounds = new Rectangle(S(24), S(24), S(84), S(84)), SizeMode = PictureBoxSizeMode.Zoom, Image = new Icon(typeof(AboutWindow).Assembly.GetManifestResourceStream("nitsnap.ico"), 256, 256).ToBitmap() });
        Txt(this, "NitSnap", 124, 18, 300, 36, F(17, true));
        Txt(this, L.T("Version ", "Версия ") + About.Version, 126, 54, 300, 22, c: Theme.Muted);
        Txt(this, L.T("Author: ", "Автор: ") + About.Author, 126, 76, 300, 22);
        Txt(this, L.T("Free software under the GNU GPL version 3, without any warranty.\nText recognition: Tesseract, Apache 2.0", "Свободная программа, лицензия GNU GPL версии 3, без каких-либо гарантий.\nРаспознавание текста: Tesseract, Apache 2.0"), 126, 100, 300, 60, F(9), Theme.Muted);
        Btn(this, L.T("Open on GitHub", "Открыть на GitHub"), true, 126, 176, 170, 34, () => About.Open(About.Site));
        CancelButton = Btn(this, L.T("Close", "Закрыть"), false, 306, 176, 110, 34, Close);
    }
}

class SettingsWindow : ThemedForm
{
    /// A drop-down list in the colors of the theme.
    class Drop : ComboBox
    {
        public Drop() { DropDownStyle = ComboBoxStyle.DropDownList; FlatStyle = FlatStyle.Flat; DrawMode = DrawMode.OwnerDrawFixed; BackColor = Theme.Card; ForeColor = Theme.Ink; }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0 ? Theme.Hot : Theme.Card)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height), Theme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
        /// The frame and the arrow are drawn over the light ones of Windows.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg is not (0xF or 0x317)) return; // paint, print
            using var g = m.Msg == 0xF ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam); int w = SystemInformation.VerticalScrollBarWidth + 2, k = Math.Max(3, DeviceDpi / 28);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, Width - w, 0, w, Height);
            using (var p = new Pen(Focused ? Theme.Accent : Theme.Hot)) { g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); g.DrawRectangle(p, 1, 1, Width - 3, Height - 3); }
            g.SmoothingMode = SmoothingMode.AntiAlias; using var a = new Pen(Theme.Ink, 1.6f); float x = Width - w / 2f - 3, y = Height / 2f - k / 2f;
            g.DrawLines(a, new[] { new PointF(x - k, y), new PointF(x, y + k), new PointF(x + k, y) });
        }
        protected override void OnMouseWheel(MouseEventArgs e) { if (e is HandledMouseEventArgs h) h.Handled = true; } // scrolling the page must not change a setting
    }

    /// On/off switch with a text.
    class Switch : CheckBox
    {
        public Switch() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; AutoSize = false; UseMnemonic = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = 18f * DeviceDpi / 96, w = h * 1.9f, y = (Height - h) / 2f, d = h - 6;
            using (var p = new GraphicsPath())
            {
                p.AddArc(1, y, h, h, 90, 180); p.AddArc(1 + w - h, y, h, h, 270, 180); p.CloseFigure();
                using var b = new SolidBrush(!Enabled ? Theme.Card : Checked ? Theme.Accent : Theme.Off); g.FillPath(b, p);
            }
            using (var k = new SolidBrush(Enabled ? Color.White : Theme.Muted)) g.FillEllipse(k, Checked ? 1 + w - h + 3 : 4, y + 3, d, d);
            if (Focused && ShowFocusCues) { using var f = new Pen(Theme.Accent); g.DrawRectangle(f, 0, 0, Width - 1, Height - 1); }
            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)w + 10, 0, Width - (int)w - 10, Height), Enabled ? Theme.Ink : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    readonly Tray tray; readonly Panel page; readonly Dictionary<string, (CancellationTokenSource Stop, int Percent)> loading = new();
    readonly List<Action> refresh = new(); Label note; readonly ToolTip tip = new();

    public SettingsWindow(Tray tray) : base(L.T("NitSnap settings", "Настройки NitSnap"))
    {
        this.tray = tray;
        int height = Math.Min(690, Screen.FromPoint(Cursor.Position).WorkingArea.Height * 96 / DeviceDpi - 60);
        ClientSize = new Size(S(600), S(height));
        page = new Panel { Bounds = new Rectangle(0, 0, ClientSize.Width, S(height - 38)), AutoScroll = true }; Controls.Add(page); Theme.Scroll(page);
        Txt(this, "NitSnap " + About.Version + ", " + L.T("author ", "автор ") + About.Author, 24, height - 34, 400, 28, F(9), Theme.Muted);
        var link = Txt(this, L.T("About", "О программе"), 456, height - 34, 120, 28, F(9), Theme.Accent, ContentAlignment.MiddleRight); link.Cursor = Cursors.Hand; link.Click += (_, _) => { using var a = new AboutWindow(); a.ShowDialog(this); };
        Build();
        FormClosed += (_, _) => { foreach (var l in loading.Values.ToArray()) l.Stop.Cancel(); };
    }

    void Head(string text, int y) => Txt(page, text, 24, y, 540, 28, F(12, true));
    void Line(string text, int y) => Txt(page, text, 24, y, 210, 30);
    Drop Pick(int y, (string Id, string Title)[] items, string now, Action<string> set)
    {
        var d = new Drop { Bounds = new Rectangle(S(240), S(y), S(300), S(30)), Font = Font, ItemHeight = S(22) };
        d.Items.AddRange(items.Select(i => (object)i.Title).ToArray()); d.SelectedIndex = Math.Max(0, Array.FindIndex(items, i => i.Id == now));
        d.SelectedIndexChanged += (_, _) => set(items[d.SelectedIndex].Id); page.Controls.Add(d); return d;
    }
    Switch Turn(string text, int x, int y, int w, bool on, Action<Switch> set)
    {
        var s = new Switch { Text = text, Checked = on, Bounds = new Rectangle(S(x), S(y), S(w), S(30)), Font = Font, BackColor = Theme.Back };
        s.Click += (_, _) => set(s); page.Controls.Add(s); return s;
    }

    void Build()
    {
        page.SuspendLayout();
        foreach (Control c in page.Controls.Cast<Control>().ToArray()) c.Dispose();
        refresh.Clear();
        var st = Program.Settings; int y = 16;
        Head(L.T("General", "Основное"), y); y += 38;
        Line(L.T("Key for an area", "Снимок области"), y); Pick(y, Tray.Choices, st.Hotkey, id => { st.Hotkey = id; st.Save(); tray?.Register(1); }); y += 40;
        // The same key cannot do two things: choosing it for one takes it from the other.
        Drop one = null, all = null; var keys = Tray.MoreChoices; int At(string id) => Math.Max(0, Array.FindIndex(keys, k => k.Id == id));
        Line(L.T("Key for this monitor", "Снимок всего экрана"), y);
        one = Pick(y, keys, st.ScreenHotkey, id => { var was = st.ScreenHotkey; if (id == was) return; st.ScreenHotkey = id; if (id != "" && st.AllHotkey == id) { st.AllHotkey = was; all.SelectedIndex = At(was); } st.Save(); tray?.Register(2); }); y += 40;
        Line(L.T("Key for all monitors", "Снимок всех экранов"), y);
        all = Pick(y, keys, st.AllHotkey, id => { var was = st.AllHotkey; if (id == was) return; st.AllHotkey = id; if (id != "" && st.ScreenHotkey == id) { st.ScreenHotkey = was; one.SelectedIndex = At(was); } st.Save(); tray?.Register(3); }); y += 40;
        Line(L.T("Language", "Язык программы"), y);
        Pick(y, new[] { ("auto", L.T("Same as Windows", "Как в Windows")), ("en", "English"), ("ru", "Русский") }, st.Language, id =>
        {
            st.Language = id; st.Save(); L.Use(id); tray?.Retitle();
            BeginInvoke(new Action(() => tray?.ShowSettings(true)));
        }); y += 40;
        Line(L.T("Theme", "Тема"), y);
        Pick(y, new[] { ("auto", L.T("Same as Windows", "Как в Windows")), ("dark", L.T("Dark", "Тёмная")), ("light", L.T("Light", "Светлая")) }, st.Theme, id =>
        {
            st.Theme = id; st.Save(); if (Theme.Update() && tray != null) BeginInvoke(new Action(tray.Restyle));
        }); y += 40;
        Turn(L.T("Start with Windows", "Запускать вместе с Windows"), 24, y, 516, Autostart.On, s => { try { Autostart.Set(s.Checked); } catch (Exception ex) { Program.Log("autostart: " + ex.Message); } s.Checked = Autostart.On; }); y += 50;

        Head(L.T("Saving", "Сохранение"), y); y += 36;
        Turn(L.T("Save every screenshot to the folder", "Сохранять каждый снимок в папку"), 24, y, 516, st.AutoSave, s => { st.AutoSave = s.Checked; st.AutoTold = true; st.Save(); }); y += 36;
        Txt(page, L.T("Folder", "Папка"), 24, y, 80, 30);
        var folder = Txt(page, st.Folder, 110, y, 326, 30, c: Theme.Muted, a: ContentAlignment.MiddleRight); folder.AutoEllipsis = true; tip.SetToolTip(folder, st.Folder);
        Btn(page, L.T("Change…", "Изменить…"), false, 442, y, 98, 30, () =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = st.Folder, Description = L.T("Folder for screenshots", "Папка для снимков") };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            st.Folder = d.SelectedPath; st.SaveFolder = ""; st.Save(); folder.Text = st.Folder; tip.SetToolTip(folder, st.Folder);
        }); y += 40;
        Line(L.T("File format", "Формат файлов"), y); Pick(y, Output.Formats, st.Format, id => { st.Format = id; st.SaveFormat = ""; st.Save(); }); y += 34;
        Txt(page, L.T("Each day gets its own subfolder. These files stay until you delete them yourself. If the folder is synchronized with a cloud, they go there too.", "Для каждого дня создаётся своя подпапка. Эти файлы остаются, пока вы не удалите их сами. Если папка синхронизируется с облаком, они попадут и туда."), 24, y, 516, 40, F(9), Theme.Muted); y += 46;
        Turn(L.T($"Keep the last {Output.Keep} screenshots in the history", $"Хранить последние {Output.Keep} снимков в истории"), 24, y, 516, st.KeepHistory, s => { st.KeepHistory = s.Checked; st.Save(); if (!s.Checked) AskHistory(); }); y += 40;
        Line(L.T("Light mode", "Облегчённый режим"), y);
        Pick(y, new[] { ("auto", L.T("Offer it if drawing is slow", "Предложить, если тормозит")), ("on", L.T("On", "Включён")), ("off", L.T("Off", "Выключен")) }, st.LightMode, id => { st.LightMode = id; st.Save(); }); y += 32;
        Txt(page, L.T("For slow computers: no shadows, simpler smoothing, up to 60 pictures a second.", "Для слабых компьютеров: без теней, проще сглаживание, до 60 кадров в секунду."), 24, y, 516, 24, F(9), Theme.Muted); y += 42;

        Head(L.T("Copy text from an image", "Текст с картинки"), y); y += 30;
        note = Txt(page, "", 24, y, 516, 40, F(9), Theme.Muted); y += 46;
        foreach (var l in Languages.All) { Row(l, y); y += 38; }
        Txt(page, "", 24, y, 10, 14);
        foreach (var r in refresh) r();
        page.ResumeLayout();
    }
    /// Turning the history off does not delete what is already there without a question.
    void AskHistory()
    {
        var old = Output.History(); if (old.Length == 0) return;
        if (MessageBox.Show(this, L.T($"New screenshots will not be kept. Also delete those already in the history ({old.Length})? Files in folders will stay.", $"Новые снимки сохраняться не будут. Удалить и те, что уже есть в истории ({old.Length})? Файлы в папках останутся."), L.T("History", "История"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        foreach (var f in old) try { File.Delete(f); } catch (IOException) { }
    }
    void Refresh_() { if (!IsDisposed) foreach (var r in refresh) r(); }

    void Row(Language l, int y)
    {
        var on = Turn(l.Title == l.Name ? l.Name : l.Title + "  ·  " + l.Name, 24, y, 330, false, s =>
        {
            bool full = s.Checked && Languages.Chosen.Length >= Languages.Most;
            if (full) { s.Checked = false; Say(L.T($"No more than {Languages.Most} at once: turn one off first.", $"Одновременно не больше {Languages.Most}: сначала выключите один из языков.")); return; }
            if (!s.Checked && Languages.Chosen.Length == 1) { s.Checked = true; Say(L.T("At least one language must stay on.", "Хотя бы один язык должен остаться включённым.")); return; }
            Languages.Choose(l, s.Checked); Refresh_();
        });
        var state = Txt(page, "", 356, y, 184, 30, F(9), Theme.Muted, ContentAlignment.MiddleRight);
        var act = Btn(page, "", false, 400, y, 140, 30, () =>
        {
            if (loading.TryGetValue(l.Id, out var now)) now.Stop.Cancel();
            else if (l.Downloaded) { try { Languages.Remove(l); } catch (Exception ex) { Program.Log("language: " + ex.Message); } Refresh_(); }
            else _ = Fetch(l);
        });
        refresh.Add(() =>
        {
            bool busy = loading.TryGetValue(l.Id, out var now);
            on.Enabled = l.Ready; on.Checked = Languages.Chosen.Contains(l);
            state.Visible = l.BuiltIn; state.Text = L.T("built in", "встроен"); act.Visible = !l.BuiltIn;
            act.BackColor = busy || l.Downloaded ? Theme.Card : Theme.Accent; act.ForeColor = busy || l.Downloaded ? Theme.Ink : Color.White;
            act.Text = busy ? L.T($"{now.Percent}%  Cancel", $"{now.Percent}%  Отмена") : l.Downloaded ? L.T("Remove", "Удалить") : L.T("Download ", "Скачать ") + (l.Size / 1048576.0).ToString("0.0") + L.T(" MB", " МБ");
        });
        if (l == Languages.All[0]) refresh.Add(() =>
        {
            var c = Languages.Chosen; note.ForeColor = Theme.Muted;
            note.Text = L.T($"Turn on up to {Languages.Most} languages. Now: ", $"Включите до {Languages.Most} языков. Сейчас: ") + string.Join(", ", c.Select(x => x.Title)) + ".\n" + L.T("Recognition works offline, only the Download button uses the internet.", "Распознавание работает без интернета, он нужен только для кнопки «Скачать».");
        });
    }
    void Say(string text) { note.Text = text; note.ForeColor = Theme.Warn; }

    /// Downloads a language and turns it on if there is room for it.
    public async Task Fetch(Language l)
    {
        var stop = new CancellationTokenSource(); loading[l.Id] = (stop, 0); Refresh_(); string error = null;
        try
        {
            await Languages.Download(l, p => { if (loading.ContainsKey(l.Id) && loading[l.Id].Percent != p) { loading[l.Id] = (stop, p); Refresh_(); } }, stop.Token);
            if (Languages.Chosen.Length < Languages.Most) Languages.Choose(l, true);
        }
        catch (Exception ex) when (stop.IsCancellationRequested) { Program.Log("language: canceled, " + ex.GetType().Name); }
        catch (Exception ex) { error = ex.Message; Program.Log("language: " + ex); }
        loading.Remove(l.Id); stop.Dispose();
        if (IsDisposed) return;
        Refresh_();
        if (error != null) Say(L.T("Could not download: ", "Не удалось скачать: ") + error);
        else if (l.Ready && !Languages.Chosen.Contains(l)) Say(L.T($"{l.Title} is downloaded. To use it, turn off one of the three languages.", $"{l.Title} скачан. Чтобы включить его, выключите один из трёх языков."));
    }
}
