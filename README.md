<p align="center">
  <img src="docs/logo.png" alt="MaidInLAN logo: a café cup with Wi-Fi steam" width="284">
</p>

# MaidInLAN

A cozy, slightly chaotic **top-down (¾ view) LAN café management game** made with **Godot 4.7 (.NET) and C#**.
You are an employee of a gaming café: take snack orders, carry them from the counter to the right
gamer, and fix PCs and the router when they crash, all before customers run out of patience.

> Current state: **playable alone (rules run on your PC) or online with up to 4 players** (rules run on
> our server; a host opens a café and friends join with a 4-letter code). Online play is still early:
> see [Online play](#online-play) for what doesn't work there yet.

## How it works at a glance

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','edgeLabelBackground':'#ffffff','clusterBkg':'#faf8ff','clusterBorder':'#b9b4d6'},'flowchart':{'curve':'basis','htmlLabels':true,'padding':14,'wrappingWidth':380,'nodeSpacing':40,'rankSpacing':55}}}%%
flowchart LR
    you(["<b>You and friends</b><br/>up to 4 per café"]):::game
    game["<b>MaidInLAN game</b><br/>Godot 4 + C#<br/>draws the café,<br/>reads your keys"]:::game
    server["<b>Game server</b><br/>ASP.NET Core + SignalR<br/>runs the café rules"]:::server
    lib["<b>Shared rules</b><br/>one C# library, used by both"]:::lib

    you --> game
    game ==>|"commands"| server
    server ==>|"snapshots and events"| game
    lib -.- game
    lib -.- server

    classDef game fill:#ffd6e8,stroke:#ff5fa3,stroke-width:2px,color:#3a0f26
    classDef server fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef room fill:#e0f7ff,stroke:#1fb5d6,stroke-width:2px,stroke-dasharray:5 3,color:#06303b
    classDef lib fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef infra fill:#e6dcff,stroke:#8b5cf6,stroke-width:2px,color:#20114d
    classDef good fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef bad fill:#ffe0e0,stroke:#ef4444,stroke-width:2px,color:#4a0d0d
    classDef decision fill:#ffffff,stroke:#6b6f8d,stroke-width:2px,color:#1b1730
```

Playing online is as simple as this:

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','edgeLabelBackground':'#ffffff','clusterBkg':'#faf8ff','clusterBorder':'#b9b4d6'},'flowchart':{'curve':'basis','htmlLabels':true,'padding':14,'wrappingWidth':380,'nodeSpacing':40,'rankSpacing':55}}}%%
flowchart LR
    a(["<b>1. Host</b><br/>press Host online café"]):::game --> b["<b>2. Code</b><br/>the server gives you<br/>a code like <b>KQZR</b>"]:::server
    b --> c(["<b>3. Join</b><br/>friends type the code<br/>and press Join with code"]):::game
    c --> d["<b>4. Play together</b><br/>one café, one shared day"]:::good

    classDef game fill:#ffd6e8,stroke:#ff5fa3,stroke-width:2px,color:#3a0f26
    classDef server fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef room fill:#e0f7ff,stroke:#1fb5d6,stroke-width:2px,stroke-dasharray:5 3,color:#06303b
    classDef lib fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef infra fill:#e6dcff,stroke:#8b5cf6,stroke-width:2px,color:#20114d
    classDef good fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef bad fill:#ffe0e0,stroke:#ef4444,stroke-width:2px,color:#4a0d0d
    classDef decision fill:#ffffff,stroke:#6b6f8d,stroke-width:2px,color:#1b1730
```

## Requirements

| Tool | Version | Notes |
|---|---|---|
| Godot Engine **.NET edition** | 4.7.x | The *standard* (non-.NET) Godot cannot run C# |
| .NET SDK | 8.0 or newer | Project targets `net8.0`; .NET 9/10 also works |

## Open & run

1. Start Godot (.NET) → **Import** → select `maid-in-lan/project.godot`.
2. Press **F5** (Run Project). The title screen opens; click **New game** (or **Continue**) to play alone,
   or **Host online café** / **Join with code** to play online.

Or from a terminal:

```bash
cd maid-in-lan
dotnet build                                   # compile C# (Godot also does this on F5)
godot --path .                                 # run the game
godot --headless --path . res://scenes/dev/SmokeTest.tscn   # automated play-through, exit code 0 = pass
godot --headless --path . --fixed-fps 60 res://scenes/dev/SmokeTest.tscn -- --soak   # + a full day run by staff only
```

(`godot` = your Godot .NET executable, e.g. `Godot_v4.7.2-stable_mono_linux.x86_64`.)

From the repository root:

```bash
dotnet test                                    # unit tests (rules, rooms)
dotnet run --project server/MaidInLAN.Server   # run the game server locally on http://localhost:5009
```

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
   - Some maid-café specialities need a **hand step** first (heart bubble on the counter): **hold E** at the
     counter to draw the ketchup heart on omurice, pour the latte heart or layer the parfait.
   - After serving a speciality (melon cream soda, heart latte, omurice, cake, parfait) press **E** again
     within 1.5 s: **"Moe moe kyun!"** gives an extra $3 tip and mood. Hired staff don't do that part.
4. PCs crash (wrench bubble, bluescreen): **hold E** next to them. The router can crash too
   (whole café lags, satisfaction drains): **hold E** at the server rack.
5. Customers whose patience bar runs out leave angry (−satisfaction). Happy customers pay for their session.
6. A day lasts 3 minutes (14:00–23:00 on the café clock), or until satisfaction hits 0.

**Progression** (saved automatically at the end of every day; *Continue* on the title screen):
- **Daily goals:** three per day (right side of the screen), e.g. "Serve 6 orders". They pay money and prestige.
- **Prestige** (star in the top bar): the café's reputation. New levels mean more customers, higher prices,
  new menu items (energy drink at Lv 2, noodles at Lv 3) and "pro gamers" (black and gold: impatient, big tips).
- **Kitchen** (Build screen): buy a tea kettle, rice cooker, drinks fridge, espresso machine, stove or dessert
  fridge to put maid-café food on the menu: green tea, onigiri, melon cream soda, heart latte, omurice,
  strawberry cake, parfait, and in the evening (from 18:00) beer and Zero Lemon Sour. Each needs a café level too.
- **Employee level:** you earn XP for taking orders, serving and repairing. Each level gives a skill point
  to spend on the end-of-day screen: Speed, Repair, Service (tips) or Stamina.
- Quitting in the middle of a day does not save that day.

**Staff** (end-of-day screen → *Staff*): hire up to 3 AI employees from the day's applicants.
**Servers** (maroon uniform) take orders, fetch them from the counter and serve them; **technicians** (blue)
repair PCs and reboot the router. Each has a walking speed, a work skill and a daily wage that is paid at
closing time; cash can go negative if you hire too many.

**Building** (end-of-day screen → *Build*; the café shows every slot, empty spots get a dashed outline):
- **New PCs** for the 4 empty spots (PC 7–10). Each extra PC costs more than the last.
- **Upgrades** (level 1–3): PCs break less and earn a higher session fee; the counter prepares orders
  faster; the router crashes less.
- **Lounge furniture**: plant, beanbag, arcade cabinet, vending machine. Furniture adds *comfort*
  (+3% customer patience per point, max +30%); arcade and vending machines also earn money every day.

**Debug keys** (only when run from the editor / debug builds): F1 spawn customer · F2 break a busy PC ·
F3 crash router · F4 make a customer order now · F5 end the day. All café events are printed to the Output panel.

## Online play

- **Host online café** asks the server for a new café and shows its **code** in the HUD. Friends type the
  code and press **Join with code**. Up to 4 players per café, up to 5 cafés on the server at once.
- The game connects to our server (`ServerAddress` in `scripts/UI/TitleScreen.cs`). To test against a local
  server instead, start it (see above) and start Godot with the environment variable `MAID_SERVER=localhost:5009`.
- `server/TestClient` is a small console client: `dotnet run --project server/TestClient -- create` or
  `-- join ABCD` (add a URL like `http://localhost:5009/cafe` to pick the server).
- A new café waits in a **lobby** that shows the code. Day 1 starts when every player has pressed
  *Open the café*. Between days everyone builds, hires and spends skill points; the next day starts when
  **every player** has pressed *Next day* (both screens show "2/3 ready").
- The server plays the same level as the game, loaded from `server/MaidInLAN.Server/level.json`. **After
  changing the level in Godot, export it again** (`godot --headless --path maid-in-lan res://scenes/dev/ExportLevel.tscn`,
  it prints `LEVEL OK`) and commit the file, or building online is rejected.
- `server/LoadTest` plays many bots at once to check the server (see its [README](server/LoadTest/README.md),
  results on the real server in the [load-test chart](docs/presentation/out/05-load-test.svg)).
- **Thrown out?** The title screen remembers the last code: press **Rejoin** and you get your own player back
  (same XP and skills). Your game keeps a secret player id in its user folder (`player_token.txt`) for that.
  A café closes 3 minutes after the last player leaves; until then everyone who left can rejoin.
- **Online saves:** at the end of every day the **host's** game keeps the café (`online_cafe.json`, separate from
  the single-player save). *Host saved online café* opens it again with a new code; friends who join get their
  own player back. Hosting a *new* online café replaces that save at the end of its first day.
- Two game windows on one PC share the player id. Start the second one with `MAID_PLAYER=2`, or it takes over
  the first one's player.
- Not working online yet: a player who doesn't press ready blocks everybody; debug keys. Details and the plan: [docs/MULTIPLAYER_PLAN.md](docs/MULTIPLAYER_PLAN.md).

## Sharing the game (export)

`maid-in-lan/export_presets.cfg` has three presets; each writes to `build/<platform>/` (ignored by git):

| Preset | Output | Send |
|---|---|---|
| Windows Desktop | `build/windows/MaidInLAN.exe` + `data_MaidInLAN_windows_x86_64/` (about 110 MB) | zip the whole `build/windows` folder |
| Linux | `build/linux/MaidInLAN.x86_64` + `data_MaidInLAN_linuxbsd_x86_64/` (about 75 MB) | zip the whole `build/linux` folder |
| macOS | `build/macos/MaidInLAN.zip` (universal: Intel + Apple Silicon, about 130 MB) | the zip as it is |

- Once: install the **.NET export templates** for exactly this Godot version (editor: *Editor → Manage Export
  Templates → Download and Install*). The C# game needs the `mono` templates, not the normal ones.
- Export in the editor (*Project → Export… → Export All*) or from a terminal:
  `godot --headless --path maid-in-lan --export-release "Linux" ../build/linux/MaidInLAN.x86_64`
  (`"Windows Desktop"`, `"macOS"` likewise). All three can be built on Linux. Create the `build/<platform>/` folder
  first, or Godot says "The given export path doesn't exist".
- The first export of each platform downloads its .NET runtime files (needs internet). If an export seems to hang for
  minutes, stop it and run it again.
- `project.godot` sets `dotnet/project/solution_directory=".."`: Godot needs the solution (`MaidInLAN.slnx` in the
  repository root) to put the C# code into the export. Without it the export "succeeds" but the game has no code.
- C# games keep their .NET files in the `data_…` folder next to the program, so always share the folder, not just the program.
- **macOS:** the app is only ad-hoc signed (no Apple developer account), so macOS blocks it at first. Players
  right-click the app → *Open* → *Open*, or allow it under *System Settings → Privacy & Security*.
- **Windows:** SmartScreen may warn about an unknown publisher: *More info → Run anyway*.
- Everybody must play the same version as the server (see *Online play*): send a new build when the server changes.

## Project layout

```
MaidInLAN.slnx               Solution: game, shared library, server, test client, tests
shared/MaidInLAN.Shared/     Core/: pure C# game rules + state (NO Godot types), used by game AND server
server/MaidInLAN.Server/     ASP.NET Core + SignalR server: rooms, tick loop, hub (see docs/MULTIPLAYER_PLAN.md)
server/TestClient/           Console client for trying the server without the game
tests/MaidInLAN.Tests/       xUnit tests (dotnet test)
Dockerfile                   Builds the server image; .github/workflows/server-image.yml pushes it to ghcr.io
maid-in-lan/                 Godot project (open this folder in Godot)
  scenes/
    main/                    TitleScreen.tscn, Main.tscn (GameManager + Cafe + Hud)
    world/                   Cafe.tscn (the level), Bubble.tscn
    objects/                 ComputerStation, Counter, NetworkRack, Prop (decoration)
    actors/                  Player, Customer
    ui/                      Hud.tscn
    dev/                     SmokeTest.tscn (automated test)
  scripts/
    Game/                    GameManager (creates the session, ticks it, debug keys), ServerCafeSession, SaveSystem
    World/                   Node scripts for things in the café (player, stations, customers...)
    UI/                      HUD, title screen, volume sliders
    Audio/                   AudioManager (autoload: music, sound effects, volume) + Footsteps
    Dev/                     SmokeTest
  art/                       Pixel art PNGs + TileSets (see docs/ASSETS.md)
  audio/                     Music + sound effects (CC0, see audio/CREDITS.md)
  default_bus_layout.tres    Audio buses: Master -> Music, SFX
  fonts/                     Jersey 10 pixel font (OFL)
  ui/theme.tres              Shared UI theme (font, panels, buttons, bars)
tools/generate_art.py        Draws floors, walls, furniture, icons (Python + Pillow, optional)
tools/make_logo.py           Draws the logo and the app icon (icon.png, icon.ico, art/ui/logo.png, docs/logo.png)
tools/build_characters.py    Builds the character sheets from LPC layers (downloads them, recolours, credits)
docs/                        Architecture, server plan, assets/licences, next steps
```

## Documentation

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): how the pieces fit together (game, rules, server)
- [docs/MULTIPLAYER_PLAN.md](docs/MULTIPLAYER_PLAN.md): the multiplayer guide, milestones and what is done
- [docs/NEXT_STEPS.md](docs/NEXT_STEPS.md): known limitations and tasks you can each pick up
- [docs/presentation/](docs/presentation/README.md): all diagrams as pictures for slides (big picture, one action,
  rooms and join codes, deployment pipeline, load test) and how to change them
- [docs/ASSETS.md](docs/ASSETS.md): where every asset comes from and its licence
