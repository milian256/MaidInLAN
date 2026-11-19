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
| **Rules** | `scripts/Core/LocalCafeSession.cs`, `ShiftRules.cs`, `Menu.cs` | The only code that *changes* state. No `using Godot;` in `Core/`. |
| **Boundary** | `scripts/Core/ICafeSession.cs` | Commands in (return `void`), state + events out. |
| **Input & interaction** | `scripts/World/Player.cs`, `IInteractable.cs` | Turns key presses into commands. |
| **Presentation** | `scripts/World/*`, `scripts/UI/*` | Reads state, shows it. Never stores gameplay data of its own. |

**Why commands return nothing:** with a server, the answer arrives later over the network. If the UI
already works by "send command → watch the state change", nothing has to be rewritten when the
answer starts coming from the server instead of from `LocalCafeSession`.

**Why `Core/` has no Godot types:** the same files can later be moved into a shared .NET class library
referenced by both the Godot project and the ASP.NET Core server, so the rules exist only once.

## Scenes and Godot concepts used

- **Isometric TileMapLayer** (`Cafe.tscn` → `Floor`, `Walls`): TileSets in `art/tiles/*.tres` use
  *Isometric* shape, *Diamond Down* layout, 32×16 tiles. Walls are 32×64 tiles with a texture origin
  offset so they stand on the back edges of the room. Paint new floor with the TileMap editor.
  Both layers sit at `(-16, -8)` so that **cell (x, y) has its centre at ((x−y)·16, (x+y)·8)**. Use that
  formula to place furniture exactly on a tile.
- **Y-sorting** (`Entities` node, `y_sort_enabled`): everything that stands on the floor is a child of
  `Entities`, and Godot draws it by its Y position so things in front cover things behind. Each object's
  origin is the floor point it stands on (sprites use `offset` to sit above it). Multi-cell objects
  (counter, PC + chair) are split into per-cell sprites inside a y-sorted parent, so the sorting stays correct.
- **CharacterBody2D + MoveAndSlide** (`Player.cs`): screen-space input with the vertical axis halved,
  so walking speed is the same in every floor direction. In isometric view the floor axes aren't at
  right angles on screen, so walking *into* a row of desks makes you slide along it. That's normal.
- **Collision**: furniture is `StaticBody2D` with a small diamond `CollisionPolygon2D` "footprint" on
  the floor; the room is a `CollisionPolygon2D` in *Segments* mode (`RoomBounds`). Physics layer 1 = world.
- **Interaction**: each interactable has an `Area2D` on physics layer 2 ("interaction"). The player's
  `InteractionSensor` area finds overlapping ones; the nearest that returns a prompt wins. Prompts can be
  disabled (info only) or require holding the key (`HoldSeconds`).
- **Scene instancing**: `ComputerStation.tscn` is reused six times with different exported `StationId`
  / `DisplayName`. `Prop.tscn` is reused for all decoration (only the sprite frame differs).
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
| Bubbles, prompts, HUD, effects | Client | Client (unchanged) |
| Debug keys (`Debug*` methods) | `LocalCafeSession` only | Not available / admin endpoint |
