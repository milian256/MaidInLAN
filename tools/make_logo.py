#!/usr/bin/env python3
"""Draws the MaidInLAN logo: a café cup whose steam is a Wi-Fi signal (pixel art, Python + Pillow).

The cup is described by shapes in a 0..1 square and drawn natively at 16, 32 and 48 px, so small icons stay
sharp instead of being scaled down. Bigger sizes are the 32 px drawing scaled up without smoothing.

    python3 tools/make_logo.py            # writes every file below
    python3 tools/make_logo.py preview D  # also writes a preview sheet into folder D

Writes:
    maid-in-lan/icon.png        256x256 project icon (Godot: application/config/icon)
    maid-in-lan/icon.ico        16-256 px icon for Windows (window icon and the exported .exe)
    maid-in-lan/art/ui/logo.png title-screen logo at 1x (the title screen shows it at 2x)
    docs/logo.png               the same logo, 4x, for the README
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
FONT = ROOT / "maid-in-lan" / "fonts" / "Jersey10-Regular.ttf"
FONT_SIZE = 20  # Jersey 10 is pixel-exact at this size (the old title label used 40 = 2x)


def c(hex_str, alpha=255):
    return tuple(int(hex_str[i:i + 2], 16) for i in (0, 2, 4)) + (alpha,)


# Same colours as tools/generate_art.py and the UI theme
PAL = {
    "outline": c("1c1426"),
    "bg": c("2d2445"), "bg_light": c("3a2f5a"), "bg_edge": c("4f4072"),
    "neon_pink": c("ff5fa2"), "pink_glow": c("a8487a"),
    "neon_cyan": c("4de8ff"), "cyan_glow": c("2f6f88"),
    "white": c("f4ece4"), "white_shade": c("c9bfb7"),
    "coffee": c("6b4226"),
}
CLEAR = (0, 0, 0, 0)


# ---------------------------------------------------------------- icon

def rounded_square(u, v, r=0.2, inset=0.0):
    """Inside a square with rounded corners (u, v in 0..1)."""
    lo, hi = inset, 1 - inset
    if not (lo <= u <= hi and lo <= v <= hi):
        return False
    cx = min(max(u, lo + r), hi - r)
    cy = min(max(v, lo + r), hi - r)
    return (u - cx) ** 2 + (v - cy) ** 2 <= r * r


def paint(img, fn):
    """Calls fn(u, v, x, y, n) for every pixel; it returns a colour or None (leave as it is)."""
    n = img.width
    px = img.load()
    for y in range(n):
        for x in range(n):
            col = fn((x + 0.5) / n, (y + 0.5) / n, x, y, n)
            if col is not None:
                px[x, y] = col


def background(u, v, x, y, n):
    """Dark purple tile: dark outline, lighter rim, a highlight under the top rim."""
    step = 1 / n
    if not rounded_square(u, v, 0.22):
        return None
    if not rounded_square(u, v, 0.22 - step, step):
        return PAL["outline"]
    if n >= 32 and not rounded_square(u, v, 0.22 - 2 * step, 2 * step):
        return PAL["bg_edge"]
    inner = 3 * step if n >= 32 else 2 * step
    return PAL["bg_light"] if not rounded_square(u, v, 0.22 - inner, inner) and v < 0.5 else PAL["bg"]


def cup(u, v, x, y, n):
    """The cup with Wi-Fi steam."""
    s = 1 / n
    big = n >= 32  # from 32 px there is room for three arcs and two-pixel details
    ccx = 0.45  # cup centre
    # Wi-Fi arcs above the cup
    cy = 0.60
    d = math.hypot(u - ccx, v - cy)
    ang = math.degrees(math.atan2(cy - v, u - ccx))
    if 45 <= ang <= 135:
        radii, w = ((0.15, 0.25, 0.35), 0.03) if big else ((0.16, 0.30), 0.045)
        for r in radii:
            if abs(d - r) <= w:
                return PAL["neon_cyan"]
    # saucer
    if 0.15 <= u <= 0.79 and 0.82 <= v <= 0.87:
        return PAL["outline"] if v > 0.87 - s or u < 0.15 + s or u > 0.79 - s else PAL["white_shade"]
    # handle: a thick ring on the right
    hr = math.hypot(u - 0.70, v - 0.69)
    if u > 0.68 and hr <= 0.12:
        if hr > 0.12 - s:
            return PAL["outline"]
        if hr > (0.06 if big else 0.05):
            return PAL["white_shade"]
        if hr > (0.06 if big else 0.05) - s:
            return PAL["outline"]
    # cup body with a rounded bottom
    if 0.60 <= v <= 0.83:
        half = 0.24 if v < 0.75 else 0.24 * math.sqrt(max(0.0, 1 - ((v - 0.75) / 0.09) ** 2))
        if abs(u - ccx) <= half:
            if abs(u - ccx) > half - s or v < 0.60 + s or v > 0.83 - s:
                return PAL["outline"]
            if v < 0.60 + 2 * s:
                return PAL["coffee"]
            if 0.68 <= v <= 0.68 + (2 * s if big else s):
                return PAL["neon_pink"]  # pink band
            return PAL["white"] if u < ccx + half * 0.45 else PAL["white_shade"]
    return None


def icon(n):
    """The icon drawn natively at n x n pixels."""
    img = Image.new("RGBA", (n, n), CLEAR)
    paint(img, background)
    paint(img, cup)
    return img


def scaled(img, factor):
    return img.resize((img.width * factor, img.height * factor), Image.NEAREST)


def icon_sizes():
    """Every size the .ico gets: 16/32/48 drawn natively, the bigger ones scaled up from 32."""
    native = {n: icon(n) for n in (16, 32, 48)}
    return {**native, 64: scaled(native[32], 2), 128: scaled(native[32], 4), 256: scaled(native[32], 8)}


# ---------------------------------------------------------------- logo (icon + name)

def wordmark():
    """'Maid' neon pink, 'In' white (so the I doesn't read as an l), 'LAN' neon cyan; dark outline, soft glow."""
    font = ImageFont.truetype(str(FONT), FONT_SIZE)
    parts = [("Maid", PAL["neon_pink"], PAL["pink_glow"]), ("In", PAL["white"], PAL["white_shade"]),
             ("LAN", PAL["neon_cyan"], PAL["cyan_glow"])]

    # Each part as a 1-bit mask, without smoothing, so every font pixel stays one pixel
    masks = []
    for text, _, _ in parts:
        m = Image.new("1", (200, 40), 0)
        d = ImageDraw.Draw(m)
        d.fontmode = "1"
        d.text((0, 0), text, font=font, fill=1)
        masks.append(m)
    boxes = [m.getbbox() for m in masks]
    top = min(b[1] for b in boxes)
    bottom = max(b[3] for b in boxes)
    gap = 1  # the parts are one word: same letter spacing as inside it
    margin = 2  # room for the outline and the glow
    width = sum(b[2] - b[0] for b in boxes) + gap
    img = Image.new("RGBA", (width + 2 * margin, bottom - top + 2 * margin), CLEAR)

    letters = {}  # pixel -> (fill, glow)
    x0 = margin
    for (_, fill, glow), m, b in zip(parts, masks, boxes):
        mp = m.load()
        for yy in range(b[1], b[3]):
            for xx in range(b[0], b[2]):
                if mp[xx, yy]:
                    letters[(x0 + xx - b[0], margin + yy - top)] = (fill, glow)
        x0 += b[2] - b[0] + gap

    near4 = ((1, 0), (-1, 0), (0, 1), (0, -1))
    near8 = near4 + ((1, 1), (1, -1), (-1, 1), (-1, -1))
    px = img.load()
    for y in range(img.height):
        for x in range(img.width):
            if (x, y) in letters:
                px[x, y] = letters[(x, y)][0]
            elif any((x + dx, y + dy) in letters for dx, dy in near8):
                px[x, y] = PAL["outline"]
    # glow: one more, half-transparent ring around the outline in the letter's glow colour
    for y in range(img.height):
        for x in range(img.width):
            if px[x, y][3] == 0:
                for dx, dy in near4:
                    hit = letters.get((x + 2 * dx, y + 2 * dy))
                    if hit:
                        px[x, y] = hit[1][:3] + (150,)
                        break
    return img


def logo():
    """The 32 px icon with the name centred underneath, at 1x (icon and font share one pixel grid)."""
    ic = icon(32)
    word = wordmark()
    gap = 1
    w = max(ic.width, word.width)
    img = Image.new("RGBA", (w, ic.height + gap + word.height), CLEAR)
    img.alpha_composite(ic, ((w - ic.width) // 2, 0))
    img.alpha_composite(word, ((w - word.width) // 2, ic.height + gap))
    return img


# ---------------------------------------------------------------- output

def build():
    sizes = icon_sizes()
    out = {
        ROOT / "maid-in-lan" / "icon.png": sizes[256],
        ROOT / "maid-in-lan" / "art" / "ui" / "logo.png": logo(),
        ROOT / "docs" / "logo.png": scaled(logo(), 4),
    }
    for path, im in out.items():
        im.save(path)
        print(path.relative_to(ROOT))
    ico = ROOT / "maid-in-lan" / "icon.ico"
    # The largest image is the base; append_images gives the hand-drawn small sizes instead of shrinking it.
    order = sorted(sizes, reverse=True)
    sizes[order[0]].save(ico, sizes=[(n, n) for n in order], append_images=[sizes[n] for n in order[1:]])
    print(ico.relative_to(ROOT))


def preview(out_dir):
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    pad = 16
    lg = scaled(logo(), 2)
    sizes = icon_sizes()
    w = max(pad * 6 + 16 + 32 + 48 + 64 + 128, lg.width + 2 * pad)
    sheet = Image.new("RGBA", (w, pad * 3 + 128 + lg.height), c("19142a"))
    x = pad
    for n in (16, 32, 48, 64, 128):
        sheet.alpha_composite(sizes[n], (x, pad + 128 - n))
        x += n + pad
    sheet.alpha_composite(lg, (pad, pad * 2 + 128))
    sheet.save(out_dir / "logo_preview.png")
    print(out_dir / "logo_preview.png")


if __name__ == "__main__":
    build()
    if len(sys.argv) >= 3 and sys.argv[1] == "preview":
        preview(sys.argv[2])
