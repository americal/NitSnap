#!/usr/bin/env bash
# Builds the Linux packages into dist/. Needs the .NET SDK 10 and dpkg-deb.
#   bash desktop/package-linux.sh x64|arm64
set -euo pipefail
cd "$(dirname "$0")"
arch="${1:-x64}"
case "$arch" in x64) deb=amd64 ;; arm64) deb=arm64 ;; *) echo "x64 or arm64" >&2; exit 2 ;; esac
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' NitSnap.Desktop.csproj)
out=../dist; work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
mkdir -p "$out"

dotnet publish NitSnap.Desktop.csproj -c Release -r "linux-$arch" --self-contained -p:PublishSingleFile=true -o "$work/app" --nologo -v q
chmod 755 "$work/app/NitSnap"
cp ../LICENSE "$work/app/GPL-3.0.txt"; bash licenses.sh "linux-$arch" linux "$work/app/Licenses.txt"

cat > "$work/nitsnap.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=NitSnap
Comment=Take, mark up and copy screenshots
Comment[ru]=Снимки экрана с пометками
Exec=nitsnap --capture
Icon=nitsnap
Terminal=false
Categories=Utility;Graphics;
Keywords=screenshot;screen;capture;скриншот;снимок;
StartupWMClass=nitsnap
Actions=history;quit;

[Desktop Action history]
Name=Recent screenshots
Name[ru]=Последние снимки
Exec=nitsnap --history

[Desktop Action quit]
Name=Quit
Name[ru]=Выйти
Exec=nitsnap --quit
EOF

# --- Debian, Ubuntu, Mint ---
root="$work/deb"
mkdir -p "$root/DEBIAN" "$root/opt/nitsnap" "$root/usr/bin" "$root/usr/share/applications" "$root/usr/share/icons/hicolor/256x256/apps" "$root/usr/share/doc/nitsnap"
cp -r "$work/app/." "$root/opt/nitsnap/"
ln -s /opt/nitsnap/NitSnap "$root/usr/bin/nitsnap"
cp "$work/nitsnap.desktop" "$root/usr/share/applications/"
cp ../assets/logo.png "$root/usr/share/icons/hicolor/256x256/apps/nitsnap.png"
{ printf 'NitSnap, https://github.com/americal/NitSnap\nCopyright 2026-2027 Michael Shapar\nLicense: GPL-3.0-only, the full text is below. The licenses of the included libraries are in /opt/nitsnap/Licenses.txt\n\n'; cat ../LICENSE; } > "$root/usr/share/doc/nitsnap/copyright"
cat > "$root/DEBIAN/control" <<EOF
Package: nitsnap
Version: $version
Architecture: $deb
Maintainer: Michael Shapar <46448642+americal@users.noreply.github.com>
Section: utils
Priority: optional
Installed-Size: $(du -sk "$root/opt" | cut -f1)
Depends: libc6, libgcc-s1, libstdc++6, libx11-6, libice6, libsm6, libxrandr2, libxi6, libxcursor1, libxext6, libfontconfig1
Recommends: tesseract-ocr, xdg-desktop-portal, fonts-noto-color-emoji
Suggests: tesseract-ocr-rus
Homepage: https://github.com/americal/NitSnap
Description: Screenshots with drawing, blur, pinning and history
 Select a part of the screen, mark it up and copy it.
EOF
chmod -R u=rwX,go=rX "$root"; chmod 755 "$root/opt/nitsnap/NitSnap"
dpkg-deb --root-owner-group --build "$root" "$out/nitsnap_${version}_${deb}.deb"

# --- Every other distribution ---
tar="$work/NitSnap-$version-linux-$arch"
mkdir -p "$tar"; cp -r "$work/app" "$tar/app"; cp "$work/nitsnap.desktop" ../assets/logo.png ../LICENSE "$tar/"
cat > "$tar/install.sh" <<'EOF'
#!/usr/bin/env bash
# Installs NitSnap for the current user, without root. "install.sh --remove" removes it.
set -euo pipefail
cd "$(dirname "$0")"
data="${XDG_DATA_HOME:-$HOME/.local/share}"; bin="$HOME/.local/bin"; app="$HOME/.local/lib/nitsnap"
[ -x "$app/NitSnap" ] && "$app/NitSnap" --quit || true
rm -rf "$app"; rm -f "$bin/nitsnap" "$data/applications/nitsnap.desktop" "$data/icons/hicolor/256x256/apps/nitsnap.png"
if [ "${1:-}" = "--remove" ]; then rm -f "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/nitsnap.desktop"; echo "NitSnap is removed. Your settings and history are in $data/NitSnap"; exit 0; fi
mkdir -p "$app" "$bin" "$data/applications" "$data/icons/hicolor/256x256/apps"
cp -r app/. "$app/"; chmod 755 "$app/NitSnap"; ln -s "$app/NitSnap" "$bin/nitsnap"
cp logo.png "$data/icons/hicolor/256x256/apps/nitsnap.png"
sed "s|Exec=nitsnap|Exec=\"$app/NitSnap\"|" nitsnap.desktop > "$data/applications/nitsnap.desktop"
echo "NitSnap is installed. Find it in the applications menu, or run: $app/NitSnap"
EOF
chmod 755 "$tar/install.sh"
XZ_OPT=-9 tar -C "$work" --owner=0 --group=0 -cJf "$out/NitSnap-$version-linux-$arch.tar.xz" "$(basename "$tar")"
ls -l "$out"
