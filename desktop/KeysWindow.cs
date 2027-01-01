using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace NitSnap;

/// The keys of macOS and Linux and their names in the key map.
static class DeskKeys
{
    static readonly Dictionary<Key, string> names = new()
    {
        [Key.PrintScreen] = "PrintScreen", [Key.Scroll] = "ScrollLock", [Key.Pause] = "Pause", [Key.Insert] = "Insert", [Key.Home] = "Home", [Key.End] = "End", [Key.PageUp] = "PageUp", [Key.PageDown] = "PageDown", [Key.Space] = "Space",
        [Key.Left] = "Left", [Key.Right] = "Right", [Key.Up] = "Up", [Key.Down] = "Down", [Key.OemMinus] = "Minus", [Key.OemPlus] = "Equals", [Key.OemOpenBrackets] = "LeftBracket", [Key.OemCloseBrackets] = "RightBracket", [Key.OemSemicolon] = "Semicolon", [Key.OemQuotes] = "Quote",
        [Key.OemComma] = "Comma", [Key.OemPeriod] = "Period", [Key.OemQuestion] = "Slash", [Key.OemPipe] = "Backslash", [Key.OemTilde] = "Backquote", [Key.Add] = "NumPlus", [Key.Subtract] = "NumMinus", [Key.Multiply] = "NumTimes", [Key.Divide] = "NumSlash", [Key.Decimal] = "NumPeriod",
        [Key.Escape] = "Esc", [Key.Enter] = "Enter", [Key.Tab] = "Tab", [Key.Delete] = "Delete", [Key.Back] = "Backspace",
    };
    /// The same keys by their place on the keyboard: that works in every keyboard layout.
    static readonly Dictionary<PhysicalKey, string> places = new()
    {
        [PhysicalKey.PrintScreen] = "PrintScreen", [PhysicalKey.ScrollLock] = "ScrollLock", [PhysicalKey.Pause] = "Pause", [PhysicalKey.Minus] = "Minus", [PhysicalKey.Equal] = "Equals", [PhysicalKey.BracketLeft] = "LeftBracket", [PhysicalKey.BracketRight] = "RightBracket",
        [PhysicalKey.Semicolon] = "Semicolon", [PhysicalKey.Quote] = "Quote", [PhysicalKey.Comma] = "Comma", [PhysicalKey.Period] = "Period", [PhysicalKey.Slash] = "Slash", [PhysicalKey.Backslash] = "Backslash", [PhysicalKey.Backquote] = "Backquote",
    };
    static DeskKeys()
    {
        for (int i = 0; i < 26; i++) { var c = ((char)('A' + i)).ToString(); names[Key.A + i] = c; places[Enum.Parse<PhysicalKey>(c)] = c; }
        for (int i = 0; i < 10; i++) { names[Key.D0 + i] = i.ToString(); names[Key.NumPad0 + i] = "Num" + i; places[Enum.Parse<PhysicalKey>("Digit" + i)] = i.ToString(); }
        for (int i = 0; i < 24; i++) names[Key.F1 + i] = "F" + (i + 1);
    }
    public static bool Has(string name) => names.ContainsValue(name);
    /// null for a key that has no name here. "place": by the place only, as macOS registers keys.
    public static string Name(Key key, PhysicalKey at, bool place = false)
    {
        string there = places.GetValueOrDefault(at), n = place && there != null ? there : names.GetValueOrDefault(key) ?? there;
        return Keymap.Mac ? n switch { "PrintScreen" => "F13", "ScrollLock" => "F14", "Pause" => "F15", _ => n } : n; // a PC keyboard on a Mac
    }
    /// For example Ctrl+Shift+Z.
    public static string Combo(KeyModifiers m, string name) => name == null ? null : Keymap.Join(m.HasFlag(KeyModifiers.Control), m.HasFlag(KeyModifiers.Alt), m.HasFlag(KeyModifiers.Shift), name, Keymap.Mac && m.HasFlag(KeyModifiers.Meta));

    /// The codes of a Mac keyboard.
    public static readonly Dictionary<string, uint> MacCodes = new()
    {
        ["A"] = 0, ["S"] = 1, ["D"] = 2, ["F"] = 3, ["H"] = 4, ["G"] = 5, ["Z"] = 6, ["X"] = 7, ["C"] = 8, ["V"] = 9, ["B"] = 11, ["Q"] = 12, ["W"] = 13, ["E"] = 14, ["R"] = 15, ["Y"] = 16, ["T"] = 17, ["O"] = 31, ["U"] = 32, ["I"] = 34, ["P"] = 35, ["L"] = 37, ["J"] = 38, ["K"] = 40, ["N"] = 45, ["M"] = 46,
        ["1"] = 18, ["2"] = 19, ["3"] = 20, ["4"] = 21, ["5"] = 23, ["6"] = 22, ["7"] = 26, ["8"] = 28, ["9"] = 25, ["0"] = 29,
        ["Equals"] = 24, ["Minus"] = 27, ["RightBracket"] = 30, ["LeftBracket"] = 33, ["Quote"] = 39, ["Semicolon"] = 41, ["Backslash"] = 42, ["Comma"] = 43, ["Slash"] = 44, ["Period"] = 47, ["Space"] = 49, ["Backquote"] = 50,
        ["NumPeriod"] = 65, ["NumTimes"] = 67, ["NumPlus"] = 69, ["NumSlash"] = 75, ["NumMinus"] = 78, ["Num0"] = 82, ["Num1"] = 83, ["Num2"] = 84, ["Num3"] = 85, ["Num4"] = 86, ["Num5"] = 87, ["Num6"] = 88, ["Num7"] = 89, ["Num8"] = 91, ["Num9"] = 92,
        ["F1"] = 122, ["F2"] = 120, ["F3"] = 99, ["F4"] = 118, ["F5"] = 96, ["F6"] = 97, ["F7"] = 98, ["F8"] = 100, ["F9"] = 101, ["F10"] = 109, ["F11"] = 103, ["F12"] = 111, ["F13"] = 105, ["F14"] = 107, ["F15"] = 113, ["F16"] = 106, ["F17"] = 64, ["F18"] = 79, ["F19"] = 80, ["F20"] = 90,
        ["Insert"] = 114, ["Home"] = 115, ["PageUp"] = 116, ["End"] = 119, ["PageDown"] = 121, ["Left"] = 123, ["Right"] = 124, ["Down"] = 125, ["Up"] = 126,
    };
    /// The sign (keysym) of a key for X11, 0 if there is none.
    public static nuint X11Sign(string name) => name switch
    {
        "PrintScreen" => 0xFF61, "Pause" => 0xFF13, "ScrollLock" => 0xFF14, "Insert" => 0xFF63, "Home" => 0xFF50, "Left" => 0xFF51, "Up" => 0xFF52, "Right" => 0xFF53, "Down" => 0xFF54, "PageUp" => 0xFF55, "PageDown" => 0xFF56, "End" => 0xFF57, "Space" => 0x20,
        "Minus" => '-', "Equals" => '=', "LeftBracket" => '[', "RightBracket" => ']', "Semicolon" => ';', "Quote" => '\'', "Comma" => ',', "Period" => '.', "Slash" => '/', "Backslash" => '\\', "Backquote" => '`',
        "NumPlus" => 0xFFAB, "NumMinus" => 0xFFAD, "NumTimes" => 0xFFAA, "NumSlash" => 0xFFAF, "NumPeriod" => 0xFFAE,
        { Length: 1 } => char.ToLowerInvariant(name[0]),
        _ when name.StartsWith("Num") && name.Length == 4 => (nuint)(0xFFB0 + name[3] - '0'),
        _ when name[0] == 'F' && int.TryParse(name[1..], out int n) => (nuint)(0xFFBD + n),
        _ => 0
    };
}

/// Shows a key. After a click it waits for another one.
class KeyBox : Button
{
    /// The one that waits now. Keys that NitSnap itself has registered come to it from there.
    public static KeyBox Open { get; private set; }
    protected override Type StyleKeyOverride => typeof(Button);
    /// Takes the key and returns whether it was possible; and what happens when the box begins to wait.
    public Func<string, bool> Choose; public Action Waiting;
    readonly bool place; string key = ""; Key held; // a key that did its work and is still down
    public bool Hears => Open == this;
    public string Value { get => key; set { key = value; Show(0); } }

    public KeyBox(bool global)
    {
        place = global && Keymap.Mac; Width = 172; Height = 32; Padding = default; HorizontalContentAlignment = HorizontalAlignment.Center; VerticalContentAlignment = VerticalAlignment.Center;
        Background = Dialog.Of(Look.Card); CornerRadius = new CornerRadius(7); BorderThickness = new Thickness(1); FontSize = 14;
        Click += (_, _) => { if (Hears) Stop(); else Hear(); }; LostFocus += (_, _) => Stop(); DetachedFromVisualTree += (_, _) => Stop();
    }
    void Show(KeyModifiers m)
    {
        m &= KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | (Keymap.Mac ? KeyModifiers.Meta : 0);
        Content = !Hears ? Keymap.Title(key) : m == 0 ? L.T("Press the keys…", "Нажмите клавиши…") : Keymap.Title(DeskKeys.Combo(m, "…"));
        BorderBrush = Dialog.Of(Hears ? Look.Accent : Look.Off); Foreground = Dialog.Of(key == "" && !Hears ? Look.Muted : Look.Ink);
    }
    void Hear() { Open?.Stop(); Open = this; Waiting?.Invoke(); Show(0); }
    public void Stop() { if (!Hears) return; Open = null; Show(0); }
    /// Gives the box a key as it is written in the key map.
    public void Press(string combo) { if (Hears && Choose(combo)) Stop(); }

    static KeyModifiers ModOf(Key k) => k switch { Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control, Key.LeftShift or Key.RightShift => KeyModifiers.Shift, Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt, Key.LWin or Key.RWin => KeyModifiers.Meta, _ => 0 };
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (held != Key.None && e.Key == held) { e.Handled = true; return; }
        if (!Hears) { base.OnKeyDown(e); if (Hears) held = e.Key; return; }
        e.Handled = true; var mod = ModOf(e.Key); if (mod != 0) { Show(e.KeyModifiers | mod); return; }
        if (e.Key == Key.Escape) { Stop(); return; }
        if (e.Key is Key.Delete or Key.Back && e.KeyModifiers == 0) { Press(""); return; } // no key
        var combo = DeskKeys.Combo(e.KeyModifiers, DeskKeys.Name(e.Key, e.PhysicalKey, place)); if (combo == null) return;
        Press(combo); Show(0); if (!Hears) held = e.Key;
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key == held) { held = Key.None; e.Handled = true; return; }
        if (!Hears) { base.OnKeyUp(e); return; }
        e.Handled = true; var mod = ModOf(e.Key); if (mod != 0) Show(e.KeyModifiers & ~mod);
    }
}

/// All keys that can be changed, each with a button that brings the default back; the button is there only after a change.
class KeysWindow : Dialog
{
    internal readonly Dictionary<string, (KeyBox Box, Button Reset)> Boxes = new(); internal readonly Button All;
    readonly List<Action> rows = new(); readonly TextBlock said = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, MinHeight = 38, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left }; readonly Func<string, bool> register;
    internal string Said => said.Text;
    static string Help => L.T("Click a key to change it. While it waits: Delete for no key, Esc to cancel.", "Нажмите на сочетание, чтобы сменить его. Пока оно ждёт: Delete убирает клавишу, Esc отменяет.");

    /// "register" makes the keys work in the whole system and tells whether the given one is free.
    public KeysWindow(Func<string, bool> register)
    {
        this.register = register; Title = L.T("Keyboard shortcuts", "Сочетания клавиш"); SizeToContent = SizeToContent.WidthAndHeight; CanResize = false;
        var left = new StackPanel { Spacing = 4 }; var right = new StackPanel { Spacing = 4, Margin = new Thickness(30, 0, 0, 0) };
        if (!Capture.Wayland) Group(left, L.T("Screenshot", "Снимок"), "area", "monitor", "monitors"); // there the desktop gives the keys away
        Group(left, L.T("Area", "Область"), "all", "last", "history"); Group(left, L.T("Actions", "Действия"), "undo", "redo", "ocr", "pin", "save", "copy");
        Group(right, L.T("Tools", "Инструменты"), "pointer", "pencil", "line", "arrow", "rect", "marker", "text", "step", "emoji", "blur", "spotlight", "eraser", "picker");
        All = Btn(L.T("Reset all", "Сбросить все"), false, () => { KeyBox.Open?.Stop(); Keymap.Reset(true); Tell(null); foreach (var r in rows) r(); register(null); });
        var end = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { said, Bar(Btn(L.T("Close", "Закрыть"), true, Close), All) } }; DockPanel.SetDock(end, Dock.Bottom); Tell(null);
        var both = new StackPanel { Orientation = Orientation.Horizontal, Children = { left, right } };
        Content = new DockPanel { Margin = new Thickness(22), Children = { end, new ScrollViewer { Content = both, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto } } };
        Opened += (_, _) => { Boxes.Values.First().Box.Focus(); var s = Screens.ScreenFromWindow(this) ?? Screens.Primary; if (s != null) MaxHeight = s.WorkingArea.Height / (OperatingSystem.IsMacOS() ? 1 : s.Scaling) - 40; };
    }
    void Tell(string what) { said.Text = what ?? Help; said.Foreground = what == null ? Muted : Of(Look.Dark ? new SkiaSharp.SKColor(255, 178, 72) : new SkiaSharp.SKColor(176, 92, 0)); }
    void Group(StackPanel to, string title, params string[] ids)
    {
        var bold = TextPainter.Bold(title); to.Children.Add(new TextBlock { Text = title, FontSize = 16, FontFamily = bold.FontFamily, FontWeight = bold.Weight, Foreground = Ink, Margin = new Thickness(0, to.Children.Count > 0 ? 12 : 0, 0, 2) });
        foreach (var id in ids)
        {
            var c = Keymap.Get(id); var name = new TextBlock { Text = c.Title(), FontSize = 14, Foreground = Ink, TextWrapping = TextWrapping.Wrap, Width = 168, VerticalAlignment = VerticalAlignment.Center };
            var box = new KeyBox(c.Global); var back = new Button { Width = 32, Height = 32, Padding = default, Margin = new Thickness(6, 0, 0, 0), Background = Card, CornerRadius = new CornerRadius(7), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M5,2 L2,5 L5,8 M2,5 L9,5 A3.5,3.5 0 0 1 9,12 L5,12"), Stroke = Ink, StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, FlowDirection = FlowDirection.LeftToRight } };
            string tip = L.T("Default: {0}", "По умолчанию: {0}", Keymap.Title(c.Default)); ToolTip.SetTip(back, tip); Avalonia.Automation.AutomationProperties.SetName(back, tip); Avalonia.Automation.AutomationProperties.SetLabeledBy(box, name);
            box.Choose = k => Take(id, k); box.Waiting = () => Tell(null); back.Click += (_, _) => { KeyBox.Open?.Stop(); Take(id, c.Default); }; Boxes[id] = (box, back);
            to.Children.Add(new DockPanel { Children = { name, box, new Panel { Width = 38, Height = 32, Children = { back } } } });
            void Now() { box.Value = Keymap.Of(id); back.IsVisible = Keymap.Changed(id); }
            rows.Add(Now); Now();
        }
    }
    bool Take(string id, string key)
    {
        bool ok = Keymap.Set(id, key, out var say); foreach (var r in rows) r();
        if (ok && Keymap.Get(id).Global && !register(id) && key != "") say = L.T("{0} is taken", "{0} занята", Keymap.Title(key));
        Tell(say); return ok;
    }
}
