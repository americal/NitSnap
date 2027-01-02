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
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPLv3-2EB872" alt="GNU GPL version 3"></a>
</p>

<p align="center">
  English · <a href="README.ru.md">Русский</a> · <a href="https://americal.github.io/NitSnap/">Website</a>
</p>

![A selected area with an arrow, a frame, a highlighted line, numbered steps and a blurred card number](docs/en/hero.png)

NitSnap is a small, free screenshot tool for Windows, macOS and Linux. Press **Print Screen**, drag over the part you need or click a window, draw on it if you like, and copy it. It captures only the monitor your mouse is on, and it opens almost instantly. A separate key copies the whole monitor, another one copies all monitors at once.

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
| ✏️ **Draw** | Pencil, line, arrow, rectangle, ellipse, triangle, diamond, star, marker and text, 8 colors, one thickness for all tools. NitSnap remembers what you chose last |
| 🪟 **A window with one click** | Windows light up under the mouse, a click takes the whole window. Not available on Wayland |
| 🔁 **The same area again** | Press <kbd>R</kbd>, or the screenshot key a second time. Handy for a series of screenshots |
| 🔦 **Spotlight** | Everything around the main thing gets dark |
| ✋ **Change what you drew** | Click an arrow, a frame, text, a number or a blurred area, then move it, resize it or give it another color |
| 🔢 **Step numbers** | Click to place 1, 2, 3… Great for instructions |
| 😀 **Emoji** | 30 of them in color, as big or small as you like |
| 🌫️ **Blur** | Hide an email, a card number or a face. The larger the area, the stronger the blur, so big letters are hidden too |
| 🧽 **Eraser** | Removes whole strokes and shapes, and each swipe can be undone |
| 📌 **Pin to screen** | Keep a screenshot above all other windows, move it and resize it with the mouse. A double click brings back the original size |
| 💾 **Saved by itself** | Every finished screenshot goes to `Pictures/NitSnap`, into a folder for each day. The folder and the format are up to you, and it can be turned off |
| 🗂️ **File formats** | PNG, JPEG and WebP, on Windows also BMP and TIFF |
| 🔤 **Copy text from an image** | Works offline. On Windows: English, Russian and Hebrew built in, 12 more languages in the settings |
| 🔳 **QR codes** | Read right from the screen, offline, with the same button as text. A link opens only when you click it |
| 🎨 **Color picker** | A magnifier with the exact color code, copied with one click |
| 🕘 **History** | The last 20 screenshots, one click to copy again |
| 🖥️ **Several monitors** | Captures the one with the mouse, or all of them in one picture. On Windows, HDR and ordinary monitors work side by side |
| 🖱️ **Mouse cursor** | Show it in the screenshot if you need it. Off until you turn it on. Not available on Wayland |
| ⚡ **Smooth** | Made for fast monitors, and a light mode for slow computers |
| 🌗 **Dark and light** | Follows the theme of the system, or choose one yourself |
| 🎨 **Your color** | Blue, green, red, purple, pink, orange or gray for buttons and frames, or any color of your own |
| 🔄 **Stays up to date** | On Windows NitSnap updates itself and shows a short list of changes, or you press **Update** in the settings. On macOS and Linux it tells you about a new version. One note for each version, and it can be turned off |
| ⌨️ **Your own keys** | Every key can be changed: those for screenshots and those for all tools and actions. Each one goes back to its default with one click |
| 🌍 **32 languages** | The interface speaks English, Arabic, Bengali, Chinese (simplified and traditional), Czech, Danish, Dutch, Finnish, French, German, Greek, Hebrew, Hindi, Hungarian, Indonesian, Italian, Japanese, Korean, Malay, Norwegian, Persian, Polish, Portuguese, Romanian, Russian, Spanish, Swedish, Thai, Turkish, Ukrainian and Vietnamese |

### Take a whole window with one click

![A window lights up under the mouse, everything around it is dark](docs/en/window.png)

### Put a spotlight on the main thing

![One bright place on a dark screenshot, with an arrow to it](docs/en/spotlight.png)

### Mark it with the shape you need

![An ellipse, a star, a triangle and other shapes on a chart, and the row of shapes next to the colors](docs/en/shapes.png)

### Say it with an emoji

![A fire, a rocket, a raised thumb and other emoji on a chart, and the emoji to choose from under the toolbar](docs/en/emoji.png)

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

### Choose your own keys

![The window with the keys of all tools and actions, changed ones have a button that brings back the default](docs/en/keys.png)

## Install on Windows

1. Download **[NitSnapSetup.exe](https://github.com/americal/NitSnap/releases/latest/download/NitSnapSetup.exe)**.
2. Run it, choose the language and press **Install**. NitSnap appears next to the clock.
3. Press **Print Screen**.

**Windows shows a "Windows protected your PC" message?** The installer has no paid code-signing certificate, so Windows may not know it yet. You can compare the file's SHA-256 with the one on the [release page](https://github.com/americal/NitSnap/releases/latest), or build it yourself from the source. If you trust it, choose **More info → Run anyway**.

**Print Screen opens something else?** Another program is using the key. In Windows 11 look at *Settings → Accessibility → Keyboard → Use the Print screen key to open screen capture*. Or right-click the NitSnap icon, open **Settings**, click the key for an area and press the one you want instead.

**Requirements:** 64-bit Windows 10 (version 1903 or newer) or Windows 11. Nothing else to install.

**More languages for text from images:** right-click the icon → **Settings** → *Copy text from an image*. English, Russian and Hebrew are built in. Ukrainian, Spanish, Portuguese, French, German, Italian, Polish, Turkish, Arabic, Chinese, Japanese and Korean are downloaded with one click (1 to 5 MB each). Up to three languages work at the same time: more would make recognition slower and less exact.

**Drawing feels slow?** Turn on **Light mode** in the settings. NitSnap also offers it by itself when it notices that drawing cannot keep up.

**Updates:** NitSnap looks for a new version once a day and installs it by itself, but only while none of its windows is open and no program fills the whole screen. In the settings you can choose that it only tells you about a new version, or not even that. The **Update** button there always works, and next to it you see the installed and the newest version.

**Silent install:** `NitSnapSetup.exe /silent`

**Uninstall:** *Settings → Apps → Installed apps → NitSnap*. Screenshots you saved to files stay where they are.

## Install on macOS

For macOS 13 or newer.

1. On the [release page](https://github.com/americal/NitSnap/releases/latest) download the `.dmg`: **apple-silicon** for M1 and newer, **intel** for older Macs.
2. Open it and drag NitSnap to **Applications**, then start it.
3. macOS says it cannot check the program, because NitSnap has no paid Apple certificate. If you trust it, open *System Settings → Privacy & Security*, scroll down and press **Open Anyway**.
4. Allow screenshots: *System Settings → Privacy & Security → Screen & System Audio Recording → NitSnap*. Then start NitSnap again.
5. Press <kbd>⇧</kbd><kbd>⌘</kbd><kbd>2</kbd>. To choose another key, click the NitSnap icon in the menu bar and open **Keyboard shortcuts**.

After an update macOS may ask for the permission again.

**Uninstall:** quit NitSnap from its menu and move it from Applications to the Trash.

## Install on Linux

**Ubuntu, Debian, Mint:** download the `.deb` from the [release page](https://github.com/americal/NitSnap/releases/latest) (**amd64** for ordinary computers) and install it:

```bash
sudo apt install ./nitsnap_*_amd64.deb
```

**Other distributions:** download the `.tar.xz`, unpack it and run `./install.sh`. It needs no root. `./install.sh --remove` removes NitSnap.

**Print Screen does nothing?** Many desktops keep this key for themselves, and with Wayland a program cannot take a key at all. Assign it once: *Settings → Keyboard → Custom Shortcuts*, command `nitsnap --capture`, key Print Screen. The commands `nitsnap --screen` and `nitsnap --all` copy the whole monitor and all monitors. Or choose a free key for NitSnap: icon menu → **Keyboard shortcuts**, or the command `nitsnap --keys`. With Wayland the desktop may also ask you to allow the first screenshot.

**Copy text from an image** uses [Tesseract](https://github.com/tesseract-ocr/tesseract). The `.deb` suggests it, and each language is a package, for example `sudo apt install tesseract-ocr tesseract-ocr-rus tesseract-ocr-heb`. Choose up to three languages in the icon menu.

**Emoji are black and white?** They need a color font: `sudo apt install fonts-noto-color-emoji`. The `.deb` suggests it too.

**GNOME shows no icon?** GNOME needs the *AppIndicator* extension for tray icons. Without it, everything still works through the key and the applications menu.

## Shortcuts

These are the defaults. On a Mac use <kbd>⌘</kbd> instead of <kbd>Ctrl</kbd>.

| Key | What it does |
|---|---|
| <kbd>Print Screen</kbd> (Mac: <kbd>⇧</kbd><kbd>⌘</kbd><kbd>2</kbd>) | Take a screenshot of the monitor with the mouse |
| <kbd>Ctrl</kbd>+<kbd>Print Screen</kbd> (Mac: <kbd>⌥</kbd><kbd>⇧</kbd><kbd>⌘</kbd><kbd>2</kbd>) | Copy the whole monitor at once |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Print Screen</kbd> (Mac: <kbd>⌃</kbd><kbd>⇧</kbd><kbd>⌘</kbd><kbd>2</kbd>) | Copy all monitors in one picture |
| <kbd>Ctrl</kbd>+<kbd>A</kbd> | Select the whole monitor |
| <kbd>Ctrl</kbd>+<kbd>C</kbd> or <kbd>Enter</kbd> | Copy and close |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Save to a file, the format is chosen there |
| <kbd>Ctrl</kbd>+<kbd>P</kbd> | Pin to screen |
| <kbd>Ctrl</kbd>+<kbd>T</kbd> | Copy text or a QR code from the selected area |
| <kbd>R</kbd>, or the screenshot key again | The area of the last screenshot |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Undo / redo |
| <kbd>1</kbd> … <kbd>9</kbd>, <kbd>0</kbd> | Pointer, pencil, line, arrow, rectangle (press <kbd>5</kbd> again for the next shape), marker, text, step number, blur, eraser |
| <kbd>E</kbd> | Emoji |
| <kbd>S</kbd> | Spotlight, press it again for the other shape |
| <kbd>I</kbd> | Color picker |
| <kbd>H</kbd> | History (before you select an area) |
| Mouse wheel | Line thickness |
| <kbd>Esc</kbd> | Close |

**Your own keys:** on Windows open **Settings**. The three keys for screenshots are at the top, all others are behind **Keys in the screenshot window**. On macOS and Linux everything is in the icon menu under **Keyboard shortcuts**. Click a key and press the new one.

- If another action already has it, the two change places, and NitSnap tells you.
- The button with the arrow next to a changed key brings back its default, **Reset all** does it for all keys in that window.
- While it waits for a key, <kbd>Delete</kbd> leaves the action without one and <kbd>Esc</kbd> cancels.
- <kbd>Esc</kbd>, <kbd>Enter</kbd>, <kbd>Delete</kbd> and the arrow keys always do the same.
- With Wayland the keys for screenshots are set in the system settings, see [above](#install-on-linux).

**To change something you have drawn,** press <kbd>1</kbd> or click the right mouse button, then click the object. Drag it to move it, pull its points to resize it (<kbd>Shift</kbd> keeps the shape), choose another color or thickness. The arrow keys move it exactly, <kbd>Delete</kbd> removes it.

**On a pinned screenshot,** drag the middle to move it, an edge or a corner to resize it, or use the wheel. A double click brings back the original size, the cross or <kbd>Esc</kbd> closes it, and a right click offers more.

## Privacy

No account, no uploads, no statistics. NitSnap goes to the internet in two cases only, and both times to GitHub:

- **Updates.** Once a day it asks this page for the number of the newest version. On Windows it then downloads the installer and checks that its SHA-256 is the one published with the release. Like any website, GitHub sees your internet address, and nothing else about you or your screenshots is sent. You can turn the daily check off. After that, NitSnap asks only when you open the settings on Windows or look for updates yourself.
- **Text recognition languages on Windows.** When you press **Download** next to a language in the settings, it gets that file from the [Tesseract project](https://github.com/tesseract-ocr/tessdata_fast) and checks it before use.

Text is always recognized on your computer. The last 20 screenshots are kept on your computer: in `%LOCALAPPDATA%\NitSnap\history` on Windows, `~/Library/Application Support/NitSnap/history` on macOS, `~/.local/share/NitSnap/history` on Linux. You can clear them in the history window, or turn the history off (on Windows in the settings, on macOS and Linux in the icon menu).

Every screenshot that you copy or pin is also saved to `Pictures/NitSnap`, and **these files stay until you delete them yourself**. If a cloud service synchronizes your pictures folder, they get there too. You can choose another folder or turn this off in the same place.

## Good to know

- The exact HDR colors are a feature of the Windows version. On macOS and Linux, NitSnap takes the picture the system gives it.
- The macOS and Linux version is new. It is tested automatically on GitHub's machines, not yet on many real computers. If something is wrong, please [open an issue](https://github.com/americal/NitSnap/issues).
- Codes on very busy pictures or strongly slanted ones may not be read. Select the code with a little space around it.
- Text recognition uses [Tesseract](https://github.com/tesseract-ocr/tesseract) on Windows and Linux, and the engine of the system on macOS.
- A **rotated** monitor in HDR mode is not supported yet. NitSnap takes an ordinary screenshot there and tells you about it.
- Videos with copy protection stay black, as in any other screenshot tool.

- Most translations of the interface were not yet checked by native speakers. If a text sounds odd, please [tell us](https://github.com/americal/NitSnap/issues). Each language is one small text file in `lang`.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) 9 or newer, the [.NET Framework 4.8 developer pack](https://dotnet.microsoft.com/download/dotnet-framework/net48), and to build Tesseract: Git, CMake and Visual Studio with C++. The first build downloads the sources of Tesseract and takes several minutes.

```powershell
git clone https://github.com/americal/NitSnap.git
cd NitSnap
.\build.ps1
```

The program appears in `out`, the installer in `dist`.

The macOS and Linux version needs only the .NET SDK 10 (and Xcode tools on a Mac): `bash desktop/package-mac.sh arm64` or `bash desktop/package-linux.sh x64`.

| Folder | What is inside |
|---|---|
| `src` | The Windows program: capture, editor, history, tray icon |
| `desktop` | The macOS and Linux program, its packages and tests |
| `lang` | Translations of the interface, used by all versions |
| `ocr` | Builds Tesseract for Windows from its source code and gets the built-in languages |
| `setup`, `uninstall` | The Windows installer and the program that removes NitSnap |
| `docs` | The [website](https://americal.github.io/NitSnap/) and the pictures for it and for this page, drawn by the program itself with `NitSnap.exe --docs <folder> en` |

These commands are only in the version with the tests: `.\build.ps1 -Tests` puts it into `test`. `NitSnap.exe --selftest <folder>` briefly shows a color pattern on every monitor and checks that the screenshot has the same colors. `NitSnap.exe --bench <folder>` measures how fast the editor draws.

Found a bug or have an idea? [Open an issue](https://github.com/americal/NitSnap/issues).

## Author and license

NitSnap, © 2026-2027 **Michael Shapar**.

NitSnap is free software: you can use it, change it and share it under the terms of [version 3 of the GNU General Public License](LICENSE). If you share a changed version, share its source code under the same license. The program comes without any warranty. Versions up to 1.2.0 were released under the MIT license.

The packages also contain other free software: Tesseract (Apache License 2.0), Leptonica, libpng and zlib on Windows, and .NET, Avalonia and Skia on macOS and Linux. Their licenses are in `Licenses.txt` next to the program.
