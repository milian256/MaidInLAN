"""
Draws the load-test slide (out/05-load-test.png and .svg) without any chart library.
Only needs Pillow:   python3 docs/presentation/make_load_chart.py
Edit DATA below when you measure again, then run the script.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

OUT = Path(__file__).parent / "out"
W, H, SCALE = 1600, 900, 2

TITLE = "Load test on the live server"
SUBTITLE = "16 simulated players in 4 cafés, on one small spare server (4 GB RAM)"
# (label, CPU % of ONE core, colour). Measured with the server's process list while bots played.
DATA = [
    ("Nobody playing",                  2, "#b9b4d6"),
    ("16 simulated players",           14, "#ff5fa3"),
    ("16 bots playing, day 1",         17, "#ff5fa3"),
    ("16 bots + 12 staff, day 2",      14, "#1fb5d6"),
]
TILES = [  # (big number, small text, fill, border)
    ("114 MB", "memory of the game server\n(106 MB when idle)", "#fff0c2", "#f0a500"),
    ("99 ms", "between two snapshots\n(they are sent every 100 ms)", "#cdf4ff", "#1fb5d6"),
    ("80 ms", "from a command to its result,\n95% of the time under 112 ms", "#ffd6e8", "#ff5fa3"),
]
FOOT = "100% would be one full CPU core. Snapshot gaps and round trips were measured from a computer outside the server's network."

INK, MUTED, GRID = "#1b1730", "#6b6f8d", "#e3e0f0"
FONT = "Segoe UI, Helvetica, Arial, sans-serif"

shapes = []  # drawn in order: ("rect", x, y, w, h, fill, stroke, radius) / ("text", x, y, string, size, colour, anchor, bold) / ("line", x1, y1, x2, y2, colour, width)
def rect(x, y, w, h, fill, stroke=None, r=0): shapes.append(("rect", x, y, w, h, fill, stroke, r))
def text(x, y, s, size, colour=INK, anchor="start", bold=False): shapes.append(("text", x, y, s, size, colour, anchor, bold))
def line(x1, y1, x2, y2, colour, width=2): shapes.append(("line", x1, y1, x2, y2, colour, width))

rect(0, 0, W, H, "#ffffff")
text(80, 100, TITLE, 54, INK, bold=True)
text(80, 150, SUBTITLE, 28, MUTED)

# bar chart
left, right, top, row_h = 460, 1500, 230, 92
scale = (right - left) / 100
for pct in (0, 25, 50, 75, 100):
    x = left + pct * scale
    line(x, top - 14, x, top + row_h * len(DATA) - 18, GRID)
    text(x, top - 24, f"{pct}%", 22, MUTED, "middle")
for i, (label, value, colour) in enumerate(DATA):
    y = top + i * row_h
    text(left - 24, y + 40, label, 28, INK, "end")
    rect(left, y + 8, max(value * scale, 6), 52, colour, None, 8)
    text(left + value * scale + 16, y + 46, f"{value}%", 30, INK, "start", True)
text(right, top + row_h * len(DATA) + 14, "of one CPU core", 22, MUTED, "end")

# tiles
tile_w, tile_h, gap = 440, 190, 40
ty = 660
for i, (big, small, fill, border) in enumerate(TILES):
    x = 80 + i * (tile_w + gap)
    rect(x, ty, tile_w, tile_h, fill, border, 16)
    text(x + 28, ty + 78, big, 56, INK, bold=True)
    for j, part in enumerate(small.split("\n")):
        text(x + 28, ty + 122 + j * 30, part, 24, INK)
text(80, 880, FOOT, 20, MUTED)

# ---------------------------------------------------------------- PNG (Pillow)
def font(size, bold):
    for p in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf" if bold else "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
              "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf" if bold else "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf"):
        if Path(p).exists(): return ImageFont.truetype(p, int(size * SCALE * 0.9))
    return ImageFont.load_default()

img = Image.new("RGB", (W * SCALE, H * SCALE), "white")
d = ImageDraw.Draw(img)
anchors = {"start": "ls", "middle": "ms", "end": "rs"}
for s in shapes:
    if s[0] == "rect":
        _, x, y, w, h, fill, stroke, r = s
        d.rounded_rectangle([x * SCALE, y * SCALE, (x + w) * SCALE, (y + h) * SCALE], radius=r * SCALE, fill=fill,
                            outline=stroke, width=3 * SCALE if stroke else 0)
    elif s[0] == "line":
        _, x1, y1, x2, y2, colour, width = s
        d.line([x1 * SCALE, y1 * SCALE, x2 * SCALE, y2 * SCALE], fill=colour, width=width * SCALE // 2)
    else:
        _, x, y, string, size, colour, anchor, bold = s
        d.text((x * SCALE, y * SCALE), string, font=font(size, bold), fill=colour, anchor=anchors[anchor])
img.save(OUT / "05-load-test.png")

# ---------------------------------------------------------------- SVG (plain text)
def esc(t): return t.replace("&", "&amp;").replace("<", "&lt;")
parts = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}" font-family="{FONT}">']
for s in shapes:
    if s[0] == "rect":
        _, x, y, w, h, fill, stroke, r = s
        st = f' stroke="{stroke}" stroke-width="3"' if stroke else ""
        parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}"{st}/>')
    elif s[0] == "line":
        _, x1, y1, x2, y2, colour, width = s
        parts.append(f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{colour}" stroke-width="{width / 2}"/>')
    else:
        _, x, y, string, size, colour, anchor, bold = s
        weight = ' font-weight="700"' if bold else ""
        parts.append(f'<text x="{x}" y="{y}" font-size="{size}" fill="{colour}" text-anchor="{anchor}"{weight}>{esc(string)}</text>')
parts.append("</svg>")
(OUT / "05-load-test.svg").write_text("\n".join(parts), encoding="utf-8")
print("wrote", OUT / "05-load-test.png", "and .svg")
