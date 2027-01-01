#!/usr/bin/env bash
# Builds NitSnap.app and a disk image into dist/. Runs on a Mac with Xcode tools and the .NET SDK 10.
#   bash desktop/package-mac.sh arm64|x64
set -euo pipefail
cd "$(dirname "$0")"
arch="${1:-arm64}"
case "$arch" in arm64) swift=arm64; name=apple-silicon ;; x64) swift=x86_64; name=intel ;; *) echo "arm64 or x64" >&2; exit 2 ;; esac
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' NitSnap.Desktop.csproj)
out=../dist; work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
app="$out/$arch/NitSnap.app"
rm -rf "$out/$arch"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

dotnet publish NitSnap.Desktop.csproj -c Release -r "osx-$arch" --self-contained -p:PublishSingleFile=true -o "$work/app" --nologo -v q
cp "$work/app/NitSnap" "$work"/app/*.dylib "$app/Contents/MacOS/"
cp ../LICENSE "$app/Contents/Resources/GPL-3.0.txt"; bash licenses.sh "osx-$arch" macos "$app/Contents/Resources/Licenses.txt"
swiftc -O -target "$swift-apple-macos13.0" ocr.swift -o "$app/Contents/MacOS/nitsnap-ocr"

mkdir "$work/icon.iconset"
for s in 16 32 128 256; do
  sips -z $s $s ../assets/logo.png --out "$work/icon.iconset/icon_${s}x${s}.png" >/dev/null
  [ $s -lt 256 ] && sips -z $((s*2)) $((s*2)) ../assets/logo.png --out "$work/icon.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$work/icon.iconset" -o "$app/Contents/Resources/NitSnap.icns"

cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>io.github.americal.nitsnap</string>
  <key>CFBundleName</key><string>NitSnap</string>
  <key>CFBundleDisplayName</key><string>NitSnap</string>
  <key>CFBundleExecutable</key><string>NitSnap</string>
  <key>CFBundleIconFile</key><string>NitSnap</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>NSHumanReadableCopyright</key><string>© 2026-2027 Michael Shapar. GNU GPL version 3</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSScreenCaptureUsageDescription</key><string>NitSnap takes screenshots when you press its key.</string>
</dict></plist>
EOF
chmod 755 "$app/Contents/MacOS/NitSnap"
codesign --force --deep --sign - "$app"   # no paid certificate: macOS asks the user to allow the first start
codesign --verify --deep --strict "$app"
# LSMinimumSystemVersion promises macOS 13: no part may ask for a newer one.
for f in "$app"/Contents/MacOS/*; do min=$(vtool -show-build "$f" | awk '/minos|version/{print $2; exit}'); echo "$(basename "$f") needs macOS $min"; [ "${min%%.*}" -le 13 ] || { echo "too new" >&2; exit 1; }; done

mkdir "$work/dmg"; cp -R "$app" "$work/dmg/"; ln -s /Applications "$work/dmg/Applications"
# The system sometimes still holds the new files ("Resource busy"), so try a few times.
for try in 1 2 3 4 5; do
  hdiutil create -volname NitSnap -srcfolder "$work/dmg" -ov -format ULMO "$out/NitSnap-$version-mac-$name.dmg" && break
  [ "$try" = 5 ] && exit 1
  sleep $((try * 5))
done
ls -l "$out"
