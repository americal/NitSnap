using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace NitSnap;

static class About
{
    public const string Author = "Michael Shapar", Site = "https://github.com/americal/NitSnap";
    /// For example 1.5.0, or 1.5.0-dev.a for a test version that was never published.
    public static string Version => Application.ProductVersion;
    public static void Open(string what) { try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); } catch (Exception ex) { Program.Log("open: " + ex.Message); } }
}

/// A window in the colors of the theme that scales with the monitor. Sizes in it are written for 100 %.
class ThemedForm : Form
{
    protected int S(int v) => v * DeviceDpi / 96;
    protected static Font F(float size, bool bold = false) => new(L.Font, size, bold ? FontStyle.Bold : FontStyle.Regular);
    /// The width of what is placed in "to": languages that are written from right to left get everything mirrored.
    protected virtual int Wide(Control to) => to.ClientSize.Width * 96 / DeviceDpi;
    protected Rectangle At(Control to, int x, int y, int w, int h) => new(S(L.RightToLeft ? Wide(to) - x - w : x), S(y), S(w), S(h));
    /// The height of a text that is as wide as w.
    protected int Tall(string text, int w, Font f) => TextRenderer.MeasureText(text, f, new Size(S(w), int.MaxValue), TextFormatFlags.WordBreak).Height * 96 / DeviceDpi + 2;

    /// Some languages need more room: the letters get smaller until the text fits.
    protected static void Fit(Control c, Font normal, Func<Size> room)
    {
        void Set()
        {
            var f = normal; var r = room();
            while (f.Size > 7 && TextRenderer.MeasureText(c.Text, f, new Size(r.Width, int.MaxValue), TextFormatFlags.WordBreak) is var m && (m.Width > r.Width || m.Height > r.Height)) f = new Font(f.FontFamily, f.Size - .5f, f.Style);
            c.Font = f;
        }
        Set(); c.TextChanged += (_, _) => Set();
    }
    protected ThemedForm(string title, bool focus = true)
    {
        if (L.RightToLeft) RightToLeft = RightToLeft.Yes;
        Text = title; Font = F(10); BackColor = Theme.Back; ForeColor = Theme.Ink; KeyPreview = true; ShowIcon = false; AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = false;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { if (focus && !SelfTest.Active) Activate(); };
    }
    protected override bool ShowWithoutActivation => SelfTest.Active;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Title(this); }
    protected Label Txt(Control to, string text, int x, int y, int w, int h, Font f = null, Color? c = null, ContentAlignment a = ContentAlignment.MiddleLeft)
    {
        var l = new Label { Text = text, AutoSize = false, Bounds = At(to, x, y, w, h), Font = f ?? Font, ForeColor = c ?? Theme.Ink, TextAlign = a, UseMnemonic = false };
        to.Controls.Add(l); Fit(l, l.Font, () => l.Size); return l;
    }
    protected Button Btn(Control to, string text, bool main, int x, int y, int w, int h, Action act)
    {
        var b = Theme.Btn(text, main, act); b.AutoSize = false; b.Padding = Padding.Empty; b.Margin = Padding.Empty; b.Bounds = At(to, x, y, w, h); b.UseMnemonic = false;
        to.Controls.Add(b); Fit(b, Font, () => new Size(b.Width - S(8), b.Height - S(4))); return b;
    }
}

class AboutWindow : ThemedForm
{
    public AboutWindow() : base(L.T("About NitSnap", "О программе NitSnap"))
    {
        ClientSize = new Size(S(440), S(232)); TopMost = true;
        Controls.Add(new PictureBox { Bounds = At(this, 24, 24, 84, 84), SizeMode = PictureBoxSizeMode.Zoom, Image = new Icon(typeof(AboutWindow).Assembly.GetManifestResourceStream("nitsnap.ico"), 256, 256).ToBitmap() });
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
            TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height), Theme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | Theme.Side);
        }
        /// The frame and the arrow are drawn over the light ones of Windows.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg is not (0xF or 0x317)) return; // paint, print
            using var g = m.Msg == 0xF ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam); int w = SystemInformation.VerticalScrollBarWidth + 2, k = Math.Max(3, DeviceDpi / 28);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, L.RightToLeft ? 0 : Width - w, 0, L.RightToLeft ? w + 2 : w, Height);
            using (var p = new Pen(Focused ? Theme.Accent : Theme.Hot)) { g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); g.DrawRectangle(p, 1, 1, Width - 3, Height - 3); }
            g.SmoothingMode = SmoothingMode.AntiAlias; using var a = new Pen(Theme.Ink, 1.6f); float x = L.RightToLeft ? w / 2f + 3 : Width - w / 2f - 3, y = Height / 2f - k / 2f;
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
            float h = 18f * DeviceDpi / 96, w = h * 1.9f, y = (Height - h) / 2f, d = h - 6, x = L.RightToLeft ? Width - w - 2 : 0;
            using (var p = new GraphicsPath())
            {
                p.AddArc(x + 1, y, h, h, 90, 180); p.AddArc(x + 1 + w - h, y, h, h, 270, 180); p.CloseFigure();
                using var b = new SolidBrush(!Enabled ? Theme.Card : Checked ? Theme.Accent : Theme.Off); g.FillPath(b, p);
            }
            using (var k = new SolidBrush(!Enabled ? Theme.Muted : Checked ? Theme.OnAccent : Color.White)) g.FillEllipse(k, x + (Checked != L.RightToLeft ? 1 + w - h + 3 : 4), y + 3, d, d);
            if (Focused && ShowFocusCues) { using var f = new Pen(Theme.Accent); g.DrawRectangle(f, 0, 0, Width - 1, Height - 1); }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(L.RightToLeft ? 0 : (int)w + 10, 0, Room, Height), Enabled ? Theme.Ink : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | Theme.Side);
        }
        /// The width for the text.
        public int Room => Width - (int)(18f * DeviceDpi / 96 * 1.9f) - 10;
    }

    readonly Tray tray; readonly Panel page; readonly Dictionary<string, (CancellationTokenSource Stop, int Percent)> loading = new();
    readonly List<Action> refresh = new(); Label note; readonly ToolTip tip = new();

    public SettingsWindow(Tray tray) : base(L.T("NitSnap settings", "Настройки NitSnap"))
    {
        this.tray = tray;
        int height = Math.Min(690, Screen.FromPoint(Cursor.Position).WorkingArea.Height * 96 / DeviceDpi - 60);
        ClientSize = new Size(S(600), S(height));
        page = new Panel { Bounds = new Rectangle(0, 0, ClientSize.Width, S(height - 38)), AutoScroll = true }; Controls.Add(page); Theme.Scroll(page);
        Txt(this, "NitSnap " + About.Version + ", " + L.T("Author: ", "автор: ") + About.Author, 24, height - 34, 400, 28, F(9), Theme.Muted);
        var link = Txt(this, L.T("About", "О программе"), 456, height - 34, 120, 28, F(9), Theme.Accent, ContentAlignment.MiddleRight); link.Cursor = Cursors.Hand; link.Click += (_, _) => { using var a = new AboutWindow(); a.ShowDialog(this); };
        Build();
        FormClosed += (_, _) => { Updates.Changed -= ShowUpdate; foreach (var l in loading.Values.ToArray()) l.Stop.Cancel(); };
        Updates.Changed += ShowUpdate; if (!SelfTest.Active) _ = Updates.Look();
    }
    protected override int Wide(Control to) => to == page ? 564 : base.Wide(to);

    Label versions, updating; Button update;
    void ShowUpdate()
    {
        if (IsDisposed || versions == null) return;
        versions.Text = L.T("Installed: ", "Установлена: ") + About.Version + "     " + L.T("Newest: ", "Самая новая: ") + (Updates.Newest?.ToString(3) ?? "…");
        updating.Text = Updates.Status?.Invoke() ?? (Program.Settings is { AutoUpdate: false, UpdateNotice: false } ? "" : L.T("Once a day NitSnap looks for a newer version on GitHub.", "Раз в день NitSnap проверяет на GitHub, нет ли версии новее."));
        update.Enabled = !Updates.Working; bool newer = Updates.Newer; update.BackColor = newer ? Theme.Accent : Theme.Card; update.ForeColor = newer ? Theme.OnAccent : Theme.Ink;
    }
    /// A grey explanation as high as its text.
    void Hint(string text, ref int y) { int h = Tall(text, 516, F(9)); Txt(page, text, 24, y, 516, h, F(9), Theme.Muted); y += h + 6; }

    void Head(string text, int y) => Txt(page, text, 24, y, 540, 28, F(12, true));
    void Line(string text, int y) => Txt(page, text, 24, y, 210, 30);
    Drop Pick(int y, (string Id, string Title)[] items, string now, Action<string> set)
    {
        var d = new Drop { Bounds = At(page, 240, y, 300, 30), Font = Font, ItemHeight = S(22) };
        d.Items.AddRange(items.Select(i => (object)i.Title).ToArray()); d.SelectedIndex = Math.Max(0, Array.FindIndex(items, i => i.Id == now));
        d.SelectedIndexChanged += (_, _) => set(items[d.SelectedIndex].Id); page.Controls.Add(d); return d;
    }
    Switch Turn(string text, int x, int y, int w, bool on, Action<Switch> set)
    {
        var s = new Switch { Text = text, Checked = on, Bounds = At(page, x, y, w, 30), Font = Font, BackColor = Theme.Back };
        s.Click += (_, _) => set(s); page.Controls.Add(s); Fit(s, Font, () => new Size(s.Room, (int)(Font.GetHeight() * 1.5))); return s;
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
        Drop one = null, all = null; var keys = Tray.MoreChoices; int Index(string id) => Math.Max(0, Array.FindIndex(keys, k => k.Id == id));
        Line(L.T("Key for this monitor", "Снимок всего экрана"), y);
        one = Pick(y, keys, st.ScreenHotkey, id => { var was = st.ScreenHotkey; if (id == was) return; st.ScreenHotkey = id; if (id != "" && st.AllHotkey == id) { st.AllHotkey = was; all.SelectedIndex = Index(was); } st.Save(); tray?.Register(2); }); y += 40;
        Line(L.T("Key for all monitors", "Снимок всех экранов"), y);
        all = Pick(y, keys, st.AllHotkey, id => { var was = st.AllHotkey; if (id == was) return; st.AllHotkey = id; if (id != "" && st.ScreenHotkey == id) { st.ScreenHotkey = was; one.SelectedIndex = Index(was); } st.Save(); tray?.Register(3); }); y += 40;
        Line(L.T("Language", "Язык программы"), y);
        var langs = Pick(y, new[] { ("auto", L.T("Same as Windows", "Как в Windows")) }.Concat(L.All).ToArray(), st.Language, id =>
        {
            st.Language = id; st.Save(); L.Use(id); tray?.Retitle();
            BeginInvoke(new Action(() => tray?.Restyle()));
        }); langs.MaxDropDownItems = 16; y += 40;
        Line(L.T("Theme", "Тема"), y);
        Pick(y, new[] { ("auto", L.T("Same as Windows", "Как в Windows")), ("dark", L.T("Dark", "Тёмная")), ("light", L.T("Light", "Светлая")) }, st.Theme, id =>
        {
            st.Theme = id; st.Save(); if (Theme.Update() && tray != null) BeginInvoke(new Action(tray.Restyle));
        }); y += 40;
        Line(L.T("Color", "Цвет"), y); page.Controls.Add(new ColorRow(Theme.Recolor) { Bounds = At(page, 240, y - 1, 300, 32) }); y += 40;
        Turn(L.T("Show the mouse cursor in screenshots", "Показывать курсор мыши на снимках"), 24, y, 516, st.ShowCursor, s => { st.ShowCursor = s.Checked; st.Save(); }); y += 36;
        Turn(L.T("Start with Windows", "Запускать вместе с Windows"), 24, y, 516, Autostart.On, s => { try { Autostart.Set(s.Checked); } catch (Exception ex) { Program.Log("autostart: " + ex.Message); } s.Checked = Autostart.On; }); y += 50;

        Head("NitSnap", y); y += 36;
        Line(L.T("New versions", "Новые версии"), y);
        Pick(y, new[] { ("auto", L.T("Update automatically", "Обновлять автоматически")), ("tell", L.T("Only tell me", "Только сообщать")), ("off", L.T("No reminders", "Не напоминать")) }, st.AutoUpdate ? "auto" : st.UpdateNotice ? "tell" : "off", id =>
        {
            st.AutoUpdate = id == "auto"; st.UpdateNotice = id == "tell"; st.Save(); ShowUpdate(); tray?.Remind();
        }); y += 40;
        versions = Txt(page, "", 24, y, 366, 30); update = Btn(page, L.T("Update", "Обновить"), false, 400, y, 140, 30, () => tray?.UpdateNow()); y += 34;
        updating = Txt(page, "", 24, y, 516, 36, F(9), Theme.Muted, ContentAlignment.TopLeft); ShowUpdate(); y += 44;

        Head(L.T("Saving", "Сохранение"), y); y += 36;
        Turn(L.T("Save every screenshot to the folder", "Сохранять каждый снимок в папку"), 24, y, 516, st.AutoSave, s => { st.AutoSave = s.Checked; st.AutoTold = true; st.Save(); }); y += 36;
        Txt(page, L.T("Folder", "Папка"), 24, y, 80, 30);
        var folder = new Label { Text = st.Folder, Bounds = At(page, 110, y, 326, 30), Font = new Font("Segoe UI", 10), ForeColor = Theme.Muted, TextAlign = L.RightToLeft ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight, RightToLeft = RightToLeft.No, AutoEllipsis = true, UseMnemonic = false }; page.Controls.Add(folder); tip.SetToolTip(folder, st.Folder);
        Btn(page, L.T("Change…", "Изменить…"), false, 442, y, 98, 30, () =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = st.Folder, Description = L.T("Folder for screenshots", "Папка для снимков") };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            st.Folder = d.SelectedPath; st.SaveFolder = ""; st.Save(); folder.Text = st.Folder; tip.SetToolTip(folder, st.Folder);
        }); y += 40;
        Line(L.T("File format", "Формат файлов"), y); Pick(y, Output.Formats, st.Format, id => { st.Format = id; st.SaveFormat = ""; st.Save(); }); y += 34;
        y += 4; Hint(L.T("Each day gets its own subfolder. These files stay until you delete them yourself. If the folder is synchronized with a cloud, they go there too.", "Для каждого дня создаётся своя подпапка. Эти файлы остаются, пока вы не удалите их сами. Если папка синхронизируется с облаком, они попадут и туда."), ref y);
        Turn(L.T("Keep the last {0} screenshots in the history", "Хранить последние {0} снимков в истории", Output.Keep), 24, y, 516, st.KeepHistory, s => { st.KeepHistory = s.Checked; st.Save(); if (!s.Checked) AskHistory(); }); y += 40;
        Line(L.T("Light mode", "Облегчённый режим"), y);
        Pick(y, new[] { ("auto", L.T("Offer it if drawing is slow", "Предложить, если тормозит")), ("on", L.T("On", "Включён")), ("off", L.T("Off", "Выключен")) }, st.LightMode, id => { st.LightMode = id; st.Save(); }); y += 32;
        y += 4; Hint(L.T("For slow computers: no shadows, simpler smoothing, up to 60 pictures a second.", "Для слабых компьютеров: без теней, проще сглаживание, до 60 кадров в секунду."), ref y); y += 14;

        Head(L.T("Copy text from an image", "Текст с картинки"), y); y += 30;
        note = Txt(page, "", 24, y, 516, 50, F(9), Theme.Muted); y += 56;
        foreach (var l in Languages.All) { Row(l, y); y += 38; }
        Txt(page, "", 24, y, 10, 14);
        foreach (var r in refresh) r();
        page.ResumeLayout();
    }
    /// Turning the history off does not delete what is already there without a question.
    void AskHistory()
    {
        var old = Output.History(); if (old.Length == 0) return;
        if (Theme.Ask(this, L.T("New screenshots will not be kept. Also delete those already in the history ({0})? Files in folders will stay.", "Новые снимки сохраняться не будут. Удалить и те, что уже есть в истории ({0})? Файлы в папках останутся.", old.Length), L.T("History", "История"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        foreach (var f in old) try { File.Delete(f); } catch (IOException) { }
    }
    void Refresh_() { if (!IsDisposed) foreach (var r in refresh) r(); }

    void Row(Language l, int y)
    {
        var on = Turn(l.Title == l.Name ? l.Name : l.Title + "  ·  " + l.Name, 24, y, 330, false, s =>
        {
            bool full = s.Checked && Languages.Chosen.Length >= Languages.Most;
            if (full) { s.Checked = false; Say(L.T("No more than {0} at once: turn one off first.", "Одновременно не больше {0}: сначала выключите один из языков.", Languages.Most)); return; }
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
            act.BackColor = busy || l.Downloaded ? Theme.Card : Theme.Accent; act.ForeColor = busy || l.Downloaded ? Theme.Ink : Theme.OnAccent;
            act.Text = busy ? now.Percent + "%  " + L.T("Cancel", "Отмена") : l.Downloaded ? L.T("Remove", "Удалить") : L.T("Download ", "Скачать ") + (l.Size / 1048576.0).ToString("0.0") + L.T(" MB", " МБ");
        });
        if (l == Languages.All[0]) refresh.Add(() =>
        {
            var c = Languages.Chosen; note.ForeColor = Theme.Muted;
            note.Text = L.T("Turn on up to {0} languages. Now: ", "Включите до {0} языков. Сейчас: ", Languages.Most) + string.Join(", ", c.Select(x => x.Title)) + ".\n" + L.T("Recognition works offline, only the Download button uses the internet.", "Распознавание работает без интернета, он нужен только для кнопки «Скачать».");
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
        else if (l.Ready && !Languages.Chosen.Contains(l)) Say(L.T("{0} is downloaded. To use it, turn off one of the three languages.", "{0} скачан. Чтобы включить его, выключите один из трёх языков.", l.Title));
    }
}
