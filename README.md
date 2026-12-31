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
  <img src="https://img.shields.io/badge/Windows%20%7C%20macOS%20%7C%20Linux-4C8DFF" alt="Windows, macOS and Linux">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2EB872" alt="MIT license"></a>
</p>

<p align="center">
  English · <a href="README.ru.md">Русский</a>
</p>

![A selected area with an arrow, a frame, a highlighted line and numbered steps](docs/en/hero.png)

NitSnap is a small, free screenshot tool for Windows, macOS and Linux. Press **Print Screen**, drag over the part you need, draw on it if you like, and copy it. It captures only the monitor your mouse is on, and it opens almost instantly.

**[⬇ Download for Windows](https://github.com/americal/NitSnap/releases/latest/download/NitSnapSetup.exe)** (about 6 MB, no administrator rights needed) · **[macOS and Linux](https://github.com/americal/NitSnap/releases/latest)** ([how to install](#install-on-macos))

## Why another screenshot tool?

With HDR turned on, many screenshot tools save some windows far too bright: whites swallow the details and colors turn neon. That happens because the picture on an HDR monitor is not made of ordinary 0–255 colors, and the usual way of copying the screen simply cuts off everything above the limit.

On Windows, NitSnap reads the real HDR picture, asks the system how bright "ordinary white" is on that monitor, and converts the colors back. What you paste looks like what you saw.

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
| 🔤 **Copy text from an image** | Works offline. On Windows: English, Russian and Hebrew built in, 12 more languages in the settings |
| 🎨 **Color picker** | A magnifier with the exact color code, copied with one click |
| 🕘 **History** | The last 20 screenshots, one click to copy again |
| 🖥️ **Several monitors** | Captures the one with the mouse. On Windows, HDR and ordinary monitors work side by side |
| ⚡ **Smooth** | Made for fast monitors, and a light mode for slow computers |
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

## Install on Windows

1. Download **[NitSnapSetup.exe](https://github.com/americal/NitSnap/releases/latest/download/NitSnapSetup.exe)**.
2. Run it and press **Install**. NitSnap appears next to the clock.
3. Press **Print Screen**.

**Windows shows a "Windows protected your PC" message?** The installer has no paid code-signing certificate, so Windows may not know it yet. You can compare the file's SHA-256 with the one on the [release page](https://github.com/americal/NitSnap/releases/latest), or build it yourself from the source. If you trust it, choose **More info → Run anyway**.

**Print Screen opens something else?** Another program is using the key. In Windows 11 look at *Settings → Accessibility → Keyboard → Use the Print screen key to open screen capture*. Or right-click the NitSnap icon, open **Settings** and choose **Pause** or **Scroll Lock** instead.

**Requirements:** 64-bit Windows 10 (version 1903 or newer) or Windows 11. Nothing else to install.

**More languages for text from images:** right-click the icon → **Settings** → *Copy text from an image*. English, Russian and Hebrew are built in. Ukrainian, Spanish, Portuguese, French, German, Italian, Polish, Turkish, Arabic, Chinese, Japanese and Korean are downloaded with one click (1 to 5 MB each). Up to three languages work at the same time: more would make recognition slower and less exact.

**Drawing feels slow?** Turn on **Light mode** in the settings. NitSnap also offers it by itself when it notices that drawing cannot keep up.

**Silent install:** `NitSnapSetup.exe /silent`

**Uninstall:** *Settings → Apps → Installed apps → NitSnap*. Screenshots you saved to files stay where they are.

## Install on macOS

For macOS 13 or newer.

1. On the [release page](https://github.com/americal/NitSnap/releases/latest) download the `.dmg`: **apple-silicon** for M1 and newer, **intel** for older Macs.
2. Open it and drag NitSnap to **Applications**, then start it.
3. macOS says it cannot check the program, because NitSnap has no paid Apple certificate. If you trust it, open *System Settings → Privacy & Security*, scroll down and press **Open Anyway**.
4. Allow screenshots: *System Settings → Privacy & Security → Screen & System Audio Recording → NitSnap*. Then start NitSnap again.
5. Press <kbd>⇧</kbd><kbd>⌘</kbd><kbd>2</kbd>. Another key can be chosen in the menu of the icon in the menu bar.

After an update macOS may ask for the permission again.

**Uninstall:** quit NitSnap from its menu and move it from Applications to the Trash.

## Install on Linux

**Ubuntu, Debian, Mint:** download the `.deb` from the [release page](https://github.com/americal/NitSnap/releases/latest) (**amd64** for ordinary computers) and install it:

```bash
sudo apt install ./nitsnap_*_amd64.deb
```

**Other distributions:** download the `.tar.gz`, unpack it and run `./install.sh`. It needs no root. `./install.sh --remove` removes NitSnap.

**Print Screen does nothing?** Many desktops keep this key for themselves, and with Wayland a program cannot take a key at all. Assign it once: *Settings → Keyboard → Custom Shortcuts*, command `nitsnap --capture`, key Print Screen. With Wayland the desktop may also ask you to allow the first screenshot.

**Copy text from an image** uses [Tesseract](https://github.com/tesseract-ocr/tesseract). The `.deb` suggests it, and each language is a package, for example `sudo apt install tesseract-ocr tesseract-ocr-rus tesseract-ocr-heb`. Choose up to three languages in the icon menu.

**GNOME shows no icon?** GNOME needs the *AppIndicator* extension for tray icons. Without it, everything still works through the key and the applications menu.

## Shortcuts

On a Mac use <kbd>⌘</kbd> instead of <kbd>Ctrl</kbd>.

| Key | What it does |
|---|---|
| <kbd>Print Screen</kbd> (Mac: <kbd>⇧</kbd><kbd>⌘</kbd><kbd>2</kbd>) | Take a screenshot of the monitor with the mouse |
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

No account, no uploads, no statistics. NitSnap goes to the internet in one case only: on Windows, when you press **Download** next to a language in the settings, it gets that file from the [Tesseract project](https://github.com/tesseract-ocr/tessdata_fast) on GitHub and checks it before use. Text is always recognized on your computer. The last 20 screenshots are kept on your computer: in `%LOCALAPPDATA%\NitSnap\history` on Windows, `~/Library/Application Support/NitSnap/history` on macOS, `~/.local/share/NitSnap/history` on Linux. You can clear them in the history window, or turn the history off (on Windows in the settings, on macOS and Linux in the icon menu).

## Good to know

- The exact HDR colors are a feature of the Windows version. On macOS and Linux, NitSnap takes the picture the system gives it.
- The macOS and Linux version is new. It is tested automatically on GitHub's machines, not yet on many real computers. If something is wrong, please [open an issue](https://github.com/americal/NitSnap/issues).
- Text recognition uses [Tesseract](https://github.com/tesseract-ocr/tesseract) on Windows and Linux, and the engine of the system on macOS.
- A **rotated** monitor in HDR mode is not supported yet. NitSnap takes an ordinary screenshot there and tells you about it.
- Videos with copy protection stay black, as in any other screenshot tool.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) 9 or newer, the [.NET Framework 4.8 developer pack](https://dotnet.microsoft.com/download/dotnet-framework/net48), and to build Tesseract: Git, CMake and Visual Studio with C++. The first build downloads the sources of Tesseract and takes several minutes.

```powershell
git clone https://github.com/americal/NitSnap.git
cd NitSnap
.\build.ps1
```

The program appears in `out`, the installer in `dist`.

The macOS and Linux version needs only the .NET SDK 9 (and Xcode tools on a Mac): `bash desktop/package-mac.sh arm64` or `bash desktop/package-linux.sh x64`.

| Folder | What is inside |
|---|---|
| `src` | The Windows program: capture, editor, history, tray icon |
| `desktop` | The macOS and Linux program, its packages and tests |
| `ocr` | Builds Tesseract for Windows from its source code and gets the built-in languages |
| `setup` | The Windows installer |
| `docs` | Pictures for this page, drawn by the program itself with `NitSnap.exe --docs <folder> en` |

`NitSnap.exe --selftest <folder>` briefly shows a color pattern on every monitor and checks that the screenshot has the same colors. `NitSnap.exe --bench <folder>` measures how fast the editor draws.

Found a bug or have an idea? [Open an issue](https://github.com/americal/NitSnap/issues).

## Author and license

Made by **Michael Shapar**. [MIT license](LICENSE): use it, change it, share it. The Windows installer also contains Tesseract (Apache License 2.0) and the libraries Leptonica, libpng and zlib. Their licenses are in `Licenses.txt` next to the program.
