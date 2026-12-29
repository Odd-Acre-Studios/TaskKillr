#!/usr/bin/env bash
#
# Regenerates the app's icons (icon.png, 1024x1024, and a multi-size icon.ico) from Art/icon.svg.
# The .ico carries every size Windows asks for; 256 is needed by the installer and Explorer.
# Requires ImageMagick (`magick`):  winget install ImageMagick.ImageMagick
#
# Usage:  ./Scripts/gen-icons.sh
#
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
OUT="Src/TaskKillr.App/Assets"

if ! command -v magick >/dev/null 2>&1; then
    echo "ImageMagick not found (need the 'magick' command on PATH)." >&2
    exit 1
fi

magick -background none Art/icon.svg -strip "$OUT/icon.png"
magick "$OUT/icon.png" -define icon:auto-resize=256,128,64,48,40,32,24,20,16 "$OUT/icon.ico"
echo "Wrote $OUT/icon.png and $OUT/icon.ico"
