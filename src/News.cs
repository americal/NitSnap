using System;
using System.Linq;

namespace NitSnap;

/// What changed for the user, shown once after an update. Shared by all versions of the program.
static class News
{
    static readonly (string Version, Func<string>[] Lines)[] all =
    {
        ("1.5.1", new Func<string>[]
        {
            () => L.T("Choose your own keys for everything", "Свои сочетания клавиш для любого действия")
#if NET
                + " (" + L.T("Keyboard shortcuts", "Сочетания клавиш") + ")",
#else
                + " (" + L.T("Settings", "Настройки") + ")",
#endif
        }),
        ("1.5.0", new Func<string>[]
        {
            () => L.T("One click takes a whole window", "Снимок окна одним щелчком"),
            () => L.T("Key R repeats the area of the last screenshot", "Клавиша R повторяет область прошлого снимка"),
            () => L.T("Spotlight, key S: everything around the main thing is dark", "Прожектор, клавиша S: всё вокруг главного затемняется"),
            () => L.T("QR codes are read right from the screen", "QR-коды читаются прямо с экрана"),
            () => L.T("The color of NitSnap is up to you: seven ready ones or your own", "Цвет NitSnap на ваш выбор: семь готовых или свой"),
        }),
        ("1.4.1", new Func<string>[]
        {
            () => L.T("Emoji for your screenshots, key E", "Эмодзи для снимков, клавиша E"),
            () => L.T("Blur hides very large letters too", "Размытие скрывает и очень крупные буквы"),
            () => L.T("The toolbar fits on small screens", "Панель инструментов помещается на маленьких экранах"),
#if NET
            () => L.T("Large screenshots are copied faster and take less memory", "Большие снимки копируются быстрее и занимают меньше памяти"),
#endif
        }),
        ("1.4.0", new Func<string>[]
        {
#if NET
            () => L.T("Language", "Язык") + $": Deutsch, Español, Français, 日本語, 한국어… ({L.All.Length})",
            () => L.T("NitSnap tells you when a newer version is out", "NitSnap сообщит, когда выйдет новая версия"),
            () => L.T("Show the mouse cursor in screenshots", "Показывать курсор мыши на снимках"),
#else
            () => L.T("Interface in 32 languages, the installer asks which one you want", "Интерфейс на 32 языках, установщик спросит, какой нужен"),
            () => L.T("NitSnap updates itself and shows what is new. You can turn this off in the settings.", "NitSnap сам обновляется и показывает, что нового. Это можно отключить в настройках."),
            () => L.T("Show the mouse cursor in screenshots", "Показывать курсор мыши на снимках") + " (" + L.T("Settings", "Настройки") + ")",
#endif
            () => L.T("Ellipse, triangle, star and other shapes next to the rectangle", "Эллипс, треугольник, звезда и другие фигуры рядом с прямоугольником"),
        }),
    };
    /// Everything newer than the version that was here before; an empty text means it is not known.
    public static string[] Since(string version)
    {
        bool test = version?.Contains("-") == true; var old = Version.TryParse(test ? version.Split('-')[0] : version, out var v) ? v : new Version(1, 3, 0); // after a test version everything of that number is new
        return all.Where(x => new Version(x.Version) is var n && (n > old || test && n == old)).SelectMany(x => x.Lines).Select(f => f()).ToArray();
    }
}
