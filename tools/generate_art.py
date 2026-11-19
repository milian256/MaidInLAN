#!/usr/bin/env python3
"""
Generates the placeholder pixel art for MaidInLAN.

Run from anywhere:  python3 tools/generate_art.py      (needs Pillow: pip install pillow)

Every PNG in maid-in-lan/art/ is produced by this script, so the art stays consistent
(one palette, one tile size). You do NOT need to run it to work on the game - the PNGs are
committed. Replace any PNG with hand-drawn art (Aseprite, LibreSprite, Krita...) as long as
you keep the same frame size and frame order, then stop regenerating that file.

Conventions (match the Godot scenes):
  * 3/4 top-down view, square 16 x 16 px floor tiles.
  * Objects show their top face and their front face. Each frame is drawn so that its
    bottom-centre pixel is the point where the object stands on the floor (its "anchor").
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

TILE = 16


def hash01(x, y, seed=0):
    """Deterministic pseudo-random 0..1 for a pixel - keeps noise identical between runs."""
    n = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0


def shade(col, f):
    return (max(0, min(255, int(col[0] * f))), max(0, min(255, int(col[1] * f))),
            max(0, min(255, int(col[2] * f))), col[3])


def rect(img, x0, y0, x1, y1, col):
    """Fill the inclusive pixel rectangle (x0, y0)-(x1, y1). col may be a function (x, y) -> RGBA."""
    px = img.load()
    for y in range(max(0, y0), min(img.size[1] - 1, y1) + 1):
        for x in range(max(0, x0), min(img.size[0] - 1, x1) + 1):
            c_ = col(x, y) if callable(col) else col
            if c_ is not None:
                px[x, y] = c_


def outline_rect(img, x0, y0, x1, y1, col=None):
    d = ImageDraw.Draw(img)
    d.rectangle([x0, y0, x1, y1], outline=col or PAL["outline"])


def box(img, x0, x1, y_top, top_h, front_h, top, front, outline=True, top_fn=None, front_fn=None):
    """A 3/4-view box: a top face (top_h rows) above a front face (front_h rows)."""
    yf = y_top + top_h
    rect(img, x0, y_top, x1, yf - 1, top_fn or top)
    rect(img, x0, yf, x1, yf + front_h - 1, front_fn or front)
    if outline:
        outline_rect(img, x0, y_top, x1, yf + front_h - 1)
        ImageDraw.Draw(img).line([(x0, yf), (x1, yf)], fill=shade(front, 0.7))


def sheet_of(frames, w, h):
    sheet = Image.new("RGBA", (w * len(frames), h), (0, 0, 0, 0))
    for i, f in enumerate(frames):
        sheet.alpha_composite(f, (i * w, 0))
    return sheet


# ---------------------------------------------------------------- floor tiles (16x16)
def floor_tile(fn):
    img = Image.new("RGBA", (TILE, TILE), (0, 0, 0, 0))
    rect(img, 0, 0, TILE - 1, TILE - 1, fn)
    return img


def wood(variant):
    def fn(x, y):
        plank = y // 4
        if y % 4 == 3:
            return PAL["wood_seam"]
        joint = (plank * 5 + variant * 9) % 16
        if x == joint:
            return PAL["wood_seam"]
        base = PAL["wood_a"] if (plank + variant) % 2 == 0 else PAL["wood_b"]
        return shade(base, 0.92) if hash01(x, y, 3 + variant) > 0.93 else base
    return fn


def carpet(variant):
    def fn(x, y):
        if (x + y * 2 + variant * 4) % 8 == 0 and y % 2 == 0:
            return PAL["carpet_dot"]
        return PAL["carpet_dark"] if hash01(x, y, 11 + variant) > 0.9 else PAL["carpet"]
    return fn


def checker(x, y):
    if x % 8 == 7 or y % 8 == 7:
        return PAL["grout"]
    return PAL["tile_a"] if (x // 8 + y // 8) % 2 == 0 else PAL["tile_b"]


def tech(x, y):
    if x == 0 or y == 0:
        return PAL["tech_line"]
    if x == 8 and hash01(x, y, 5) > 0.5:
        return shade(PAL["tech_line"], 0.8)
    return PAL["tech"]


def mat(x, y):
    return PAL["mat_edge"] if x in (0, 15) or y in (0, 15) else PAL["mat"]


def make_floor():
    tiles = [wood(0), wood(1), carpet(0), carpet(1), checker, tech, mat]
    save(sheet_of([floor_tile(f) for f in tiles], TILE, TILE), "tiles/floor.png")


# ---------------------------------------------------------------- walls
# The back wall is 3 tiles (48 px) tall: we see its front face. Side and bottom walls are seen
# from above as thin "cap" strips.
WALL_H = 48


def wall_face(width, deco=None):
    """Draws a back-wall strip `width` px wide and 48 px tall."""
    img = Image.new("RGBA", (width, WALL_H), (0, 0, 0, 0))

    def fn(x, y):
        if y < 4:
            return PAL["wall_cap"]
        if y == 4:
            return PAL["outline"]
        if y >= WALL_H - 3:
            return PAL["base"]
        col = PAL["wainscot_l"] if y >= WALL_H - 15 else PAL["wall_l"]
        if y == WALL_H - 16:
            col = PAL["trim"]
        if y < WALL_H - 16 and x % 16 == 15:
            col = shade(col, 0.92)  # subtle panel seams
        if deco:
            d = deco(x, y, width)
            if d is not None:
                col = d
        return col
    rect(img, 0, 0, width - 1, WALL_H - 1, fn)
    return img


def deco_window(x, y, w):
    if 4 <= x <= w - 5 and 9 <= y <= 30:
        if x in (4, w - 5) or y in (9, 30) or x in (w // 2 - 1, w // 2):
            return PAL["base"]
        t = (y - 10) / 20
        sky = tuple(int(PAL["sky_top"][i] * (1 - t) + PAL["sky_bot"][i] * t) for i in range(3)) + (255,)
        skyline = 30 - 7 * hash01((x - 4) // 4, 1, 7)
        if y > skyline:
            return PAL["lit"] if hash01(x, y, 9) > 0.8 else PAL["city"]
        if hash01(x, y, 2) > 0.985:
            return PAL["white"]
        return sky
    return None


def deco_poster(x, y, w):
    if 3 <= x <= 12 and 10 <= y <= 27:
        if x in (3, 12) or y in (10, 27):
            return PAL["base"]
        if y < 13:
            return PAL["neon_cyan"]
        if y > 26 - (5 - abs(x - 7.5)) * 2:
            return PAL["counter_panel"]
        return PAL["orange"]
    return None


def deco_neon(x, y, w):
    cx, cy = w / 2 - 0.5, 19
    xx, yy = (x - cx) / 7.0, -(y - cy) / 7.0
    val = (xx * xx + yy * yy - 1) ** 3 - xx * xx * yy ** 3
    if -0.25 < val < 0.12:
        return PAL["neon_pink"]
    if -0.6 < val < 0.45 and abs(x - cx) < 10:
        return PAL["neon_pink_glow"]
    return None


def deco_door(x, y, w):
    if 3 <= x <= w - 4 and y >= 10:
        if x in (3, w - 4) or y == 10:
            return PAL["base"]
        if 14 <= y <= 22 and 8 <= x <= w - 9:
            return PAL["sky_bot"]
        if x == w // 2:
            return PAL["desk_dark"]  # gap between the two door leaves
        if y == 30 and x in (w // 2 - 3, w // 2 + 2):
            return PAL["orange"]  # handles
        return PAL["desk_side"]
    if w // 2 - 4 <= x <= w // 2 + 3 and 6 <= y <= 8:
        return PAL["green"]  # entrance lamp
    return None


def make_walls():
    """Atlas of 16x16 tiles, 13 columns x 3 rows. See docs/ASSETS.md for the layout."""
    atlas = Image.new("RGBA", (16 * 13, 48), (0, 0, 0, 0))
    atlas.alpha_composite(wall_face(16), (0, 0))                     # col 0: plain
    atlas.alpha_composite(wall_face(32, deco_window), (16, 0))       # col 1-2: window
    atlas.alpha_composite(wall_face(16, deco_poster), (48, 0))       # col 3: poster
    atlas.alpha_composite(wall_face(32, deco_neon), (64, 0))         # col 4-5: neon heart
    atlas.alpha_composite(wall_face(32, deco_door), (96, 0))         # col 6-7: door
    # col 8-12, row 0: side/bottom wall caps seen from above
    cap, edge = PAL["wall_cap"], PAL["outline"]
    side_l = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    rect(side_l, 10, 0, 15, 15, cap); rect(side_l, 15, 0, 15, 15, edge); rect(side_l, 10, 0, 10, 15, edge)
    side_r = side_l.transpose(Image.FLIP_LEFT_RIGHT)
    bottom = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    rect(bottom, 0, 0, 15, 5, cap); rect(bottom, 0, 0, 15, 0, edge); rect(bottom, 0, 5, 15, 5, edge)
    corner_l = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    rect(corner_l, 10, 0, 15, 5, cap); rect(corner_l, 10, 0, 10, 5, edge); rect(corner_l, 10, 5, 15, 5, edge)
    corner_r = corner_l.transpose(Image.FLIP_LEFT_RIGHT)
    for i, t in enumerate([side_l, side_r, bottom, corner_l, corner_r]):
        atlas.alpha_composite(t, (16 * (8 + i), 0))
    save(atlas, "tiles/walls.png")


# ---------------------------------------------------------------- furniture
# Every frame is drawn so that the bottom-centre pixel is where the object stands on the floor.

def screen_pattern(kind, frame):
    def fn(x, y):
        if kind == "off":
            return PAL["screen_off"]
        if kind == "broken":
            if y % 3 == 0 and 2 < (x + y) % 9 < 7:
                return PAL["white"]
            return PAL["screen_blue"]
        # a tiny "game": sky, hills, a little hero that moves between frames
        if y > 13:
            return c("6bdc7a") if (x + frame) % 3 else c("4fae5c")
        if y > 11:
            return c("e0864a") if hash01(x, 1, 3) > 0.5 else c("6bdc7a")
        if (x - 10 - frame) in (0, 1) and y in (10, 11):
            return PAL["neon_pink"]
        return c("3fa7d6") if y > 7 else c("5fd3ff")
    return fn


def draw_station(kind, frame, level=1):
    """level 1 = basic, 2 = RGB setup (light strip, glowing keys), 3 = pro rig (gold accents, underglow)."""
    img = Image.new("RGBA", (32, 40), (0, 0, 0, 0))
    if level >= 3 and kind != "off":
        rect(img, 4, 34, 27, 39, (170, 80, 255, 70))  # purple underglow on the floor
    # legs, then desk (top face + front panel)
    rect(img, 2, 33, 3, 39, PAL["desk_dark"]); rect(img, 28, 33, 29, 39, PAL["desk_dark"])
    box(img, 1, 30, 22, 8, 4, PAL["desk_top"], PAL["desk_side"])
    # PC tower on the right with RGB stripe
    box(img, 25, 30, 9, 2, 13, PAL["metal_light"], PAL["metal"],
        front_fn=lambda x, y: (PAL["neon_pink"] if kind != "off" and x == 27 else PAL["metal"]))
    # monitor: stand, bezel, screen
    rect(img, 13, 18, 16, 23, PAL["metal_dark"])
    rect(img, 10, 23, 19, 24, PAL["metal_dark"])
    box(img, 3, 23, 2, 1, 16, PAL["metal_light"], PAL["metal_dark"])
    rect(img, 5, 5, 21, 16, lambda x, y: screen_pattern(kind, frame)(x - 5, y - 4))
    # keyboard + mouse on the desk
    rect(img, 7, 26, 20, 28, lambda x, y: PAL["neon_cyan"] if kind == "ok" and (x + y + frame) % 4 == 0
         else PAL["metal"])
    outline_rect(img, 7, 26, 20, 28, PAL["metal_dark"])
    rect(img, 23, 26, 24, 28, PAL["metal_light"])
    if level >= 2:
        # light strip along the desk edge, alternating cyan/pink
        rect(img, 2, 31, 29, 31, lambda x, y: (PAL["neon_cyan"] if x % 4 < 2 else PAL["neon_pink"]) if kind != "off"
             else PAL["desk_dark"])
    if level >= 3:
        rect(img, 4, 2, 22, 2, PAL["yellow"])     # gold monitor top
        rect(img, 26, 12, 29, 12, PAL["yellow"])  # gold tower band
        rect(img, 26, 18, 29, 18, PAL["yellow"])
    return img


def make_station():
    # rows = upgrade level 1..3; columns = game A, game B, broken, off
    sheet = Image.new("RGBA", (32 * 4, 40 * 3), (0, 0, 0, 0))
    for level in (1, 2, 3):
        frames = [draw_station("ok", 0, level), draw_station("ok", 2, level),
                  draw_station("broken", 0, level), draw_station("off", 0, level)]
        sheet.alpha_composite(sheet_of(frames, 32, 40), (0, 40 * (level - 1)))
    save(sheet, "objects/station.png")

    # gaming chair seen from behind (the customer sits facing the monitor, away from us)
    chair = Image.new("RGBA", (16, 20), (0, 0, 0, 0))
    rect(chair, 7, 15, 8, 17, PAL["metal_dark"])                  # gas spring
    rect(chair, 2, 18, 13, 19, PAL["metal_dark"])                 # wheel base
    rect(chair, 1, 13, 14, 15, PAL["chair_side"])                 # seat edges / armrests
    outline_rect(chair, 1, 13, 14, 15)
    rect(chair, 3, 7, 12, 14, lambda x, y: PAL["orange"] if x in (5, 10) and y > 7 else
         (shade(PAL["chair"], 1.3) if y == 7 else PAL["chair"]))  # backrest with racing stripes
    outline_rect(chair, 3, 7, 12, 14)
    save(chair, "objects/chair.png")


def make_counter():
    def base():
        img = Image.new("RGBA", (16, 32), (0, 0, 0, 0))
        box(img, 0, 15, 10, 9, 13, PAL["counter_top"], PAL["counter_panel"], outline=False)
        rect(img, 0, 19, 15, 19, PAL["orange"])                     # warm light strip
        rect(img, 0, 20, 15, 20, PAL["orange_dark"])
        rect(img, 0, 31, 15, 31, PAL["counter_panel_dark"])
        rect(img, 0, 10, 15, 10, shade(PAL["counter_top"], 1.15))
        return img

    frames = []
    img = base()  # 0: plain
    frames.append(img)
    img = base()  # 1: coffee machine
    box(img, 2, 12, 1, 2, 12, PAL["steel"], PAL["steel_dark"])
    rect(img, 6, 11, 8, 13, PAL["white"])
    rect(img, 4, 4, 10, 5, PAL["metal_dark"])
    frames.append(img)
    img = base()  # 2: soda fountain
    box(img, 2, 13, 2, 2, 11, PAL["metal_light"], PAL["metal"],
        front_fn=lambda x, y: [PAL["red"], PAL["neon_cyan"], PAL["yellow"]][(x - 2) // 4 % 3] if 5 <= y <= 8 else PAL["metal"])
    frames.append(img)
    img = base()  # 3: snack display
    box(img, 1, 14, 4, 2, 10, c("cfe6f2"), c("a9d0e2"),
        front_fn=lambda x, y: [PAL["orange"], PAL["red"], PAL["yellow"], PAL["leaf"]][(x // 3) % 4] if y >= 9 else c("a9d0e2"))
    frames.append(img)
    save(sheet_of(frames, 16, 32), "objects/counter.png")


def draw_rack(router, leds):
    img = Image.new("RGBA", (16, 40), (0, 0, 0, 0))
    led_cols = {"a": [PAL["green"], PAL["neon_cyan"]], "b": [PAL["neon_cyan"], PAL["green"]],
                "bad": [PAL["red"], PAL["metal_dark"]]}[leds]

    def front(x, y):
        if y % 5 == 0:
            return PAL["metal_dark"]
        if y % 5 == 2 and x % 3 == 0:
            return led_cols[(x // 3 + y // 5) % 2]
        return PAL["metal"]
    box(img, 1, 14, 6, 3, 33, PAL["metal_light"], PAL["metal"], front_fn=front)
    if router:
        box(img, 3, 12, 2, 2, 3, PAL["metal_dark"], PAL["metal_dark"],
            front_fn=lambda x, y: led_cols[0] if x % 2 == 0 else PAL["metal_dark"])
        for ax in (4, 11):
            rect(img, ax, 0, ax, 2, PAL["outline"])
            img.putpixel((ax, 0), led_cols[0])
    return img


def make_rack():
    frames = [draw_rack(False, "a"), draw_rack(False, "b"), draw_rack(True, "a"), draw_rack(True, "b"),
              draw_rack(True, "bad")]
    save(sheet_of(frames, 16, 40), "objects/rack.png")


def make_decor():
    frames = []
    for col in (c("7a5aa8"), c("d9773b")):  # 0, 1: beanbags
        img = Image.new("RGBA", (32, 40), (0, 0, 0, 0))
        d = ImageDraw.Draw(img)
        d.ellipse([7, 26, 24, 39], fill=shade(col, 0.75), outline=PAL["outline"])
        d.ellipse([9, 26, 22, 35], fill=col)
        d.ellipse([12, 27, 16, 30], fill=shade(col, 1.2))
        frames.append(img)
    img = Image.new("RGBA", (32, 40), (0, 0, 0, 0))  # 2: low table with controller + drink
    rect(img, 7, 35, 8, 39, PAL["desk_dark"]); rect(img, 23, 35, 24, 39, PAL["desk_dark"])
    box(img, 5, 26, 27, 6, 3, PAL["desk_top"], PAL["desk_side"])
    rect(img, 10, 28, 15, 30, PAL["metal"]); rect(img, 9, 29, 9, 29, PAL["metal"]); rect(img, 16, 29, 16, 29, PAL["metal"])
    rect(img, 20, 25, 22, 30, PAL["red"]); rect(img, 20, 25, 22, 25, PAL["white"])
    frames.append(img)
    img = Image.new("RGBA", (32, 40), (0, 0, 0, 0))  # 3: plant
    box(img, 11, 20, 30, 2, 8, shade(PAL["pot"], 1.15), PAL["pot"])
    d = ImageDraw.Draw(img)
    for (x, y, r, col) in [(12, 22, 5, PAL["leaf_dark"]), (19, 21, 5, PAL["leaf_dark"]), (16, 16, 6, PAL["leaf"]),
                           (11, 18, 4, PAL["leaf"]), (21, 25, 3, PAL["leaf"])]:
        d.ellipse([x - r, y - r, x + r, y + r], fill=col)
    frames.append(img)
    img = Image.new("RGBA", (32, 40), (0, 0, 0, 0))  # 4: vending machine (front faces us)

    def vend(x, y):
        if 8 <= y <= 25 and 7 <= x <= 20:
            if y % 4 == 0:
                return c("cfe6f2")
            return [PAL["red"], PAL["neon_cyan"], PAL["yellow"], PAL["leaf"]][((x // 3) + (y // 4)) % 4]
        if 29 <= y <= 32 and 8 <= x <= 19:
            return PAL["metal_dark"]
        if 22 <= x <= 24 and 12 <= y <= 18:
            return PAL["metal_dark"]
        return c("c45b8c")
    box(img, 5, 26, 0, 4, 36, c("d97aa6"), c("c45b8c"), front_fn=vend)
    frames.append(img)
    img = Image.new("RGBA", (32, 40), (0, 0, 0, 0))  # 5: arcade cabinet

    def cabinet_front(x, y):
        if 2 <= y <= 5 and 8 <= x <= 23:
            return PAL["neon_pink"] if (x + y) % 3 else PAL["yellow"]       # marquee
        if 8 <= y <= 19 and 9 <= x <= 22:
            return screen_pattern("ok", 1)(x - 9, y - 6)                    # game screen
        if 22 <= y <= 24 and 9 <= x <= 22:
            return PAL["metal_dark"]                                         # control panel
        if y == 23 and x in (12, 18):
            return PAL["red"]                                                # buttons
        return c("4a2b7a")
    box(img, 6, 25, 0, 2, 38, c("6a4aa8"), c("4a2b7a"), front_fn=cabinet_front)
    frames.append(img)
    save(sheet_of(frames, 32, 40), "objects/decor.png")

    # dashed outline with a "+" = an empty building slot (shown in build mode)
    marker = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    dash = (255, 215, 94, 200)
    for i in range(32):
        if (i // 3) % 2 == 0:
            for (x, y) in [(i, 0), (i, 31), (0, i), (31, i)]:
                marker.putpixel((x, y), dash)
    rect(marker, 15, 10, 16, 21, dash)
    rect(marker, 10, 15, 21, 16, dash)
    save(marker, "ui/slot_marker.png")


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
EMPLOYEE_SIDE = [  # facing right; flipped in Godot for left
    "................",
    "................",
    ".....ooooo......",
    "....oHHHHHo.....",
    "...oaaaaaaao....",
    "...ohhhhhhho....",
    "...ohhhssssso...",
    "...ohhhssseso...",
    "...ohhhssssso...",
    "....ohhsmsso....",
    ".....oSSSo......",
    ".....oddwo......",
    "....odddwwo.....",
    "....osddwwo.....",
    "....osddwwo.....",
    "....oSdwawo.....",
    "....oddwwwo.....",
    "....oDdwwwo.....",
    "...oDDDwwwwo....",
    "...oDDDDDDDo....",
    "....ooooooo.....",
    ".....olo.lo.....",
    ".....obbobbo....",
    ".....oooooo.....",
]
CUSTOMER_SIDE = [
    "................",
    "................",
    ".....ooooo......",
    "....ohhhhho.....",
    "...ohhhhhhho....",
    "...ohhhhhhho....",
    "...ohhhssssso...",
    "...ohhhssseso...",
    "...ohhhssssso...",
    "....ohhsmsso....",
    ".....okSSko.....",
    "....occkkcco....",
    "....occcccco....",
    "....oCccccco....",
    "....oCccccco....",
    "....oCcccsco....",
    "....oCccccco....",
    "....oCCCCCCo....",
    "....ojjjjjjo....",
    "....ojjjjjjo....",
    "....ojjoojjo....",
    ".....ojo.ojo....",
    ".....obbo.obbo..",
    ".....oooo.oooo..",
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
    # employees: columns = front, back, side (faces right)
    # rows = player 1 (teal), player 2 (pink), hired server, hired technician
    employees = [
        char_palette(c("4a2c2a"), c("6b3e35"), c("2b3a67"), c("1f2a4d"), c("3fd0c9")),
        char_palette(c("d9c27a"), c("efdc9c"), c("4a2b5c"), c("361f44"), c("ff5fa2")),
        # row 2: hired server (maroon uniform, orange headband)
        char_palette(c("b5532d"), c("d9763f"), c("5c2a3a"), c("421e2a"), c("ffb347")),
        # row 3: hired technician (blue overalls, yellow cap band, grey shirt instead of apron)
        char_palette(c("2b1d1a"), c("4a3530"), c("2f4f7a"), c("223a5c"), c("ffd75e"), apron=c("8a96aa")),
    ]
    sheet = Image.new("RGBA", (16 * 3, 24 * len(employees)), (0, 0, 0, 0))
    for r, pal in enumerate(employees):
        for col, rows in enumerate([EMPLOYEE_FRONT, EMPLOYEE_BACK, EMPLOYEE_SIDE]):
            sheet.alpha_composite(sprite_from_map(rows, pal), (col * 16, r * 24))
    save(sheet, "characters/employee.png")

    # customers: columns = front, back, side, sitting (from behind) · rows = look variants
    looks = [
        (c("2b1d1a"), c("d9773b"), c("a8582a")),
        (c("8a5a2b"), c("5f9e6e"), c("437a52")),
        (c("d9c27a"), c("4a78c2"), c("355a96")),
        (c("3a2f5c"), c("c45b8c"), c("963f69")),
        (c("1c1a26"), c("2b2a3a"), c("d9a93b")),  # row 4: "pro gamer" (black + gold)
    ]
    sheet = Image.new("RGBA", (16 * 4, 24 * len(looks)), (0, 0, 0, 0))
    for r, (hair, main, dark) in enumerate(looks):
        pal = char_palette(hair, hair, main, dark, main)
        for col, rows in enumerate([CUSTOMER_FRONT, CUSTOMER_BACK, CUSTOMER_SIDE, CUSTOMER_SITTING]):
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
    "energy": [
        "....oooo....",
        "...owwwwo...",
        "...okkkko...",
        "...okkgko...",
        "...okggko...",
        "...oggkko...",
        "...okggko...",
        "...okgkko...",
        "...okkkko...",
        "...okkkko...",
        "...owwwwo...",
        "....oooo....",
    ],
    "noodles": [
        "........yy..",
        ".......yy...",
        "..w.w.yy....",
        ".w.w.yy.....",
        ".oooooooooo.",
        ".owwwwwwwwo.",
        ".orrrrrrrro.",
        ".owwwwwwwwo.",
        "..owwwwwwo..",
        "..owwwwwwo..",
        "...oooooo...",
        "............",
    ],
    "star": [
        ".....oo.....",
        "....oyyo....",
        "....oyyo....",
        "oooooyyooooo",
        "oyyyyyyyyyyo",
        ".oyyyyyyyyo.",
        "..oyyyyyyo..",
        "..oyyyyyyo..",
        ".oyyyooyyyo.",
        ".oyyo..oyyo.",
        "oyyo....oyyo",
        "ooo......ooo",
    ],
}
ICON_PAL = {
    "o": PAL["outline"], "w": PAL["white"], "b": c("6b3e2a"), "r": PAL["red"], "y": PAL["yellow"],
    "g": PAL["green"], "c": PAL["neon_cyan"], "s": PAL["steel"],
    "k": PAL["metal_dark"],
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
