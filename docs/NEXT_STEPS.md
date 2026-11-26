# Known limitations & next steps

## Known limitations

- **No multiplayer, no server.** `LocalCafeSession` simulates everything inside the client.
- **Customers walk a fixed L-shaped route** (door → down → along the aisle → chair) and ignore
  furniture; there is no pathfinding. The layout keeps the door column and aisles free.
- **The player can be hidden behind tall objects** (monitors, racks) when standing right behind them.
  That's correct depth sorting, but an outline/silhouette shader would help.
- **Distance is not validated in the rules**: the client only lets you interact when close, but
  `LocalCafeSession` itself trusts the command (the server should check).
- **Sound volumes are rough guesses** (`SfxFiles` in `scripts/Audio/AudioManager.cs`); some sounds may
  need a different file or loudness once everyone has played with them.
- **AI employees walk through the player and each other** (they have no physics body); the player can
  also block nothing. Fine for now; collision avoidance would be the next step.
- **Staff balancing is rough**: in the soak test two employees keep satisfaction near 100% on their own.
  Tune `StaffRules` (wages, work times) and `ShiftRules` (satisfaction gains) together.
- Staff earn XP (they are actors) but nothing uses it yet - a natural hook for staff levels.
- The Build panel covers the lounge on the right side of the café; the lounge slots are still listed and
  can be bought, but you can't see their outlines while the panel is open.
- Counter and router upgrades have no visual change yet (only PCs show their level).
- Building prices and effects (`BuildCatalog`) are first guesses and need play-testing.
- **Art is generated placeholder art** (consistent, but simple). Animations are code-driven (walk hop,
  blinking screens/LEDs); there are no sprite animations.
- The window can be resized; at non-integer scales (not 2× / 3×) pixels become slightly uneven.
- Characters only use the LPC walk and sit animations; there are no carrying, repair or typing poses
  yet (LPC has more animations, e.g. "thrust" or "emote", that could be added in build_characters.py).
- Customers don't wear headphones (LPC has none under an attribution-only licence).
- Balancing (`ShiftRules.cs`) has only been tried briefly.

## Tasks you can take ownership of

Each task mostly touches one area, so you can work in parallel without merge conflicts.

**Gameplay / rules (Core)**
1. *New menu item:* add `Pizza` to `Menu.cs` and an icon (`IconId`, icons.png). Touches: `Core/Menu.cs`, `World/Icons.cs`.
2. *Unit tests:* `Core/` has no Godot dependency, so create an xUnit project that tests `LocalCafeSession`
   (e.g. "serving the wrong customer is rejected"). Good C# practice.
3. *New incident type:* e.g. "customer spilled a drink" → a mess on the floor that must be cleaned.
   Needs state (`CafeState`), rules (`LocalCafeSession`), and a new interactable scene.
4. *Difficulty per shift:* make `ShiftRules` get harder each shift (more customers, more crashes).

**World / Godot**
5. *Extend the café:* add PCs (instance `ComputerStation.tscn`, unique `StationId`), paint floor tiles,
   add decoration with `Prop.tscn`.
6. *Second employee locally:* add a second `Player` with `PlayerId = 2`, `Look = 1` and separate input
   actions (e.g. arrow keys + Enter). Great preparation for co-op, and needs a second `PlayerState`.
7. *Repair mini-game:* instead of only holding E, show a short sequence ("press ↑ ↓ ←") in the hold bar.
8. *More sound:* quiet café ambience (keyboard clicks, chatter), PC fan noise, a faster music track near closing time.

**UI**
9. *Order ticket list on the counter* or a small mini-map of which PCs need attention.
10. *Settings menu:* window scale, volume, key rebinding.

**Server (bigger, together)**
11. Follow the plan in [ARCHITECTURE.md](ARCHITECTURE.md#plan-for-the-aspnet-core-server): shared library →
    minimal API with `GET state` / `POST commands` → `ServerCafeSession` in the client.

## Testing your changes

- `dotnet build` in `maid-in-lan/` must show 0 errors.
- Run `res://scenes/dev/SmokeTest.tscn` (or headless, see README). It plays the core loop with simulated
  input and prints `ok` / `FAIL` for each check. Add a check when you add a feature.
- Use the debug keys (F1–F5) to create situations quickly instead of waiting for random events.
