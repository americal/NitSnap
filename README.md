<p align="center">
  <img src="assets/logo.png" width="112" alt="NitSnap logo">
</p>

<h1 align="center">NitSnap</h1>

<p align="center">
  <b>Screenshots that match your screen, even in HDR.</b><br>
  Select, mark up, press <kbd>Ctrl</kbd>+<kbd>C</kbd>. That's it.
</p>

<p align="center">
  <a href="https://github.com/americal/NitSnap/releases/latest"><img src="https://img.shields.io/github/v/release/americal/NitSnap?label=download&color=4C8DFF" alt="Download"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-4C8DFF" alt="Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2EB872" alt="MIT license"></a>
</p>

<p align="center">
  English · <a href="README.ru.md">Русский</a>
</p>

![A selected area with an arrow, a frame, a highlighted line and numbered steps](docs/en/hero.png)

NitSnap is a small, free screenshot tool for Windows. Press **Print Screen**, drag over the part you need, draw on it if you like, and copy it. It captures only the monitor your mouse is on, and it opens almost instantly.

**[⬇ Download NitSnapSetup.exe](https://github.com/americal/NitSnap/releases/latest/download/NitSnapSetup.exe)** (about 0.2 MB, no administrator rights needed)

## Why another screenshot tool?

With HDR turned on, many screenshot tools save some windows far too bright: whites swallow the details and colors turn neon. That happens because the picture on an HDR monitor is not made of ordinary 0–255 colors, and the usual way of copying the screen simply cuts off everything above the limit.

NitSnap reads the real HDR picture from Windows, asks Windows how bright "ordinary white" is on that monitor, and converts the colors back. What you paste looks like what you saw.

![Comparison: a blown-out HDR screenshot and the same picture in NitSnap](docs/en/hdr.png)

<sub>The left half is a simulation of the problem, made to show the difference.</sub>

*A nit is the unit of screen brightness. Hence the name.*

## Features

| | |
|---|---|
| ✏️ **Draw** | Pencil, line, arrow, rectangle, marker and text, 8 colors, adjustable thickness |
| 🔢 **Step numbers** | Click to place 1, 2, 3… Great for instructions |
| 🌫️ **Blur** | Hide an email, a card number or a face |
| 🧽 **Eraser** | Removes whole strokes and shapes, and each swipe can be undone |
| 📌 **Pin to screen** | Keep a screenshot above all other windows, move it and resize it with the wheel |
| 🔤 **Copy text from an image** | Text recognition built into Windows, works offline |
| 🎨 **Color picker** | A magnifier with the exact color code, copied with one click |
| 🕘 **History** | The last 20 screenshots, one click to copy again |
| 🖥️ **Several monitors** | HDR and ordinary monitors side by side, each with its own scaling |
| 🌍 **Two languages** | English and Russian |

### Blur what others should not see

![Blurred email and card fields](docs/en/blur.png)

> For passwords and other real secrets, cover the text with a thick line or crop it out. Blur is meant for everyday privacy, not for protection against someone determined.

### Pick a color

![A magnifier above a chart showing the color code](docs/en/picker.png)

### Erase only what you drew

![The eraser over a pencil line](docs/en/eraser.png)

### Copy text from a picture

![A window with recognized text](docs/en/text.png)

### Go back to a recent screenshot

![The window with recent screenshots](docs/en/history.png)

## Install

1. Download **[NitSnapSetup.exe](https://github.com/americal/NitSnap/releases/latest/download/NitSnapSetup.exe)**.
2. Run it and press **Install**. NitSnap appears next to the clock.
3. Press **Print Screen**.

**Windows shows a "Windows protected your PC" message?** The installer has no paid code-signing certificate, so Windows may not know it yet. You can compare the file's SHA-256 with the one on the [release page](https://github.com/americal/NitSnap/releases/latest), or build it yourself from the source. If you trust it, choose **More info → Run anyway**.

**Print Screen opens something else?** Another program is using the key. In Windows 11 look at *Settings → Accessibility → Keyboard → Use the Print screen key to open screen capture*. Or right-click the NitSnap icon and choose **Pause** or **Scroll Lock** instead.

**Requirements:** 64-bit Windows 10 (version 1903 or newer) or Windows 11. Nothing else to install.

**Silent install:** `NitSnapSetup.exe /silent`

**Uninstall:** *Settings → Apps → Installed apps → NitSnap*. Screenshots you saved to files stay where they are.

## Shortcuts

| Key | What it does |
|---|---|
| <kbd>Print Screen</kbd> | Take a screenshot of the monitor with the mouse |
| <kbd>Ctrl</kbd>+<kbd>A</kbd> | Select the whole monitor |
| <kbd>Ctrl</kbd>+<kbd>C</kbd> or <kbd>Enter</kbd> | Copy and close |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Save as PNG or JPEG |
| <kbd>Ctrl</kbd>+<kbd>P</kbd> | Pin to screen |
| <kbd>Ctrl</kbd>+<kbd>T</kbd> | Copy text from the selected area |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Undo / redo |
| <kbd>1</kbd> … <kbd>9</kbd>, <kbd>0</kbd> | Move, pencil, line, arrow, rectangle, marker, text, step number, blur, eraser |
| <kbd>I</kbd> | Color picker |
| <kbd>H</kbd> | History (before you select an area) |
| Mouse wheel | Line thickness |
| <kbd>Esc</kbd> | Close |

On a pinned screenshot: drag to move, wheel to resize, double-click or <kbd>Esc</kbd> to close, right-click for more.

## Privacy

NitSnap does not connect to the internet at all: no account, no uploads, no statistics. The last 20 screenshots are kept on your PC in `%LOCALAPPDATA%\NitSnap\history`. You can clear them in the history window, or turn the history off in the icon menu.

## Good to know

- Text recognition uses the languages installed in Windows. English and Russian are tried first. If neither is installed, NitSnap uses the languages of your Windows profile.
- A **rotated** monitor in HDR mode is not supported yet. NitSnap takes an ordinary screenshot there and tells you about it.
- Videos with copy protection stay black, as in any other screenshot tool.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) 9 or newer and the [.NET Framework 4.8 developer pack](https://dotnet.microsoft.com/download/dotnet-framework/net48).

```powershell
git clone https://github.com/americal/NitSnap.git
cd NitSnap
.\build.ps1
```

The program appears in `out`, the installer in `dist`.

| Folder | What is inside |
|---|---|
| `src` | The program: capture, editor, history, tray icon |
| `ocr` | A tiny helper that calls the text recognition in Windows |
| `setup` | The installer |
| `docs` | Pictures for this page, drawn by the program itself with `NitSnap.exe --docs <folder> en` |

`NitSnap.exe --selftest <folder>` briefly shows a color pattern on every monitor and checks that the screenshot has the same colors.

Found a bug or have an idea? [Open an issue](https://github.com/americal/NitSnap/issues).

## License

[MIT](LICENSE). Use it, change it, share it.
