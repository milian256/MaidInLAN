#!/usr/bin/env python3
"""
Generates the placeholder pixel art for MaidInLAN.

Run from anywhere:  python3 tools/generate_art.py      (needs Pillow: pip install pillow)

Every PNG in maid-in-lan/art/ is produced by this script, so the art stays consistent
(one palette, one tile size). You do NOT need to run it to work on the game - the PNGs are
committed. Replace any PNG with hand-drawn art (Aseprite, LibreSprite, Krita...) as long as
you keep the same frame size and frame order, then stop regenerating that file.

Conventions (match the Godot scenes):
  * 3/4 top-down view, square 32 x 32 px floor tiles; the back wall is 2 tiles (64 px) tall.
  * Objects show their top face and their front face. Each frame is drawn so that its
    bottom-centre pixel is the point where the object stands on the floor (its "anchor").
  * Characters are NOT made here: see tools/build_characters.py (LPC layers, 64x64 frames).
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
    # floor: "warm oak cafe" theme
    "wood_a": c("b07a4a"), "wood_b": c("a46f42"), "wood_c": c("b98452"), "wood_d": c("9c6a40"),
    "wood_seam": c("7d5233"),
    "carpet": c("8a4a3c"), "carpet_dot": c("9c5a49"), "carpet_dark": c("7c4235"), "carpet_centre": c("c98a5a"),
    "tile_a": c("e8dcc4"), "tile_b": c("cdbf9f"), "grout": c("a89a7c"),
    "tech": c("4a4038"), "tech_line": c("8a6a4a"), "tech_screw": c("c8b89a"),
    "mat": c("6b4a30"), "mat_edge": c("8a6440"),
    "rug": c("7e2f3a"), "rug_dark": c("6a2630"), "rug_border": c("e9d6b0"), "rug_pattern": c("c4924e"),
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


# ---------------------------------------------------------------- 32 px environment
TILE = 32


def gradient(c1, c2, t):
    t = max(0.0, min(1.0, t))
    return tuple(int(c1[i] * (1 - t) + c2[i] * t) for i in range(3)) + (255,)


def ellipse(img, box_, fill, outline=None):
    ImageDraw.Draw(img).ellipse(box_, fill=fill, outline=outline)


def line(img, pts, col, width=1):
    ImageDraw.Draw(img).line(pts, fill=col, width=width)


# ---------------------------------------------------------------- floor tiles (32x32)
# Wood and carpet are drawn as one seamless 128x128 patch (4x4 tiles) each. The level picks the
# piece of the patch that matches each cell's position, so the floor repeats only every 4 tiles
# and planks run across tile borders, instead of every single tile looking the same.
PATCH = 4 * TILE  # 128 px


def floor_tile(fn):
    img = Image.new("RGBA", (TILE, TILE), (0, 0, 0, 0))
    rect(img, 0, 0, TILE - 1, TILE - 1, fn)
    return img


def floor_patch(fn):
    img = Image.new("RGBA", (PATCH, PATCH), (0, 0, 0, 0))
    rect(img, 0, 0, PATCH - 1, PATCH - 1, fn)
    return img


PLANK_H = 8  # px per plank row -> 16 rows in a patch


def _plank_joints(row):
    """Where the planks of one row end. The row wraps around, so the patch tiles seamlessly."""
    first = int(hash01(row, 1, 21) * PATCH)
    joints, x, i = [first], first, 0
    while True:
        x += 36 + int(hash01(row, i, 22) * 52)  # planks 36..87 px long
        i += 1
        if x >= first + PATCH - 30:  # the last plank (which wraps around) stays at least 30 px long
            return sorted(joints)
        joints.append(x % PATCH)


_JOINTS = [_plank_joints(r) for r in range(PATCH // PLANK_H)]
_WOODS = ("wood_a", "wood_b", "wood_c", "wood_d")


def wood_patch(x, y):
    row, yy = y // PLANK_H, y % PLANK_H
    if yy == PLANK_H - 1:
        return PAL["wood_seam"]
    joints = _JOINTS[row]
    if x in joints:
        return PAL["wood_seam"]
    # which plank of the row we are on (planks wrap around the patch edge)
    plank = sum(1 for j in joints if j < x) % len(joints)
    base = PAL[_WOODS[int(hash01(row, plank, 23) * 4)]]
    if yy == 0:
        base = shade(base, 1.08)  # top edge of each plank catches light
    if (x - 1) in joints:
        base = shade(base, 1.1)   # light edge right after a joint
    grain = hash01((x + row * 11) // 6, row, 24 + plank)
    if grain > 0.8 and yy in (2, 5):
        return shade(base, 0.92)  # grain streaks along the plank
    if hash01(x, y, 25) > 0.975:
        return shade(base, 0.88)
    return base


def carpet_patch(x, y):
    # diamond motif every 16 px; 16 divides 128, so the pattern runs on across tile and patch borders
    dx, dy = x % 16 - 8, y % 16 - 8
    if abs(dx) + abs(dy) == 6:
        return PAL["carpet_dot"]
    if abs(dx) + abs(dy) <= 1:
        return PAL["carpet_centre"]
    return PAL["carpet_dark"] if hash01(x, y, 11) > 0.92 else PAL["carpet"]


def checker(x, y):
    if x % 16 == 15 or y % 16 == 15:
        return PAL["grout"]
    base = PAL["tile_a"] if (x // 16 + y // 16) % 2 == 0 else PAL["tile_b"]
    if x % 16 == 0 or y % 16 == 0:
        return shade(base, 1.08)
    return base


def tech(x, y):
    if x in (0, 31) or y in (0, 31):
        return PAL["tech_line"]
    if 10 <= x <= 21 and y in (12, 15, 18):
        return shade(PAL["tech"], 0.7)  # floor vent
    if (x, y) in ((3, 3), (28, 3), (3, 28), (28, 28)):
        return PAL["tech_screw"]
    return PAL["tech"]


def mat(x, y):
    """Door mat, 64x32: two tiles that together make one mat."""
    if x in (0, 63) or y in (0, 31):
        return PAL["outline"]
    if x in (2, 61) or y in (2, 29):
        return PAL["mat_edge"]
    if (y // 3) % 2 == 0 and 4 <= y <= 27:
        return shade(PAL["mat"], 1.1)
    return PAL["mat"]


def make_floor():
    """floor.png (see docs/ASSETS.md): columns 0-3 wood patch, 4-7 carpet patch (4 rows each);
    row 0 of columns 8-11: tiles, tech floor, door mat left, door mat right."""
    sheet = Image.new("RGBA", (12 * TILE, 4 * TILE), (0, 0, 0, 0))
    sheet.alpha_composite(floor_patch(wood_patch), (0, 0))
    sheet.alpha_composite(floor_patch(carpet_patch), (4 * TILE, 0))
    sheet.alpha_composite(floor_tile(checker), (8 * TILE, 0))
    sheet.alpha_composite(floor_tile(tech), (9 * TILE, 0))
    door_mat = Image.new("RGBA", (2 * TILE, TILE), (0, 0, 0, 0))
    rect(door_mat, 0, 0, 2 * TILE - 1, TILE - 1, mat)
    sheet.alpha_composite(door_mat, (10 * TILE, 0))
    save(sheet, "tiles/floor.png")


def make_rug():
    """Lounge rug (160x96), lies flat on the floor: border, fringe on the short sides, a simple pattern."""
    w, h = 160, 96
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))

    def fn(x, y):
        if x < 4 or x > w - 5:  # fringe
            return PAL["rug_border"] if y % 3 != 2 and 6 <= y <= h - 7 else None
        x0 = x - 4
        rw = w - 8
        if y in (0, h - 1) or x0 in (0, rw - 1):
            return PAL["outline"]
        if y in (4, h - 5) or x0 in (4, rw - 5) or y in (1, 2, 3, h - 2, h - 3, h - 4) or x0 in (1, 2, 3, rw - 2, rw - 3, rw - 4):
            return PAL["rug_border"]
        if y in (7, h - 8) or x0 in (7, rw - 8):
            return PAL["rug_pattern"]
        cx, cy = abs(x0 - rw // 2), abs(y - h // 2)
        d = int(cx * 0.6 + cy)          # "diamond distance" from the centre
        if d in (24, 25):
            return PAL["rug_pattern"]   # big diamond outline
        if d in (14, 15):
            return PAL["rug_border"]    # small diamond inside it
        if d < 6:
            return PAL["rug_pattern"]   # centre medallion
        if (x0 + y) % 12 == 0 or (x0 - y) % 12 == 0:
            return PAL["rug_dark"]      # fine woven lattice
        return PAL["rug"]
    rect(img, 0, 0, w - 1, h - 1, fn)
    save(img, "objects/rug.png")


# ---------------------------------------------------------------- walls (back wall: 2 tiles = 64 px tall)
WALL_H = 64


def wall_face(width, deco=None):
    img = Image.new("RGBA", (width, WALL_H), (0, 0, 0, 0))

    def fn(x, y):
        if y < 7:
            return shade(PAL["wall_cap"], 1.15) if y < 2 else PAL["wall_cap"]
        if y == 7:
            return PAL["outline"]
        if y >= WALL_H - 4:
            return PAL["base"] if y > WALL_H - 4 else shade(PAL["base"], 1.4)
        if y >= WALL_H - 22:
            col = PAL["wainscot_l"]
            # inset wainscot panels
            px = x % 32
            if y in (WALL_H - 19, WALL_H - 7) and 3 <= px <= 28:
                col = shade(col, 0.85)
            if px in (3, 28) and WALL_H - 19 <= y <= WALL_H - 7:
                col = shade(col, 0.85)
        else:
            col = PAL["wall_l"]
            if y < 12:
                col = shade(col, 0.9)  # shadow under the cap
            if x % 32 == 31:
                col = shade(col, 0.9)
        if y in (WALL_H - 23, WALL_H - 22):
            col = PAL["trim"] if y == WALL_H - 23 else shade(PAL["trim"], 0.8)
        if deco:
            d = deco(x, y, width)
            if d is not None:
                col = d
        return col
    rect(img, 0, 0, width - 1, WALL_H - 1, fn)
    return img


def deco_window(x, y, w):
    if 6 <= x <= w - 7 and 12 <= y <= 40:
        if x in (6, w - 7) or y in (12, 40) or x == w // 2:
            return PAL["base"]
        if y == 13 or x == 7:
            return PAL["trim"]
        sky = gradient(PAL["sky_top"], PAL["sky_bot"], (y - 13) / 27)
        skyline = 40 - 12 * hash01((x - 6) // 5, 1, 7)
        if y > skyline:
            return PAL["lit"] if (x % 3 == 0 and y % 3 == 0 and hash01(x, y, 9) > 0.5) else PAL["city"]
        if hash01(x, y, 2) > 0.985:
            return PAL["white"]
        if (x - 40) ** 2 + (y - 20) ** 2 < 10 and w == 64:
            return c("f4e7c0")  # the moon
        return sky
    if 4 <= x <= w - 5 and y == 41:
        return PAL["trim"]  # window sill
    return None


def deco_poster(x, y, w):
    if 6 <= x <= 25 and 12 <= y <= 40:
        if x in (6, 25) or y in (12, 40):
            return PAL["base"]
        if y < 18:
            return PAL["neon_cyan"] if not (8 <= x <= 23 and y in (14, 15)) else PAL["base"]  # title bar
        horizon = 38 - (9 - abs(x - 15.5)) * 1.6
        if y > horizon:
            return PAL["counter_panel"]
        if (x - 19) ** 2 + (y - 24) ** 2 < 9:
            return PAL["yellow"]
        return gradient(PAL["orange"], PAL["neon_pink"], (y - 18) / 20)
    return None


def neon_shape(x, y, w, inside):
    """Draws a neon tube along the outline of a shape given by inside(x, y) (with a soft glow)."""
    if inside(x, y) and not all(inside(x + dx, y + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
        return "tube"
    for r in (1, 2):
        if any(inside(x + dx, y + dy) != inside(x, y) for dx in (-r, 0, r) for dy in (-r, 0, r)):
            return "glow" if r == 1 else "halo"
    return None


def deco_neon_heart(x, y, w):
    def inside(px, py):
        xx, yy = (px - w / 2 + 0.5) / 11.0, -(py - 26) / 11.0
        return (xx * xx + yy * yy - 1) ** 3 - xx * xx * yy ** 3 < 0
    kind = neon_shape(x, y, w, inside)
    return {"tube": PAL["neon_pink"], "glow": PAL["neon_pink_glow"], "halo": c("6a3d6a")}.get(kind)


def deco_neon_pad(x, y, w):
    def inside(px, py):
        cx = w / 2
        body = abs(px - cx) <= 14 and 18 <= py <= 32
        left = (px - (cx - 12)) ** 2 + (py - 32) ** 2 <= 30
        right = (px - (cx + 12)) ** 2 + (py - 32) ** 2 <= 30
        return body or left or right
    kind = neon_shape(x, y, w, inside)
    cx = w / 2
    if kind == "tube":
        return PAL["neon_cyan"]
    if abs(x - (cx - 9)) <= 3 and y == 24 or x == cx - 9 and abs(y - 24) <= 3:
        return PAL["neon_cyan"]  # d-pad
    if (x, y) in ((int(cx + 8), 22), (int(cx + 11), 25), (int(cx + 5), 25), (int(cx + 8), 28)):
        return PAL["neon_pink"]  # buttons
    return {"glow": c("2f6f88"), "halo": c("2c4060")}.get(kind)


def deco_door(x, y, w):
    if 4 <= x <= w - 5 and y >= 14:
        if x in (4, w - 5) or y == 14:
            return PAL["base"]
        if x == w // 2 or x == w // 2 - 1:
            return PAL["desk_dark"]  # gap between the two leaves
        if 20 <= y <= 36 and (9 <= x <= w // 2 - 5 or w // 2 + 4 <= x <= w - 10):
            return gradient(PAL["sky_bot"], PAL["sky_top"], (y - 20) / 16)  # glass
        if 42 <= y <= 44 and x in (w // 2 - 4, w // 2 - 3, w // 2 + 2, w // 2 + 3):
            return PAL["yellow"]  # handles
        return PAL["desk_side"] if (x // 3) % 2 else shade(PAL["desk_side"], 1.08)
    if w // 2 - 10 <= x <= w // 2 + 9 and 8 <= y <= 12:
        if y in (8, 12) or x in (w // 2 - 10, w // 2 + 9):
            return PAL["base"]
        return PAL["green"] if (x // 2) % 2 else c("8af0a0")  # "OPEN" sign
    return None


def deco_menu(x, y, w):
    if 6 <= x <= w - 7 and 10 <= y <= 40:
        if x in (6, w - 7) or y in (10, 40):
            return PAL["desk_side"]
        if 13 <= y <= 15:
            return PAL["white"] if 20 <= x <= w - 21 and x % 3 != 2 else c("2a2a2a")  # "MENU"
        row = (y - 18) // 6
        if 0 <= row < 4 and (y - 18) % 6 < 4:
            if 10 <= x <= 13:
                return [PAL["orange"], PAL["red"], PAL["yellow"], PAL["neon_cyan"]][row]  # item icon
            if 16 <= x <= w - 22 and (y - 18) % 6 == 1:
                return c("bcbcbc")  # item name
            if w - 18 <= x <= w - 11 and (y - 18) % 6 == 1:
                return PAL["yellow"]  # price
        return c("2a2a2a")
    return None


def deco_shelf(x, y, w):
    if 3 <= x <= 28 and y == 30:
        return PAL["desk_side"]
    if 3 <= x <= 28 and y == 31:
        return PAL["desk_dark"]
    if 6 <= x <= 11 and 22 <= y <= 29:
        return PAL["pot"] if y >= 25 else (PAL["leaf"] if (x + y) % 2 else PAL["leaf_dark"])
    if 16 <= x <= 19 and 21 <= y <= 29:
        return [PAL["neon_pink"], PAL["yellow"], PAL["neon_cyan"]][(y - 21) // 3]  # game boxes
    if 21 <= x <= 25 and 23 <= y <= 29:
        return c("3fa7d6") if y < 27 else PAL["white"]  # a little figure
    return None


def make_walls():
    """32x32 tiles. Back wall pieces: columns 0-12, rows 0-1 (plain, window x2, poster, neon heart x2,
    door x2, menu board x2, neon gamepad x2, shelf). Wall caps seen from above, row 0: columns 13-17
    (left side, right side, bottom, bottom-left corner, bottom-right corner)."""
    atlas = Image.new("RGBA", (32 * 18, 64), (0, 0, 0, 0))
    col = 0
    for width, deco in [(32, None), (64, deco_window), (32, deco_poster), (64, deco_neon_heart),
                        (64, deco_door), (64, deco_menu), (64, deco_neon_pad), (32, deco_shelf)]:
        atlas.alpha_composite(wall_face(width, deco), (col * 32, 0))
        col += width // 32
    assert col == 13
    cap, edge = PAL["wall_cap"], PAL["outline"]

    def cap_tile(kind):
        t = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
        if kind in ("left", "corner_left"):
            rect(t, 20, 0, 31, 31 if kind == "left" else 11, cap)
            rect(t, 20, 0, 20, 31 if kind == "left" else 11, edge)
            rect(t, 31, 0, 31, 31 if kind == "left" else 11, shade(cap, 0.8))
        if kind in ("bottom", "corner_left", "corner_right"):
            x0, x1 = (20, 31) if kind == "corner_left" else (0, 11) if kind == "corner_right" else (0, 31)
            rect(t, x0, 0, x1, 11, cap)
            rect(t, x0, 11, x1, 11, edge)
            rect(t, x0, 0, x1, 0, shade(cap, 0.8))
        return t
    left = cap_tile("left")
    tiles = [left, left.transpose(Image.FLIP_LEFT_RIGHT), cap_tile("bottom"), cap_tile("corner_left"),
             cap_tile("corner_left").transpose(Image.FLIP_LEFT_RIGHT)]
    for i, t in enumerate(tiles):
        atlas.alpha_composite(t, (32 * (13 + i), 0))
    save(atlas, "tiles/walls.png")


# ---------------------------------------------------------------- furniture
# Every frame is drawn so that its bottom-centre pixel is where the object stands on the floor.

def screen_pattern(kind, frame):
    """A 36x25 screen. x, y are local screen coordinates."""
    def fn(x, y):
        if kind == "off":
            return c("191623") if (x - y) % 13 else c("26223a")  # dark with a faint reflection
        if kind == "broken":
            if 3 <= y <= 7 and 3 <= x <= 7 and (x in (4, 6) and y == 4 or y == 6 and 4 <= x <= 6 or (x, y) == (3, 7) or (x, y) == (7, 7)):
                return PAL["white"]  # ":(" face
            if y in (11, 14, 17, 20) and 3 <= x <= 3 + int(28 * hash01(y, 1, 5)):
                return c("cfd8ff")
            return PAL["screen_blue"]
        # a small platformer: sky, clouds, hills, ground, hero, coin
        if y >= 21:
            return c("8a5a3c") if y > 22 else c("6bdc7a")
        hill = 21 - 6 * abs(((x + frame * 2) % 24) - 12) / 12
        if y > hill + 2:
            return c("3f9e5c")
        hero_x = 10 + frame
        if hero_x <= x <= hero_x + 2 and 17 <= y <= 20:
            return PAL["neon_pink"] if y < 19 else c("2b2a3a")
        if (x - 26) ** 2 + (y - 12 + frame % 2) ** 2 <= 2:
            return PAL["yellow"]
        if 4 <= x - (frame * 3) % 30 <= 9 and 5 <= y <= 6:
            return PAL["white"]
        return gradient(c("5fd3ff"), c("3fa7d6"), y / 20)
    return fn


def draw_station(kind, frame, level=1):
    img = Image.new("RGBA", (64, 96), (0, 0, 0, 0))
    on = kind != "off"
    if level >= 3 and on:
        ellipse(img, [6, 86, 57, 95], fill=(170, 80, 255, 70))  # purple underglow on the floor
    # desk legs, top, front
    for lx in (4, 56):
        rect(img, lx, 84, lx + 3, 95, PAL["desk_dark"])
        rect(img, lx, 84, lx, 95, shade(PAL["desk_dark"], 1.3))
    box(img, 1, 62, 60, 16, 10, PAL["desk_top"], PAL["desk_side"],
        top_fn=lambda x, y: shade(PAL["desk_top"], 1.12) if y == 60 else (PAL["desk_top"] if (x + y * 3) % 23 else shade(PAL["desk_top"], 0.92)))
    rect(img, 22, 78, 41, 83, shade(PAL["desk_side"], 0.85))  # drawer
    rect(img, 30, 80, 33, 80, PAL["metal_light"])
    # PC tower (right) with fan and RGB
    box(img, 50, 60, 34, 4, 36, PAL["metal_light"], PAL["metal"],
        front_fn=lambda x, y: (PAL["neon_pink"] if on and x == 52 else
                               PAL["metal_dark"] if (x - 55) ** 2 + (y - 48) ** 2 <= 9 and not ((x - 55) ** 2 + (y - 48) ** 2 <= 2) else
                               PAL["metal"]))
    if on:
        img.putpixel((57, 66), PAL["green"])  # power LED
    # monitor: foot, neck, bezel, screen
    rect(img, 22, 62, 41, 64, PAL["metal_dark"])
    rect(img, 29, 52, 34, 62, PAL["metal"])
    box(img, 10, 49, 22, 2, 30, PAL["metal_light"], PAL["metal_dark"])
    rect(img, 12, 26, 47, 50, lambda x, y: screen_pattern(kind, frame)(x - 12, y - 26))
    if on:
        rect(img, 12, 26, 47, 26, shade(PAL["metal_dark"], 1.6))  # bezel highlight
    # keyboard + mouse
    rect(img, 16, 66, 44, 71, lambda x, y: (PAL["neon_cyan"] if kind == "ok" and level < 2 and (x + y + frame) % 5 == 0 else
                                             gradient(PAL["neon_pink"], PAL["neon_cyan"], (x - 16) / 28) if on and level >= 2 and (x + y) % 2 == 0 else
                                             PAL["metal"]))
    outline_rect(img, 16, 66, 44, 71, PAL["metal_dark"])
    rect(img, 6, 67, 9, 71, PAL["metal_light"])
    rect(img, 6, 67, 9, 67, PAL["white"])
    # a can of energy drink
    rect(img, 47, 64, 49, 70, PAL["green"])
    rect(img, 47, 64, 49, 64, PAL["steel"])
    if level >= 2:
        rect(img, 2, 76, 61, 76, lambda x, y: (PAL["neon_cyan"] if (x // 3) % 2 else PAL["neon_pink"]) if on else PAL["desk_dark"])
    if level >= 3:
        rect(img, 10, 22, 49, 22, PAL["yellow"])   # gold monitor top
        rect(img, 50, 34, 60, 34, PAL["yellow"])   # gold tower top
        rect(img, 51, 56, 59, 56, PAL["yellow"])
    return img


def make_station():
    # rows = upgrade level 1..3; columns = game A, game B, broken, off
    sheet = Image.new("RGBA", (64 * 4, 96 * 3), (0, 0, 0, 0))
    for level in (1, 2, 3):
        frames = [draw_station("ok", 0, level), draw_station("ok", 3, level),
                  draw_station("broken", 0, level), draw_station("off", 0, level)]
        sheet.alpha_composite(sheet_of(frames, 64, 96), (0, 96 * (level - 1)))
    save(sheet, "objects/station.png")

    # gaming chair seen from behind (the customer sits facing the monitor)
    chair = Image.new("RGBA", (32, 48), (0, 0, 0, 0))
    for wx in (4, 10, 16, 21, 27):
        rect(chair, wx - 1, 45, wx + 1, 47, PAL["outline"])  # wheels
    rect(chair, 4, 42, 27, 44, PAL["metal_dark"])          # star base
    rect(chair, 15, 34, 16, 41, PAL["metal"])              # gas spring
    rect(chair, 3, 28, 28, 34, PAL["chair_side"])          # seat + armrests
    outline_rect(chair, 3, 28, 28, 34)
    rect(chair, 1, 22, 4, 30, PAL["chair_side"])           # armrests
    rect(chair, 27, 22, 30, 30, PAL["chair_side"])
    # a low backrest, so the head and shoulders of the person sitting on it stay visible
    rect(chair, 6, 18, 25, 31, lambda x, y: PAL["orange"] if x in (11, 20) and y > 20 else
         shade(PAL["chair"], 1.25) if y == 18 or x == 6 else PAL["chair"])
    outline_rect(chair, 6, 18, 25, 31)
    rect(chair, 13, 22, 18, 25, PAL["neon_pink"])          # logo
    save(chair, "objects/chair.png")


def make_counter():
    def base():
        img = Image.new("RGBA", (32, 80), (0, 0, 0, 0))
        box(img, 0, 31, 40, 16, 24, PAL["counter_top"], PAL["counter_panel"], outline=False,
            top_fn=lambda x, y: shade(PAL["counter_top"], 1.15) if y in (40, 41) else
            PAL["counter_top"] if (x * 2 + y) % 19 else shade(PAL["counter_top"], 0.93),
            front_fn=lambda x, y: PAL["counter_panel_dark"] if x in (0, 31) or (y - 56) % 12 == 11 else PAL["counter_panel"])
        rect(img, 0, 56, 31, 57, PAL["orange"])        # warm LED strip under the counter top
        rect(img, 0, 58, 31, 58, PAL["orange_dark"])
        rect(img, 0, 79, 31, 79, PAL["outline"])
        return img

    frames = [base()]                                 # 0: plain (pick-up area)
    img = base()                                      # 1: coffee machine
    box(img, 3, 28, 6, 4, 34, PAL["steel"], PAL["steel_dark"],
        front_fn=lambda x, y: PAL["metal_dark"] if 8 <= y <= 18 and 6 <= x <= 25 else
        PAL["neon_cyan"] if y == 12 and 9 <= x <= 14 else PAL["steel_dark"])
    rect(img, 12, 28, 19, 31, PAL["metal_dark"])      # spout
    rect(img, 13, 37, 18, 43, PAL["white"])           # cup
    rect(img, 13, 37, 18, 38, c("6b3e2a"))
    frames.append(img)
    img = base()                                      # 2: soda fountain
    box(img, 2, 29, 10, 4, 30, PAL["metal_light"], PAL["metal"],
        front_fn=lambda x, y: [PAL["red"], PAL["neon_cyan"], PAL["yellow"]][(x - 2) // 9 % 3]
        if 16 <= y <= 24 and (x - 2) % 9 not in (0, 8) else PAL["metal"])
    for nx in (7, 16, 25):
        rect(img, nx - 1, 28, nx, 32, PAL["metal_dark"])
    frames.append(img)
    img = base()                                      # 3: snack display (glass case)
    box(img, 2, 29, 16, 3, 22, c("d8eef8", 255), c("a9d0e2", 255),
        front_fn=lambda x, y: [PAL["orange"], PAL["red"], PAL["yellow"], PAL["leaf"]][(x // 6) % 4]
        if (y - 22) % 7 < 4 and 3 <= x <= 28 else c("bfe0ee"))
    frames.append(img)
    save(sheet_of(frames, 32, 80), "objects/counter.png")


def draw_rack(router, leds):
    img = Image.new("RGBA", (32, 96), (0, 0, 0, 0))
    led_cols = {"a": [PAL["green"], PAL["neon_cyan"]], "b": [PAL["neon_cyan"], PAL["green"]],
                "bad": [PAL["red"], PAL["metal_dark"]]}[leds]

    def front(x, y):
        unit, uy = (y - 24) // 12, (y - 24) % 12
        if uy == 0:
            return PAL["metal_dark"]
        if uy in (3, 4) and 5 <= x <= 26 and x % 4 == 1:
            return led_cols[(x // 4 + unit) % 2]
        if uy in (7, 8, 9) and 5 <= x <= 26 and x % 2 == 0:
            return c("1d1a28")  # vents
        if x in (2, 29):
            return PAL["metal_light"]
        return PAL["metal"]
    box(img, 1, 30, 16, 8, 72, PAL["metal_light"], PAL["metal"], front_fn=front)
    if router:
        box(img, 5, 26, 8, 3, 5, PAL["metal_dark"], PAL["metal_dark"],
            front_fn=lambda x, y: led_cols[0] if x % 3 == 0 and y == 13 else PAL["metal_dark"])
        for ax in (8, 23):
            rect(img, ax, 0, ax, 8, PAL["outline"])
            img.putpixel((ax, 0), led_cols[0])
    return img


def make_rack():
    frames = [draw_rack(False, "a"), draw_rack(False, "b"), draw_rack(True, "a"), draw_rack(True, "b"),
              draw_rack(True, "bad")]
    save(sheet_of(frames, 32, 96), "objects/rack.png")


def make_decor():
    frames = []
    for col in (c("7a5aa8"), c("d9773b")):          # 0, 1: beanbags
        img = Image.new("RGBA", (64, 96), (0, 0, 0, 0))
        ellipse(img, [14, 70, 50, 95], fill=shade(col, 0.7), outline=PAL["outline"])
        ellipse(img, [17, 68, 47, 88], fill=col)
        ellipse(img, [22, 70, 34, 77], fill=shade(col, 1.25))
        line(img, [(30, 78), (40, 86)], shade(col, 0.8))
        frames.append(img)
    img = Image.new("RGBA", (64, 96), (0, 0, 0, 0))  # 2: low table with controller, snacks and a drink
    for lx in (14, 47):
        rect(img, lx, 86, lx + 2, 95, PAL["desk_dark"])
    box(img, 10, 53, 76, 8, 4, PAL["desk_top"], PAL["desk_side"])
    rect(img, 18, 78, 29, 81, PAL["metal"]); rect(img, 16, 79, 17, 80, PAL["metal"]); rect(img, 30, 79, 31, 80, PAL["metal"])
    rect(img, 21, 79, 21, 79, PAL["red"]); rect(img, 26, 79, 26, 79, PAL["neon_cyan"])
    rect(img, 38, 73, 42, 81, PAL["red"]); rect(img, 38, 73, 42, 74, PAL["white"])
    ellipse(img, [44, 77, 51, 82], fill=PAL["yellow"], outline=PAL["orange_dark"])
    frames.append(img)
    img = Image.new("RGBA", (64, 96), (0, 0, 0, 0))  # 3: big plant
    box(img, 22, 41, 76, 4, 16, shade(PAL["pot"], 1.15), PAL["pot"],
        front_fn=lambda x, y: shade(PAL["pot"], 0.85) if y in (80, 81) else PAL["pot"])
    for (x, y, r, col) in [(24, 62, 9, PAL["leaf_dark"]), (40, 60, 9, PAL["leaf_dark"]), (32, 50, 10, PAL["leaf"]),
                           (20, 50, 7, PAL["leaf"]), (44, 48, 7, PAL["leaf"]), (32, 38, 7, shade(PAL["leaf"], 1.15)),
                           (26, 70, 6, PAL["leaf"]), (38, 70, 6, PAL["leaf"])]:
        ellipse(img, [x - r, y - r, x + r, y + r], fill=col)
    for (x0, y0, x1, y1) in [(32, 74, 32, 44), (32, 60, 22, 52), (32, 58, 43, 50)]:
        line(img, [(x0, y0), (x1, y1)], PAL["leaf_dark"])
    frames.append(img)
    img = Image.new("RGBA", (64, 96), (0, 0, 0, 0))  # 4: vending machine

    def vend(x, y):
        if 14 <= x <= 41 and 20 <= y <= 66:  # glass with drinks
            if x in (14, 41) or y in (20, 66):
                return c("cfe6f2")
            if (y - 21) % 9 == 8:
                return c("8fb6cc")
            return [PAL["red"], PAL["neon_cyan"], PAL["yellow"], PAL["leaf"], PAL["orange"]][((x - 15) // 5 + (y - 21) // 9) % 5]
        if 44 <= x <= 49 and 30 <= y <= 50:
            return PAL["metal_dark"] if (y - 30) % 4 else PAL["neon_cyan"]  # buttons
        if 18 <= x <= 37 and 72 <= y <= 80:
            return PAL["metal_dark"]   # output slot
        if y < 18:
            return PAL["neon_pink"] if 16 <= x <= 47 and 8 <= y <= 14 and (x + y) % 3 else c("d97aa6")
        return c("c45b8c")
    box(img, 10, 53, 2, 4, 90, c("e08ab4"), c("c45b8c"), front_fn=vend)
    frames.append(img)
    img = Image.new("RGBA", (64, 96), (0, 0, 0, 0))  # 5: arcade cabinet

    def cabinet(x, y):
        if 14 <= x <= 49 and 6 <= y <= 15:
            return PAL["neon_pink"] if (x + y) % 3 else PAL["yellow"]          # marquee
        if 16 <= x <= 47 and 20 <= y <= 47:
            return screen_pattern("ok", 2)(int((x - 16) * 36 / 32), y - 22)    # screen
        if 14 <= x <= 49 and 52 <= y <= 58:
            return PAL["metal_dark"]                                            # control panel
        if y == 55 and x in (22, 23, 38, 41, 44):
            return PAL["red"] if x < 30 else PAL["neon_cyan"]
        if 26 <= x <= 37 and 70 <= y <= 78:
            return PAL["metal_dark"] if (x + y) % 2 else PAL["yellow"]          # coin slot
        return c("4a2b7a") if x not in (12, 51) else c("6a4aa8")
    box(img, 12, 51, 2, 3, 91, c("6a4aa8"), c("4a2b7a"), front_fn=cabinet)
    frames.append(img)
    save(sheet_of(frames, 64, 96), "objects/decor.png")

    # dashed outlines with a "+" = empty building slots (shown in build mode)
    for size, name in ((64, "slot_marker.png"), (32, "slot_marker_small.png")):
        marker = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        dash = (255, 215, 94, 210)
        for i in range(size):
            if (i // 4) % 2 == 0:
                for (x, y) in [(i, 0), (i, size - 1), (0, i), (size - 1, i)]:
                    marker.putpixel((x, y), dash)
        m = size // 2
        rect(marker, m - 1, m - size // 5, m, m + size // 5 - 1, dash)
        rect(marker, m - size // 5, m - 1, m + size // 5 - 1, m, dash)
        save(marker, "ui/" + name)

    shadow = Image.new("RGBA", (32, 12), (0, 0, 0, 0))
    ellipse(shadow, [1, 1, 30, 10], fill=(10, 6, 20, 90))
    save(shadow, "characters/shadow.png")


# ---------------------------------------------------------------- icons
# 12x12 maps drawn inside 16x16 cells. Order must match IconId in scripts/World/Icons.cs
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
    # ---- maid-café menu (keep the same order as MenuItem / IconId)
    "green_tea": [
        "...w...w....",
        "....w...w...",
        "...w...w....",
        "............",
        "..oooooooo..",
        "..otttttto..",
        "..owwwwwwo..",
        "..owtwwtwo..",
        "..owwwwwwo..",
        "..owwwwwwo..",
        "...owwwwo...",
        "....oooo....",
    ],
    "onigiri": [
        ".....oo.....",
        "....owwo....",
        "...owwwwo...",
        "...owwwwo...",
        "..owwwwwwo..",
        "..owwwwwwo..",
        ".owwwwwwwwo.",
        ".owwkkkkwwo.",
        "owwkkkkkkwwo",
        "owwkkkkkkwwo",
        "owwkkkkkkwwo",
        "oooooooooooo",
    ],
    "beer": [
        "..wwwwww....",
        ".owwwwwwo...",
        ".oaaaaaaoooo",
        ".oaayaaao..o",
        ".oaaaaaao..o",
        ".oaayaaao..o",
        ".oaaaaaao..o",
        ".oaaaayaoooo",
        ".oaaaaaao...",
        ".oaaaaaao...",
        ".oaaaaaao...",
        ".oooooooo...",
    ],
    "lemon_sour": [
        "...oooooo...",
        "..osssssso..",
        "..owwwwwwo..",
        "..owoyyowo..",
        "..oyyyyyyo..",
        "..oyywwyyo..",
        "..oyyyyyyo..",
        "..owoyyowo..",
        "..owwwwwwo..",
        "..okkkkkko..",
        "..osssssso..",
        "...oooooo...",
    ],
    "melon_soda": [
        "......r.....",
        "....owwro...",
        "...owwwwwo..",
        "..oooooooo..",
        "..ollllllo..",
        "..ollllwlo..",
        "..ollllllo..",
        "..olwllllo..",
        "..ollllllo..",
        "...ollllo...",
        "....oooo....",
        "...oooooo...",
    ],
    "heart_latte": [
        "............",
        "...oooooo...",
        "..obbbbbbo..",
        ".obwwbbwwbo.",
        ".obwwwwwwbo.",
        ".obbwwwwbbo.",
        ".obbbwwbbbo.",
        "..obbbbbbo..",
        "...oooooo...",
        ".osssssssso.",
        "..oooooooo..",
        "............",
    ],
    "omurice": [
        "............",
        "............",
        "...oooooo...",
        "..oyyyyyyo..",
        ".oyrryrryyo.",
        ".oyrrrrryyo.",
        ".oyyrrryyyo.",
        "..oyyryyyo..",
        "...oooooo...",
        "owwwwwwwwwwo",
        ".oooooooooo.",
        "............",
    ],
    "strawberry_cake": [
        "......oo....",
        ".....orro...",
        "....orrrro..",
        ".oooooooooo.",
        ".owwwwwwwwo.",
        ".oyyyyyyyyo.",
        ".orrrrrrrro.",
        ".oyyyyyyyyo.",
        ".owwwwwwwwo.",
        ".oyyyyyyyyo.",
        ".oooooooooo.",
        "............",
    ],
    "parfait": [
        ".....rr.....",
        "....owwo....",
        "...owwwwo...",
        "..oooooooo..",
        "..owwwwwwo..",
        "..oppppppo..",
        "..oyyyyyyo..",
        "..obbbbbbo..",
        "...owwwwo...",
        "....oooo....",
        ".....oo.....",
        "...oooooo...",
    ],
}
ICON_PAL = {
    "o": PAL["outline"], "w": PAL["white"], "b": c("6b3e2a"), "r": PAL["red"], "y": PAL["yellow"],
    "g": PAL["green"], "c": PAL["neon_cyan"], "s": PAL["steel"],
    "k": PAL["metal_dark"], "t": c("7fb069"), "a": PAL["orange"], "l": c("9be36b"), "p": PAL["neon_pink"],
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
    make_rug()
    make_walls()
    make_station()
    make_counter()
    make_rack()
    make_decor()
    make_icons()
    # Characters come from tools/build_characters.py (LPC layers).
