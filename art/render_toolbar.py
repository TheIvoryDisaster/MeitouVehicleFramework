#!/usr/bin/env python3
"""Renders the toolbar's icons (art/toolbar/*.svg) into mod/ui/toolbar/*.png.

    ./art/render_toolbar.py                    every icon, 128 px, transparent
    ./art/render_toolbar.py --size 96          another size
    ./art/render_toolbar.py --sheet sheet.png  also a contact sheet to judge them by

Needs resvg on the PATH, the sheet ImageMagick's magick as well (both: brew install resvg imagemagick).

The sheet shows every icon at the sizes it is seen at, scaled down from the rendered PNGs, over several terrains.
A new icon needs no change here: the sheet puts the icons that share the name up to the first "_" (the states of one control) side by side,
the "bar" ones and "info" at their own small size too, and lays "mark_mixed" over the first state of every control.

How an icon is drawn: a 64 x 64 canvas with 1 unit left free at its edges, shapes with round 4 to 8 unit wide white strokes (filled ones too, which rounds their corners),
and under them the same shapes in black with a stroke 6 wider, the 3 unit outline. What crosses another part (a slash) comes after it with an outline of its own.
Every icon takes the same room: its white about 55 units each way, with no band left empty for what only another state of the control shows there (an anchor
with no bed under it is drawn bigger), and its parts no further apart than their outlines, unless the gap is what the icon says (a hovering craft).
"""

import argparse
import shutil
import subprocess
import sys
import tempfile
from itertools import groupby
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCES = ROOT / "art" / "toolbar"
OUTPUT = ROOT / "mod" / "ui" / "toolbar"

TERRAINS = ["#d9c49a", "#f4f4f0", "#5d7f45", "#16344a", "#0a0a0c"]  # pale sand, salt, swamp, deep water, night
SHEET_SIZES = [96, 48, 32]
SMALL_SIZE = 16
SMALL = ("bar", "info")
MARKS = "mark"
MIXED = "mark_mixed"
COLUMNS = 13
CELL_GAP = 6
CONTROL_GAP = 22


def tool(name):
    path = shutil.which(name)
    if path is None:
        sys.exit(f"{name} is not on the PATH (brew install {'imagemagick' if name == 'magick' else name})")
    return path


def run(command):
    done = subprocess.run([str(part) for part in command], capture_output=True, text=True)
    if done.returncode != 0:
        sys.exit(f"{Path(command[0]).name} failed:\n{done.stderr.strip()}")


def control(name):
    return name.split("_")[0]


def render(sources, size):
    resvg = tool("resvg")
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for source in sources:
        run([resvg, "--width", size, "--height", size, source, OUTPUT / f"{source.stem}.png"])


def lines(names):
    """The controls in lines of up to COLUMNS icons, a control never split."""
    line = []
    for _, states in groupby(names, control):
        states = list(states)
        if line and sum(map(len, line)) + len(states) > COLUMNS:
            yield line
            line = []
        line.append(states)
    if line:
        yield line


def strip(controls, size, mixed=False):
    """magick's arguments for one line of icons at one size, with the marker over them if mixed."""
    arguments = ["("]
    for states in controls:
        for name in states:
            arguments += ["(", OUTPUT / f"{name}.png"]
            if mixed:
                arguments += [OUTPUT / f"{MIXED}.png", "-composite"]
            arguments += ["-filter", "Triangle", "-resize", f"{size}x{size}", "-bordercolor", "none", "-border", CELL_GAP, ")"]
        arguments += ["(", "-size", f"{CONTROL_GAP}x1", "xc:none", ")"]
    return arguments + ["-background", "none", "+append", ")"]


def sheet(names, target):
    magick = tool("magick")
    arguments = []
    for line in lines(names):
        for size in SHEET_SIZES:
            arguments += strip(line, size)
        small = [states for states in line if control(states[0]) in SMALL]
        if small:
            arguments += strip(small, SMALL_SIZE)
    if MIXED in names:
        first = [[next(states)] for key, states in groupby(names, control) if key not in (*SMALL, MARKS)]
        for size in SHEET_SIZES:
            arguments += strip(first, size, mixed=True)
    with tempfile.TemporaryDirectory() as folder:
        icons = Path(folder) / "icons.png"
        run([magick, *arguments, "-background", "none", "-append", "+repage", "-bordercolor", "none", "-border", CONTROL_GAP, "+repage", icons])
        panels = [part for terrain in TERRAINS for part in ("(", icons, "-background", terrain, "-flatten", ")")]
        run([magick, *panels, "-append", "+repage", target])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--size", type=int, default=128, help="the PNGs' width and height in pixels (default: 128)")
    parser.add_argument("--sheet", type=Path, metavar="PNG", help="also make a contact sheet there")
    options = parser.parse_args()

    sources = sorted(SOURCES.glob("*.svg"))
    if not sources:
        sys.exit(f"no icons in {SOURCES}")
    render(sources, options.size)
    print(f"{len(sources)} icons at {options.size} px in {OUTPUT}")
    if options.sheet:
        sheet([source.stem for source in sources], options.sheet)
        print(f"contact sheet: {options.sheet}")


if __name__ == "__main__":
    main()
