#!/usr/bin/env bash
# Regenerates Paarde.Presentation/Assets/Fonts/MaterialSymbolsOutlined-Subset.ttf and its
# .codepoints file from Google's Material Symbols Outlined variable font (Apache-2.0).
# specs/spec-working-set design.md "Font". Needs curl and fonttools (pip install fonttools).
#
# Usage: tools/icons/subset-material-symbols.sh   (from the Paarde/ directory)
set -euo pipefail

# Pinned upstream commit of github.com/google/material-design-icons. Bump deliberately.
SHA=10ecc14790612ca8fd164e3f4ffe9c16fc50d5b7
BASE="https://raw.githubusercontent.com/google/material-design-icons/$SHA"
NAME='MaterialSymbolsOutlined%5BFILL,GRAD,opsz,wght%5D'

here="$(cd "$(dirname "$0")" && pwd)"
out="$here/../../Paarde.Presentation/Assets/Fonts"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

curl -sSfL -o "$work/ms.ttf" "$BASE/variablefont/$NAME.ttf"
curl -sSfL -o "$work/ms.codepoints" "$BASE/variablefont/$NAME.codepoints"
curl -sSfL -o "$work/LICENSE" "$BASE/LICENSE"

# Static instance at the default axes so Skia (Avalonia) and DirectWrite (WinUI) render the same.
fonttools varLib.instancer "$work/ms.ttf" FILL=0 wght=400 GRAD=0 opsz=20 -o "$work/ms-static.ttf"

# Map the wanted names to codepoints; fail loudly on an unknown name.
names=()
unicodes=()
while read -r name; do
  [[ -z "$name" || "$name" == \#* ]] && continue
  cp="$(awk -v n="$name" '$1 == n { print $2; exit }' "$work/ms.codepoints")"
  [[ -n "$cp" ]] || { echo "unknown Material Symbol: $name" >&2; exit 1; }
  names+=("$name")
  unicodes+=("U+$cp")
done < "$here/nav-icons.txt"

mkdir -p "$out"
pyftsubset "$work/ms-static.ttf" --unicodes="$(IFS=,; echo "${unicodes[*]}")" \
  --no-hinting --desubroutinize \
  --output-file="$out/MaterialSymbolsOutlined-Subset.ttf"

# Keep only the bundled glyphs' codepoints, so the file matches the font (NavIconsTests).
: > "$out/MaterialSymbolsOutlined-Subset.codepoints"
for name in "${names[@]}"; do
  awk -v n="$name" '$1 == n { print; exit }' "$work/ms.codepoints" >> "$out/MaterialSymbolsOutlined-Subset.codepoints"
done

cp "$work/LICENSE" "$out/MaterialSymbols-LICENSE.txt"

echo "Wrote $(wc -c < "$out/MaterialSymbolsOutlined-Subset.ttf") bytes to $out"
