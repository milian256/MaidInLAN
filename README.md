# MaidInLAN

A cozy, slightly chaotic **top-down (¾ view) LAN café management game** made with **Godot 4.7 (.NET) and C#**.
You are an employee of a gaming café: take snack orders, carry them from the counter to the right
gamer, and fix PCs and the router when they crash, all before customers run out of patience.

> Current state: **single-player prototype with a local simulation.** There is no server and no
> multiplayer yet. The code is organised so both can be added (see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)).

## Requirements

| Tool | Version | Notes |
|---|---|---|
| Godot Engine **.NET edition** | 4.7.x | The *standard* (non-.NET) Godot cannot run C# |
| .NET SDK | 8.0 or newer | Project targets `net8.0`; .NET 9/10 also works |

## Open & run

1. Start Godot (.NET) → **Import** → select `maid-in-lan/project.godot`.
2. Press **F5** (Run Project). The title screen opens; click **Start shift**.

Or from a terminal:

```bash
cd maid-in-lan
dotnet build                                   # compile C# (Godot also does this on F5)
godot --path .                                 # run the game
godot --headless --path . res://scenes/dev/SmokeTest.tscn   # automated play-through, exit code 0 = pass
```

(`godot` = your Godot .NET executable, e.g. `Godot_v4.7.2-stable_mono_linux.x86_64`.)

## How to play

| Key | Action |
|---|---|
| WASD / arrow keys / left stick | Walk |
| Shift / right shoulder (RB) | Sprint (uses stamina: the yellow bar under your feet) |
| E / Space / gamepad A | Interact with what the prompt shows |
| Hold E | Repair a PC (2 s) or reboot the router (3 s) |
| Esc | Pause (also shows the controls) |

**The loop:**
1. A customer shows a **!** bubble → walk to their chair and press **E** to take the order.
2. The counter prepares it (hourglass bubble). When it appears on the counter, press **E** there to pick it up.
3. Carry it to **the customer who ordered it** (the HUD shows *Carrying Coffee > PC 3*) and press **E**.
   You earn money, and satisfaction rises (extra if you were fast).
4. PCs crash (wrench bubble, bluescreen): **hold E** next to them. The router can crash too
   (whole café lags, satisfaction drains): **hold E** at the server rack.
5. Customers whose patience bar runs out leave angry (−satisfaction). Happy customers pay for their session.
6. After 3 minutes (or if satisfaction hits 0) the shift ends with a summary.

**Debug keys** (only when run from the editor / debug builds): F1 spawn customer · F2 break a busy PC ·
F3 crash router · F4 make a customer order now · F5 end shift. All café events are printed to the Output panel.

## Project layout

```
maid-in-lan/                 Godot project (open this folder in Godot)
  scenes/
    main/                    TitleScreen.tscn, Main.tscn (GameManager + Cafe + Hud)
    world/                   Cafe.tscn (the level), Bubble.tscn
    objects/                 ComputerStation, Counter, NetworkRack, Prop (decoration)
    actors/                  Player, Customer
    ui/                      Hud.tscn
    dev/                     SmokeTest.tscn (automated test)
  scripts/
    Core/                    Pure C# game rules + state (NO Godot types) - future shared server code
    Game/                    GameManager: creates the session, ticks it, debug keys
    World/                   Node scripts for things in the café (player, stations, customers...)
    UI/                      HUD and title screen
    Dev/                     SmokeTest
  art/                       Pixel art PNGs + TileSets (generated, see tools/)
  fonts/                     Pixelify Sans (OFL)
  ui/theme.tres              Shared UI theme (font, panels, buttons, bars)
tools/generate_art.py        Regenerates the placeholder art (Python + Pillow, optional)
docs/                        Architecture, server plan, assets/licences, next steps
```

## Documentation

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): how the pieces fit together, and the plan for the ASP.NET Core server
- [docs/NEXT_STEPS.md](docs/NEXT_STEPS.md): known limitations and tasks you can each pick up
- [docs/ASSETS.md](docs/ASSETS.md): where every asset comes from and its licence
