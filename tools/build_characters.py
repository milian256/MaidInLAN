#!/usr/bin/env python3
"""
Builds the character sprite sheets from the Universal LPC Spritesheet Character Generator
(https://github.com/LiberatedPixelCup/Universal-LPC-Spritesheet-Character-Generator).

Run:  python3 tools/build_characters.py        (needs Pillow and an internet connection the first time)

What it does
  1. Downloads the layer images it needs (body, head, hair, clothes...) into tools/.lpc_cache/.
  2. Recolours each layer with the generator's own palettes (skin, hair, cloth colours).
  3. Stacks the layers in the right order and writes our sheets to maid-in-lan/art/characters/.
  4. Writes docs/CREDITS.md with every author and licence of the layers used.

Only layers that may be used under CC0 or OGA-BY (attribution only) are used here, so the result
must be credited (docs/CREDITS.md) but has no share-alike requirement. Check the licence list in
the output before adding new layers.

Sheet layout (64x64 frames, 9 columns), rows per look:
  employee.png  : 4 rows per look  -> walk up, left, down, right   (looks: player 1, player 2, server, technician)
  customers.png : 8 rows per look  -> walk up/left/down/right, then sit up/left/down/right (3 sit frames)
"""
import json
import os
import urllib.request

from PIL import Image

REPO_RAW = "https://raw.githubusercontent.com/LiberatedPixelCup/Universal-LPC-Spritesheet-Character-Generator/master/"
ROOT = os.path.dirname(os.path.abspath(__file__))
CACHE = os.path.join(ROOT, ".lpc_cache")
OUT = os.path.normpath(os.path.join(ROOT, "..", "maid-in-lan", "art", "characters"))
CREDITS_FILE = os.path.normpath(os.path.join(ROOT, "..", "docs", "CREDITS.md"))

FRAME = 64
COLUMNS = 9
ALLOWED_LICENSES = ("CC0", "OGA-BY 3.0", "OGA-BY 3.0+")

# Layer definitions (paths inside sheet_definitions/ of the generator repository)
BODY = "body/body"
HEAD_MALE = "head/heads/human/heads_human_male"
HEAD_FEMALE = "head/heads/human/heads_human_female"
TSHIRT = "torso/shirts/shortsleeve/torso_clothes_tshirt"
LONGSLEEVE = "torso/shirts/longsleeve/torso_clothes_longsleeve"
PANTS = "legs/pants/legs_pants"
SKIRT = "legs/skirts/legs_skirts_plain"
SHOES = "feet/shoes/feet_shoes_basic"
APRON = "torso/aprons/torso_aprons_apron"
HEADBAND = "headwear/coverings/headbands/hat_headband_thick"
# maid cafe uniforms
BLOUSE = "torso/shirts/torso_clothes_blouse"                 # puffed short sleeves
MAID_SKIRT = "legs/skirts/legs_skirt_belle"                  # full, flared skirt
APRON_FULL = "torso/aprons/torso_aprons_apron_full"           # white pinafore apron
APRON_HALF = "torso/aprons/torso_aprons_apron_half"
LACE_CUFFS = "arms/wrists/wrists_cuffs_lace"
KNEE_SOCKS = "feet/socks/feet_socks_high"
MARY_JANES = "feet/shoes/feet_shoes_sara"
HEADDRESS = "headwear/coverings/headbands/hat_headband_hairtie"  # white band = maid headdress (kachusha)
KERCHIEF = "headwear/coverings/headbands/hat_headband_kerchief"
NECK_BOW = "headwear/neck/neck_bowtie2"
# butler
DRESS_SHIRT = "torso/shirts/longsleeve/torso_clothes_longsleeve2_buttoned"
WAISTCOAT = "torso/shirts/sleeveless/torso_clothes_sleeveless2_vneck"  # worn over the shirt, looks like a vest
HAIR = {name: path for name, path in {
    "high_ponytail": "hair/braids/hair_high_ponytail",
    "bob": "hair/bob/hair_bob",
    "buzzcut": "hair/bald/hair_buzzcut",
    "curly_short": "hair/curly/hair_curly_short",
    "afro": "hair/afro/hair_afro",
    "long_straight": "hair/long/hair_long_straight",
    "cowlick": "hair/short/hair_cowlick",
    "idol": "hair/short/hair_idol",
    "flat_top_fade": "hair/afro/hair_flat_top_fade",
    "bangs_bun": "hair/braids/hair_bangs_bun",
    "sara": "hair/xlong/hair_sara",
    "half_up": "hair/braids/hair_half_up",
    "parted_side_bangs": "hair/short/hair_parted_side_bangs",
}.items()}


def character(body, skin, hair, hair_colour, layers):
    """body: 'male' or 'female'. layers: list of (definition, colour)."""
    head = HEAD_FEMALE if body == "female" else HEAD_MALE
    return {"body": body, "skin": skin,
            "layers": [(BODY, skin), (head, skin), (HAIR[hair], hair_colour)] + layers}


def maid(skin, hair, hair_colour, skirt, bow, apron=APRON_FULL, headwear=HEADDRESS, socks="white"):
    """Classic Japanese maid cafe uniform: puffed white blouse, flared skirt, white apron and headdress."""
    return character("female", skin, hair, hair_colour,
                     [(BLOUSE, "white"), (MAID_SKIRT, skirt), (KNEE_SOCKS, socks), (MARY_JANES, "black"),
                      (apron, "white"), (LACE_CUFFS, "white"), (NECK_BOW, bow), (headwear, "white")])


EMPLOYEES = [
    # player 1: the classic black-and-white maid with a red bow
    maid("light", "bangs_bun", "dark_brown", skirt="black", bow="red"),
    # player 2 (future co-op): butler - white shirt, black waistcoat and trousers, black bow tie
    character("male", "amber", "parted_side_bangs", "black",
              [(DRESS_SHIRT, "white"), (WAISTCOAT, "black"), (PANTS, "black"), (SHOES, "black"), (NECK_BOW, "black")]),
    # hired server: pink maid
    maid("light", "sara", "blonde", skirt="pink", bow="pink"),
    # hired technician: navy work maid with a half apron and kerchief
    maid("bronze", "half_up", "black", skirt="navy", bow="yellow", apron=APRON_HALF, headwear=KERCHIEF, socks="black"),
]

CUSTOMERS = [
    character("male", "light", "cowlick", "chestnut", [(TSHIRT, "orange"), (PANTS, "navy"), (SHOES, "white")]),
    character("female", "brown", "afro", "black", [(LONGSLEEVE, "green"), (PANTS, "charcoal"), (SHOES, "black")]),
    character("male", "amber", "flat_top_fade", "dark_brown", [(TSHIRT, "sky"), (PANTS, "gray"), (SHOES, "black")]),
    character("female", "light", "long_straight", "blonde", [(LONGSLEEVE, "pink"), (PANTS, "blue"), (SHOES, "white")]),
    # row 4: "pro gamer" - black with gold
    character("male", "taupe", "idol", "platinum", [(LONGSLEEVE, "black"), (PANTS, "black"), (SHOES, "black"),
                                                     (HEADBAND, "yellow")]),
]


# ---------------------------------------------------------------- downloading
def fetch(rel_path, binary=True):
    path = os.path.join(CACHE, rel_path)
    if not os.path.exists(path):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with urllib.request.urlopen(REPO_RAW + rel_path, timeout=30) as response:
            data = response.read()
        with open(path, "wb") as f:
            f.write(data)
    return path


def definition(name):
    with open(fetch(f"sheet_definitions/{name}.json")) as f:
        return json.load(f)


PALETTES = {}


def palette(material):
    if material not in PALETTES:
        with open(fetch(f"palette_definitions/{material}/{material}_ulpc.json")) as f:
            colours = json.load(f)
        with open(fetch(f"palette_definitions/{material}/meta_{material}.json")) as f:
            base = json.load(f)["base"]
        PALETTES[material] = (colours, base)
    return PALETTES[material]


def hex_rgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


def recolour(img, material, target):
    colours, base = palette(material)
    mapping = dict(zip(map(hex_rgb, colours[base]), map(hex_rgb, colours[target])))
    px = img.load()
    for y in range(img.size[1]):
        for x in range(img.size[0]):
            r, g, b, a = px[x, y]
            if a and (r, g, b) in mapping:
                px[x, y] = mapping[(r, g, b)] + (a,)
    return img


def material_of(defn):
    rec = defn.get("recolors")
    if isinstance(rec, dict):
        if "material" in rec:
            return rec["material"]
        if "color_1" in rec:
            return rec["color_1"]["material"]
    if defn.get("match_body_color"):
        return "body"
    return None


# ---------------------------------------------------------------- compositing
CREDITS = {}


def layer_images(defn_name, colour, body, anim):
    """Returns [(zPos, image)] for one definition (some have several layers, e.g. hair fg/bg)."""
    defn = definition(defn_name)
    # Older definitions have no "animations" list - then we simply try to load the image.
    if "animations" in defn and anim not in defn["animations"]:
        return []
    result = []
    for key, layer in defn.items():
        if not key.startswith("layer_"):
            continue
        base_path = layer.get(body) or layer.get("male")
        variants = defn.get("variants")
        rel = f"spritesheets/{base_path}{anim}/{colour}.png" if variants else f"spritesheets/{base_path}{anim}.png"
        try:
            img = Image.open(fetch(rel)).convert("RGBA")
        except Exception:
            continue  # this layer has no image for this animation
        register_credit(defn_name, defn, base_path)
        if not variants:
            material = material_of(defn)
            if material:
                img = recolour(img, material, colour)
        result.append((layer["zPos"], img))
    return result


def register_credit(defn_name, defn, used_path):
    """Remember the credit entry that covers the file we used, and make sure its licence is allowed."""
    matches = [c for c in defn.get("credits", []) if used_path.rstrip("/").startswith(c["file"].rstrip("/"))]
    if not matches:
        raise SystemExit(f"{defn_name}: no credit entry for {used_path}")
    credit = max(matches, key=lambda c: len(c["file"]))  # the most specific entry
    if not any(l in ALLOWED_LICENSES for l in credit.get("licenses", [])):
        raise SystemExit(f"{defn_name} ({used_path}): no attribution-only licence in {credit.get('licenses')}")
    CREDITS[credit["file"]] = credit


def compose(spec, anim):
    width = {"walk": 9, "sit": 3}[anim] * FRAME
    canvas = Image.new("RGBA", (width, 4 * FRAME), (0, 0, 0, 0))
    stack = []
    for defn_name, colour in spec["layers"]:
        stack += layer_images(defn_name, colour, spec["body"], anim)
    for _, img in sorted(stack, key=lambda t: t[0]):
        canvas.alpha_composite(img.crop((0, 0, width, 4 * FRAME)))
    return canvas


def build_sheet(specs, anims, filename):
    rows_per_look = 4 * len(anims)
    sheet = Image.new("RGBA", (COLUMNS * FRAME, rows_per_look * FRAME * len(specs)), (0, 0, 0, 0))
    for i, spec in enumerate(specs):
        for j, anim in enumerate(anims):
            sheet.alpha_composite(compose(spec, anim), (0, (i * rows_per_look + j * 4) * FRAME))
    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, filename))
    print("wrote", filename, sheet.size)


def write_credits():
    lines = [
        "# Credits",
        "",
        "## Character sprites",
        "",
        "`maid-in-lan/art/characters/employee.png` and `customers.png` are composed from layers of the",
        "[Universal LPC Spritesheet Character Generator](https://github.com/LiberatedPixelCup/Universal-LPC-Spritesheet-Character-Generator)",
        "by `tools/build_characters.py` (recoloured and stacked). They are used under **OGA-BY 3.0** or **CC0**",
        "(each layer below lists all licences it is offered under). Authors per layer:",
        "",
    ]
    for file, credit in sorted(CREDITS.items()):
        lines.append(f"### `{file}`")
        lines.append(f"- Authors: {', '.join(credit.get('authors', []))}")
        lines.append(f"- Licences: {', '.join(credit.get('licenses', []))}")
        if credit.get("notes"):
            lines.append(f"- Notes: {credit['notes'].strip()}")
        for url in credit.get("urls", []):
            lines.append(f"- {url}")
        lines.append("")
    section = "\n".join(lines[2:])  # from "## Character sprites" on
    # Only replace the "## Character sprites" section; other sections (e.g. audio) are kept.
    old = open(CREDITS_FILE).read() if os.path.exists(CREDITS_FILE) else "# Credits\n\n"
    start = old.find("## Character sprites")
    if start == -1:
        new = old.rstrip() + "\n\n" + section
    else:
        end = old.find("\n## ", start + 1)
        new = old[:start] + section.rstrip() + ("\n" + old[end:] if end != -1 else "")
    with open(CREDITS_FILE, "w") as f:
        f.write(new.rstrip() + "\n")
    print("wrote", os.path.relpath(CREDITS_FILE, os.path.join(ROOT, "..")))


if __name__ == "__main__":
    build_sheet(EMPLOYEES, ["walk"], "employee.png")
    build_sheet(CUSTOMERS, ["walk", "sit"], "customers.png")
    write_credits()
