#!/usr/bin/env bash
# Installs the package and uses NitSnap like a person would: real keys and mouse on a virtual screen.
# Needs xvfb openbox xdotool xclip imagemagick x11-xserver-utils dbus python3-dbus python3-gi.
set -uo pipefail
cd "$(dirname "$0")/.."
res="$PWD/results"; mkdir -p "$res"; bad=0
check() { if [ "$2" = "$3" ]; then echo "ok   $1: $2"; else echo "FAIL $1: $2 (expected $3)"; bad=1; fi; }
near() { python3 - "$2" "$3" <<'EOF' && echo "ok   $1: $2" || { echo "FAIL $1: $2 (expected about $3)"; bad=1; }
import sys
a, b = (sys.argv[1].lstrip('#')[:6], sys.argv[2].lstrip('#'))
sys.exit(0 if len(a) == 6 and all(abs(int(a[i:i+2], 16) - int(b[i:i+2], 16)) <= 2 for i in (0, 2, 4)) else 1)
EOF
}
pixel() { convert "$1" -alpha off -depth 8 -format "#%[hex:p{$2}]" info: 2>/dev/null; }
size() { identify -format '%wx%h' "$1" 2>/dev/null; }

owner() { python3 - <<'EOF'
import ctypes as c
x = c.CDLL("libX11.so.6"); x.XOpenDisplay.restype = c.c_void_p; x.XInternAtom.restype = x.XGetSelectionOwner.restype = c.c_ulong
d = c.c_void_p(x.XOpenDisplay(None)); print("clipboard owner:", hex(x.XGetSelectionOwner(d, c.c_ulong(x.XInternAtom(d, b"CLIPBOARD", 0)))))
EOF
}
export DISPLAY=:99 LANG=C.UTF-8; unset WAYLAND_DISPLAY
mkdir -p "$HOME/.local/share/NitSnap/history"; chmod 755 "$HOME/.local/share/NitSnap" "$HOME/.local/share/NitSnap/history" # as an older version left it
Xvfb :99 -screen 0 1600x900x24 >/dev/null 2>&1 & sleep 2
# This window manager takes Print Screen for itself, as many desktops do.
openbox >/dev/null 2>&1 & wm=$!; sleep 1
xsetroot -solid '#3366cc'

echo "== editor"; nitsnap --uitest "$res/ui" || bad=1

echo "== screenshot"
nitsnap --shot "$res/shot.png" || bad=1
check "size" "$(size "$res/shot.png")" 1600x900
near "color" "$(pixel "$res/shot.png" 50,50)" '#3366cc'
xdotool mousemove 600 400; sleep .5; nitsnap --shot "$res/no-cursor.png" || bad=1; nitsnap --shot "$res/cursor.png" cursor || bad=1
around() { convert "$1" -crop 80x80+560+360 +repage -format %k info:; }
check "colors around the mouse without the cursor" "$(around "$res/no-cursor.png")" 1
[ "$(around "$res/cursor.png")" -gt 1 ] && echo "ok   the cursor is in the picture" || { echo "FAIL there is no cursor"; bad=1; }
near "nothing else is changed" "$(pixel "$res/cursor.png" 50,50)" '#3366cc'

echo "== the key is taken"
rm -f "$HOME/.local/share/NitSnap/log.txt"; nitsnap >/dev/null 2>&1 & sleep 4; import -window root "$res/00-first-start.png"; xdotool key Escape; sleep 1; import -window root "$res/0-key-taken.png"; nitsnap --quit; sleep 1
grep -q 'key not available' "$HOME/.local/share/NitSnap/log.txt" && echo "ok   noticed" || { echo "FAIL not noticed"; bad=1; }
kill $wm; sed 's/key="Print"/key="W-F12"/' /etc/xdg/openbox/rc.xml > /tmp/rc.xml; openbox --config-file /tmp/rc.xml >/dev/null 2>&1 & sleep 1; xsetroot -solid '#3366cc'

echo "== real keys and mouse"
nitsnap --background > "$res/app.log" 2>&1 & app=$!
sleep 4
import -window root "$res/1-desktop.png"
xdotool mousemove 800 450 key Print; sleep 3
import -window root "$res/2-overlay.png"
near "the screen is dimmed" "$(pixel "$res/2-overlay.png" 50,880)" '#1d386f'
xdotool mousemove 400 200 mousedown 1 mousemove 700 400 mousemove 1000 500 mouseup 1; sleep .5
xdotool key 5 mousemove 500 260 mousedown 1 mousemove 600 300 mousemove 700 360 mouseup 1; sleep .3
xdotool key e mousemove 860 420 click 1; sleep .5
xdotool key 7 mousemove 760 300 click 1; sleep .5; xdotool type --delay 60 'Hello 123'; sleep .5

import -window root "$res/3-drawing.png"
near "the selection is bright" "$(pixel "$res/3-drawing.png" 450,450)" '#3366cc'
near "the rectangle is red" "$(pixel "$res/3-drawing.png" 600,260)" '#ff3b30'
xdotool key ctrl+c; sleep 2
owner; echo "formats: $(timeout 10 xclip -selection clipboard -t TARGETS -o 2>&1 | tr '\n' ' ')"
timeout 10 xclip -selection clipboard -t image/png -o > "$res/clipboard.png"
check "copied size" "$(size "$res/clipboard.png")" 600x300
near "copied color" "$(pixel "$res/clipboard.png" 50,250)" '#3366cc'
colors=$(convert "$res/clipboard.png" -crop 60x60+430+190 +repage -format %k info:); [ "${colors:-0}" -gt 50 ] && echo "ok   the emoji is there in color: $colors" || { echo "FAIL no emoji: $colors"; bad=1; }
near "copied rectangle" "$(pixel "$res/clipboard.png" 200,60)" '#ff3b30'
import -window root "$res/4-after.png"
near "the window is closed" "$(pixel "$res/4-after.png" 50,880)" '#3366cc'

echo "== a big picture"
convert -size 1600x900 xc:gray50 +noise Random -depth 8 "$res/noise.png"
display -window root "$res/noise.png" >/dev/null 2>&1; sleep 1
xdotool key Print; sleep 3; xdotool key ctrl+a; sleep .5; xdotool key ctrl+c; sleep 4
timeout 20 xclip -selection clipboard -t image/png -o > "$res/big.png"
echo "bytes: $(stat -c %s "$res/big.png")"; check "copied size" "$(size "$res/big.png")" 1600x900
rm -f "$res/noise.png" "$res/big.png"; xsetroot -solid '#3366cc'

echo "== picker, pin, history"
xdotool key Print; sleep 2; xdotool key i; xdotool mousemove 300 300; sleep .3; xdotool mousemove 301 301 click 1; sleep .7
check "picked color" "$(timeout 5 xclip -selection clipboard -o)" '#3366CC'
xdotool key Escape; sleep 1
xdotool key Print; sleep 2; xdotool mousemove 300 200 mousedown 1 mousemove 500 300 mousemove 600 400 mouseup 1; sleep .5; xdotool key ctrl+p; sleep 2
xdotool mousemove 450 300; sleep .3; xdotool mousemove_relative 5 5; sleep .5
import -window root "$res/5-pin.png"
near "the pinned shot has a frame" "$(pixel "$res/5-pin.png" 301,300)" '#4c8dff'
pinned() { xdotool search --onlyvisible --name 'Pinned screenshot' getwindowgeometry --shell 2>/dev/null | sed -n 's/^\(WIDTH\|HEIGHT\)=//p' | paste -sd x; }
check "pinned size" "$(pinned)" 300x200
xdotool mousemove 598 398 mousedown 1 mousemove 640 420 mousemove 698 465 mouseup 1; sleep 1; import -window root "$res/5-pin-bigger.png"; check "a corner enlarges it" "$(pinned)" 400x267
xdotool mousemove 450 300 click --repeat 2 --delay 80 1; sleep 1; check "a double click restores the size" "$(pinned)" 300x200
place() { xdotool search --onlyvisible --name 'Pinned screenshot' getwindowgeometry --shell 2>/dev/null | sed -n 's/^[XY]=//p' | paste -sd ' '; }
from=$(place); sleep 1; xdotool mousedown 1; for i in 1 2 3 4 5 6 7 8 9 10; do xdotool mousemove_relative 5 4; sleep .05; done; xdotool mouseup 1; sleep 1; to=$(place)
python3 -c 'import sys; a, b, c, d = map(int, sys.argv[1:]); sys.exit(not (40 <= c - a <= 52 and 30 <= d - b <= 42))' $from $to && echo "ok   the mouse moves it: $from to $to" || { echo "FAIL the mouse moves it: $from to $to"; bad=1; }
xdotool key Escape; sleep 1; check "Esc closes it" "$(pinned)" ""
nitsnap --history; sleep 3; import -window root "$res/6-history.png"; xdotool key Escape; sleep 1
nitsnap --about; sleep 2; import -window root "$res/8-about.png"; xdotool key Escape; sleep 1
check "screenshots in the history" "$(ls "$HOME/.local/share/NitSnap/history" | wc -l)" 3
check "nobody else can open the history" "$(stat -c %a "$HOME/.local/share/NitSnap" "$HOME/.local/share/NitSnap/history" | tr '\n' ' ')" "700 700 "
nitsnap; sleep 2; import -window root "$res/7-second-start.png"
near "a second start takes a screenshot" "$(pixel "$res/7-second-start.png" 50,880)" '#1d386f'
xdotool key Escape; sleep 1

echo "== the whole monitor, all monitors"
xdotool key ctrl+Print; sleep 3; import -window root "$res/9-screen.png"; timeout 10 xclip -selection clipboard -t image/png -o > "$res/screen.png"
check "the monitor is copied" "$(size "$res/screen.png")" 1600x900
xdotool key ctrl+shift+Print; sleep 3; timeout 10 xclip -selection clipboard -t image/png -o > "$res/all.png"
check "all monitors are copied" "$(size "$res/all.png")" 1600x900
near "the note about the last one is not in the picture" "$(pixel "$res/all.png" 1400,840)" '#3366cc'
day="$HOME/Pictures/NitSnap/$(date +%F)"; ls -l "$day"
check "files in the folder of the day" "$(ls "$day" 2>/dev/null | wc -l)" 5
check "nobody else can open the folder" "$(stat -c %a "$HOME/Pictures/NitSnap" "$day" | tr '\n' ' ')" "700 700 "
echo "== a window with one click, the same area again"
convert -size 400x300 xc:'#22aa55' "$res/green.png"; display "$res/green.png" >/dev/null 2>&1 & viewer=$!; sleep 3
at=$(xdotool search --onlyvisible --class display getwindowgeometry --shell 2>/dev/null | sed -n 's/^[XY]=//p' | head -2 | paste -sd ' '); read -r x y <<< "$at"; echo "the window is at $at"; x=$((${x:-0} + 200)); y=$((${y:-0} + 150))
xdotool mousemove 5 890 key Print; sleep 3; xdotool mousemove $x $y; sleep 1; import -window root "$res/10-window.png"; near "the window lights up" "$(pixel "$res/10-window.png" $x,$y)" '#22aa55'; near "the rest stays dark" "$(pixel "$res/10-window.png" 50,880)" '#1d386f'
xdotool click 1; sleep 1; xdotool key ctrl+c; sleep 2; timeout 10 xclip -selection clipboard -t image/png -o > "$res/window.png"; got=$(size "$res/window.png"); w=${got%x*}; h=${got#*x}
[ "${w:-0}" -ge 400 ] && [ "$w" -le 412 ] && [ "${h:-0}" -ge 300 ] && [ "$h" -le 340 ] && echo "ok   the window is copied with its title: $got" || { echo "FAIL the window is copied: $got"; bad=1; }
near "its color" "$(pixel "$res/window.png" 200,200)" '#22aa55'; kill $viewer
xdotool key Print; sleep 3; xdotool key Print; sleep 1; import -window root "$res/11-again.png"; xdotool key ctrl+c; sleep 2; timeout 10 xclip -selection clipboard -t image/png -o > "$res/again.png"
check "the key a second time takes the same area" "$(size "$res/again.png")" "$got"; near "now without the window" "$(pixel "$res/again.png" 200,200)" '#3366cc'
echo "== own keys"
kept() { python3 -c 'import json, os, sys; print(json.load(open(os.path.expanduser("~/.local/share/NitSnap/settings.json")))[sys.argv[1]])' "$1"; }
xdotool key Escape; sleep 1; nitsnap --keys; sleep 3; xdotool key Return; sleep 1; import -window root "$res/12-keys.png"; xdotool key shift+Print; sleep 2; check "a new key for an area" "$(kept Hotkey)" "Shift+PrintScreen"
xdotool key Return; sleep 1; xdotool key ctrl+Print; sleep 2; import -window root "$res/13-keys-swapped.png"; check "a key that NitSnap itself uses changes places" "$(kept Hotkey) $(kept ScreenHotkey)" "Ctrl+PrintScreen Shift+PrintScreen"
xdotool key Escape; sleep 1; xdotool key ctrl+Print; sleep 3; import -window root "$res/14-own-key.png"; near "the new key takes a screenshot" "$(pixel "$res/14-own-key.png" 50,880)" '#1d386f'
xdotool key Escape; sleep 1; xdotool key Print; sleep 2; import -window root "$res/15-old-key.png"; near "the old key is free" "$(pixel "$res/15-old-key.png" 50,880)" '#3366cc'
nitsnap --quit; sleep 2
if kill -0 $app 2>/dev/null; then echo "FAIL it does not quit"; bad=1; kill $app; else echo "ok   it quits"; fi

echo "== Wayland request (a stand-in for the desktop answers)"
WAYLAND_DISPLAY=wayland-test dbus-run-session -- bash -c "python3 desktop/test-portal.py '$res/shot.png' & sleep 2; timeout 60 nitsnap --shot '$res/portal.png'" || bad=1
check "size" "$(size "$res/portal.png")" 1600x900
near "color" "$(pixel "$res/portal.png" 50,50)" '#3366cc'

cp "$HOME/.local/share/NitSnap/log.txt" "$res/log.txt" 2>/dev/null; echo "== log"; cat "$res/log.txt" "$res/app.log"
[ $bad = 0 ] && echo "RESULT: PASS" || echo "RESULT: FAIL"
exit $bad
