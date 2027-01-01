using System;
using System.Collections.Generic;
using System.Linq;

namespace NitSnap;

/// Every key that a person can change. A key is written like Ctrl+Shift+Z or PrintScreen; "" is no key.
/// Only what differs from the defaults is kept in the settings.
static class Keymap
{
    public sealed class Command
    {
        public string Id, Usual, Apple; public Func<string> Title;
        public string Default => !Mac ? Usual : Apple ?? Usual.Replace("Ctrl+", "Cmd+");
        /// Works everywhere in the system, not only in the window of the screenshot.
        public bool Global;
    }
    /// On a Mac Cmd takes the place of Ctrl, and keys are written with its signs. The test switches this.
    internal static bool Mac = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX);
    static Command C(string id, string key, Func<string> title, string apple = null) => new() { Id = id, Usual = key, Apple = apple, Title = title, Global = apple != null };
    static string Big(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1);

    public static readonly Command[] All =
    {
        C("area", "PrintScreen", () => L.T("Key for an area", "Снимок области"), "Shift+Cmd+2"),
        C("monitor", "Ctrl+PrintScreen", () => L.T("Key for this monitor", "Снимок всего экрана"), "Alt+Shift+Cmd+2"),
        C("monitors", "Ctrl+Shift+PrintScreen", () => L.T("Key for all monitors", "Снимок всех экранов"), "Ctrl+Shift+Cmd+2"),

        C("pointer", "1", () => L.T("Select, move, resize", "Выбрать, двигать, менять размер")), C("pencil", "2", () => L.T("Pencil", "Карандаш")), C("line", "3", () => L.T("Line", "Линия")),
        C("arrow", "4", () => L.T("Arrow", "Стрелка")), C("rect", "5", () => Figures.Name(Figure.Rect)), C("marker", "6", () => L.T("Marker", "Маркер")), C("text", "7", () => L.T("Text", "Текст")),
        C("step", "8", () => L.T("Step number", "Номер шага")), C("emoji", "E", () => L.T("Emoji", "Эмодзи")), C("blur", "9", () => L.T("Blur", "Размытие")), C("spotlight", "S", () => L.T("Spotlight", "Прожектор")),
        C("eraser", "0", () => L.T("Eraser", "Ластик")), C("picker", "I", () => L.T("Color picker", "Пипетка: код цвета")),

        C("all", "Ctrl+A", () => Big(L.T("whole monitor", "весь монитор"))), C("last", "R", () => Big(L.T("last area", "прошлая область"))), C("history", "H", () => Big(L.T("history", "история"))),

        C("undo", "Ctrl+Z", () => L.T("Undo", "Отменить")), C("redo", "Ctrl+Y", () => L.T("Redo", "Вернуть")), C("ocr", "Ctrl+T", () => L.T("Copy text or QR code", "Прочитать текст или QR-код")),
        C("pin", "Ctrl+P", () => L.T("Pin to screen", "Закрепить на экране")), C("save", "Ctrl+S", () => L.T("Save to file", "Сохранить в файл")), C("copy", "Ctrl+C", () => L.T("Copy and close", "Скопировать и закрыть")),
    };
    public static Command Get(string id) => All.First(c => c.Id == id);

    static Settings S => Program.Settings;
    static string Stored(Command c) => c.Id switch { "area" => S.Hotkey, "monitor" => S.ScreenHotkey, "monitors" => S.AllHotkey, _ => S.Keys != null && S.Keys.TryGetValue(c.Id, out var k) ? k : null };
    static void Put(Command c, string key)
    {
        switch (c.Id)
        {
            case "area": S.Hotkey = key; break;
            case "monitor": S.ScreenHotkey = key; break;
            case "monitors": S.AllHotkey = key; break;
            default: S.Keys ??= new(); if (key == c.Default) S.Keys.Remove(c.Id); else S.Keys[c.Id] = key; break;
        }
    }
    static string Of(Command c) { var k = Stored(c); return k == "" || k != null && Wrong(c, k) == null ? k : c.Default; } // a damaged file gives the default
    public static string Of(string id) => Of(Get(id));
    public static bool Changed(string id) => Of(id) != Get(id).Default;

    /// The command of the screenshot window for a key. Shift does not disturb, and the digits at the side work like those on top, unless they have a command of their own.
    /// Old habits work as long as nothing else has them: Ctrl+Shift+Z, Ctrl+Insert, and on a Mac Ctrl instead of Cmd.
    public static string Find(string key)
    {
        string Has(string k) => All.FirstOrDefault(c => !c.Global && Of(c) == k)?.Id;
        if (string.IsNullOrEmpty(key)) return null;
        string top = key.Replace("Num", ""), plain = top.Replace("Shift+", ""); if (!Names.Contains(Last(top))) plain = top = key;
        return Has(key) ?? Has(top) ?? (key == Base("Z", true) && Of("undo") == Base("Z") ? "redo" : Has(plain)) ?? (key == Base("Insert") ? "copy" : Mac && key.StartsWith("Ctrl+") && !key.Contains("Cmd+") ? Find(Join(false, key.Contains("Alt+"), key.Contains("Shift+"), Last(key), true)) : null);
    }
    static string Base(string last, bool shift = false) => Join(!Mac, false, shift, last, Mac);

    /// Gives a command another key. A key of the same kind that is in use changes places; "say" tells about it, or why it is not possible.
    public static bool Set(string id, string key, out string say)
    {
        var c = Get(id); say = null; string was = Of(c);
        if (key != "")
        {
            say = Wrong(c, key); if (say != null) return false;
            var other = All.FirstOrDefault(x => x != c && Of(x) == key);
            if (other != null)
            {
                if (other.Global != c.Global) { say = L.T("{0} already belongs to “{1}”.", "Сочетание {0} уже занято: «{1}».", Title(key), other.Title()); return false; }
                Put(other, was); say = L.T("{0} belonged to “{1}”, which now has: {2}", "Сочетание {0} было у «{1}», теперь там: {2}", Title(key), other.Title(), Title(was));
            }
        }
        Put(c, key); S.Save(); return true;
    }
    /// The defaults for everything in the screenshot window, or for all keys.
    public static void Reset(bool all = false) { S.Keys = new(); if (all) foreach (var c in All) if (c.Global) Put(c, c.Default); S.Save(); }
    /// The names of keys in the settings of NitSnap up to 1.5.0 for macOS and Linux, such as ctrl-shift-print.
    public static string Old(string id)
    {
        var p = id.Split('-'); string last = p[p.Length - 1]; if (id == "" || id != id.ToLowerInvariant()) return id;
        return Join(p.Contains("ctrl"), p.Contains("alt"), p.Contains("shift"), last switch { "print" => "PrintScreen", "pause" => "Pause", "scroll" => "ScrollLock", _ => last.ToUpperInvariant() }, p.Contains("cmd"));
    }

    // ---------- names ----------
    static readonly Dictionary<string, string> signs = new()
    {
        ["PrintScreen"] = "Print Screen", ["ScrollLock"] = "Scroll Lock", ["Pause"] = "Pause", ["Insert"] = "Insert", ["Home"] = "Home", ["End"] = "End", ["PageUp"] = "Page Up", ["PageDown"] = "Page Down", ["Space"] = "Space",
        ["Left"] = "←", ["Right"] = "→", ["Up"] = "↑", ["Down"] = "↓", ["Minus"] = "-", ["Equals"] = "=", ["LeftBracket"] = "[", ["RightBracket"] = "]", ["Semicolon"] = ";", ["Quote"] = "'", ["Comma"] = ",", ["Period"] = ".", ["Slash"] = "/", ["Backslash"] = "\\", ["Backquote"] = "`",
        ["NumPlus"] = "Num +", ["NumMinus"] = "Num -", ["NumTimes"] = "Num *", ["NumSlash"] = "Num /", ["NumPeriod"] = "Num .",
        ["Esc"] = "Esc", ["Enter"] = "Enter", ["Tab"] = "Tab", ["Delete"] = "Delete", ["Backspace"] = "Backspace",
    };
    static readonly HashSet<string> Names = new(signs.Keys.Concat(Enumerable.Range('A', 26).Select(c => ((char)c).ToString())).Concat(Enumerable.Range(0, 10).SelectMany(i => new[] { i.ToString(), "Num" + i })).Concat(Enumerable.Range(1, 24).Select(i => "F" + i)));
    static string Last(string key) => key.Substring(key.LastIndexOf('+') + 1);
    /// How a key is shown: with spaces in the settings, without them on the screenshot.
    public static string Title(string key, bool wide = true)
    {
        if (key == "") return wide ? L.T("No key", "Без клавиши") : "";
        if (Mac) return L.Ltr(string.Concat(key.Split('+').Select(Sign)));
        return L.Ltr(string.Join(wide ? " + " : "+", key.Split('+').Select(Sign)));
    }
    static string Sign(string p) => Mac && p switch { "Ctrl" => "⌃", "Alt" => "⌥", "Shift" => "⇧", "Cmd" => "⌘", _ => null } is { } s ? s : signs.TryGetValue(p, out var t) ? t : p.StartsWith("Num") ? "Num " + p.Substring(3) : p;
    /// The key of a command as it is shown on the screenshot.
    public static string Short(string id) => Title(Of(id), false);

    /// Why a command cannot have this key, null if it can.
    static string Wrong(Command c, string key)
    {
        string last = Last(key); bool ctrl = false, alt = false, shift = false, cmd = false;
        foreach (var p in key.Split('+').Reverse().Skip(1)) if (p == "Ctrl") ctrl = true; else if (p == "Alt") alt = true; else if (p == "Shift") shift = true; else if (p == "Cmd" && Mac) cmd = true; else return "?";
        if (!Names.Contains(last) || key != Join(ctrl, alt, shift, last, cmd)) return "?";
        bool taken = last is "Esc" or "Enter" or "Tab" or "Delete" or "Backspace" || !ctrl && !alt && !cmd && last is "Left" or "Right" or "Up" or "Down" || !Mac && alt && !ctrl && last is "F4" or "Space" || key == Base("V") || !c.Global && last == "PrintScreen";
        if (taken) return L.T("{0} always does the same and cannot be changed.", "{0} всегда делает одно и то же, её нельзя занять.", Title(key));
        bool free = last is "PrintScreen" or "Pause" or "ScrollLock" || last[0] == 'F' && last.Length > 1;
        if (c.Global && !free && new[] { ctrl, alt, shift, cmd }.Count(x => x) < 2)
            return L.T("{0} is needed in other programs. Add two of these: {1}. Or take one of F1 to F12.", "{0} нужна другим программам. Добавьте две из этих клавиш: {1}. Или возьмите одну из F1–F12.", Title(key), L.Ltr(Mac ? "⌃ ⌥ ⇧ ⌘" : "Ctrl, Alt, Shift"));
        return null;
    }
    public static string Join(bool ctrl, bool alt, bool shift, string last, bool cmd = false) => (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + (cmd ? "Cmd+" : "") + last;
}
