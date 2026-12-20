#!/usr/bin/env python3
"""Top-down pictures of the hulls from a VEHICLE_ROUTE_TRACE log.

  hullplot.py <trace> <out dir> [--bumps [n]] [--at HH:MM:SS ...] [--every s] [--trail s]
  hullplot.py <trace> <out dir> --sea [hull]
  hullplot.py --model <out dir> <csv...>

--sea: each hull's ride on the simulated sea over time (its "hull-sea" lines), one picture a hull (or the one named): its bottom's height
and the sea's under its middle over the water's level and the sea's roughness, its pitch and roll, its screw's immersion and its share of
the waves, its speed, the speed its driver takes it at in that sea (SeaFeel) and its jolt, and whether it has waves to read.

--model: the hull model tests' rides (the CSV files they write into HULL_TRACE_DIR): the bottom's height and the sea's, pitch and roll,
speed along, heading with the driver's throttle and steering, vertical speed and jolt over time.

--bumps: one picture per bump (the first n, default 12); --at: the picture nearest each time; --every: one each s seconds.
Each hull is its rectangle (bow marked), its name, speed and cap; a line to the point it steers for; a dashed line to its place in
its column (a ring); its track over the last --trail seconds (default 40). Red: the two that bumped; orange: on a way of its own;
purple: waiting at the side; grey: lying still. +X right, +Z down, as the game's map. PNG with macOS Quick Look or ImageMagick, else SVG.
"""
import math, os, shutil, subprocess, sys


def read(path):
    shots, bumps = [], []
    for line in open(path, errors="replace"):
        stamp, _, rest = line.rstrip("\n").partition(" ")
        if rest.startswith("bump "):
            bumps.append((stamp, rest.split()[1:3]))
        elif rest.startswith("hulls "):
            hulls = {}
            for part in rest[6:].split(" | "):
                f = part.split()
                if len(f) < 15:
                    continue
                hulls[f[0]] = dict(x=float(f[1]), z=float(f[2]), hx=float(f[3]), hz=float(f[4]), w=float(f[5]), l=float(f[6]),
                                   v=float(f[7]), ax=float(f[8]), az=float(f[9]), ev=float(f[10]), cap=float(f[11]), mode=f[12],
                                   px=float(f[13]), pz=float(f[14]))
            shots.append((stamp, hulls))
    return shots, bumps


def seconds(stamp):
    h, m, s = stamp.split(":")
    return int(h) * 3600 + int(m) * 60 + float(s)


def draw(shots, index, red, trail, out):
    stamp, hulls = shots[index]
    moving = [h for h in hulls.values() if h["mode"] != "still"] or list(hulls.values())
    xs = [h["x"] for h in moving] + [h["px"] for h in moving]
    zs = [h["z"] for h in moving] + [h["pz"] for h in moving]
    span = max(max(xs) - min(xs), max(zs) - min(zs), 600) + 500
    cx, cz, size = (max(xs) + min(xs)) / 2, (max(zs) + min(zs)) / 2, 1100
    k = size / span

    def at(x, z):
        return (x - cx) * k + size / 2, (z - cz) * k + size / 2

    colours = {"own": "#e08a00", "aside": "#8a4fd0", "still": "#999999", "line": "#1f6fd0", "alone": "#1f9f6f"}
    o = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" font-family="Helvetica" font-size="13">',
         f'<rect width="{size}" height="{size}" fill="#eef4f8"/>',
         f'<text x="8" y="18">{stamp}  {"bump: " + " ".join(red) if red else ""}  (grid 100 units = 10 m)</text>']
    step = 100
    g = math.floor((cx - span / 2) / step) * step
    while g < cx + span / 2:
        x, _ = at(g, 0)
        o.append(f'<line x1="{x:.0f}" y1="0" x2="{x:.0f}" y2="{size}" stroke="#d5e0e8"/>')
        g += step
    g = math.floor((cz - span / 2) / step) * step
    while g < cz + span / 2:
        _, y = at(0, g)
        o.append(f'<line x1="0" y1="{y:.0f}" x2="{size}" y2="{y:.0f}" stroke="#d5e0e8"/>')
        g += step

    now = seconds(stamp)
    for name, h in hulls.items():
        colour = "#d01f1f" if name in red else colours.get(h["mode"], "#1f6fd0")
        track = [at(s[1][name]["x"], s[1][name]["z"]) for s in shots[max(0, index - 400):index + 1]
                 if name in s[1] and 0 <= now - seconds(s[0]) <= trail]
        if len(track) > 1:
            o.append(f'<polyline points="{" ".join(f"{x:.1f},{y:.1f}" for x, y in track)}" fill="none" stroke="{colour}" stroke-opacity="0.35" stroke-width="2"/>')

        fx, fz, sx, sz = h["hx"], h["hz"], h["hz"], -h["hx"]
        corners = [(h["x"] + fx * a * h["l"] / 2 + sx * b * h["w"] / 2, h["z"] + fz * a * h["l"] / 2 + sz * b * h["w"] / 2)
                   for a, b in ((1, 0.35), (1, -0.35), (0.7, -1), (-1, -1), (-1, 1), (0.7, 1))]
        pts = " ".join(f"{x:.1f},{y:.1f}" for x, y in (at(*c) for c in corners))
        o.append(f'<polygon points="{pts}" fill="{colour}" fill-opacity="0.45" stroke="{colour}" stroke-width="1.5"/>')
        x, y = at(h["x"], h["z"])
        if h["mode"] != "still":
            ax, ay = at(h["ax"], h["az"])
            o.append(f'<line x1="{x:.1f}" y1="{y:.1f}" x2="{ax:.1f}" y2="{ay:.1f}" stroke="#111" stroke-width="1.2"/>')
            o.append(f'<circle cx="{ax:.1f}" cy="{ay:.1f}" r="3" fill="#111"/>')
            px, py = at(h["px"], h["pz"])
            o.append(f'<line x1="{x:.1f}" y1="{y:.1f}" x2="{px:.1f}" y2="{py:.1f}" stroke="{colour}" stroke-dasharray="4 3"/>')
            o.append(f'<circle cx="{px:.1f}" cy="{py:.1f}" r="6" fill="none" stroke="{colour}" stroke-width="2"/>')
        label = f'{name.replace("meitou-", "")} v{h["v"]:.0f} c{h["cap"]:.0f} {h["mode"]}' + (f' ev{h["ev"]:+.1f}' if h["ev"] else "")
        o.append(f'<text x="{x + 10:.0f}" y="{y - 10:.0f}" stroke="#fff" stroke-width="3" paint-order="stroke">{label}</text>')
    o.append("</svg>")

    svg = os.path.join(out, f'{stamp.replace(":", "").replace(".", "_")}.svg')
    open(svg, "w").write("\n".join(o))
    quick, magick = shutil.which("qlmanage"), shutil.which("magick")
    if quick and subprocess.run([quick, "-t", "-s", str(size), "-o", out, svg], capture_output=True).returncode == 0 and os.path.exists(svg + ".png"):
        os.replace(svg + ".png", svg[:-4] + ".png")
        os.remove(svg)
        svg = svg[:-4] + ".png"
    elif magick and subprocess.run([magick, svg, svg[:-4] + ".png"], capture_output=True).returncode == 0:
        os.remove(svg)
        svg = svg[:-4] + ".png"
    print(svg, "bump " + " ".join(red) if red else "")


def sea(path, out, only):
    rides = {}
    for line in open(path, errors="replace"):
        _, _, rest = line.rstrip("\n").partition(" ")
        if rest.startswith("hull-sea "):
            f = rest.split()
            if len(f) >= 12 and (only is None or f[1] == only):
                # Older traces end at the waves to read: no roughness or sea speed.
                rides.setdefault(f[1], []).append([float(x) for x in f[2:14]] + [math.nan] * (14 - max(len(f), 12)))
    if not rides:
        sys.exit("no hull-sea lines in the trace")
    for name, rows in rides.items():
        t0 = rows[0][0]
        ts = [(r[0] - t0) / 30 for r in rows]
        rows = [r[:8] + [r[8] * 10] + r[9:] for r in rows]
        chart(name, ts, rows, [("height over the water level (units): bottom, sea, the sea's roughness", [(1, "#1f6fd0"), (2, "#1f9f6f"), (10, "#e08a00")]),
                               ("pitch, roll (degrees)", [(3, "#d01f1f"), (4, "#e08a00")]),
                               ("screw immersion, share of the waves, waves to read", [(5, "#1f6fd0"), (6, "#8a4fd0"), (9, "#999999")]),
                               ("speed (units/s), the sea's speed for it, jolt (g x 10)", [(7, "#111111"), (11, "#1f9f6f"), (8, "#d01f1f")])], out, name.replace("#", "_") + "-sea")


def model(paths, out):
    for path in paths:
        lines = open(path).read().split()
        rows = [[float(x) for x in line.split(",")] for line in lines[1:]]
        if not rows:
            continue
        ts = [r[0] - rows[0][0] for r in rows]
        rows = [r[:7] + [r[7] * 10] + r[8:9] + [x * 100 for x in r[9:11]] for r in rows]
        name = os.path.splitext(os.path.basename(path))[0]
        chart(name, ts, rows, [("height over the water level (units): bottom, sea under its middle", [(1, "#1f6fd0"), (2, "#1f9f6f")]),
                               ("pitch, roll (degrees)", [(3, "#d01f1f"), (4, "#e08a00")]),
                               ("speed along (units/s)", [(5, "#111111")]),
                               ("heading (degrees), throttle and steering (x 100)", [(8, "#111111"), (9, "#1f9f6f"), (10, "#8a4fd0")]),
                               ("vertical speed (units/s), jolt (g x 10)", [(6, "#1f6fd0"), (7, "#d01f1f")])], out, name)


def chart(name, ts, rows, panels, out, stem):
    w, ph, pad = 1400, 220, 40
    o = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{len(panels) * ph + 30}" font-family="Helvetica" font-size="13">',
         f'<rect width="{w}" height="{len(panels) * ph + 30}" fill="#ffffff"/>', f'<text x="8" y="18">{name}: {ts[-1]:.0f} s</text>']
    for k, (title, series) in enumerate(panels):
        top = 30 + k * ph
        vals = [r[i] for r in rows for i, _ in series if not math.isnan(r[i])] or [0]
        lo, hi = min(vals), max(vals)
        if hi - lo < 1e-6:
            lo, hi = lo - 1, hi + 1

        def y(v):
            return top + ph - pad / 2 - (v - lo) / (hi - lo) * (ph - pad)

        def x(t):
            return 60 + t / max(ts[-1], 1e-6) * (w - 80)
        o.append(f'<rect x="60" y="{top + pad / 2 - 10}" width="{w - 80}" height="{ph - pad + 10}" fill="#f4f7fa"/>')
        o.append(f'<text x="64" y="{top + 14}">{title}</text>')
        o.append(f'<text x="4" y="{y(hi) + 4:.0f}">{hi:.1f}</text><text x="4" y="{y(lo) + 4:.0f}">{lo:.1f}</text>')
        if lo < 0 < hi:
            o.append(f'<line x1="60" x2="{w - 20}" y1="{y(0):.1f}" y2="{y(0):.1f}" stroke="#ccc"/>')
        for i, colour in series:
            pts = " ".join(f"{x(t):.1f},{y(r[i]):.1f}" for t, r in zip(ts, rows) if not math.isnan(r[i]))
            if not pts:
                continue
            o.append(f'<polyline points="{pts}" fill="none" stroke="{colour}" stroke-width="1.2"/>')
    o.append("</svg>")
    save(out, stem, o, w)


def save(out, stem, o, size):
    svg = os.path.join(out, stem + ".svg")
    open(svg, "w").write("\n".join(o))
    quick, magick = shutil.which("qlmanage"), shutil.which("magick")
    if quick and subprocess.run([quick, "-t", "-s", str(size), "-o", out, svg], capture_output=True).returncode == 0 and os.path.exists(svg + ".png"):
        os.replace(svg + ".png", svg[:-4] + ".png")
        os.remove(svg)
        svg = svg[:-4] + ".png"
    elif magick and subprocess.run([magick, svg, svg[:-4] + ".png"], capture_output=True).returncode == 0:
        os.remove(svg)
        svg = svg[:-4] + ".png"
    print(svg)


def main():
    args = sys.argv[1:]
    if len(args) < 2:
        sys.exit(__doc__)
    if args[0] == "--model":
        os.makedirs(args[1], exist_ok=True)
        model(args[2:], args[1])
        return
    if "--sea" in args:
        i = args.index("--sea")
        os.makedirs(args[1], exist_ok=True)
        sea(args[0], args[1], args[i + 1] if i + 1 < len(args) and not args[i + 1].startswith("--") else None)
        return
    shots, bumps = read(args[0])
    os.makedirs(args[1], exist_ok=True)
    trail = float(args[args.index("--trail") + 1]) if "--trail" in args else 40
    if not shots:
        sys.exit("no hulls lines in the trace")

    def nearest(stamp):
        t = seconds(stamp)
        return min(range(len(shots)), key=lambda i: abs(seconds(shots[i][0]) - t))

    print(f"{len(shots)} pictures' worth of data, {len(bumps)} bumps")
    if "--bumps" in args:
        i = args.index("--bumps")
        most = int(args[i + 1]) if i + 1 < len(args) and args[i + 1].isdigit() else 12
        for stamp, pair in bumps[:most]:
            draw(shots, nearest(stamp), pair, trail, args[1])
    if "--at" in args:
        i = args.index("--at") + 1
        while i < len(args) and not args[i].startswith("--"):
            draw(shots, nearest(args[i]), [], trail, args[1])
            i += 1
    if "--every" in args:
        gap, last = float(args[args.index("--every") + 1]), -1e9
        for i, (stamp, _) in enumerate(shots):
            if seconds(stamp) - last >= gap:
                last = seconds(stamp)
                draw(shots, i, [], trail, args[1])


main()
