# Assets and licences

Our own code, art, text and diagrams are under the [MIT licence](../LICENSE). The third-party
assets below keep their own licences.

| Asset | Source | Licence |
|---|---|---|
| `maid-in-lan/art/characters/employee.png`, `customers.png` | Layers of the [Universal LPC Spritesheet Character Generator](https://github.com/LiberatedPixelCup/Universal-LPC-Spritesheet-Character-Generator), recoloured and stacked by `tools/build_characters.py` | **OGA-BY 3.0 / CC0** - attribution required, all authors listed in [CREDITS.md](CREDITS.md) |
| All other PNGs in `maid-in-lan/art/` except the logo (floors, walls, furniture, icons, bubble, markers, shadow) | Original, drawn by `tools/generate_art.py` for this project | Project's own |
| `maid-in-lan/fonts/Jersey10-Regular.ttf` | [Jersey 10](https://github.com/scfried/soft-type-jersey) via the [Google Fonts repository](https://github.com/google/fonts/tree/main/ofl/jersey10) | SIL Open Font License 1.1 (`fonts/Jersey10-OFL.txt`) |
| `maid-in-lan/icon.png`, `icon.ico`, `art/ui/logo.png`, `docs/logo.png` | Original logo (café cup with Wi-Fi steam), drawn by `tools/make_logo.py`; the name uses the Jersey 10 font above | Project's own |

**Important for the LPC characters:** only layers offered under CC0 or OGA-BY are used (the builder
refuses others), so the sprites need attribution but are *not* share-alike. If you add layers (e.g. a
new hairstyle), run `tools/build_characters.py` again: it checks the licence and updates CREDITS.md.
Show the credits in the game's final credits screen too.

No paid or account-gated assets are used.

## Replacing the placeholder art

The generated art is a consistent placeholder, not final art. To replace a sprite, draw it with the same
frame size and frame order and overwrite the PNG (then stop running the generator for that file):

| File | Frame size | Frames | Anchor (where it stands) |
|---|---|---|---|
| `tiles/floor.png` | 32×32 | columns 0–3 × rows 0–3: wood patch · columns 4–7 × rows 0–3: carpet patch · row 0: 8 tiles, 9 tech floor, 10–11 door mat (left, right) | – |
| `objects/rug.png` | 160×96 | – (lies flat on the floor, `LoungeRug` in Cafe.tscn) | top left |
| `tiles/walls.png` | 32×32 atlas | back wall, columns × rows 0–1: 0 plain, 1–2 window, 3 poster, 4–5 neon heart, 6–7 door, 8–9 menu board, 10–11 neon gamepad, 12 shelf; caps (row 0): 13 left side, 14 right side, 15 bottom, 16/17 bottom corners | – |
| `objects/station.png` | 64×96 | columns: game A, game B, broken, off · rows: upgrade level 1, 2, 3 | bottom centre |
| `objects/chair.png` | 32×48 | – (seen from behind) | bottom centre |
| `objects/counter.png` | 32×80 | plain, coffee machine, soda, snacks | bottom centre |
| `objects/rack.png` | 32×96 | rack A, rack B, router A, router B, router broken | bottom centre |
| `objects/decor.png` | 64×96 | beanbag purple, beanbag orange, table, plant, vending machine, arcade cabinet | bottom centre |
| `characters/employee.png` | 64×64 | 9 columns (0 = standing, 1–8 = walk cycle) · 4 rows per look (up, left, down, right) · looks: player 1, player 2, hired server, hired technician | feet at (32, 61) |
| `characters/customers.png` | 64×64 | 8 rows per look: 4 walk rows, 4 sit rows (column 2 = sitting on a chair) · 5 looks (row block 4 = "pro gamer") | feet at (32, 61) |
| `characters/shadow.png` | 32×12 | – | centre |
| `ui/icons.png` | 16×16 | order defined in `scripts/World/Icons.cs` (`IconId`); every Sprite2D using it has `hframes = 27`; drawn by `make_icons()` in `tools/generate_art.py` | centre |
| `ui/slot_marker.png`, `slot_marker_small.png` | 64×64 / 32×32 | dashed "+" outline for empty build slots | centre |

### Painting the floor in the Godot editor

Wood and carpet are **4×4-tile patches** (128×128 px) that only look seamless when each cell gets the piece
matching its position. So in the TileMap editor, don't paint with a single wood or carpet tile: drag-select
the whole 4×4 block in the TileSet panel and paint with that block, keeping it aligned to multiples of 4
cells (Godot's grid snapping helps). One stray single tile shows up as a visible square.

If you use external art, add a row to the first table with the link and the licence (CC0 / CC-BY are the
easiest; CC-BY needs attribution here and in the game's credits).
