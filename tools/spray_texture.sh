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

# mod/textures/vehicle_spray_drops.png: a handful of separate drops of several sizes, hard edged, thinning out from the middle: the sheet a
# wave throws up a hull's side breaking into drops.
OUT=mod/textures/vehicle_spray_drops.png
T=$(mktemp -d)
# The drops are fixed (drawn once from a seeded scatter): a tight middle, a few strays, sizes from a pixel or two to a tenth of the picture.
magick -size 128x128 xc:black -fill white -draw "ellipse 75,65 3.5,3.3 0,360 ellipse 90,56 1.7,2.3 0,360 ellipse 58,54 7.3,6.7 0,360 ellipse 72,92 1.6,2.4 0,360 ellipse 52,72 2.9,3.2 0,360 ellipse 65,99 4.3,4.2 0,360 ellipse 104,52 2.6,2.6 0,360 ellipse 70,44 2.3,2.4 0,360 ellipse 55,51 4.5,3.5 0,360 ellipse 54,52 1.4,1.4 0,360 ellipse 41,53 3.7,3.7 0,360 ellipse 103,62 3.6,3.2 0,360 ellipse 103,48 2.5,2.7 0,360 ellipse 90,50 2.2,1.9 0,360 ellipse 50,104 2.1,2.2 0,360 ellipse 53,83 1.6,1.3 0,360 ellipse 115,101 2.5,1.8 0,360 ellipse 99,118 2.0,2.0 0,360 ellipse 68,47 3.7,3.1 0,360 ellipse 28,41 4.3,5.6 0,360 ellipse 43,10 1.4,1.7 0,360 ellipse 84,62 1.3,1.6 0,360" \
    -blur 0x0.7 "$T/alpha.png"
magick -size 128x128 xc:'gray(97%)' "$T/alpha.png" -alpha off -compose copy-opacity -composite -define png:color-type=6 "$OUT"
rm -rf "$T"
echo "$OUT"

# mod/textures/vehicle_spray_haze.png: the fine spray hanging over a hard hit, a faint speckle and no smooth cloud (a soft one read as steam).
OUT=mod/textures/vehicle_spray_haze.png
T=$(mktemp -d)
magick -seed 41 -size 128x128 xc: +noise Random -channel G -separate -blur 0x0.8 -auto-level "$T/speckle.png"
magick -seed 42 -size 128x128 xc: +noise Random -channel G -separate -blur 0x9 -auto-level "$T/cloud.png"
magick -size 128x128 radial-gradient:white-black -level 5%,80% "$T/fall.png"
magick "$T/speckle.png" -level 45%,100% "$T/cloud.png" -compose multiply -composite "$T/fall.png" -compose multiply -composite -auto-level -evaluate multiply 0.6 "$T/alpha.png"
magick -size 128x128 xc:'gray(97%)' "$T/alpha.png" -alpha off -compose copy-opacity -composite -define png:color-type=6 "$OUT"
rm -rf "$T"
echo "$OUT"
