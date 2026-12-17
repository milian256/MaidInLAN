# Architecture

## The big idea: state + rules are separate from what you see

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','edgeLabelBackground':'#ffffff','clusterBkg':'#faf8ff','clusterBorder':'#b9b4d6','titleColor':'#1b1730'},'flowchart':{'curve':'basis','htmlLabels':true,'padding':14,'wrappingWidth':380,'nodeSpacing':40,'rankSpacing':55}}}%%
flowchart TB
    subgraph client["Godot client"]
        direction TB
        key(["Keyboard"]):::game
        player["<b>Player.cs</b><br/>finds the nearest IInteractable"]:::game
        things["<b>ComputerStation, Counter, NetworkRack</b><br/>the things you can interact with"]:::game
        session["<b>GameManager.Session</b><br/>an ICafeSession"]:::lib
        views["<b>Views read State every frame</b><br/>stations, CustomerView, HUD, counter items"]:::game
        key --> player
        player --> things
        things -->|"commands (TakeOrder, ServeOrder, ...)"| session
        session -->|"State (CafeState)<br/>and EventRaised"| views
    end

    local["<b>Alone: LocalCafeSession</b><br/>the rules run on this PC"]:::lib
    remote["<b>Online: ServerCafeSession</b><br/>sends commands over SignalR,<br/>shows the server's snapshots"]:::game
    server["<b>Server: CafeRoom</b><br/>runs the same LocalCafeSession"]:::server

    session -. "implemented by" .-> local
    session -. "implemented by" .-> remote
    remote ==>|"commands, snapshots, events"| server

    classDef game fill:#ffd6e8,stroke:#ff5fa3,stroke-width:2px,color:#3a0f26
    classDef server fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef room fill:#e0f7ff,stroke:#1fb5d6,stroke-width:2px,stroke-dasharray:5 3,color:#06303b
    classDef lib fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef infra fill:#e6dcff,stroke:#8b5cf6,stroke-width:2px,color:#20114d
    classDef good fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef bad fill:#ffe0e0,stroke:#ef4444,stroke-width:2px,color:#4a0d0d
    classDef decision fill:#ffffff,stroke:#6b6f8d,stroke-width:2px,color:#1b1730
```

More diagrams (the server, joining a café, deployment, load test) are in [presentation/](presentation/README.md).

| Layer | Where | Rule of thumb |
|---|---|---|
| **State** | `shared/MaidInLAN.Shared/Core/CafeState.cs` | Plain data classes (money, satisfaction, customers, orders, equipment, players). Serializable to JSON. |
| **Rules** | `shared/MaidInLAN.Shared/Core/LocalCafeSession.cs` plus focused rule files: `StaminaRules`, `ProgressionRules` (XP, skills), `PrestigeRules`, `GoalRules`, `GameClock`; tuning in `ShiftRules.cs`, `Menu.cs` | The only code that *changes* state. No `using Godot;` in `Core/`. |
| **Boundary** | `shared/MaidInLAN.Shared/Core/ICafeSession.cs` | Commands in (return `void`), state + events out. |
| **Input & interaction** | `scripts/World/Player.cs`, `IInteractable.cs` | Turns key presses into commands. |
| **Presentation** | `scripts/World/*`, `scripts/UI/*` | Reads state, shows it. Never stores gameplay data of its own. |

**Why commands return nothing:** with a server, the answer arrives later over the network. If the UI
already works by "send command → watch the state change", nothing has to be rewritten when the
answer starts coming from the server instead of from `LocalCafeSession`. This is exactly how
`ServerCafeSession` works now.

**Why `Core/` has no Godot types:** it lives in the class library `shared/MaidInLAN.Shared` (`net8.0`),
which both the Godot project and the ASP.NET Core server reference, so the rules exist only once.

## Scenes and Godot concepts used

- **¾ top-down view**: the floor is a grid of square 32×32 tiles; objects show their top and their
  front face, and the back wall shows its front face (2 tiles tall). Characters are ~48 px tall LPC
  sprites. The game renders at **640×360** and is scaled up (2× in the default 1280×720 window, 3× in
  1080p fullscreen) so pixels stay crisp.
- **TileMapLayer** (`Cafe.tscn` → `Floor`, `Walls`): TileSets in `art/tiles/*.tres`. Tile (x, y)
  covers pixels (32x, 32y)–(32x+31, 32y+31). The walkable room is tiles x 0–13, y 0–7; the back wall
  is painted in rows −2…−1. Paint new floor/walls with the TileMap editor.
- **Y-sorting** (`Entities` node, `y_sort_enabled`): everything that stands on the floor is a child of
  `Entities`; Godot draws it by its Y position so things lower on screen cover things behind them.
  Each object's **origin is the floor point it stands on** (bottom-centre); sprites use `offset` to sit
  above it. Multi-part objects (PC desk + chair, counter segments) keep their parts in a y-sorted parent.
- **Character animation** (`World/Facing.cs`): sheets have one row per direction (up, left, down,
  right); `LpcSheet` picks the frame - column 0 standing, 1-8 the walk cycle, and for customers a
  "sitting on a chair" pose. No AnimationPlayer needed: the frame is computed from time and direction.
- **CharacterBody2D + MoveAndSlide** (`Player.cs`): input vector × speed (× `SprintSpeedMultiplier`
  while sprinting; whether sprinting is allowed is decided by `Core/StaminaRules.cs`). `Facing.cs` turns a movement
  direction into the sprite column (down / up / side, side flipped for left).
- **Collision**: furniture is `StaticBody2D` with a small `CollisionPolygon2D` "footprint" at its base
  (only the bottom part, so you can walk "behind" the top of tall objects); the room is a
  `CollisionPolygon2D` in *Segments* mode (`RoomBounds`). Physics layer 1 = world.
- **Interaction**: each interactable has an `Area2D` on physics layer 2 ("interaction"). The player's
  `InteractionSensor` area finds overlapping ones; the nearest that returns a prompt wins, gets a light
  highlight, and its prompt is shown above the player's head. Prompts can be disabled (info only) or
  require holding the key (`HoldSeconds`).
- **Customers** walk an L-shaped route: door → straight down → along the aisle → chair
  (`CustomerView.RouteFromDoor`). Keep the door column and aisles free when you change the layout.
- **AI employees** (`Core/StaffAi.cs`, shown by `World/StaffView.cs`): every hired employee is also an
  *actor* with a `PlayerState`, and does its work by calling the **same commands** a human player uses
  (`TakeOrder`, `PickUpOrder`, `FinishByHand`, `ServeOrder`, `RepairEquipment`). Each frame an employee is *Idle* (pick the
  most urgent unclaimed task for its role), *Walking* (follow a path) or *Working* (wait, then send the
  command). A task is claimed by the employee doing it so two employees never do the same job; if a human
  finishes it first, the employee drops it and picks something else.
- **Pathfinding** (`Core/NavGrid.cs`): `CafeWorld.BuildLayout()` turns the level into a 32 px grid
  (floor tiles minus furniture footprints) plus named spots (door, counter, each PC's service point, idle
  spots), passed to the session as a `CafeLayout`. A* finds a path, then "string pulling" removes
  unnecessary waypoints so employees walk straight across open floor. Plain C#, so the server can reuse it.
- **Building slots** (`Core/BuildCatalog.cs`, `World/DecorSlot.cs`, `UI/BuildPanel.cs`): the level defines
  *where* things can be built (every `ComputerStation` with `BuiltAtStart` true/false and every
  `DecorSlot`); `CafeState.Slots` stores *what* is built there (level, furniture) and is saved. Scene nodes
  copy that state each frame (`ApplyBuildState`): empty PC spots are hidden and have no collision. Before
  each day `GameManager.RefreshLayout()` rebuilds the AI's walking grid so new furniture is walked around.
  All prices and effects live in `BuildCatalog` (one place to rebalance).
- **Scene instancing**: `ComputerStation.tscn` is reused six times with different exported `StationId`
  / `DisplayName`. `Prop.tscn` is reused for all decoration (sprite frame and footprint differ).
  `Counter` and `NetworkRack` have a `ServicePoint` marker (where an employee stands).
- **Lighting**: a `CanvasModulate` slightly dims the room and a few `PointLight2D`s add warm/neon glow.
- **UI**: `CanvasLayer` + Containers, a shared `Theme` (`ui/theme.tres`), `%UniqueName` node access.

## The server

Built with ASP.NET Core and SignalR (`server/MaidInLAN.Server`). The full guide, with milestones and what
is still missing, is [MULTIPLAYER_PLAN.md](MULTIPLAYER_PLAN.md). In short:

| Part | File | What it does |
|---|---|---|
| Host | `Program.cs` | Registers SignalR, the `RoomManager` singleton and the tick loop; hub at `/cafe` |
| Rooms | `RoomManager.cs` | Open cafés by 4-letter code (no `I`/`O`); max 5; closes cafés empty for 3 minutes |
| One café | `CafeRoom.cs` | Owns one `LocalCafeSession`, a command mailbox (`ConcurrentQueue`) and the players (max 4). No SignalR code, so it is unit-tested (`tests/MaidInLAN.Tests/RoomTests.cs`) |
| Tick loop | `RoomService.cs` | `BackgroundService`: ticks every café at 30 Hz with a fixed delta, sends its events, then every 3rd tick a snapshot, to the café's SignalR group |
| Hub | `CafeHub.cs` | `CreateRoom(token)` / `JoinRoom(code, token)` / `HostSavedCafe(token, save)` return a `JoinResult`; command methods only enqueue, with the player id taken from the connection |

On the client, `TitleScreen` connects, creates or joins a room, waits for the first snapshot and hands a
`ServerCafeSession` to `GameManager` (`GameManager.ServerSession`). `ServerCafeSession` sends commands and
queues incoming `Snapshot` / `Event` messages, which `Update()` applies on Godot's main thread. Other players
are drawn by `World/RemotePlayerView.cs`.

The server is packaged by the `Dockerfile` and published to ghcr.io by `.github/workflows/server-image.yml`
on every push to `main` that touches the server or `shared/`.

### Who does what: alone vs. online

| Feature | Alone (local) | Online (server) |
|---|---|---|
| Money, satisfaction, shift timer | `LocalCafeSession.Update` | Server tick (`CafeRoom.Tick`), sent in the snapshot |
| Customer spawning, patience, leaving | `LocalCafeSession` (random) | Server |
| Order preparation & status | `LocalCafeSession` | Server |
| PC / router breakdowns & repairs | `LocalCafeSession` | Server (trusts the client's hold time for now) |
| Which order a player carries | `PlayerState.CarriedOrderId` | Server (prevents two players taking the same order) |
| Player id | `GameManager.LocalPlayerId = 1` | `JoinResult.PlayerId` from `CreateRoom` / `JoinRoom` |
| Player movement & collision | Client only | Client; position sent with `ReportPosition` ~15×/s and drawn by the others |
| Stamina & sprinting | `StaminaRules` via `UpdateMovement`, run by the client | Server: the client sends `SetMovement` when the keys change, the server applies `StaminaRules` every tick |
| Bubbles, prompts, HUD, effects | Client | Client (unchanged) |
| Day progression, goals, prestige, XP & skill points | `LocalCafeSession` + rule files | Server |
| AI employees (decisions, movement, work) | `StaffAi` inside `LocalCafeSession` | Server runs `StaffAi`; clients only draw `StaffState.Position` |
| Hiring, firing, wages | `HireStaff` / `FireStaff` commands, wages at day end | Server |
| Café layout & walking grid | Built from the Godot level (`CafeWorld.BuildLayout`) | Server loads `level.json`, exported from the level by `scenes/dev/ExportLevel.tscn` (`Core/LevelData.cs`) |
| Buildings, upgrades, furniture, kitchen (`CafeState.Slots`, `CafeState.Kitchen`) | `BuyPc` / `UpgradeSlot` / `BuyDecor` / `BuyKitchen` commands | Server (validates money), same slots as the game thanks to `level.json` |
| Save game | `SaveData` → JSON file `user://savegame.json` (`Game/SaveSystem.cs`), written at the end of each day | The server sends the host a `SaveData` at the end of each day (`CafeSaved`); the host's game writes `user://online_cafe.json` |
| Debug keys (`Debug*` methods) | `LocalCafeSession` only | Not available |

## Terminal commands

```bash
cd maid-in-lan
dotnet build                                   # compile C# (Godot also does this on F5)
godot --path .                                 # run the game
godot --headless --path . res://scenes/dev/SmokeTest.tscn   # automated play-through, exit code 0 = pass
godot --headless --path . --fixed-fps 60 res://scenes/dev/SmokeTest.tscn -- --soak   # + a full day run by staff only
```

`godot` = your Godot .NET executable, e.g. `Godot_v4.7.2-stable_mono_linux.x86_64`.
