using System.Runtime.InteropServices;

namespace NitSnap;

/// The keys of Windows and their names in the key map.
static class WinKeys
{
    static readonly (Keys Key, string Name)[] names = new[]
    {
        (Keys.PrintScreen, "PrintScreen"), (Keys.Scroll, "ScrollLock"), (Keys.Pause, "Pause"), (Keys.Insert, "Insert"), (Keys.Home, "Home"), (Keys.End, "End"), (Keys.PageUp, "PageUp"), (Keys.PageDown, "PageDown"), (Keys.Space, "Space"),
        (Keys.Left, "Left"), (Keys.Right, "Right"), (Keys.Up, "Up"), (Keys.Down, "Down"), (Keys.OemMinus, "Minus"), (Keys.Oemplus, "Equals"), (Keys.OemOpenBrackets, "LeftBracket"), (Keys.OemCloseBrackets, "RightBracket"), (Keys.OemSemicolon, "Semicolon"), (Keys.OemQuotes, "Quote"),
        (Keys.Oemcomma, "Comma"), (Keys.OemPeriod, "Period"), (Keys.OemQuestion, "Slash"), (Keys.OemPipe, "Backslash"), (Keys.Oemtilde, "Backquote"), (Keys.Add, "NumPlus"), (Keys.Subtract, "NumMinus"), (Keys.Multiply, "NumTimes"), (Keys.Divide, "NumSlash"), (Keys.Decimal, "NumPeriod"),
        (Keys.Escape, "Esc"), (Keys.Enter, "Enter"), (Keys.Tab, "Tab"), (Keys.Delete, "Delete"), (Keys.Back, "Backspace"),
    }.Concat(Enumerable.Range(0, 26).Select(i => (Keys.A + i, ((char)('A' + i)).ToString()))).Concat(Enumerable.Range(0, 10).SelectMany(i => new[] { (Keys.D0 + i, i.ToString()), (Keys.NumPad0 + i, "Num" + i) })).Concat(Enumerable.Range(0, 24).Select(i => (Keys.F1 + i, "F" + (i + 1)))).ToArray();

    /// For example Ctrl+Shift+Z, null for a key that has no name here.
    public static string Combo(Keys data)
    {
        var name = names.FirstOrDefault(n => n.Key == (data & Keys.KeyCode)).Name;
        return name == null ? null : Keymap.Join((data & Keys.Control) != 0, (data & Keys.Alt) != 0, (data & Keys.Shift) != 0, name);
    }
    /// For RegisterHotKey.
    public static (uint Mod, Keys Key) Parse(string combo)
    {
        var p = combo.Split('+'); uint mod = 0; foreach (var m in p) mod |= m switch { "Alt" => 1u, "Ctrl" => 2u, "Shift" => 4u, _ => 0u };
        return (mod, names.First(n => n.Name == p[p.Length - 1]).Key);
    }
}

/// Shows a key. After a click it waits for another one.
class KeyBox : Button
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    /// Takes the key and returns whether it was possible; and what happens while the box waits.
    public Func<string, bool> Choose; public Action<bool> Waiting;
    string key = ""; bool held;
    public bool Hears { get; private set; }
    public string Key { get => key; set { key = value; Show_(); } }

    public KeyBox()
    {
        AutoSize = false; FlatStyle = FlatStyle.Flat; UseMnemonic = false; Cursor = Cursors.Hand; BackColor = Theme.Card; ForeColor = Theme.Ink; Padding = Padding.Empty;
        FlatAppearance.BorderSize = 1; FlatAppearance.MouseOverBackColor = Theme.Hot;
    }
    void Show_()
    {
        var m = Hears ? ModifierKeys : Keys.None; held = m != Keys.None;
        Text = !Hears ? Keymap.Title(key) : held ? L.Ltr(Keymap.Join((m & Keys.Control) != 0, (m & Keys.Alt) != 0, (m & Keys.Shift) != 0, "…").Replace("+", " + ")) : L.T("Press the keys…", "Нажмите клавиши…");
        FlatAppearance.BorderColor = Hears ? Theme.Accent : Theme.Hot; ForeColor = key == "" && !Hears ? Theme.Muted : Theme.Ink;
    }
    protected override void OnClick(EventArgs e) { base.OnClick(e); if (Hears) Stop(); else Hear(); }
    internal void Hear() { if (Hears) return; Hears = true; Waiting?.Invoke(true); Grab(true); Show_(); }
    internal void Stop() { if (!Hears) return; Hears = false; Grab(false); Waiting?.Invoke(false); if (!IsDisposed) Show_(); }
    /// Print Screen never arrives as an ordinary key, and Windows would open its own program for it.
    void Grab(bool on)
    {
        if (SelfTest.Active || !IsHandleCreated) return;
        for (uint m = 0; m < 8; m++) if (on) RegisterHotKey(Handle, 50 + (int)m, m | 0x4000, (uint)Keys.PrintScreen); else UnregisterHotKey(Handle, 50 + (int)m);
    }
    /// A key was pressed. Esc leaves everything as it is, Delete takes the key away.
    internal void Press(Keys data)
    {
        if (!Hears) return;
        if (data == Keys.Escape) { Stop(); return; }
        if ((data & Keys.KeyCode) is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.CapsLock) { Show_(); return; }
        var to = data is Keys.Delete or Keys.Back ? "" : WinKeys.Combo(data); if (to == null) return;
        Grab(false); if (Choose(to)) Stop(); else { Grab(true); Show_(); }
    }
    protected override bool ProcessCmdKey(ref Message m, Keys data)
    {
        if (!Hears) return base.ProcessCmdKey(ref m, data);
        if (((long)m.LParam & 1 << 30) == 0) Press(data); // not again while the key is held
        return true;
    }
    protected override void WndProc(ref Message m)
    {
        if (Hears && m.Msg == 0x312) { int at = (int)(long)m.LParam, mod = at & 7; Press((Keys)(at >> 16 & 0xFFFF) | ((mod & 1) != 0 ? Keys.Alt : 0) | ((mod & 2) != 0 ? Keys.Control : 0) | ((mod & 4) != 0 ? Keys.Shift : 0)); return; }
        if (Hears && m.Msg is 0x101 or 0x105 && Hears) { if (held) Show_(); return; } // released; Alt alone would open the menu of the window
        base.WndProc(ref m);
    }
    protected override void OnLostFocus(EventArgs e) { Stop(); base.OnLostFocus(e); }
    protected override void OnHandleDestroyed(EventArgs e) { Stop(); base.OnHandleDestroyed(e); }
}

/// A window with keys that can be changed.
class KeyForm : ThemedForm
{
    protected readonly Tray tray; protected Label said; protected readonly List<Action> rows = new(); readonly ToolTip about = new();
    internal readonly Dictionary<string, (KeyBox Box, Button Reset)> Boxes = new();
    protected KeyForm(Tray tray, string title) : base(title) => this.tray = tray;
    protected static string Help => L.T("Click a key to change it. While it waits: Delete for no key, Esc to cancel.", "Нажмите на сочетание, чтобы сменить его. Пока оно ждёт: Delete убирает клавишу, Esc отменяет.");

    /// Name, key and the button that brings the default back; the button is there only after a change.
    protected void KeyRow(Control to, string id, int x, int y, int name, int width)
    {
        var c = Keymap.Get(id); Txt(to, c.Title(), x, y, name, 30);
        var box = new KeyBox { Bounds = At(to, x + name + 6, y, width, 30), Font = Font, AccessibleName = c.Title() }; to.Controls.Add(box); Fit(box, Font, () => new Size(box.Width - S(8), box.Height - S(4)));
        var back = Btn(to, "\uE7A7", false, x + name + width + 10, y, 30, 30, () => { Quiet(); Take(id, c.Default); }); back.Font = new Font(Overlay.IconFont, 9); back.AccessibleName = L.T("Default: {0}", "По умолчанию: {0}", Keymap.Title(c.Default)); about.SetToolTip(back, back.AccessibleName);
        box.Choose = k => Take(id, k); box.Waiting = on => { if (on) Tell(null); tray?.Pause(on); }; Boxes[id] = (box, back);
        void Now() { box.Key = Keymap.Of(id); back.Visible = Keymap.Changed(id); }
        rows.Add(Now); Now();
    }
    protected void Quiet() { foreach (var b in Boxes.Values) b.Box.Stop(); }
    void Tell(string what) { said.Text = what ?? Help; said.ForeColor = what == null ? Theme.Muted : Theme.Warn; }
    bool Take(string id, string key)
    {
        bool ok = Keymap.Set(id, key, out var say); Tell(say); foreach (var r in rows) r();
        if (ok && Keymap.Get(id).Global && tray != null) { tray.Pause(false); tray.Register(Array.FindIndex(Keymap.All, c => c.Id == id) + 1); }
        return ok;
    }
}

/// All keys of the screenshot window.
class KeysWindow : KeyForm
{
    public KeysWindow(Tray tray) : base(tray, L.T("Keys in the screenshot window", "Клавиши в окне снимка"))
    {
        const int w = 780, full = 560; int high = Math.Min(full, Screen.FromPoint(Cursor.Position).WorkingArea.Height * 96 / DeviceDpi - 50);
        ClientSize = new Size(S(w), S(high)); var page = new Panel { Bounds = new Rectangle(Point.Empty, ClientSize), AutoScroll = high < full }; Controls.Add(page); Theme.Scroll(page);
        int Column(string title, int x, int y, params string[] ids)
        {
            Txt(page, title, x, y, 340, 28, F(12, true)); y += 34;
            foreach (var id in ids) { KeyRow(page, id, x, y, 166, 142); y += 34; }
            return y + 10;
        }
        int left = Column(L.T("Tools", "Инструменты"), 24, 12, "pointer", "pencil", "line", "arrow", "rect", "marker", "text", "step", "emoji", "blur", "spotlight", "eraser", "picker");
        int right = Column(L.T("Area", "Область"), 404, 12, "all", "last", "history"); Column(L.T("Actions", "Действия"), 404, right, "undo", "redo", "ocr", "pin", "save", "copy");
        said = Txt(page, Help, 24, left + 2, 480, 40, F(9), Theme.Muted);
        Btn(page, L.T("Reset all", "Сбросить все"), false, 516, left + 5, 130, 34, () => { Quiet(); Keymap.Reset(); said.Text = Help; said.ForeColor = Theme.Muted; foreach (var r in rows) r(); });
        CancelButton = Btn(page, L.T("Close", "Закрыть"), false, 654, left + 5, 102, 34, Close);
    }
}
