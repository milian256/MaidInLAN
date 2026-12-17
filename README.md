<p align="center">
  <img src="docs/logo.png" alt="MaidInLAN logo: a café cup with Wi-Fi steam" width="284">
</p>

# MaidInLAN

A cozy, slightly chaotic **top-down (¾ view) LAN café management game** made with **Godot 4.7 (.NET) and C#**.
You are an employee of a gaming café: take snack orders, carry them from the counter to the right
gamer, and fix PCs and the router when they crash, all before customers run out of patience.

> Current state: **playable alone (rules run on your PC) or online with up to 4 players** (rules run on
> our server; a host opens a café and friends join with a 4-letter code). Online play is still early:
> see [Online play](#online-play) and [docs/ONLINE_PLAY.md](docs/ONLINE_PLAY.md) for what doesn't work there yet.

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

From the repository root you can also run `dotnet test` (unit tests) and
`dotnet run --project server/MaidInLAN.Server` (the game server on `http://localhost:5009`).
Other terminal commands (smoke test, soak test) are in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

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
5. Customers whose patience bar runs out leave angry. Happy customers pay for their session.
6. A day lasts 3 minutes, or until satisfaction hits 0. Then you build, hire staff and level up.

More (menu and kitchen, staff, building, progression, debug keys): [docs/GAMEPLAY.md](docs/GAMEPLAY.md).

## Online play

1. One player presses **Host online café** and gets a 4-letter code.
2. Friends type the code and press **Join with code** (up to 4 players per café).
3. The day starts when everyone has pressed *Open the café*. Thrown out? Press **Rejoin**.

The game connects to our server by default. To use your own, run it (see above) and start Godot with
`MAID_SERVER=localhost:5009`. Rejoin, saves, changing the level and the load test:
[docs/ONLINE_PLAY.md](docs/ONLINE_PLAY.md).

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
MaidInLAN.slnx            Solution: game, shared library, server, test client, tests
maid-in-lan/              The Godot project (open this folder in Godot): scenes/, scripts/, art/, audio/
shared/MaidInLAN.Shared/  Pure C# game rules (no Godot types), used by the game AND the server
server/                   MaidInLAN.Server (ASP.NET Core + SignalR), TestClient, LoadTest
tests/MaidInLAN.Tests/    xUnit tests (dotnet test)
docs/                     Architecture, multiplayer plan, assets and licences, diagrams
tools/                    Python scripts that draw art, characters and the logo (optional)
```

## Documentation

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): how the pieces fit together (game, rules, server)
- [docs/GAMEPLAY.md](docs/GAMEPLAY.md): menu, kitchen, staff, building, progression
- [docs/ONLINE_PLAY.md](docs/ONLINE_PLAY.md): rejoin, online saves, local server, load test
- [docs/MULTIPLAYER_PLAN.md](docs/MULTIPLAYER_PLAN.md): the multiplayer guide, milestones and what is done
- [docs/NEXT_STEPS.md](docs/NEXT_STEPS.md): known limitations and tasks you can each pick up
- [docs/presentation/](docs/presentation/README.md): all diagrams as pictures for slides and how to change them
- [docs/ASSETS.md](docs/ASSETS.md): where every asset comes from and its licence
