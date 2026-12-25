#!/usr/bin/env bash
#
# Generates the graphics that CodeForFire/brand does not supply, because only Lagebuch needs them:
# the Einsatzdatei's document icon, the icon in the PDF header, the GitHub social preview and the Play feature graphic. The
# icons they are drawn from are synced copies (brand.json). Run this after a brand update; never
# hand-edit the outputs.
#
#   ./packaging/logo/build-logo-assets.sh        (or: make logo-assets)
#
# Requires ImageMagick 7 (`magick`) and rsvg-convert.

set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
assets="$repo_root/src/LageBuch.App/Assets"
icon="$assets/icon.svg"
icon_small="$assets/icon-small.svg"
out_docs="$repo_root/docs/logo"
out_pdf="$repo_root/src/LageBuch.Documents/Assets"
out_play="$repo_root/docs/play"

# The app's background and signal red (the brand's dark palette), and its own fonts, so the Play
# banner matches the product.
app_bg="#0B0E13"
accent="#FF3D2E"
fonts="$repo_root/src/LageBuch.App.Shared/Assets/Fonts"

for tool in magick rsvg-convert; do
    command -v "$tool" >/dev/null || { echo "error: $tool not found" >&2; exit 1; }
done

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# --- Einsatzdatei document icon ------------------------------------------------------------
#
# What Explorer, Finder and the Linux file managers show for a .lagebuch file. A page with a
# folded corner, so it reads as a document and not as a second copy of the app, with the icon on
# it. The grey-edged version, because the plain icon's pale rings would vanish on the white page.
# The page edge gets a grey outline so it does not dissolve into a white Explorer window. The
# installers render their own sizes from the 1024 master (build-deb.sh, build-dmg.sh); only Windows
# needs a ready-made .ico, so that one is committed here next to icon.ico.

echo "==> src/LageBuch.App/Assets/document-1024.png (document icon master, 1024)"
doc="$assets/document-1024.png"
rsvg-convert -w 520 -h 520 "$icon_small" -o "$work/doc-icon.png"
# Page from x=160 to 864, y=40 to 984; the top-right corner folds down 200 px. The outline is
# 32 px so that it is still about one pixel wide in the 16 px frame.
magick -size 1024x1024 xc:none \
    -fill "#FFFFFF" -stroke "#8A919C" -strokewidth 32 -draw "stroke-linejoin round" \
    -draw "polygon 160,40 664,40 864,240 864,984 160,984" \
    -fill "#D5D9DF" \
    -draw "polygon 664,40 664,240 864,240" \
    "$work/doc-icon.png" -gravity center -geometry +0+90 -compose over -composite \
    -strip "PNG32:$doc"

echo "==> src/LageBuch.App/Assets/document.ico (Windows document icon, 16-256)"
# Lanczos for the same reason build-deb.sh uses it: the default filter blurs the icon at 16-32 px,
# which is the size Explorer's details view shows.
magick "$doc" -filter Lanczos -define icon:auto-resize=256,48,32,24,16 "$assets/document.ico"

echo "==> src/LageBuch.Documents/Assets/lagebuch-icon.png (PDF header, 256)"
# Grey-edged for the same reason as the document icon: the report is printed on white paper.
rsvg-convert -w 256 -h 256 "$icon_small" -o "$out_pdf/lagebuch-icon.png"

echo "==> docs/logo/lagebuch-social-preview.png (GitHub social preview, 1280x640)"
rsvg-convert -w 400 -h 400 "$icon" -o "$work/social-icon.png"
magick -size 1280x640 "xc:$app_bg" "$work/social-icon.png" \
    -gravity center -compose over -composite \
    -strip "PNG24:$out_docs/lagebuch-social-preview.png"

# --- Google Play feature graphic -----------------------------------------------------------
#
# A horizontal lockup: the icon beside the wordmark, set in the app's own fonts (Oswald for the
# wordmark, Barlow for the tagline). Opaque, because Play rejects alpha here. Play crops this asset
# to several ratios, so the lockup stays in the middle ~80% with nothing near an edge.
#
# Each piece is rendered to its own file and appended, rather than assembled in one command with
# nested parentheses: -append takes its width from the first image's canvas, which silently cropped
# the tagline when the wordmark happened to be narrower.

echo "==> docs/play/feature-graphic-1024x500.png (Play feature graphic, no alpha)"
mkdir -p "$out_play"
rsvg-convert -w 300 -h 300 "$icon" -o "$work/icon.png"

# 108/30 is not arbitrary: it is the smallest wordmark that stays wider than the tagline
# (485 px against 458 px), which is what keeps the block left-aligned without a ragged edge.
magick -background none -fill "#FFFFFF" -font "$fonts/Oswald-SemiBold.ttf" \
    -pointsize 108 -kerning 3 label:"LAGEBUCH" +repage "PNG32:$work/word.png"
magick -background none -fill "#9AA4B2" -font "$fonts/Barlow-Regular.ttf" \
    -pointsize 30 label:"Einsatzdokumentation für den ELW" +repage "PNG32:$work/tag.png"
magick -size 110x6 "xc:$accent" +repage "PNG32:$work/rule.png"
magick -size 1x18 "xc:none" +repage "PNG32:$work/gap.png"

magick "$work/word.png" "$work/gap.png" "$work/rule.png" "$work/gap.png" "$work/tag.png" \
    -background none -gravity west -append +repage "PNG32:$work/text.png"

magick -size 1024x500 "xc:$app_bg" \
    \( "$work/icon.png" "$work/text.png" -background none -gravity center +smush 48 \) \
    -gravity center -compose over -composite \
    -alpha remove -alpha off \
    -strip "PNG24:$out_play/feature-graphic-1024x500.png"

echo
echo "Done. Generated:"
for f in "$doc" "$assets/document.ico" "$out_pdf/lagebuch-icon.png" "$out_docs/lagebuch-social-preview.png" \
         "$out_play/feature-graphic-1024x500.png"; do
    printf '  %-58s %s\n' "${f#"$repo_root/"}" "$(magick identify -format '%wx%h %B bytes' "$f[0]")"
done
