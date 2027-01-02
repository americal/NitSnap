#!/usr/bin/env bash
# Starts NitSnap.app and uses it like a person would: real keys and mouse.
#   bash desktop/test-mac.sh arm64|x64
set -uo pipefail
cd "$(dirname "$0")/.."
res="$PWD/results"; mkdir -p "$res"; bad=0
app="$PWD/dist/${1:-arm64}/NitSnap.app"; exe="$app/Contents/MacOS/NitSnap"; data="$HOME/Library/Application Support/NitSnap"
check() { if [ "$2" = "$3" ]; then echo "ok   $1: $2"; else echo "FAIL $1: $2 (expected $3)"; bad=1; fi; }
limit() { perl -e 'alarm shift; exec @ARGV' "$@"; }

echo "== editor"; limit 400 "$exe" --uitest "$res/ui" || bad=1
echo "== screenshot"; limit 60 "$exe" --shot "$res/shot.png" || bad=1

echo "== real keys and mouse"
swiftc desktop/test-input.swift -o /tmp/input || bad=1
/tmp/input click 300 500; sleep 1; /tmp/input cursor; limit 60 "$exe" --shot "$res/no-cursor.png" >/dev/null; limit 60 "$exe" --shot "$res/cursor.png" cursor || bad=1
bounds="0,0,$(sips -g pixelWidth -g pixelHeight "$res/no-cursor.png" | awk '/pixel/{print $2}' | paste -sd, -)"; screencapture -x -R "$bounds" /tmp/r.png; screencapture -x -C -R "$bounds" /tmp/rc.png; screencapture -x /tmp/f.png; screencapture -x -C /tmp/fc.png; screencapture -C -x -D 1 /tmp/dc.png
echo "     differences around the mouse and elsewhere: with -R: $(/tmp/input diff /tmp/r.png /tmp/rc.png 300 500), whole: $(/tmp/input diff /tmp/f.png /tmp/fc.png 300 500), display 1: $(/tmp/input diff /tmp/f.png /tmp/dc.png 300 500), NitSnap: $(/tmp/input diff "$res/no-cursor.png" "$res/cursor.png" 300 500)"
[ "$(/tmp/input diff "$res/no-cursor.png" "$res/cursor.png" 300 500 | cut -d' ' -f1)" -gt 20 ] && echo "ok   the cursor is in the picture" || { echo "FAIL there is no cursor"; bad=1; }
"$exe" --background > "$res/app.log" 2>&1 & pid=$!
sleep 6; screencapture -x "$res/1-desktop.png"
# The virtual Macs are slow, sometimes the first window needs six seconds: wait for it, not for a fixed time.
windows() { grep -c ' window .* scale ' "$data/log.txt" 2>/dev/null; }
shoot() { local n; n=$(windows); /tmp/input key 19 cmd shift; for i in $(seq 40); do [ "$(windows)" != "$n" ] && break; sleep .5; done; echo "the window came after about $((i / 2)) s"; sleep 3; }
shoot; screencapture -x "$res/2-overlay.png"
/tmp/input drag 200 200 700 500; sleep 1
/tmp/input key 23; sleep .5; /tmp/input drag 260 260 420 360; sleep 1          # 5: rectangle
/tmp/input key 26; sleep .5; /tmp/input click 460 300; sleep 1; /tmp/input text "Hello 123"; sleep 1   # 7: text
screencapture -x "$res/3-drawing.png"
osascript -e 'set the clipboard to "nothing"'; /tmp/input key 8 cmd; for i in $(seq 30); do osascript -e 'clipboard info' | grep -q -e PNGf -e TIFF && break; sleep .5; done; sleep 1
osascript -e 'clipboard info' | tee "$res/clipboard.txt"
grep -q -e PNGf -e TIFF "$res/clipboard.txt" && echo "ok   a picture is copied" || { echo "FAIL no picture on the clipboard"; bad=1; }
osascript -e 'set f to open for access POSIX file "'"$res/clipboard.png"'" with write permission' -e 'write (the clipboard as «class PNGf») to f' -e 'close access f' || true
screencapture -x "$res/4-after.png"
shoot; /tmp/input drag 200 200 500 400; sleep 1; /tmp/input key 35 cmd; sleep 2; screencapture -x "$res/5-pin.png"   # P: pin
pinned() { /tmp/input windows | grep -x -E '300x200|(39|40)[0-9]x2[0-9][0-9]' | head -1; }
check "pinned size" "$(pinned)" 300x200
/tmp/input drag 498 398 598 465; sleep 1; screencapture -x "$res/5-pin-bigger.png"; check "a corner enlarges it" "$(pinned)" 400x267
/tmp/input double 350 300; sleep 1; check "a double click restores the size" "$(pinned)" 300x200
/tmp/input key 53; sleep 1; check "Esc closes it" "$(pinned)" ""
"$exe" --history; sleep 3; screencapture -x "$res/6-history.png"; /tmp/input key 53; sleep 1
check "screenshots in the history" "$(ls "$data/history" 2>/dev/null | wc -l | tr -d ' ')" 2
check "nobody else can open the history" "$(stat -f %Lp "$data" "$data/history" | tr '\n' ' ')" "700 700 "
echo "== the whole monitor, all monitors"
for keys in "cmd shift opt" "cmd shift ctrl"; do
  osascript -e 'set the clipboard to "nothing"'; /tmp/input key 19 $keys; sleep 4; screencapture -x "$res/9-${keys##* }.png"
  osascript -e 'clipboard info' | grep -q -e PNGf -e TIFF && echo "ok   copied with $keys" || { echo "FAIL nothing is copied with $keys"; bad=1; }
done
day="$HOME/Pictures/NitSnap/$(date +%F)"; ls -l "$day"
check "files in the folder of the day" "$(ls "$day" 2>/dev/null | wc -l | tr -d ' ')" 4
check "nobody else can open the folder" "$(stat -f %Lp "$HOME/Pictures/NitSnap")" 700
echo "== a window with one click, the same area again"
copied() { rm -f /tmp/c.png; osascript -e 'set the clipboard to "nothing"'; /tmp/input key 8 cmd; for i in $(seq 30); do osascript -e 'clipboard info' | grep -q PNGf && break; sleep .5; done; osascript -e 'set f to open for access POSIX file "/tmp/c.png" with write permission' -e 'write (the clipboard as «class PNGf») to f' -e 'close access f' >/dev/null; sips -g pixelWidth -g pixelHeight /tmp/c.png | awk '/pixel/{print $2}' | paste -sd x -; }
sleep 5; "$exe" --about; sleep 4; read -r about x y <<< "$(/tmp/input windows at | awk '{split($1, s, "x"); if (s[1] > 400 && s[1] < 600) print}' | head -1)"; echo "the window: $about at $x $y"
shoot; /tmp/input click $((${x:-0} + ${about%x*} / 2)) $((${y:-0} + ${about#*x} / 2)); sleep 1; screencapture -x "$res/10-window.png"; check "the window is copied" "$(copied)" "$about"
sleep 3; shoot; /tmp/input key 19 cmd shift; sleep 2; screencapture -x "$res/11-again.png"; check "the key a second time takes the same area" "$(copied)" "$about"
echo "== own keys"
/tmp/input key 53; sleep 1; "$exe" --keys; sleep 5; /tmp/input key 36; sleep 1; screencapture -x "$res/12-keys.png"; /tmp/input key 1 ctrl opt; sleep 2; check "a new key for an area" "$(plutil -extract Hotkey raw "$data/settings.json")" "Ctrl+Alt+S"
/tmp/input key 53; sleep 1; n=$(windows); /tmp/input key 1 ctrl opt; for i in $(seq 40); do [ "$(windows)" != "$n" ] && break; sleep .5; done; sleep 2; screencapture -x "$res/13-own-key.png"; [ "$(windows)" != "$n" ] && echo "ok   the new key takes a screenshot" || { echo "FAIL the new key does nothing"; bad=1; }
/tmp/input key 53; sleep 1
"$exe" --quit; sleep 2
if kill -0 $pid 2>/dev/null; then echo "FAIL it does not quit"; bad=1; kill $pid; else echo "ok   it quits"; fi

grep -q Exception "$data/log.txt" && { echo "FAIL there is an exception in the log"; bad=1; }
echo "== log"; cat "$data/log.txt"; head -20 "$res/app.log"; cp "$data/log.txt" "$res/log.txt"
for f in "$res"/*.png "$res"/ui/*2x.png; do sips -Z 1600 "$f" >/dev/null 2>&1; done
[ $bad = 0 ] && echo "RESULT: PASS" || echo "RESULT: FAIL"
exit $bad
