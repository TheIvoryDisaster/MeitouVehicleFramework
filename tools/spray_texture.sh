#!/bin/sh
# Makes mod/textures/vehicle_spray.png (ImageMagick 7): a torn clump of white water with hard edges, its alpha froth with holes inside a
# ragged outline: no soft glow (that read as steam). Seeded, so it comes out the same every time.
set -eu
cd "$(dirname "$0")/.."
OUT=mod/textures/vehicle_spray.png
T=$(mktemp -d)
# Noise of three sizes added up, so it clumps.
for o in 1:10 2:4 3:1.5; do
    magick -seed "${o%%:*}7" -size 128x128 xc: +noise Random -channel G -separate -blur "0x${o#*:}" -auto-level "$T/n${o%%:*}.png"
done
magick "$T/n1.png" "$T/n2.png" "$T/n3.png" -evaluate-sequence mean -auto-level "$T/noise.png"
# The outline: a disc whose edge the noise tears; inside it the froth, holes where the noise is low.
magick -size 128x128 radial-gradient:white-black "$T/noise.png" -compose blend -define compose:args=55 -composite \
    -sigmoidal-contrast 60x45% "$T/outline.png"
magick "$T/noise.png" -sigmoidal-contrast 50x42% "$T/froth.png"
magick "$T/outline.png" "$T/froth.png" -compose multiply -composite -blur 0x0.5 "$T/alpha.png"
magick -size 128x128 xc:'gray(97%)' "$T/alpha.png" -alpha off -compose copy-opacity -composite -define png:color-type=6 "$OUT"
rm -rf "$T"
echo "$OUT"
