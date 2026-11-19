# Architecture

## The big idea: state + rules are separate from what you see

```
          ┌──────────────── Godot client ────────────────┐
 keyboard │  Player.cs ──(nearest IInteractable)──┐      │
 ───────▶ │                                       ▼      │
          │  ComputerStation / Counter / NetworkRack     │
          │        │ commands: TakeOrder, PickUpOrder,   │
          │        │ ServeOrder, RepairEquipment         │
          │        ▼                                     │
          │  GameManager.Session : ICafeSession ◀── today: LocalCafeSession (rules run here)
          │        │ State (CafeState)   + EventRaised   │    later: ServerCafeSession (HTTP/JSON)
          │        ▼                                     │
          │  Views read State every frame:               │
          │  stations, CustomerView, Hud, counter items  │
          └──────────────────────────────────────────────┘
```

| Layer | Where | Rule of thumb |
|---|---|---|
| **State** | `scripts/Core/CafeState.cs` | Plain data classes (money, satisfaction, customers, orders, equipment, players). Serializable to JSON. |
| **Rules** | `scripts/Core/LocalCafeSession.cs` plus focused rule files: `StaminaRules`, `ProgressionRules` (XP, skills), `PrestigeRules`, `GoalRules`, `GameClock`; tuning in `ShiftRules.cs`, `Menu.cs` | The only code that *changes* state. No `using Godot;` in `Core/`. |
| **Boundary** | `scripts/Core/ICafeSession.cs` | Commands in (return `void`), state + events out. |
| **Input & interaction** | `scripts/World/Player.cs`, `IInteractable.cs` | Turns key presses into commands. |
| **Presentation** | `scripts/World/*`, `scripts/UI/*` | Reads state, shows it. Never stores gameplay data of its own. |

**Why commands return nothing:** with a server, the answer arrives later over the network. If the UI
already works by "send command → watch the state change", nothing has to be rewritten when the
answer starts coming from the server instead of from `LocalCafeSession`.

**Why `Core/` has no Godot types:** the same files can later be moved into a shared .NET class library
referenced by both the Godot project and the ASP.NET Core server, so the rules exist only once.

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
  (`TakeOrder`, `PickUpOrder`, `ServeOrder`, `RepairEquipment`). Each frame an employee is *Idle* (pick the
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

## Plan for the ASP.NET Core server

Not implemented. This is the intended path:

1. **Shared library**: move `scripts/Core/*` into `MaidInLAN.Shared` (class library, `net8.0`), referenced
   by the Godot project and the server. `LocalCafeSession` becomes the server's rules engine (rename e.g.
   `CafeSimulation`); the server ticks it with a timer (`BackgroundService`).
2. **HTTP API** (JSON, first version):

   | Method & path | Body | Purpose |
   |---|---|---|
   | `POST /api/cafes/{id}/join` | `{ name }` | Returns `playerId` (replaces the hard-coded player 1) |
   | `GET  /api/cafes/{id}/state?since={version}` | – | Current `CafeState` (+ a version number) |
   | `GET  /api/cafes/{id}/events?after={n}` | – | Events since n (for toasts/effects) |
   | `POST /api/cafes/{id}/shift/start` | – | `StartShift` |
   | `POST /api/cafes/{id}/orders/take` | `{ playerId, customerId }` | `TakeOrder` |
   | `POST /api/cafes/{id}/orders/pickup` | `{ playerId }` | `PickUpOrder` |
   | `POST /api/cafes/{id}/orders/serve` | `{ playerId, customerId }` | `ServeOrder` |
   | `POST /api/cafes/{id}/equipment/{equipmentId}/repair` | `{ playerId }` | `RepairEquipment` |

3. **Client**: write `ServerCafeSession : ICafeSession` using Godot's `HttpRequest` node or
   `System.Net.Http.HttpClient`. Commands → POST. `Update()` → poll state ~5–10×/s and replace `State`.
   Then change **one line** in `GameManager._Ready`. Later, polling can be replaced with WebSockets/SignalR.
4. **Other players**: `PlayerState` needs a position so others can be drawn; send your position
   periodically and spawn a second `Player.tscn` (with `Look = 1`, pink uniform, no input) for each remote
   player. Remote players' movement is purely visual; only commands change the café.
5. **Server-side validation** the client currently skips: is the player actually near the station? Was
   the repair really held long enough (server can time it from a `StartRepair` command)?
6. **Persistence**: total money, shift number, stats per café in a database (EF Core + SQLite/PostgreSQL).

### What exactly needs to move to / be connected to the API

| Feature | Today (local) | With the server |
|---|---|---|
| Money, satisfaction, shift timer | `LocalCafeSession.Update` | Server tick, sent in state |
| Customer spawning, patience, leaving | `LocalCafeSession` (random) | Server |
| Order preparation & status | `LocalCafeSession` | Server |
| PC / router breakdowns & repairs | `LocalCafeSession` | Server (validates repair commands) |
| Which order a player carries | `PlayerState.CarriedOrderId` | Server (prevents two players taking the same order) |
| Player id | `GameManager.LocalPlayerId = 1` | Returned by `join` |
| Player movement & collision | Client only | Client, position shared for display |
| Stamina & sprinting | `StaminaRules` via `UpdateMovement`, run by the client | Client predicts with the same `StaminaRules`, server re-checks it from reported movement |
| Bubbles, prompts, HUD, effects | Client | Client (unchanged) |
| Day progression, goals, prestige, XP & skill points | `LocalCafeSession` + rule files | Server |
| AI employees (decisions, movement, work) | `StaffAi` inside `LocalCafeSession` | Server runs `StaffAi`; clients only draw `StaffState.Position` |
| Hiring, firing, wages | `HireStaff` / `FireStaff` commands, wages at day end | Server |
| Café layout & walking grid | Built from the Godot level (`CafeWorld.BuildLayout`) | Server loads the same `CafeLayout` (e.g. exported to JSON once) |
| Buildings, upgrades, furniture (`CafeState.Slots`) | `BuyPc` / `UpgradeSlot` / `BuyDecor` commands | Server (validates money) |
| Save game | `SaveData` → JSON file `user://savegame.json` (`Game/SaveSystem.cs`), written at the end of each day | Server database; `SaveData` maps directly to a table/document per café |
| Debug keys (`Debug*` methods) | `LocalCafeSession` only | Not available / admin endpoint |
