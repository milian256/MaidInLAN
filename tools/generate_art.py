#!/usr/bin/env python3
"""
Generates the placeholder pixel art for MaidInLAN.

Run from anywhere:  python3 tools/generate_art.py      (needs Pillow: pip install pillow)

Every PNG in maid-in-lan/art/ is produced by this script, so the art stays consistent
(one palette, one tile size). You do NOT need to run it to work on the game - the PNGs are
committed. Replace any PNG with hand-drawn art (Aseprite, LibreSprite, Krita...) as long as
you keep the same frame size and frame order, then stop regenerating that file.

Conventions (match the Godot scenes):
  * Isometric tile: 32 x 16 px (2:1 diamond).
  * Furniture images are 32 px wide; the centre of the floor cell they stand on (their
    "anchor") is 8 px above the bottom edge of the image.
  * Character frames are 16 x 24 px; the feet are at pixel (8, 23).
"""
import math
import os

from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(ROOT, "..", "maid-in-lan", "art"))


def c(hex_str, alpha=255):
    h = hex_str.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), alpha)


# ---------------------------------------------------------------- palette
PAL = {
    "outline": c("1c1426"),
    "wood_a": c("6e4c3a"), "wood_b": c("644434"), "wood_seam": c("4d3329"),
    "carpet": c("3a2d57"), "carpet_dot": c("46376a"), "carpet_dark": c("33284d"),
    "tile_a": c("5b4e70"), "tile_b": c("4d4162"), "grout": c("41375a"),
    "tech": c("292536"), "tech_line": c("35506a"),
    "mat": c("5c2f3c"), "mat_edge": c("74404c"),
    "wall_l": c("4f4072"), "wall_r": c("433662"), "wall_cap": c("7a64a8"),
    "wainscot_l": c("3c3058"), "wainscot_r": c("342a4d"), "trim": c("6d5a96"),
    "base": c("261e38"),
    "sky_top": c("1b2149"), "sky_bot": c("33417e"), "city": c("151530"), "lit": c("ffcf6b"),
    "neon_pink": c("ff5fa2"), "neon_pink_glow": c("a8487a"), "neon_cyan": c("4de8ff"),
    "orange": c("ffb347"), "orange_dark": c("c97c2e"),
    "desk_top": c("8a5a3c"), "desk_side": c("5e3d2a"), "desk_dark": c("4a3022"),
    "metal_dark": c("23202e"), "metal": c("34314a"), "metal_light": c("4a4766"),
    "screen_off": c("15131d"), "screen_blue": c("2b5fd9"),
    "chair": c("3b2f5a"), "chair_side": c("2c2344"),
    "counter_top": c("a0704a"), "counter_panel": c("4b3a6e"), "counter_panel_dark": c("3d2f5c"),
    "steel": c("9aa0b5"), "steel_dark": c("6d7290"),
    "green": c("6bdc7a"), "red": c("ff4d5e"), "yellow": c("ffd75e"),
    "leaf": c("5f9e6e"), "leaf_dark": c("3f7a52"), "pot": c("b0623c"),
    "white": c("f4ece4"), "white_shade": c("c9bfb7"),
}

TILE_W, TILE_H = 32, 16


def hash01(x, y, seed=0):
    """Deterministic pseudo-random 0..1 for a pixel - keeps noise identical between runs."""
    n = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0


# ---------------------------------------------------------------- iso helpers
def iso(ax, ay, u, v, z=0.0):
    """Project floor coordinates (u, v in cells, z in px up) to image pixels around anchor."""
    return (ax + (u - v) * TILE_W / 2, ay + (u + v) * TILE_H / 2 - z)


def poly_mask(size, pts):
    mask = Image.new("1", size, 0)
    ImageDraw.Draw(mask).polygon([(round(x), round(y)) for x, y in pts], fill=1)
    return mask


def fill_poly(img, pts, color_fn):
    """Fill a polygon; color_fn(x, y) -> RGBA or a fixed RGBA tuple."""
    mask = poly_mask(img.size, pts)
    px = img.load()
    mk = mask.load()
    for y in range(img.size[1]):
        for x in range(img.size[0]):
            if mk[x, y]:
                col = color_fn(x, y) if callable(color_fn) else color_fn
                if col is not None:
                    px[x, y] = col


def outline_poly(img, pts, color):
    d = ImageDraw.Draw(img)
    pts = [(round(x), round(y)) for x, y in pts]
    d.line(pts + [pts[0]], fill=color, width=1)


def iso_box(img, ax, ay, u0, v0, u1, v1, z0, z1, top, left, right,
            outline=PAL["outline"], left_fn=None, right_fn=None, top_fn=None):
    """Draw an axis-aligned box. 'left' is the face looking down-left, 'right' looks down-right."""
    t = [iso(ax, ay, u0, v0, z1), iso(ax, ay, u1, v0, z1), iso(ax, ay, u1, v1, z1), iso(ax, ay, u0, v1, z1)]
    r = [iso(ax, ay, u1, v0, z1), iso(ax, ay, u1, v1, z1), iso(ax, ay, u1, v1, z0), iso(ax, ay, u1, v0, z0)]
    l = [iso(ax, ay, u0, v1, z1), iso(ax, ay, u1, v1, z1), iso(ax, ay, u1, v1, z0), iso(ax, ay, u0, v1, z0)]
    fill_poly(img, l, left_fn or left)
    fill_poly(img, r, right_fn or right)
    fill_poly(img, t, top_fn or top)
    if outline:
        outline_poly(img, [t[0], t[1], r[3], r[2], l[3], t[3]], outline)
    return t, l, r


def shade(col, f):
    return (max(0, min(255, int(col[0] * f))), max(0, min(255, int(col[1] * f))),
            max(0, min(255, int(col[2] * f))), col[3])


# ---------------------------------------------------------------- floor tiles
def floor_tile(fn):
    img = Image.new("RGBA", (TILE_W, TILE_H), (0, 0, 0, 0))
    for y in range(TILE_H):
        for x in range(TILE_W):
            px, py = x + 0.5 - 16, y + 0.5 - 8
            if abs(px) / 16 + abs(py) / 8 <= 1.04:
                u = (px / 16 + py / 8) / 2  # -0.5 .. 0.5 across the tile
                v = (py / 8 - px / 16) / 2
                img.putpixel((x, y), fn(u, v, x, y))
    return img


def wood(variant):
    def fn(u, v, x, y):
        plank = math.floor((v + 0.5) * 3 - 1e-6)
        f = (v + 0.5) * 3 - plank
        if f < 0.12:
            return PAL["wood_seam"]
        # plank butt joint, offset per plank
        joint = ((plank * 0.37 + variant * 0.5) % 1.0) - 0.5
        if abs(u - joint) < 0.035:
            return PAL["wood_seam"]
        base = PAL["wood_a"] if (plank + variant) % 2 == 0 else PAL["wood_b"]
        if hash01(x, y, 3 + variant) > 0.93:
            return shade(base, 0.9)
        return base
    return fn


def carpet(variant):
    def fn(u, v, x, y):
        if (x + 2 * y + variant * 4) % 8 == 0 and y % 2 == 0:
            return PAL["carpet_dot"]
        if hash01(x, y, 11 + variant) > 0.9:
            return PAL["carpet_dark"]
        return PAL["carpet"]
    return fn


def checker(u, v, x, y):
    if abs(u) < 0.03 or abs(v) < 0.03 or abs(u) > 0.47 or abs(v) > 0.47:
        return PAL["grout"]
    return PAL["tile_a"] if (u < 0) != (v < 0) else PAL["tile_b"]


def tech(u, v, x, y):
    if abs(u) > 0.45 or abs(v) > 0.45:
        return PAL["tech_line"]
    if abs(u) < 0.03 and hash01(x, y, 5) > 0.5:
        return shade(PAL["tech_line"], 0.8)
    return PAL["tech"]


def mat(u, v, x, y):
    if abs(u) > 0.4 or abs(v) > 0.4:
        return PAL["mat_edge"]
    return PAL["mat"]


def make_floor():
    tiles = [wood(0), wood(1), carpet(0), carpet(1), checker, tech, mat]
    sheet = Image.new("RGBA", (TILE_W * len(tiles), TILE_H), (0, 0, 0, 0))
    for i, fn in enumerate(tiles):
        sheet.alpha_composite(floor_tile(fn), (i * TILE_W, 0))
    save(sheet, "tiles/floor.png")


# ---------------------------------------------------------------- walls
WALL_H = 48
WALL_IMG_H = WALL_H + TILE_H  # 64


def wall_tile(side_left, side_right, deco_left=None, deco_right=None):
    """side_*: draw the left (upper-left edge) / right (upper-right edge) wall face."""
    img = Image.new("RGBA", (TILE_W, WALL_IMG_H), (0, 0, 0, 0))
    px = img.load()
    for x in range(TILE_W):
        for y in range(WALL_IMG_H):
            if side_left and x < 16:
                y_floor = 56 - x / 2  # line from (0,56) to (16,48)
                h = y_floor - (y + 0.5)  # height above floor
                s = (x + 0.5) / 16
                if 0 <= h <= WALL_H:
                    px[x, y] = wall_pixel(h, s, True, deco_left, x, y)
            if side_right and x >= 16:
                y_floor = 48 + (x - 16) / 2
                h = y_floor - (y + 0.5)
                s = (x - 16 + 0.5) / 16
                if 0 <= h <= WALL_H:
                    px[x, y] = wall_pixel(h, s, False, deco_right, x, y)
    return img


def wall_pixel(h, s, is_left, deco, x, y):
    face = PAL["wall_l"] if is_left else PAL["wall_r"]
    wain = PAL["wainscot_l"] if is_left else PAL["wainscot_r"]
    if h > WALL_H - 2:
        return PAL["wall_cap"]
    if h < 2.5:
        return PAL["base"]
    col = wain if h < 15 else face
    if 15 <= h < 16:
        col = PAL["trim"]
    if deco:
        dc = deco(h, s, x, y)
        if dc is not None:
            col = dc
    return col


def deco_window(h, s, x, y):
    if 0.18 <= s <= 0.82 and 19 <= h <= 41:
        if s < 0.25 or s > 0.75 or h < 21 or h > 39 or abs(s - 0.5) < 0.04:
            return PAL["base"]
        t = (h - 21) / 18
        sky = tuple(int(PAL["sky_bot"][i] * (1 - t) + PAL["sky_top"][i] * t) for i in range(3)) + (255,)
        bh = 21 + 7 * hash01(int(s * 6), 1, 7)  # skyline height per "building"
        if h < bh:
            return PAL["lit"] if hash01(x, y, 9) > 0.8 else PAL["city"]
        if hash01(x, y, 2) > 0.985:
            return PAL["white"]
        return sky
    return None


def deco_poster(h, s, x, y):
    if 0.25 <= s <= 0.75 and 20 <= h <= 38:
        if s < 0.31 or s > 0.69 or h < 21.5 or h > 36.5:
            return PAL["base"]
        # a little "game" poster: orange sky, purple mountain, cyan title bar
        if h > 33:
            return PAL["neon_cyan"]
        if h < 21 + (0.5 - abs(s - 0.5)) * 30:
            return PAL["counter_panel"]
        return PAL["orange"]
    return None


def deco_neon(h, s, x, y):
    # neon heart outline - the café's sign
    cx, cy = 0.5, 30
    dx, dy = (s - cx) * 16, h - cy
    # implicit heart curve
    xx, yy = dx / 6.5, dy / 6.5
    val = (xx * xx + yy * yy - 1) ** 3 - xx * xx * yy ** 3
    if -0.28 < val < 0.14:
        return PAL["neon_pink"]
    if -0.6 < val < 0.5 and abs(dx) < 10:
        return PAL["neon_pink_glow"]
    return None


def deco_door(h, s, x, y):
    if 0.12 <= s <= 0.88 and h <= 38:
        if s < 0.18 or s > 0.82 or h > 36:
            return PAL["base"]
        if 22 <= h <= 32 and 0.3 <= s <= 0.7:
            return PAL["sky_bot"]  # door window
        if abs(s - 0.68) < 0.04 and 14 <= h <= 17:
            return PAL["orange"]  # handle
        return PAL["desk_side"]
    if 0.35 <= s <= 0.65 and 40 <= h <= 43:
        return PAL["green"]  # entrance lamp
    return None


def make_walls():
    # atlas order: 0 L plain, 1 L poster, 2 L window, 3 L door, 4 R plain, 5 R window,
    #              6 R neon, 7 R poster, 8 corner
    tiles = [
        wall_tile(True, False), wall_tile(True, False, deco_left=deco_poster),
        wall_tile(True, False, deco_left=deco_window), wall_tile(True, False, deco_left=deco_door),
        wall_tile(False, True), wall_tile(False, True, deco_right=deco_window),
        wall_tile(False, True, deco_right=deco_neon), wall_tile(False, True, deco_right=deco_poster),
        wall_tile(True, True),
    ]
    sheet = Image.new("RGBA", (TILE_W * len(tiles), WALL_IMG_H), (0, 0, 0, 0))
    for i, t in enumerate(tiles):
        sheet.alpha_composite(t, (i * TILE_W, 0))
    save(sheet, "tiles/walls.png")


# ---------------------------------------------------------------- furniture
def canvas(h):
    img = Image.new("RGBA", (32, h), (0, 0, 0, 0))
    return img, 16, h - 8  # image, anchor x, anchor y


def screen_pattern(kind, frame):
    def fn(x, y):
        if kind == "off":
            return PAL["screen_off"]
        if kind == "broken":
            if (y + x // 2) % 3 == 0 and hash01(x, y, 4) > 0.3:
                return PAL["white"]
            return PAL["screen_blue"]
        # "game" screen: sky + ground band + a blinking sprite
        band = (y + frame) % 6
        if band < 2:
            return c("3fa7d6")
        if band < 4:
            return c("5fd3ff") if hash01(x, y + frame, 8) > 0.5 else c("3fa7d6")
        return c("6bdc7a") if (x + frame) % 2 == 0 else c("e0864a")
    return fn


def draw_desk(kind, frame):
    img, ax, ay = canvas(48)
    # legs
    for (u, v) in [(0.32, -0.4), (0.32, 0.38), (-0.38, 0.38)]:
        iso_box(img, ax, ay, u - 0.04, v - 0.04, u + 0.04, v + 0.04, 0, 9,
                PAL["desk_dark"], PAL["desk_dark"], PAL["desk_dark"], outline=None)
    iso_box(img, ax, ay, -0.42, -0.46, 0.38, 0.46, 9, 12, PAL["desk_top"], PAL["desk_side"], PAL["desk_dark"])
    # PC tower with RGB stripe
    def tower_right(x, y):
        return PAL["neon_cyan"] if y % 4 == 0 else PAL["metal"]
    iso_box(img, ax, ay, -0.4, 0.2, -0.12, 0.42, 12, 25, PAL["metal_light"], PAL["metal"], PAL["metal_dark"],
            left_fn=lambda x, y: PAL["neon_pink"] if (kind != "off" and y % 3 == 0) else PAL["metal"])
    # keyboard
    iso_box(img, ax, ay, 0.0, -0.3, 0.14, 0.12, 12, 13, PAL["metal_light"], PAL["metal_dark"], PAL["metal_dark"],
            outline=None,
            top_fn=lambda x, y: PAL["neon_cyan"] if (kind == "ok" and hash01(x, y, frame) > 0.75) else PAL["metal"])
    # monitor stand + screen (screen = the face looking down-right, towards the chair)
    iso_box(img, ax, ay, -0.3, -0.06, -0.24, 0.0, 12, 16, PAL["metal"], PAL["metal"], PAL["metal_dark"], outline=None)
    t, l, r = iso_box(img, ax, ay, -0.34, -0.4, -0.26, 0.16, 16, 31,
                      PAL["metal_dark"], PAL["metal_dark"], PAL["metal_dark"])
    # inset screen area
    inset = [iso(ax, ay, -0.26, -0.34, 29.5), iso(ax, ay, -0.26, 0.1, 29.5),
             iso(ax, ay, -0.26, 0.1, 18), iso(ax, ay, -0.26, -0.34, 18)]
    fill_poly(img, inset, screen_pattern(kind, frame))
    return img


def make_station():
    frames = [draw_desk("ok", 0), draw_desk("ok", 2), draw_desk("broken", 0), draw_desk("off", 0)]
    sheet = Image.new("RGBA", (32 * len(frames), 48), (0, 0, 0, 0))
    for i, f in enumerate(frames):
        sheet.alpha_composite(f, (i * 32, 0))
    save(sheet, "objects/station.png")

    img, ax, ay = canvas(32)
    iso_box(img, ax, ay, -0.04, -0.04, 0.04, 0.04, 0, 6, PAL["metal_dark"], PAL["metal_dark"], PAL["metal_dark"],
            outline=None)
    iso_box(img, ax, ay, -0.24, -0.24, 0.22, 0.24, 5, 8, PAL["chair"], PAL["chair_side"], PAL["chair_side"])
    # backrest on the side facing the viewer (customer sits facing the desk = up-left)
    iso_box(img, ax, ay, 0.18, -0.22, 0.3, 0.22, 8, 17, PAL["chair"], PAL["chair_side"], PAL["chair"],
            right_fn=lambda x, y: PAL["orange"] if y % 5 == 0 else PAL["chair"])
    save(img, "objects/chair.png")


def make_counter():
    def base(img, ax, ay):
        def panel(x, y):
            return PAL["orange"] if (y - (ay - 13)) < 1 + (x - ax) / 2 + 0.5 and (y - (ay - 14)) >= (x - ax) / 2 - 0.5 \
                else PAL["counter_panel"]
        iso_box(img, ax, ay, -0.5, -0.42, 0.5, 0.36, 0, 15, PAL["counter_top"], PAL["counter_panel"],
                PAL["counter_panel_dark"])
        # warm light strip under the counter top on the customer side
        strip = [iso(ax, ay, -0.5, 0.36, 13), iso(ax, ay, 0.5, 0.36, 13),
                 iso(ax, ay, 0.5, 0.36, 12), iso(ax, ay, -0.5, 0.36, 12)]
        fill_poly(img, strip, PAL["orange"])
        outline_poly(img, strip, PAL["orange"])

    frames = []
    # 0: plain (tip jar)
    img, ax, ay = canvas(56)
    base(img, ax, ay)
    iso_box(img, ax, ay, -0.12, -0.1, 0.06, 0.08, 15, 21, c("8fd3e8", 255), c("6fb3c8"), c("5f9fb8"))
    frames.append(img)
    # 1: coffee machine
    img, ax, ay = canvas(56)
    base(img, ax, ay)
    iso_box(img, ax, ay, -0.38, -0.3, 0.05, 0.22, 15, 34, PAL["steel"], PAL["steel_dark"], PAL["metal"])
    iso_box(img, ax, ay, -0.08, -0.12, 0.08, 0.04, 15, 19, PAL["white"], PAL["white_shade"], PAL["white_shade"])
    iso_box(img, ax, ay, -0.3, -0.25, 0.0, 0.18, 34, 36, PAL["metal_dark"], PAL["metal_dark"], PAL["metal_dark"],
            outline=None)
    frames.append(img)
    # 2: soda fountain
    img, ax, ay = canvas(56)
    base(img, ax, ay)
    iso_box(img, ax, ay, -0.35, -0.32, 0.02, 0.28, 15, 33, PAL["metal_light"], PAL["metal"], PAL["metal_dark"],
            left_fn=lambda x, y: [PAL["red"], PAL["neon_cyan"], PAL["yellow"]][(x // 4) % 3]
            if 20 <= (ay - y) <= 28 else PAL["metal"])
    frames.append(img)
    # 3: snack display (glass case with colourful bags)
    img, ax, ay = canvas(56)
    base(img, ax, ay)
    iso_box(img, ax, ay, -0.36, -0.3, 0.3, 0.26, 15, 27, c("cfe6f2"),
            None, c("8fb6cc"),
            left_fn=lambda x, y: [PAL["orange"], PAL["red"], PAL["yellow"], PAL["leaf"]][(x // 3) % 4]
            if (ay - y) < 24 else c("a9d0e2"))
    frames.append(img)
    sheet = Image.new("RGBA", (32 * len(frames), 56), (0, 0, 0, 0))
    for i, f in enumerate(frames):
        sheet.alpha_composite(f, (i * 32, 0))
    save(sheet, "objects/counter.png")


def draw_rack(router, leds_state):
    img, ax, ay = canvas(64)
    led_colors = {"a": [PAL["green"], PAL["neon_cyan"]], "b": [PAL["neon_cyan"], PAL["green"]],
                  "bad": [PAL["red"], PAL["metal_dark"]]}[leds_state]

    def front(x, y):
        hh = ay - y
        if hh % 6 == 0:
            return PAL["metal_dark"]
        if hh % 6 == 3 and (x % 4 == 1):
            return led_colors[(x // 4 + hh // 6) % 2]
        return PAL["metal"]
    iso_box(img, ax, ay, -0.36, -0.36, 0.36, 0.36, 0, 40, PAL["metal_light"], PAL["metal"], PAL["metal_dark"],
            left_fn=front)
    if router:
        iso_box(img, ax, ay, -0.28, -0.28, 0.28, 0.28, 40, 44, PAL["metal_dark"], PAL["metal_dark"],
                PAL["metal_dark"],
                left_fn=lambda x, y: led_colors[0] if x % 3 == 0 else PAL["metal_dark"])
        d = ImageDraw.Draw(img)
        for u in (-0.15, 0.15):
            x0, y0 = iso(ax, ay, u, 0.0, 44)
            d.line([(round(x0), round(y0)), (round(x0), round(y0) - 7)], fill=PAL["outline"])
            img.putpixel((round(x0), round(y0) - 8), led_colors[0])
    return img


def make_rack():
    frames = [draw_rack(False, "a"), draw_rack(False, "b"), draw_rack(True, "a"), draw_rack(True, "b"),
              draw_rack(True, "bad")]
    sheet = Image.new("RGBA", (32 * len(frames), 64), (0, 0, 0, 0))
    for i, f in enumerate(frames):
        sheet.alpha_composite(f, (i * 32, 0))
    save(sheet, "objects/rack.png")


def make_decor():
    frames = []
    # 0, 1: beanbags
    for col in (c("7a5aa8"), c("d9773b")):
        img, ax, ay = canvas(56)
        d = ImageDraw.Draw(img)
        d.ellipse([ax - 11, ay - 12, ax + 11, ay + 4], fill=shade(col, 0.75), outline=PAL["outline"])
        d.ellipse([ax - 9, ay - 14, ax + 8, ay - 2], fill=col)
        d.ellipse([ax - 5, ay - 13, ax + 1, ay - 9], fill=shade(col, 1.2))
        frames.append(img)
    # 2: low table with a controller and a drink
    img, ax, ay = canvas(56)
    iso_box(img, ax, ay, -0.32, -0.32, 0.32, 0.32, 0, 7, PAL["desk_top"], PAL["desk_side"], PAL["desk_dark"])
    iso_box(img, ax, ay, -0.12, -0.05, 0.08, 0.12, 7, 9, PAL["metal_light"], PAL["metal"], PAL["metal"],
            outline=None)
    iso_box(img, ax, ay, 0.12, -0.2, 0.2, -0.12, 7, 12, PAL["red"], shade(PAL["red"], 0.7), shade(PAL["red"], 0.6),
            outline=None)
    frames.append(img)
    # 3: plant
    img, ax, ay = canvas(56)
    iso_box(img, ax, ay, -0.2, -0.2, 0.2, 0.2, 0, 9, shade(PAL["pot"], 1.15), PAL["pot"], shade(PAL["pot"], 0.75))
    d = ImageDraw.Draw(img)
    for (dx, dy, r, col) in [(-4, -16, 6, PAL["leaf_dark"]), (4, -18, 6, PAL["leaf_dark"]),
                             (0, -24, 6, PAL["leaf"]), (-5, -21, 4, PAL["leaf"]), (5, -13, 4, PAL["leaf"])]:
        d.ellipse([ax + dx - r, ay + dy - r, ax + dx + r, ay + dy + r], fill=col)
    frames.append(img)
    # 4: vending machine (front looks down-right)
    img, ax, ay = canvas(56)

    def vend_front(x, y):
        hh = ay - y
        if 22 < hh < 38:
            return [PAL["red"], PAL["neon_cyan"], PAL["yellow"], PAL["leaf"]][((x // 3) + (hh // 4)) % 4] \
                if hh % 4 != 0 else c("cfe6f2")
        if 8 < hh < 13:
            return PAL["metal_dark"]
        return c("c45b8c")
    iso_box(img, ax, ay, -0.36, -0.36, 0.3, 0.36, 0, 40, c("d97aa6"), c("a84a78"), None, right_fn=vend_front)
    frames.append(img)
    sheet = Image.new("RGBA", (32 * len(frames), 56), (0, 0, 0, 0))
    for i, f in enumerate(frames):
        sheet.alpha_composite(f, (i * 32, 0))
    save(sheet, "objects/decor.png")


# ---------------------------------------------------------------- characters
EMPLOYEE_FRONT = [
    "................",
    "................",
    ".....oooooo.....",
    "....oHHHHHHo....",
    "...oaaaaaaaao...",
    "...ohhhhhhhho...",
    "...ohssssssho...",
    "...ohsessesho...",
    "...ohssssssho...",
    "....ossmmsso....",
    ".....oSSSSo.....",
    "....oddwwddo....",
    "...odddwwdddo...",
    "..osdwwwwwwdso..",
    "..osdwwwwwwdso..",
    "..oSdwwaawwdSo..",
    "...odwwwwwwdo...",
    "...oDwwwwwwDo...",
    "..oDDwwwwwwDDo..",
    "..oDDDDDDDDDDo..",
    "...oooooooooo...",
    "....olo..olo....",
    "...obbo..obbo...",
    "...oooo..oooo...",
]
EMPLOYEE_BACK = [
    "................",
    "................",
    ".....oooooo.....",
    "....oHHHHHHo....",
    "...oaaaaaaaao...",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "....ohhhhhho....",
    ".....oSSSSo.....",
    "....oddddddo....",
    "...oddddddddo...",
    "..osddddddddso..",
    "..osddwaawddso..",
    "..oSdddwwdddSo..",
    "...oddddddddo...",
    "...oDDDDDDDDo...",
    "..oDDDDDDDDDDo..",
    "..oDDDDDDDDDDo..",
    "...oooooooooo...",
    "....olo..olo....",
    "...obbo..obbo...",
    "...oooo..oooo...",
]
CUSTOMER_FRONT = [
    "................",
    "................",
    ".....oooooo.....",
    "....ohhhhhho....",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "...ohssssssho...",
    "...ohsessesho...",
    "....osssssso....",
    "....ossmmsso....",
    "....okSSSSko....",
    "...occkkkkcco...",
    "..occccccccco...",
    "..oCccccccccCo..",
    "..oCccCCCCccCo..",
    "..oCccccccccCo..",
    "..osccccccccso..",
    "...oCCCCCCCCo...",
    "...ojjjjjjjjo...",
    "...ojjjjjjjjo...",
    "...ojjjoojjjo...",
    "...ojjo..ojjo...",
    "...obbo..obbo...",
    "...oooo..oooo...",
]
CUSTOMER_BACK = [
    "................",
    "................",
    ".....oooooo.....",
    "....ohhhhhho....",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "...ohhhhhhhho...",
    "....ohhhhhho....",
    "....ohhhhhho....",
    "....okSSSSko....",
    "...occCCCCcco...",
    "..occcCCCCccco..",
    "..oCccccccccCo..",
    "..oCccccccccCo..",
    "..oCccccccccCo..",
    "..osccccccccso..",
    "...oCCCCCCCCo...",
    "...ojjjjjjjjo...",
    "...ojjjjjjjjo...",
    "...ojjjoojjjo...",
    "...ojjo..ojjo...",
    "...obbo..obbo...",
    "...oooo..oooo...",
]
CUSTOMER_SITTING = [  # seen from behind, wearing headphones; hips at row 16
    "................",
    "................",
    "................",
    ".....oooooo.....",
    "....okkkkkko....",
    "...ohhhhhhhho...",
    "..okhhhhhhhhko..",
    "..okhhhhhhhhko..",
    "...ohhhhhhhho...",
    "....ohhhhhho....",
    ".....oSSSSo.....",
    "...occCCCCcco...",
    "..occcCCCCccco..",
    "..occcccccccco..",
    "..occcccccccco..",
    "..occcccccccco..",
    "...occcccccco...",
    "...oooooooooo...",
    "................",
    "................",
    "................",
    "................",
    "................",
    "................",
]


def sprite_from_map(rows, palette):
    img = Image.new("RGBA", (16, 24), (0, 0, 0, 0))
    assert len(rows) == 24, len(rows)
    for y, row in enumerate(rows):
        assert len(row) == 16, (y, row, len(row))
        for x, ch in enumerate(row):
            if ch != ".":
                img.putpixel((x, y), palette[ch])
    return img


def char_palette(hair, hair_light, main, main_dark, accent, apron=PAL["white"]):
    return {
        "o": PAL["outline"], "s": c("f2c6a0"), "S": c("d79f7f"), "e": PAL["outline"], "m": c("c0706a"),
        "h": hair, "H": hair_light, "a": accent, "d": main, "D": main_dark, "w": apron,
        "c": main, "C": main_dark, "k": c("2b2a3a"), "j": c("3e4d78"), "l": c("2a2233"), "b": c("3a2a30"),
    }


def make_characters():
    # employees: row 0 = player 1 (teal accents), row 1 = player 2 (pink) for future co-op
    employees = [
        char_palette(c("4a2c2a"), c("6b3e35"), c("2b3a67"), c("1f2a4d"), c("3fd0c9")),
        char_palette(c("d9c27a"), c("efdc9c"), c("4a2b5c"), c("361f44"), c("ff5fa2")),
    ]
    sheet = Image.new("RGBA", (16 * 2, 24 * len(employees)), (0, 0, 0, 0))
    for r, pal in enumerate(employees):
        sheet.alpha_composite(sprite_from_map(EMPLOYEE_FRONT, pal), (0, r * 24))
        sheet.alpha_composite(sprite_from_map(EMPLOYEE_BACK, pal), (16, r * 24))
    save(sheet, "characters/employee.png")

    # customers: rows = look variants; columns = standing front, standing back, sitting (back)
    looks = [
        (c("2b1d1a"), c("d9773b"), c("a8582a")),
        (c("8a5a2b"), c("5f9e6e"), c("437a52")),
        (c("d9c27a"), c("4a78c2"), c("355a96")),
        (c("3a2f5c"), c("c45b8c"), c("963f69")),
    ]
    sheet = Image.new("RGBA", (16 * 3, 24 * len(looks)), (0, 0, 0, 0))
    for r, (hair, main, dark) in enumerate(looks):
        pal = char_palette(hair, hair, main, dark, main)
        for col, rows in enumerate([CUSTOMER_FRONT, CUSTOMER_BACK, CUSTOMER_SITTING]):
            sheet.alpha_composite(sprite_from_map(rows, pal), (col * 16, r * 24))
    save(sheet, "characters/customers.png")

    shadow = Image.new("RGBA", (16, 8), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).ellipse([1, 1, 14, 6], fill=(10, 6, 20, 90))
    save(shadow, "characters/shadow.png")


# ---------------------------------------------------------------- icons
# 12x12 maps drawn inside 16x16 cells. Order must match scripts/World/IconId.cs
ICONS = {
    "coffee": [
        "...w...w....",
        "....w...w...",
        "...w...w....",
        "............",
        ".oooooooo...",
        ".owwwwwwoooo",
        ".obbbbbbo..o",
        ".owwwwwwo..o",
        ".owwwwwwoooo",
        ".owwwwwwo...",
        "..owwwwo....",
        "...oooo.....",
    ],
    "soda": [
        "......o.....",
        ".....o......",
        "..ooooooo...",
        "..owwwwwo...",
        "..orrrrro...",
        "..orrrrro...",
        "..owwwwwo...",
        "..orrrrro...",
        "..orrrrro...",
        "..orrrrro...",
        "...orrro....",
        "...ooooo....",
    ],
    "chips": [
        "..oooooooo..",
        "..oyyyyyyo..",
        "..oyooooyo..",
        "..oyorroyo..",
        "..oyorroyo..",
        "..oyooooyo..",
        "..oyyyyyyo..",
        "..oyyyyyyo..",
        "..oyyrryyo..",
        "..oyyyyyyo..",
        "..oyyyyyyo..",
        "..oooooooo..",
    ],
    "exclaim": [
        ".....oo.....",
        "....oyyo....",
        "....oyyo....",
        "....oyyo....",
        "....oyyo....",
        "....oyyo....",
        ".....yy.....",
        ".....oo.....",
        "............",
        ".....oo.....",
        "....oyyo....",
        ".....oo.....",
    ],
    "wrench": [
        "......oooo..",
        ".....ossso..",
        "....osso....",
        "....oso..oo.",
        "....osso.oso",
        "...osssssso.",
        "..ossssooo..",
        ".ossso......",
        "ossso.......",
        "osso........",
        ".oo.........",
        "............",
    ],
    "heart": [
        "............",
        "..ooo..ooo..",
        ".orrro.orrro",
        ".orwrrorrrro",
        ".orwrrrrrrro",
        ".orrrrrrrrro",
        "..orrrrrrro.",
        "...orrrrro..",
        "....orrro...",
        ".....oro....",
        "......o.....",
        "............",
    ],
    "angry": [
        "...oooooo...",
        "..orrrrrro..",
        ".orrrrrrrro.",
        "orroorroorro",
        "orrrorrorrro",
        "orrrrrrrrrro",
        "orrrrrrrrrro",
        "orrroooorrro",
        "orrorrrrorro",
        ".orrrrrrrro.",
        "..orrrrrro..",
        "...oooooo...",
    ],
    "coin": [
        "...oooooo...",
        "..oyyyyyyo..",
        ".oyywwyyyyo.",
        ".oywyyoyyyo.",
        ".oyyyoooyyo.",
        ".oyyyoyyyyo.",
        ".oyyyoooyyo.",
        ".oyyyyyoyyo.",
        ".oyyyoooyyo.",
        ".oyyyyoyyyo.",
        "..oyyyyyyo..",
        "...oooooo...",
    ],
    "wifi_ok": [
        "............",
        "...gggggg...",
        ".gg......gg.",
        "g...gggg...g",
        "...g....g...",
        "..g.gggg.g..",
        "....g..g....",
        "............",
        ".....gg.....",
        ".....gg.....",
        "............",
        "............",
    ],
    "wifi_bad": [
        "r..........r",
        ".r.gggg...r.",
        ".grr....rrg.",
        "g...rggr...g",
        "...g.rr.g...",
        "..g.rggr.g..",
        "....r..r....",
        "...r....r...",
        "..r..gg..r..",
        ".r...gg...r.",
        "r..........r",
        "............",
    ],
    "clock": [
        "...oooooo...",
        "..owwwwwwo..",
        ".owwwwowwwo.",
        "owwwwwowwwwo",
        "owwwwwowwwwo",
        "owwwwwowwwwo",
        "owwwwwoooowo",
        "owwwwwwwwwwo",
        "owwwwwwwwwwo",
        ".owwwwwwwwo.",
        "..owwwwwwo..",
        "...oooooo...",
    ],
    "pc": [
        "oooooooooooo",
        "occcccccccco",
        "occcccccccco",
        "occgcccccrco",
        "occcccccccco",
        "occcccccccco",
        "oooooooooooo",
        ".....oo.....",
        ".....oo.....",
        "...oooooo...",
        "............",
        "............",
    ],
    "hourglass": [
        "oooooooooo..",
        ".owwwwwwo...",
        ".oyyyyyyo...",
        "..oyyyyo....",
        "...oyyo.....",
        "....oo......",
        "...owwo.....",
        "..owwywo....",
        ".owwyyywo...",
        ".oyyyyyyo...",
        "oooooooooo..",
        "............",
    ],
    "check": [
        "............",
        "..........gg",
        ".........ggo",
        "........ggo.",
        ".......ggo..",
        "gg....ggo...",
        "ogg..ggo....",
        ".oggggo.....",
        "..oggo......",
        "...oo.......",
        "............",
        "............",
    ],
    "person": [
        "....oooo....",
        "...owwwwo...",
        "...owwwwo...",
        "...owwwwo...",
        "....oooo....",
        "..oooooooo..",
        ".owwwwwwwwo.",
        ".owwwwwwwwo.",
        ".owwwwwwwwo.",
        ".owwwwwwwwo.",
        "............",
        "............",
    ],
}
ICON_PAL = {
    "o": PAL["outline"], "w": PAL["white"], "b": c("6b3e2a"), "r": PAL["red"], "y": PAL["yellow"],
    "g": PAL["green"], "c": PAL["neon_cyan"], "s": PAL["steel"],
}


def make_icons():
    names = list(ICONS.keys())
    sheet = Image.new("RGBA", (16 * len(names), 16), (0, 0, 0, 0))
    for i, name in enumerate(names):
        rows = ICONS[name]
        assert len(rows) == 12, name
        for y, row in enumerate(rows):
            assert len(row) == 12, (name, y, row)
            for x, ch in enumerate(row):
                if ch != ".":
                    sheet.putpixel((i * 16 + 2 + x, 2 + y), ICON_PAL[ch])
    save(sheet, "ui/icons.png")
    print("icon order:", ", ".join(names))

    # speech bubble (20x20) - the icon is drawn on top of it, centred at (10, 8)
    bub = Image.new("RGBA", (20, 20), (0, 0, 0, 0))
    d = ImageDraw.Draw(bub)
    d.rounded_rectangle([0, 0, 19, 16], radius=4, fill=PAL["white"], outline=PAL["outline"])
    d.polygon([(7, 16), (12, 16), (9, 19)], fill=PAL["white"])
    d.line([(7, 16), (9, 19), (12, 16)], fill=PAL["outline"])
    save(bub, "ui/bubble.png")


def save(img, rel):
    path = os.path.join(OUT, rel)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save(path)
    print("wrote", os.path.relpath(path, os.path.join(ROOT, "..")))


if __name__ == "__main__":
    make_floor()
    make_walls()
    make_station()
    make_counter()
    make_rack()
    make_decor()
    make_characters()
    make_icons()
