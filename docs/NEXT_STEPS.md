# Known limitations & next steps

## Known limitations

- **Online play is still young** (details in [MULTIPLAYER_PLAN.md](MULTIPLAYER_PLAN.md#progress)): progress is
  not saved and a player who never presses ready blocks the others. The lag in the first 20-player load
  test came from the test machine, not the server (see task 10).
  Sprinting online reacts a fraction of a second late (stamina comes from the server).
- **Customers walk a fixed L-shaped route** (door → down → along the aisle → chair) and ignore
  furniture; there is no pathfinding. The layout keeps the door column and aisles free.
- **The player can be hidden behind tall objects** (monitors, racks) when standing right behind them.
  That's correct depth sorting, but an outline/silhouette shader would help.
- **Distance is not validated in the rules**: the client only lets you interact when close, but
  `LocalCafeSession` itself trusts the command, also on the server. The same goes for reported positions
  and repair hold times.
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
1. *New menu item:* add `Pizza` at the end of `MenuItem` in `Menu.cs` (with the kitchen machine it `Needs`, or none), an icon
   in `ICONS` in `tools/generate_art.py` (run `make_icons()`), `IconId` + `Icons.ForItem` + `Icons.Count`, and `hframes`
   in the 5 scenes that use icons.png. `MenuTests` checks that every item has an entry.
2. *Unit tests:* `tests/MaidInLAN.Tests` exists but has few rule tests. Add some for `LocalCafeSession`
   (e.g. "serving the wrong customer is rejected"). Good C# practice.
3. *New incident type:* e.g. "customer spilled a drink" → a mess on the floor that must be cleaned.
   Needs state (`CafeState`), rules (`LocalCafeSession`), and a new interactable scene.
4. *Difficulty per shift:* make `ShiftRules` get harder each shift (more customers, more crashes).

**World / Godot**
5. *Extend the café:* add PCs (instance `ComputerStation.tscn`, unique `StationId`), paint floor tiles,
   add decoration with `Prop.tscn`. Afterwards export the level for the server again (see README, *Online play*).
6. *Repair mini-game:* instead of only holding E, show a short sequence ("press ↑ ↓ ←") in the hold bar.
7. *More sound:* quiet café ambience (keyboard clicks, chatter), PC fan noise, a faster music track near closing time.

**UI**
8. *Order ticket list on the counter* or a small mini-map of which PCs need attention.
9. *Settings menu:* window scale and key rebinding (volume sliders already exist on the title and pause screens).

**Server / multiplayer (see the [progress table](MULTIPLAYER_PLAN.md#progress))**
10. *Load test on the server machine:* find out whether the lag with 20 players comes from the server
    (`server/LoadTest`, PR #10).
    A test against the live server (December 2026; 16 bots in 4 cafés that took orders, repaired and hired
    12 staff, from a computer outside the server's network) did not show server-side lag: the game server used
    13-17% of one CPU core and about 110 MB, snapshots arrived every 99 ms (95% under 106 ms) and a command
    took about 80 ms (95% under 112 ms). So look at the machine and the connection that run the bots first:
    20 players in one process receive about 1 MB/s of snapshots (about 5 KB, 10 times a second, per player).
    Smaller snapshots (`[JsonIgnore]` on computed properties, M0-3) would help every client.
11. *Saves for online cafés* and *join tokens* so players keep their XP (M3-1, M4-3).
12. *AFK players:* a timeout or a way to start the day without someone who never presses ready.

## Testing your changes

- `dotnet build` in `maid-in-lan/` must show 0 errors, and `dotnet test` (repository root) must pass.
- Run `res://scenes/dev/SmokeTest.tscn` (or headless, see README). It plays the core loop with simulated
  input and prints `ok` / `FAIL` for each check. Add a check when you add a feature.
- Use the debug keys (F1–F5) to create situations quickly instead of waiting for random events.
