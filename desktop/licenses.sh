#!/usr/bin/env bash
# Collects the licenses of the libraries inside the packages. Run it after "dotnet publish".
#   bash desktop/licenses.sh linux-x64 linux FILE
set -euo pipefail
runtime="microsoft.netcore.app.runtime.$1"; skia="skiasharp.nativeassets.$2"; harfbuzz="harfbuzzsharp.nativeassets.$2"; to="$3"
packages="${NUGET_PACKAGES:-$HOME/.nuget/packages}"

text() { # package, file
  local f; f=$(find "$packages/$1" -type f -iname "$2" | sort | tail -n 1)
  [ -s "$f" ] || { echo "no $2 in $1" >&2; exit 1; }
  printf '\n\n===== %s: %s =====\n\n' "$1" "$2"; tr -d '\r' < "$f"
}

{
  cat <<'EOF'
NitSnap uses these free libraries.

===== Avalonia, MicroCom, Tmds.DBus.Protocol =====

Avalonia: Copyright 2013-2026 (c) The AvaloniaUI Project, https://github.com/AvaloniaUI/Avalonia
MicroCom: Copyright 2021 (c) Nikita Tsukanov, https://github.com/kekekeks/MicroCom
Tmds.DBus.Protocol: Copyright (c) Tom Deseyn and contributors, https://github.com/tmds/Tmds.DBus

The MIT License (MIT)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
EOF
  text "$skia" LICENSE.txt; text "$skia" THIRD-PARTY-NOTICES.txt
  text "$harfbuzz" LICENSE.txt
  text "$runtime" LICENSE.txt; text "$runtime" THIRD-PARTY-NOTICES.txt
} > "$to"
