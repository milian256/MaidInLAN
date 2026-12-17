# Multiplayer guide for MaidInLAN

> **Status (December 2026):** M0 to M2 and rooms with join codes are done, M3 mostly, M4 and M5 in part.
> The table below says what is left; each ticket also has a status line. Steps that are done are kept as a
> record of how it was built.
> **Audience:** two people who are fairly new to C# and networking. The two of you write the code; this
> file explains what to build, in which order, what the words mean, and where the traps are.

## Progress

| Milestone | Status | Left to do |
|---|---|---|
| **M0** Prepare | Done (PR #9 added the level export) | M0-3 `[JsonIgnore]` + JSON round-trip test |
| **M1** Server | Done | The bot test (M1-4) was never written |
| **M2** One client | Done | - |
| **Rooms** | Done (PR #7) | Limit per IP address |
| **M3** Two players | Mostly done | Position sanity checks (M3-2), real interpolation for players and staff (M3-3). Done: token identity (M3-1) |
| **M4** Day flow | Mostly done | AFK players. Done: everyone-ready check with "2/3 ready" (PR #9), a lobby before day 1, rejoin with your own player, the host keeps the café's save |
| **M5** Internet | Mostly done | Runs as a Docker container behind Caddy with HTTPS (`ServerAddress` in `TitleScreen.cs`). Left: rate limit, server-timed repairs, distance checks, and the lag with 20 players found by the load test (`server/LoadTest`) |

## Contents

1. [The plan in one minute](#1-the-plan-in-one-minute)
2. [Glossary: the words you will meet](#2-glossary-the-words-you-will-meet)
3. [The big picture](#3-the-big-picture)
4. [Before you start](#4-before-you-start): tools, git teamwork, running two clients
5. [Roadmap](#5-roadmap)
6. [Milestone 0: prepare the code (no networking)](#6-milestone-0-prepare-the-code-no-networking)
7. [Milestone 1: the server runs without a client](#7-milestone-1-the-server-runs-without-a-client)
8. [Milestone 2: one real client](#8-milestone-2-one-real-client)
9. [Milestone 3: two players](#9-milestone-3-two-players)
10. [Milestone 4: the day flow (ready-check, saves, disconnects)](#10-milestone-4-the-day-flow)
11. [Milestone 5: the internet and the VPS](#11-milestone-5-the-internet-and-the-vps)
12. [Reference: protocol, code traps, ready-check rules](#12-reference)
13. [Testing](#13-testing)
14. [Open questions](#14-open-questions)
15. [When you are stuck](#15-when-you-are-stuck)

---

## 1. The plan in one minute

Today the whole café (customers, money, orders, staff AI) is simulated **inside the game**, by
`LocalCafeSession`. For multiplayer we move that simulation into a separate program, the **server**.
Every player's game becomes a **client** that sends *commands* ("I want to serve this customer") and
draws the *state* the server sends back.

The existing code already helps a lot:

- `scripts/Core/` (now `shared/MaidInLAN.Shared/Core/`) contains the rules and has **no Godot code**, so it can be reused on the server as it is.
- `ICafeSession` is the one door between the game and the rules. Today `LocalCafeSession` stands behind
  it; later a `ServerCafeSession` (talking over the network) will stand behind it instead.
- Commands return nothing; the game reacts when the state changes. That is exactly how network code
  works, so the screens and views barely need to change.

### Rooms and join codes

Decided together (December 2026):

| Question | Decision |
|---|---|
| Code format | Random **4 letters**, with confusing characters left out (no `O`/`0`, `I`/`1`) |
| Empty café | Closes a few minutes **after the last player leaves**, so a crashed game can come back |
| Who may create a café | **Anyone, but limited:** a small maximum number of cafés on the server and of players per café (suggested 5 and 4). A host password is *not* used for now; add one if strangers ever abuse it. |
| Joining | Only needs the code. Unknown codes are refused. |

What changes in the code:

| Part | Before | With rooms (done) |
|---|---|---|
| Café | One, made at startup | One per room, made on demand |
| Tick loop and command mailbox | One of each | One per room |
| Snapshots and events | Sent to every connection | Sent only to the connections in that room (SignalR groups) |
| Hub | `Join()` | `CreateRoom()` returns the code, `JoinRoom(code)` returns your player number |
| Title screen | Connects and plays at once | **Create café** and **Join with code** |

Known weak spot: because anyone may create a café, a stranger who finds the address could use up the room slots.
Cheap protections: small limits and rooms that close when empty (both done); an unguessable address and a limit per IP address (not yet: the address is in the game's code).

### Decisions already taken

| Question | Decision | Why |
|---|---|---|
| Who runs the rules? | One **authoritative server** (a console program). Clients only send commands and draw. | Nobody can cheat or get out of sync; the rules exist once. |
| Where does it run? | A **rented VPS / cloud machine** (the spare server managed through NeoRun, as a Docker container behind Caddy), so you can play over the internet. | Always on, reachable by both of you. |
| One café or many? | **Many cafés ("rooms") per server, Kahoot-style:** the host creates a café and gets a random **4-letter code**; friends join by typing it. See [Rooms and join codes](#rooms-and-join-codes). | One server can host several groups, and the code is how people get in. |
| Network library | **ASP.NET Core + SignalR** (WebSockets, messages as JSON). | Part of .NET, great documentation, typed messages, already matches `docs/ARCHITECTURE.md`. |
| Walking | Each client moves its own character and **reports its position**. | It is a friendly co-op game; this feels instant and keeps the server simple. |
| Starting a new day / building / hiring | **Everyone must press Ready** before the next shift starts. | Fair when several people are in the café. |

---

## 2. Glossary: the words you will meet

Skim this now, come back whenever a word is unclear.

| Term | Plain-language meaning |
|---|---|
| **Client** | The game on a player's PC. Draws things, reads the keyboard, talks to the server. |
| **Server** | A program without graphics that runs the rules for everybody and is the single source of truth. |
| **Authoritative** | "The server decides." If the client says "I'm rich", the server ignores it. |
| **Command** | A request from a client: "serve customer 4". It may be rejected. |
| **State / snapshot** | All the data describing the café right now (`CafeState`). A *snapshot* is one copy of it sent over the network. |
| **Event** | A one-off thing that happened ("order served"), used for sounds and floating text. Can't be lost, unlike a snapshot. |
| **Tick** | One step of the server's simulation. 30 ticks per second means the server calls `Update` every 1/30 s. |
| **Latency / ping** | How long a message takes to cross the network. Over the internet: 30 to 150 ms. |
| **Interpolation** | Showing a remote player slightly in the past and sliding smoothly between the last two known positions, so they don't jump. |
| **WebSocket** | A connection that stays open so both sides can send messages any time. |
| **SignalR** | A .NET library on top of WebSockets. You write methods on the server, and the client calls them by name (and the other way around). |
| **Hub** | The SignalR class on the server that receives calls from clients. |
| **Serialization / JSON** | Turning an object into text (and back) so it can travel over the network or into a file. The save game already does this. |
| **Class library** | A project that builds a `.dll` (reusable code), not a program you can start. `MaidInLAN.Shared` will be one. |
| **NuGet package** | A library you download and add to a project (`dotnet add package ...`). |
| **ProjectReference** | "This project uses the code of that project." The Godot game and the server both reference `Shared`. |
| **Solution (`.sln`)** | A file that groups several projects so `dotnet build` / your IDE handles them together. |
| **Interface** | A list of methods a class promises to have (`ICafeSession`). Lets you swap one implementation for another. |
| **Record** | A short way to write a class that just holds data, e.g. `record Join(string Name)`. Good for network messages. |
| **async / await** | C# keywords for "start this slow thing (a network call), continue when it finishes" without freezing everything. |
| **Thread** | A path of execution. Network code runs on other threads than the game's main loop, which causes the most common multiplayer bugs (see 4.5). |
| **Queue** | A to-do list: add at the back from one thread, take from the front on another. Our safe way to cross threads. |
| **Dependency injection (DI)** | ASP.NET hands your classes the things they need (via the constructor) instead of you creating them with `new`. You will see it in the server's `Program.cs`. |
| **BackgroundService** | An ASP.NET class that runs a loop for as long as the server lives. Our tick loop will be one. |
| **xUnit / unit test** | A small program that calls your code and checks the result (`dotnet test`). |
| **VPS** | A rented Linux machine in a data center. |
| **TLS / `wss://`** | Encryption for the connection (like `https://`). Needed on the internet so nobody can read or change the traffic. |
| **Reverse proxy** | A small program (Caddy) in front of your server that handles TLS and forwards traffic to it. |

---

## 3. The big picture

### 3.1 Projects

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','edgeLabelBackground':'#ffffff','clusterBkg':'#faf8ff','clusterBorder':'#b9b4d6'},'flowchart':{'curve':'basis','htmlLabels':true,'padding':14,'wrappingWidth':380,'nodeSpacing':40,'rankSpacing':55}}}%%
flowchart LR
    subgraph repo["MaidInLAN repository"]
        direction LR
        game["<b>maid-in-lan/</b><br/>Godot game<br/><i>scenes, views, UI</i>"]:::game
        shared["<b>shared/MaidInLAN.Shared</b><br/>class library (net8.0)<br/><i>Core rules and state, LevelData</i>"]:::lib
        server["<b>server/MaidInLAN.Server</b><br/>ASP.NET Core + SignalR<br/><i>rooms, hub, tick loop, level.json</i>"]:::server
        tests["<b>tests/MaidInLAN.Tests</b><br/>xUnit<br/><i>rules, rooms, level</i>"]:::infra
        tools["<b>server/TestClient</b><br/><b>server/LoadTest</b><br/><i>console client, many bots</i>"]:::infra
    end

    game -->|ProjectReference| shared
    server -->|ProjectReference| shared
    tests -->|ProjectReference| shared
    tests -->|ProjectReference| server
    tools -->|ProjectReference| shared
    tools -. "connect to" .-> server

    classDef game fill:#ffd6e8,stroke:#ff5fa3,stroke-width:2px,color:#3a0f26
    classDef server fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef room fill:#e0f7ff,stroke:#1fb5d6,stroke-width:2px,stroke-dasharray:5 3,color:#06303b
    classDef lib fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef infra fill:#e6dcff,stroke:#8b5cf6,stroke-width:2px,color:#20114d
    classDef good fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef bad fill:#ffe0e0,stroke:#ef4444,stroke-width:2px,color:#4a0d0d
    classDef decision fill:#ffffff,stroke:#6b6f8d,stroke-width:2px,color:#1b1730
```

The new projects live **next to** `maid-in-lan/`, not inside it. The Godot project automatically
compiles every `.cs` file below its own folder, so a server project inside it would be pulled into the game.

### 3.2 How a running game fits together

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','edgeLabelBackground':'#ffffff','clusterBkg':'#faf8ff','clusterBorder':'#b9b4d6'},'flowchart':{'curve':'basis','htmlLabels':true,'padding':14,'wrappingWidth':380,'nodeSpacing':40,'rankSpacing':55}}}%%
flowchart LR
    subgraph client["Godot game"]
        direction TB
        player["<b>Player.cs</b><br/>input and interaction"]:::game
        session["<b>ServerCafeSession</b><br/>implements ICafeSession"]:::game
        views["<b>Views and HUD</b><br/>read State every frame"]:::game
        player -->|commands| session
        session -->|"State, EventRaised"| views
    end

    subgraph server["Server (Docker, behind Caddy)"]
        direction TB
        hub["<b>SignalR hub</b><br/>CreateRoom, JoinRoom,<br/>player id per connection"]:::server
        queue[("mailbox<br/>of the room")]:::lib
        sim["<b>CafeRoom</b><br/>one LocalCafeSession per café,<br/>ticked 30 times a second"]:::room
        hub -->|enqueue| queue
        queue -->|"applied on each tick"| sim
        sim -->|"snapshots and events"| hub
    end

    session ==>|"commands and position (wss)"| hub
    hub ==>|"snapshot 10 times a second + events"| session

    classDef game fill:#ffd6e8,stroke:#ff5fa3,stroke-width:2px,color:#3a0f26
    classDef server fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef room fill:#e0f7ff,stroke:#1fb5d6,stroke-width:2px,stroke-dasharray:5 3,color:#06303b
    classDef lib fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef infra fill:#e6dcff,stroke:#8b5cf6,stroke-width:2px,color:#20114d
    classDef good fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef bad fill:#ffe0e0,stroke:#ef4444,stroke-width:2px,color:#4a0d0d
    classDef decision fill:#ffffff,stroke:#6b6f8d,stroke-width:2px,color:#1b1730
```

### 3.3 One command, from key press to everyone's screen

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','primaryTextColor':'#1b1730','actorBkg':'#ffd6e8','actorBorder':'#ff5fa3','actorTextColor':'#3a0f26','actorLineColor':'#b9b4d6','signalColor':'#6b6f8d','signalTextColor':'#1b1730','noteBkgColor':'#fff0c2','noteBorderColor':'#f0a500','noteTextColor':'#3d2a00','labelBoxBkgColor':'#e6dcff','labelBoxBorderColor':'#8b5cf6','labelTextColor':'#20114d','loopTextColor':'#20114d','sequenceNumberColor':'#ffffff'},'sequence':{'mirrorActors':false,'messageMargin':38,'boxMargin':8}}}%%
sequenceDiagram
    autonumber
    actor A as Player A
    participant GA as Game A
    participant H as Server hub
    participant R as Café room
    participant GB as Game B
    actor B as Player B

    Note over A,GB: Joining, once per connection
    A->>GA: Host online café (or a code)
    GA->>H: CreateRoom(token) or JoinRoom(code, token)
    H-->>GA: JoinResult (code, player id), then snapshots

    Note over A,GB: Playing
    loop about 15 times a second
        GA->>H: ReportPosition
    end
    A->>GA: presses E at a gamer
    GA->>H: ServeOrder(customer 4)
    H->>R: put the command in the mailbox
    Note over R: next tick, every 33 ms:<br/>check the rules, add the money,<br/>create an event
    R-->>H: event "served, +$7"
    H-->>GA: event
    H-->>GB: event
    loop every 100 ms
        R-->>H: snapshot of the whole café
        H-->>GA: snapshot
        H-->>GB: snapshot
    end
    GA->>A: floating "+$7"
    GB->>B: the order disappears
    Note over GA,GB: Each game replaces its state with the snapshot<br/>and moves the other players smoothly
```

Read this diagram twice. Almost every ticket below is one arrow of it.

---

## 4. Before you start

### 4.1 Install

Both of you need the same tools.

| Tool | Version | Notes |
|---|---|---|
| **.NET SDK** | 8, 9 or 10 | See the box below. Check what you have with `dotnet --list-sdks` and `dotnet --list-runtimes`. |
| **Godot 4.7.2, .NET edition** | 4.7.2 | The normal Godot cannot run C#. |
| **An IDE** | any | JetBrains Rider (free for non-commercial use), Visual Studio 2022, or VS Code with the *C# Dev Kit* extension. Rider/VS show errors and let you step through code with a debugger. Learn the debugger, it will save you hours. |
| **git** | any | Already in use. |

Quick check that everything works: `cd maid-in-lan && dotnet build`, then run the game.

#### Only .NET 10 installed? That works.

Tested with SDK/runtime 10 only (no .NET 8):

| Project | Target | Why |
|---|---|---|
| `maid-in-lan` (game) | `net8.0` (unchanged) | Godot 4.7 requires it. Godot runs it on a newer runtime. |
| `shared/MaidInLAN.Shared` | **`net8.0`** | The game references it, and a `net8.0` project cannot reference a `net10.0` one. A `net10.0` project *can* reference this `net8.0` library, so the server and the tests are fine. |
| `server/MaidInLAN.Server` | `net10.0` (the template default) | Runs on your runtime. The VPS gets a self-contained build (M5), so it needs no .NET installed. |
| `tests/MaidInLAN.Tests` | `net10.0` (the template default) | Same reason. |

Two things to know:

1. **`dotnet new ... -f net8.0` is rejected by SDK 10** ("'net8.0' is not a valid value for -f"). Create the
   project without `-f` and change `<TargetFramework>` in its `.csproj` by hand. Only `MaidInLAN.Shared`
   needs that edit. (The commands below already do it this way.)
2. **A `net8.0` program (not a library) refuses to start** without the .NET 8 runtime ("You must install
   .NET to run this application"). It runs if you set the environment variable `DOTNET_ROLL_FORWARD=Major`
   or add `<RollForward>Major</RollForward>` to its `.csproj`. You only need this if you ever create an app
   with `net8.0`; following the table above you won't.

**Agree on one SDK as a team.** If one of you has only SDK 10 and the other only SDK 8, the `net10.0`
server and tests will not build for the second person. Either both use 10, or both install the .NET 8 SDK
too (versions install side by side without problems) and you switch the server and tests to `net8.0`.

> **Tip:** on Linux, `dotnet` projects are started with `dotnet run --project <folder>`. Most commands
> in this guide are meant to be run from the **repository root** (the folder that contains `README.md`).

### 4.2 Working together without breaking each other's work

Split the work by *area*, so you rarely edit the same file:

| Person | Mostly works in |
|---|---|
| **Server person** | `shared/`, `server/`, `tests/` |
| **Client person** | `maid-in-lan/` (scripts, scenes, UI) |

Rules of thumb:

1. **One branch per ticket**, named like `m0-shared-library`. Never commit directly to `main`.
2. **Open a pull request and let the other person read it** before merging. Reading each other's code is
   the best way to learn. If something is unclear to the reviewer, that is a comment worth leaving in the code.
3. **Scenes (`.tscn`) and resources (`.tres`) are the worst files to merge.** Only one person edits a given
   scene at a time; say so in your chat before you start. Scripts (`.cs`) merge fine.
4. **Pull before you start working**, and commit small and often. A message like `Move Core to Shared
   library` is better than `stuff`.
5. The `shared/` code is used by both sides. If you must change something there, tell the other person
   (and re-run the game and the tests).
6. Godot creates a `.cs.uid` file next to every script. They are committed in this repo. When you *move* a
   script, move or delete its `.uid` too (the steps below say how).

### 4.3 Running two clients on one PC

You will test a lot with two game windows. In the Godot editor use **Debug → Customize Run Instances…**
and enable multiple instances. Give the second instance the environment variable `MAID_PLAYER=2`, otherwise
both windows use the same player token and the second takes over the first one's player (M3-1). Start the server first (`dotnet run --project server/MaidInLAN.Server`),
then press F5.

### 4.4 Learn as you go

Spend 30 to 60 minutes on each of these when you reach the milestone that needs it. Search the titles; Microsoft's docs are
excellent.

| Before | Topic (search for it) |
|---|---|
| Milestone 0 | "dotnet new" and solutions; "xUnit getting started"; "System.Text.Json how to serialize" |
| Milestone 1 | "ASP.NET Core BackgroundService"; "PeriodicTimer"; "ASP.NET Core dependency injection basics" |
| Milestone 2 | "ASP.NET Core SignalR introduction"; "SignalR .NET client"; "C# async await" |
| Milestone 3 | "client-side interpolation multiplayer games" (Gabriel Gambetta's articles are great) |
| Milestone 5 | "systemd service", "Caddy reverse proxy" |

### 4.5 The one rule that causes most multiplayer bugs: threads

- **Godot nodes may only be touched from Godot's main thread.** Network messages arrive on other threads
  (SignalR calls your handler on a background thread). If that handler changes a `Sprite2D`, a `Label`, or
  even the state the views read, you get random crashes that are hard to reproduce.
  **Fix:** the handler only puts the message into a thread-safe queue (`ConcurrentQueue<T>`); the game
  drains the queue in `Update()` / `_Process`, which runs on the main thread.
- **The server has the same problem in reverse.** SignalR calls hub methods from many threads at once, but
  the simulation (`CafeSimulation`) is not thread-safe and must be touched by **one** thread only (the tick
  loop). **Fix:** hub methods only enqueue commands; the tick loop executes them.
- **Do not keep café data in the hub class.** SignalR creates a new hub object for every call. Anything
  you store in a hub field is gone on the next call. Put shared things into a class registered as a
  singleton (see "dependency injection").

---

## 5. Roadmap

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','edgeLabelBackground':'#ffffff','clusterBkg':'#faf8ff','clusterBorder':'#b9b4d6'},'flowchart':{'curve':'basis','htmlLabels':true,'padding':14,'wrappingWidth':380,'nodeSpacing':40,'rankSpacing':55}}}%%
flowchart LR
    m0["<b>M0</b> Prepare<br/>shared library,<br/>tests, level export<br/><i>done</i>"]:::good
    m1["<b>M1</b> Server<br/>runs headless<br/><i>done</i>"]:::good
    m2["<b>M2</b> One client<br/>connect, snapshots,<br/>commands<br/><i>done</i>"]:::good
    r["<b>Rooms</b><br/>join codes<br/><i>done</i>"]:::good
    m3["<b>M3</b> Two players<br/>positions, remote<br/>avatars<br/><i>mostly done</i>"]:::lib
    m4["<b>M4</b> Day flow<br/>ready check, saves,<br/>disconnects<br/><i>mostly done</i>"]:::lib
    m5["<b>M5</b> Internet<br/>Docker, HTTPS,<br/>deploy<br/><i>mostly done</i>"]:::lib
    m0 --> m1 --> m2 --> r --> m3 --> m4 --> m5

    classDef game fill:#ffd6e8,stroke:#ff5fa3,stroke-width:2px,color:#3a0f26
    classDef server fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef room fill:#e0f7ff,stroke:#1fb5d6,stroke-width:2px,stroke-dasharray:5 3,color:#06303b
    classDef lib fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef infra fill:#e6dcff,stroke:#8b5cf6,stroke-width:2px,color:#20114d
    classDef good fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef bad fill:#ffe0e0,stroke:#ef4444,stroke-width:2px,color:#4a0d0d
    classDef decision fill:#ffffff,stroke:#6b6f8d,stroke-width:2px,color:#1b1730
```

| Milestone | You can play... | Biggest new thing you learn |
|---|---|---|
| **M0** | exactly as before | Projects, solutions, unit tests |
| **M1** | nothing yet; a bot plays on the server | ASP.NET host, background loop |
| **M2** | alone, but the rules run on your own server | SignalR, async, crossing threads |
| **M3** | with your friend, on one PC or one LAN | Interpolation, identity |
| **M4** | whole days with a ready-check and saves | State machines, disconnect handling |
| **M5** | over the internet | TLS, deployment |

Agree the messages in section 12.1 together at the start of **M1**. After that you can mostly work in
parallel: the server person builds M1 while the client person builds the pieces of M0 and the
`ServerCafeSession` skeleton.

---

## 6. Milestone 0: prepare the code (no networking)

**Goal:** the game plays exactly like today, but the code is organised so a server can reuse it.
**Definition of done:** `dotnet build` shows 0 errors in the game and in `tests/`; the smoke test passes;
you can start the game and play a day.

### M0-1 Move `Core` into a shared class library (server person)

> **Done** (PR #1). The library is `shared/MaidInLAN.Shared`, the solution `MaidInLAN.slnx`.

*Why:* both the game and the server need the rules, and they should exist only once.

An empty file `shared/MaidInLAN.Shared/MaidInLAN.Shared.csproj` already exists. **A 0-byte `.csproj` is
broken**; either fill it as in step 3 or delete the folder and start with step 2.

1. Create the branch: `git switch -c m0-shared-library`.
2. Create the class library and a solution (from the repo root):
   ```bash
   dotnet new classlib -n MaidInLAN.Shared -o shared/MaidInLAN.Shared
   dotnet new sln -n MaidInLAN
   dotnet sln add shared/MaidInLAN.Shared
   ```
   (`dotnet new classlib` also creates a `Class1.cs`: delete it. With SDK 10 the solution file may be named
   `MaidInLAN.slnx`; that is fine, all `dotnet sln` commands work the same. Don't add `-f net8.0`: SDK 10
   rejects it, see the box in 4.1. You change the framework by hand in the next step.)
3. Open `shared/MaidInLAN.Shared/MaidInLAN.Shared.csproj` and make it match the game's settings:
   - `TargetFramework` must be changed from `net10.0` to **`net8.0`** (Godot 4.7 needs it).
   - `Nullable` should be `disable` and `ImplicitUsings` `disable`, like the Godot project, because the existing
     files were written without them.
4. Move the files (the `Core` code has no Godot types; the one `using Godot` that a text search finds is
   inside a comment):
   ```bash
   mkdir -p shared/MaidInLAN.Shared/Core
   git mv maid-in-lan/scripts/Core/*.cs shared/MaidInLAN.Shared/Core/
   git rm maid-in-lan/scripts/Core/*.uid
   ```
   The namespace stays `MaidInLAN.Core`, so no `using` lines have to change.
5. Build the library: `dotnet build shared/MaidInLAN.Shared`. If a file complains about Godot, it is not
   as pure as it looks; tell the group before you fix it.
6. Let the game use the library. In `maid-in-lan/MaidInLAN.csproj`, inside `<Project>`, add:
   ```xml
   <ItemGroup>
     <ProjectReference Include="..\shared\MaidInLAN.Shared\MaidInLAN.Shared.csproj" />
   </ItemGroup>
   ```
7. Create a **root `.gitignore`** that contains `bin/` and `obj/` (the Godot folder has its own, the new
   projects don't). Check `git status`: no `bin` or `obj` folders should be listed.
8. Verify: `cd maid-in-lan && dotnet build`, open the project in Godot, play a day, then run the smoke
   test from the README (`godot --headless --path . res://scenes/dev/SmokeTest.tscn`).

*Common mistakes:* leaving the `.cs.uid` files behind (Godot complains about orphan files); putting the new
folder *inside* `maid-in-lan/` (the game then compiles it twice); forgetting that a pull request that moves
many files is easiest to review if it contains **only** the move.

### M0-2 Unit tests for the rules (server person)

> **Started:** `tests/MaidInLAN.Tests` exists, with building and room tests. The rule tests listed below are still worth writing.

*Why:* the rules will soon run on a server where you cannot click through the game. Tests are your safety
net, and they are also the quickest way to learn how the rules behave.

1. Create the test project and add it:
   ```bash
   dotnet new xunit -n MaidInLAN.Tests -o tests/MaidInLAN.Tests
   dotnet sln add tests/MaidInLAN.Tests
   dotnet add tests/MaidInLAN.Tests reference shared/MaidInLAN.Shared
   ```
2. `LocalCafeSession` can be created without Godot: its constructor takes a list of `SlotInfo` (what PC
   spots exist). Without a `Layout` the AI staff simply stand still, which is fine for tests.
3. Write tests in the **Arrange / Act / Assert** shape: set up a situation, do one command, check the
   result. Ideas for the first tests (one `[Fact]` each):
   - serving the wrong customer is rejected (listen to `EventRaised` for an `ActionRejected`);
   - picking up an order with full hands is rejected;
   - repairing broken equipment makes it work again;
   - money goes up after a served order.
   Use `session.DebugSpawnCustomer(...)` / `DebugMakeCustomerOrder(...)` to create situations, and call
   `session.Update(0.1)` in a loop to let time pass. Pass a fixed random `seed` to the constructor so tests
   behave the same every time.
4. Run them: `dotnet test`.

### M0-3 Make the state ready for the network (server person)

> **Open.** Snapshots work without it (computed properties are sent but ignored when read), so it only saves bytes.

1. `CafeState` has computed properties (`Comfort`, `PrestigeLevel`, `IsNetworkDown`). Today they would be
   written into every snapshot. Mark them with `[JsonIgnore]` (from `System.Text.Json.Serialization`).
2. Write a test that creates a busy state (run the session for a while), turns it into JSON with
   `System.Text.Json` (use the same options as `SaveSerializer`: enums as names), reads it back, and compares
   important values. Things that can go wrong: `Point2` (a `record struct`), nullable enums, `int?`.
3. Print the JSON length of a typical mid-day state (`json.Length`). **Write the number down.** It decides
   how often snapshots can be sent later (section 12.3).

### M0-4 Players need a position (client person)

> **Done** for the position (`PlayerState.Position`, `ReportPosition`). There is no facing field: `RemotePlayerView` works out the direction from the movement. Instead of an `IsLocal` switch, other players are drawn by a separate `RemotePlayerView`.

Other players must be drawn where they really are, so the state needs to know.

1. In `PlayerState` add `Position` (a `Point2`) and a facing direction. Decide together whether `Facing`
   is an enum in `Core` (Core has no Godot types, so it cannot use `Vector2`).
2. Add a **new** command to `ICafeSession`, for example `ReportPosition(int playerId, Point2 position, ...)`.
   It is cleaner than changing `UpdateMovement`, which only handles stamina. Implement it in
   `LocalCafeSession` (just store the values) and call it from `Player.cs` every physics frame.
3. `Player.cs` needs a switch like `IsLocal` (default true): a remote player has no input and no interaction
   sensor, and its position comes from the state. You don't have to finish the remote player now; the switch
   and the position are enough.

### M0-5 Every command needs to know who sent it (server person)

> **Done** (PR #2).

Look at `LocalCafeSession.HireStaff`, `FireStaff`, `BuyPc`, `UpgradeSlot`, `BuyDecor`: they take **no
player id**, and every rejection message is hard-coded to player 1 (`Reject(1, ...)`). In multiplayer a
"not enough money" message would always go to player 1.

1. Add an `int playerId` parameter to those five methods in `ICafeSession` and `LocalCafeSession`, and use
   it in `Reject`.
2. Fix all callers (the compiler lists them: `StaffPanel`, `BuildPanel`, tests, `SmokeTest`). `GameManager.LocalPlayerId`
   is the id to pass.
3. Run tests and the smoke test.

### M0-6 Export the level to JSON (client person; the hardest ticket of M0)

> **Done** (PR #9): `scenes/dev/ExportLevel.tscn` writes `server/MaidInLAN.Server/level.json`, which every
> `CafeRoom` loads (`Core/LevelData.cs`). The walkable floor is measured with every spot built, so the server never
> rebuilds it. How to re-export: `SERVER_CHANGES_FOR_CLIENT.md`, last section.

*Why:* the server has no Godot, so it cannot read `Cafe.tscn`. But the rules need to know which PC spots
exist (`SlotInfo`) and where staff can walk (`CafeLayout`, `NavGrid`). Today `GameManager._Ready` and
`CafeWorld.BuildLayout()` build both from the scene. We write them to a file once and let the server load
that file.

1. Read `GameManager._Ready` (where `SlotInfo` is created) and `CafeWorld.BuildLayout()` (where the grid
   and the service points are created). Everything the server needs is computed there.
2. Plan the file together. A suggestion:

   | Field | Content |
   |---|---|
   | `cellSize`, `width`, `height` | grid size (32 px cells today) |
   | `floorCells` | which cells have floor |
   | `slots` | `id`, name, kind, start level, start furniture, exactly like `SlotInfo` |
   | `footprints` | furniture outlines (polygons), each tagged with the **slot id** it belongs to, or `null` if it is always there |
   | `door`, `counterPoint`, `servicePoints`, `idlePoints` | the named spots |

   The tags matter: an **unbuilt** PC spot has no collision today (`ApplyBuildState` disables it), so the
   server must apply the *slot state* when it rebuilds the walkable grid.
3. Write a small Godot scene + script (like `scenes/dev/SmokeTest.tscn`) that gathers this data and writes
   `level.json`. It should run headless: `godot --headless --path . res://scenes/dev/ExportLevel.tscn`.
4. In `Shared` add a `LevelData` class and a loader that builds the `SlotInfo` list and a `CafeLayout`
   from the JSON plus the slot levels.
5. **Check it:** add a smoke-test check that the grid built from `level.json` for the starting state equals
   the grid from `BuildLayout()`. Otherwise it silently drifts when someone changes the level.
6. Commit `level.json` and re-export whenever the level changes.

### M0 review checklist

- [ ] `dotnet build` of the game, `dotnet test` and the smoke test all pass.
- [ ] No Godot types in `shared/`.
- [ ] Both of you can explain why `LocalCafeSession` must not use random numbers or time from Godot.

---

## 7. Milestone 1: the server runs without a client

**Goal:** a console program simulates a café and a *bot* (a script that plays) completes a day.
**You learn:** the ASP.NET host, background services, running simulated time faster than real time.

### M1-1 Agree the protocol (both, ~1 hour)

> **Done**, but simpler than planned: the hub methods themselves are the protocol (see 12.1). The only shared message type is `Core/JoinResult.cs`; there is no `Protocol/` folder.

Sit down together and decide the message names and fields in section 12.1. Put them as `record`s in
`shared/MaidInLAN.Shared/Protocol/`. They are the contract: changing them later means both of you change code.

### M1-2 The server project (server person)

> **Done** (PR #3).

```bash
dotnet new web -n MaidInLAN.Server -o server/MaidInLAN.Server
dotnet sln add server/MaidInLAN.Server
dotnet add server/MaidInLAN.Server reference shared/MaidInLAN.Shared
```

The template picks your SDK's framework (`net10.0` if you only have SDK 10). Leave it; only
`MaidInLAN.Shared` has to be `net8.0` (see 4.1).

`dotnet new web` creates a tiny `Program.cs`. SignalR is already part of ASP.NET, so no package is needed.
Start it with `dotnet run --project server/MaidInLAN.Server`.

### M1-3 The tick loop (server person)

> **Done:** `RoomService` (the `BackgroundService`) ticks every `CafeRoom` with a fixed 1/30 s. `LocalCafeSession` was not renamed.

1. Create a `CafeHost`-style class that owns **one** simulation: it loads `level.json` (add it to the
   server project and set *Copy to output directory*), builds the `SlotInfo` list and `Layout`, and creates the
   simulation (`LocalCafeSession`; rename it to `CafeSimulation` once your tests exist, then rename is safe).
2. Run it from a `BackgroundService` (look up `AddHostedService`, `ExecuteAsync`, `PeriodicTimer`). In every
   iteration call `Update` with a **fixed** delta (for 30 ticks per second `1.0 / 30`), not "time since
   last frame". Fixed steps make the simulation predictable and testable.
3. Register the class as a **singleton** in `Program.cs` so other parts (the hub later) can receive it
   through their constructor.
4. First checks: log "Day 1 started" and customer spawns with the normal `ILogger`.

### M1-4 A bot that plays (server person)

> **Open.** `server/TestClient` is a console client that can create or join a café and prints events, but there is no automated bot test.

Before any networking, prove the server logic works: a test that creates the simulation, loops
`Update(1.0/30)` for 180 simulated seconds (this runs in milliseconds, not minutes) and uses the same
commands a human uses (`TakeOrder`, `PickUpOrder`, `ServeOrder`, `RepairEquipment`) whenever a customer
needs something. The existing `SmokeTest.cs` in the game is a good template for what to do.

### M1-5 Simulation hardening (server person)

- Make sure nothing in `shared/` reads the clock (`DateTime.Now`) or Godot time; everything uses the `delta`.
- Make sure a started simulation can run **without** a `Layout` (tests) and **with** one (server).

**Done when:** `dotnet run` on the server prints events, and the bot test finishes a day with money > 0.

---

## 8. Milestone 2: one real client

**Goal:** you play the normal game, but every rule runs on the server.
**You learn:** SignalR from both sides, async/await, handing data between threads.

### M2-1 The hub (server person)

> **Done** (`CafeHub.cs`). JSON uses the default settings on both sides, so enums travel as numbers (not strings as suggested in step 7). Events are sent before the snapshot of the same tick; there is no sequence number.

1. Add SignalR (`builder.Services.AddSignalR()`) and map a hub class that inherits from `Hub`
   (`app.MapHub<CafeHub>("/cafe")`; look up the exact usage in the SignalR tutorial).
2. For every command in the protocol, add a hub method with the same name and parameters.
   **Do not execute the command in the hub method.** Only put it into a thread-safe queue (a
   `ConcurrentQueue`) together with the player id belonging to *this connection*.
3. Remember who is who: a singleton "connection registry" maps the connection id (`Context.ConnectionId`) to a
   player id. **Never** accept a player id from the message itself.
4. In the tick loop, empty the queue **before** `Update`, calling the matching session method for each command.
5. After the tick (every 2nd or 3rd tick) send a snapshot: use `IHubContext<CafeHub>` (you cannot use `this`
   outside a hub) and `Clients.All.SendAsync("Snapshot", ...)`.
6. Forward every `EventRaised` event the same way, in order, with a running sequence number.
7. Configure JSON the same on both sides (enums as strings, as in `SaveSerializer`): look up
   `AddJsonProtocol`. Mismatched settings are a classic "it connects but nothing works" bug.

### M2-2 `ServerCafeSession` (client person)

> **Done** (`scripts/Game/ServerCafeSession.cs`).

1. Add the SignalR client package to the game project:
   ```bash
   cd maid-in-lan
   dotnet add package Microsoft.AspNetCore.SignalR.Client --version "8.*"
   ```
2. Create `ServerCafeSession : ICafeSession` (in `scripts/Game/`, it uses networking so it does **not** belong
   in `Shared`). Every command method just *sends* the matching message and returns.
3. Receiving: build the connection (`HubConnectionBuilder`, `WithUrl`, `WithAutomaticReconnect`), register
   handlers with `connection.On<...>("Snapshot", ...)`. **In the handler only enqueue** (section 4.5).
4. `Update(delta)` runs every frame on the main thread: take everything from the queue; for a snapshot,
   replace `State` with the newest one (older ones can be dropped); for events, raise `EventRaised`.
5. Methods that don't apply to a client (`StartShift`, `Update` simulation, debug) become no-ops or send
   `SetReady` later.
6. Connect with `await connection.StartAsync()` inside an `async` method. Don't block on the result with
   `.Result` or `.Wait()`; it can freeze the game.

### M2-3 Connect screen and starting the game (client person)

> **Done**, with rooms: **Host online café** / **Join with code** on the title screen. The server address is fixed in `TitleScreen.cs`; set `MAID_SERVER=localhost:5009` to use a local server. The property is called `GameManager.ServerSession`.

1. `TitleScreen` gets a **Join server** button with fields for address and name. The existing pattern
   `GameManager.SaveToLoad` (set by the title screen before `Main` loads) is the model: add something like
   `GameManager.PendingSession`.
2. In `GameManager._Ready`, if a pending server session exists use it; otherwise create `LocalCafeSession`
   as today. This is the "one line to change" from `docs/ARCHITECTURE.md`.
3. Show a "Connecting…" state and a readable error if it fails (wrong address, wrong password, server full).
4. Start on the title screen, connect, wait for the **first snapshot**, then load `Main`.

### M2 test plan

- Start the server, start one client, play a full day. Everything should behave as before.
- Kill the server while playing: the client must show an error and not crash.

**Done when:** one player can do the whole loop (take order → pick up → serve → repair), and the money in the
HUD comes from the server.

---

## 9. Milestone 3: two players

**Goal:** two people (two game windows) work in the same café and see each other.
**You learn:** identity, interpolation, conflicts.

### M3-1 Identity (server person)

> **Done:** `OnlineProfile.Token` (a GUID in `user://player_token.txt`) is sent with `CreateRoom`/`JoinRoom`/`HostSavedCafe`.
> `CafeRoom` keeps SHA-256 hashes of the tokens: a known token gets its old player id back, a new one the next
> free id (below 100). A rejoin while the old connection is still registered takes it over. No name, no password.

1. On `Join` the client sends a **token** (a `Guid` it generated once and stores in a local file) and a name.
2. The server looks up that token: known → give back the same `PlayerState` (XP and skills are kept);
   unknown → create a new one with the next free id.
3. Human ids must stay **below** `StaffRules.FirstStaffActorId` (100) because hired staff use ids from 100.
   `State.Players` is a list of humans **and** staff actors, so don't count it to decide the next human id.
4. Reject the join with a clear reason when: wrong password, wrong protocol version, server full.

### M3-2 Positions (both)

> **Done** apart from step 1's sanity checks: the client sends its position about 15 times per second; the server stores it without checking.

1. Server: when `ReportPosition` arrives, store it in the player's `PlayerState`. Clamp or reject absurd
   numbers (a position outside the café, or a jump of 500 px in one message).
2. Client: send your position about 15 times per second, not every frame. Sending only when it changed is
   a nice bonus.

### M3-3 Remote players on screen (client person)

> **Mostly done:** `CafeWorld` creates and removes a `RemotePlayerView` per other player. It glides towards the newest position (`Lerp`) instead of buffering snapshots 100 ms in the past, and staff (`StaffView`) still jump from snapshot to snapshot.

1. Whenever a snapshot contains a player id that has no `Player` node yet (and isn't you), instantiate
   `Player.tscn` with `IsLocal = false`, give it a different `Look`, and remove it when the id disappears.
   `CafeWorld.SyncCustomers` already does the same trick for customers; copy its pattern.
2. **Interpolation:** each snapshot gives a new target position. Don't teleport; keep the last two
   positions with the time they arrived and draw the player about 100 ms in the past, sliding between them.
   Do the same for the **staff** (their position is simulated by the server).
3. The local player is never moved by the server. Your own position is yours.

### M3-4 Conflicts (server person)

> **Works** by design (one mailbox per café); no tests for it yet.

Because all commands pass through one queue, the first one wins and the second gets an `ActionRejected`
event ("Nothing is ready yet.", "Your hands are full."). Test the cases: two players press E on the same
ready order; one player is carrying an order, and the other serves the same customer.

### M3 test plan

Two game windows (4.3). Walk around, serve the same customer from both, repair together. Watch what happens
when one window is closed (nothing may crash on the server; handle the full disconnect rules in M4).

---

## 10. Milestone 4: the day flow

**Goal:** the loop *play → summary → build/hire → everyone ready → next day* works for several players, and
progress is saved.

### 10.1 The ready-check

```mermaid
%%{init: {'theme':'base','themeVariables':{'fontFamily':'Segoe UI, Helvetica, Arial, sans-serif','fontSize':'16px','lineColor':'#6b6f8d','primaryTextColor':'#1b1730','primaryColor':'#cdf4ff','primaryBorderColor':'#1fb5d6','transitionColor':'#6b6f8d','transitionLabelColor':'#1b1730','labelBackgroundColor':'#ffffff','noteBkgColor':'#ffffff','noteTextColor':'#1b1730','edgeLabelBackground':'#ffffff','tertiaryColor':'#ffffff'}}}%%
stateDiagram-v2
    direction LR
    state "Day summary<br/>build, hire, spend skill points" as Summary
    state "Waiting for the others<br/>(2/3 ready)" as Waiting
    state "Shift running" as Running
    state "Paused when nobody is connected<br/>(planned)" as Paused

    [*] --> Summary
    Summary --> Waiting: I press Next day
    Waiting --> Summary: I un-ready
    Waiting --> Running: every human player is ready
    Running --> Summary: shift ends
    Running --> Paused: last player leaves
    Paused --> Running: someone rejoins

    classDef done fill:#d5f5e3,stroke:#2ecc71,stroke-width:2px,color:#0b3a1f
    classDef wait fill:#fff0c2,stroke:#f0a500,stroke-width:2px,color:#3d2a00
    classDef play fill:#cdf4ff,stroke:#1fb5d6,stroke-width:2px,color:#06303b
    classDef later fill:#f1f1f5,stroke:#9aa0b5,stroke-width:2px,stroke-dasharray:5 3,color:#4b4f66
    class Summary done
    class Waiting wait
    class Running play
    class Paused later
```

Rules (change them if you like, but write the final rules here):

- `CafeState.ReadyPlayerIds` lists the ready humans. AI staff don't vote.
- `SetReady(playerId, bool)` is only allowed between days.
- When **every connected human** is ready, the server starts the shift and clears the list.
- A player who disconnects is removed from the check, so a vanished friend never blocks the game.
- Building, hiring and skill points stay possible while you are not ready; Ready is the last step.
- Single player: the one player is automatically "everyone", so offline play feels the same.

### M4-1 Server

> **Done** (PR #9): `PlayerState.IsReady`; `CafeRoom.Tick` starts the day when every human in the café is ready
> (staff don't count, a player who leaves no longer blocks). **Lobby:** a new café stays in `ShiftPhase.NotStarted`
> until everyone is ready, then day 1 starts; the HUD reuses the end-of-day screen for it (code, *Open the café*,
> "1/2 ready"). Open: nobody can be skipped if they never press ready.

- Add `SetReady` to the interface and the simulation; the server calls `StartShift` itself.
- The first day starts when the first player joins and is ready (or define a lobby rule; see open questions).
- Remove `GameManager.StartNextShift` direct `Session.StartShift()` use on the client; the button becomes "Ready".

### M4-2 Disconnects

> **Mostly done:** a player who leaves stays in the café marked `IsAway` (`LocalCafeSession.SetAway`): carried order
> back on the counter, not drawn, doesn't count for "ready". Rejoining with the same token clears it. The title
> screen remembers the last code ("Rejoin"). An empty café keeps ticking for 3 minutes, then closes. Open: pause
> the shift when the last human leaves; automatic reconnect.

- A disconnected player's **carried order** goes back to the counter (`OrderStatus.Ready`, no carrier), otherwise
  the customer waits forever.
- Keep the player's `PlayerState` (XP, skills) for the next login with the same token.
- If the **last** human leaves during a shift, pause (don't tick the shift); decide the timeout in the open
  questions.

### M4-3 Saves

> **Done, differently:** the **host keeps the save**, the server stores nothing. At the end of every day
> `CafeRoom` builds a `SaveData` (with `PlayerTokens`: token hash → player id) and `RoomService` sends it to the
> host as `CafeSaved` (or `CafeHub` sends it when the host comes back). The host's game writes
> `user://online_cafe.json`; *Host saved online café* calls `HostSavedCafe(token, save)`, which opens a new room
> from it (new code, everybody away until they join). The server trusts the uploaded save (fine among friends).
> The plan below (server-side saves) is kept for reference.

- `SaveData` already exists. The server writes it at the end of each day into a file in its own folder
  (`saves/cafe.json`). Write to a temporary file and then rename it, so a crash while writing never destroys the
  save.
- On start, the server loads the save if it exists. Players (by token) get their old stats back.
- Back the folder up before the first real play session.

### M4-4 Client screens

> **Mostly done:** the HUD shows the café code, a lost connection shows a message, and the end-of-day screen shows
> "2/3 ready" / "Waiting for the others…". It shows numbers, not names.

Show "Waiting for: Anna, Ben" on the summary screen, who is online, and a clear message when you are
disconnected.

**Done when:** you and your friend can play three days in a row, one of you can leave and rejoin between
days, and the next start continues from the save.

---

## 11. Milestone 5: the internet and the VPS

**Goal:** the server runs 24/7 on a rented machine, secured well enough for two friends.

### 11.1 Security basics (do these before the port is open to the world)

> **Status:** encryption (HTTPS via Caddy) and caps (5 cafés, 4 players) are done; identity comes from the connection. No password, by decision. Rate limit, distance checks and turning off debug commands are open (the server has no debug hub methods, so that one is fine).

| Measure | How |
|---|---|
| **Join password** | Put a secret into configuration (an environment variable like `Server__Password`, ASP.NET reads it as `Server:Password`). Check it in `Join`; refuse otherwise. Never commit it to git. |
| **Encryption** | Clients connect with `wss://`. Let a reverse proxy (Caddy) handle the certificate. You need a (cheap) domain name pointing at the VPS for automatic certificates. |
| **Player cap** | Max 4 humans; refuse more. |
| **Validate everything** | Is the customer id real? Is it the right phase? Does the player stand near the station (distance check)? Use the player's *connection*, not a field in the message, for identity. |
| **Rate limit** | Ignore a connection that sends hundreds of messages per second. |
| **No debug commands** in production. |

### 11.2 Server-timed repairs

Today the client lets you hold E for 2 s and then sends `RepairEquipment`; the server would trust it. Better:
the client sends `StartRepair` and `CancelRepair`; the server measures the time itself. (Optional for friends,
useful practice.)

### 11.3 Making the snapshots smaller (only if needed)

You wrote down the snapshot size in M0-3. If it is more than a few KB, try in this order: send fewer
snapshots per second (10 Hz is fine); switch SignalR to the **MessagePack** protocol (a package and one line on both
sides); send only what changed.

### 11.4 Deploying (outline)

> **Done differently:** the server runs as a **Docker container** (`Dockerfile`, image built and pushed to `ghcr.io` by `.github/workflows/server-image.yml` on every push to `main` that touches the server) on the NeoRun-managed machine behind Caddy. The systemd outline below is the alternative without Docker.

1. Rent a small Linux VPS (Ubuntu). Set up an SSH key; disable password logins.
2. Open only the ports you need in the firewall: **22** (SSH), **80** and **443** (Caddy). The server itself
   listens on `localhost`, never directly on the internet.
3. Publish: `dotnet publish server/MaidInLAN.Server -c Release -r linux-x64 --self-contained -o publish`
   (self-contained means you don't need to install .NET on the VPS). Copy the folder to the VPS.
4. Run it as a **systemd service** so it starts on boot and restarts after a crash. Minimal unit:
   ```ini
   [Unit]
   Description=MaidInLAN server
   After=network.target

   [Service]
   WorkingDirectory=/opt/maidinlan
   ExecStart=/opt/maidinlan/MaidInLAN.Server
   Restart=always
   Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
   Environment=Server__Password=change-me
   User=maidinlan

   [Install]
   WantedBy=multi-user.target
   ```
5. Put **Caddy** in front. A `Caddyfile` for it is just:
   ```
   cafe.your-domain.example {
       reverse_proxy 127.0.0.1:5000
   }
   ```
   Caddy gets the certificate itself and forwards WebSockets automatically.
6. Point the game's server address at `https://cafe.your-domain.example/cafe`.
7. Check the logs with `journalctl -u maidinlan -f`.

### 11.5 Client polish for the internet

Reconnect (`WithAutomaticReconnect`) and re-join with the same token, a ping indicator, readable error
messages ("server full", "wrong password", "update your game").

---

## 12. Reference

### 12.1 Protocol

What is implemented (hub at `/cafe`, `CafeHub.cs` / `ServerCafeSession.cs`):

| Direction | Message | Notes |
|---|---|---|
| client → server | `CreateRoom(token)` → `JoinResult` | Opens a café; fails when 5 are open. `token` = the player's secret id (M3-1) |
| client → server | `HostSavedCafe(token, save)` → `JoinResult` | Opens a café from a `SaveData` the host kept (M4-3), with a new code |
| client → server | `JoinRoom(code, token)` → `JoinResult` | Case and spaces are ignored; fails for unknown, full (4) or closed cafés. A known token gets its old player back |
| server → client | `JoinResult { Ok, Error, Code, PlayerId }` | The reply to the two calls above |
| client → server | `TakeOrder(customerId)`, `PickUpOrder()`, `ServeOrder(customerId)`, `RepairEquipment(equipmentId)`, `SpendSkillPoint(skill)`, `HireStaff(candidateId)`, `FireStaff(staffId)`, `BuyPc(slotId)`, `UpgradeSlot(slotId)`, `BuyDecor(slotId, item)`, `BuyKitchen(item)`, `FinishByHand()`, `MoeMoeKyun()`, `SetReady(ready)` | **No `playerId` argument**: the server uses the one tied to the connection |
| client → server | `ReportPosition(x, y)` | About 15 per second |
| client → server | `SetMovement(isMoving, wantsToSprint)` | Only when the keys change; the server owns the stamina |
| server → client | `Event` (`CafeEvent`) | Every event of a tick, in order, **before** that tick's snapshot. The client holds events until the next snapshot. |
| server → client | `Snapshot` (`CafeState`) | 10 per second (every 3rd tick), the whole state |
| server → client | `CafeSaved` (`SaveData`) | Only to the host, at the end of every day (or when the host rejoins after one) |

`SetReady(true)` means "ready for the next day"; `SetReady(false)` takes it back. Planned but not built: a
`ProtocolVersion` check ("update your game").

### 12.2 Things in the current code that matter

1. ~~**The server cannot read the level**~~ → `level.json` since PR #9. Export it again after changing the level.
2. **Commands carry a player id** → the network layer must overwrite it with the connection's id.
3. ~~**Five commands have no player id**~~ → fixed in M0-5.
4. ~~**`PlayerState` has no position**~~ → added in M0-4 (no facing; not needed so far).
5. **Godot main thread rule** → section 4.5.
6. **`GameManager` casts the session to `LocalCafeSession`** for layout, saving and debug keys. These are already
   guarded with `LocalSession != null`, so with a `ServerCafeSession` they switch off by themselves. Saving and
   layout become the server's job.
7. **`CafeState` computed properties** → `[JsonIgnore]` (M0-3).
8. **`GameManager.StartNextShift` calls `Session.StartShift()`** → `ServerCafeSession.StartShift` sends `SetReady(true)`, so the button already works online.
9. ~~**Per-player progress**~~ → `SaveData.PlayerTokens` maps token hashes to player ids (M3-1).
10. **Shared rules must match on both sides:** `ShiftRules`, `BuildCatalog` and friends are used by client
    and server, so check the protocol version on join.
11. **Replacing the whole `State` is safe:** the views look up customers/orders by id every frame instead of
    keeping references. Keep it that way; don't cache a `CustomerState` in a node.

### 12.3 Bandwidth and latency in numbers

- Messages from clients are tiny (a few dozen bytes). SignalR accepts up to 32 KB per incoming message by
  default, plenty.
- A snapshot of S bytes at R per second to P players costs `S × R × P` bytes per second. With the whole state
  as JSON, 10 KB at 15 Hz to 4 players is about 600 KB/s. A VPS handles that, but it is wasteful; see 11.3.
- Interpolating about 100 ms in the past hides normal internet jitter. Walking feels instant because the client
  moves its own character without waiting for the server.

---

## 13. Testing

| Kind | Tool | What it covers |
|---|---|---|
| **Unit tests** | xUnit, `dotnet test` | Rooms, building, level loading and playing a room (`RoomTests`, `BuildingTests`, `LevelAndRoomPlayTests`); later more rules and a JSON round trip |
| **Bot test** | xUnit | The simulation plays a day by using commands, fast |
| **Smoke test** | existing `SmokeTest.tscn` | The Godot side with the local session |
| **Manual two-window test** | Godot "Customize Run Instances" | Real play, positions, conflicts |
| **Bot clients** | `server/TestClient` (one player by hand), `server/LoadTest` (many bots that play, with PASSED/FAILED; [results on the real server](../server/LoadTest/README.md#results-on-the-real-server-december-2026)) | The server under load, over the real network |

Write a test whenever you fix a bug. A bug that was fixed once and has a test does not come back unnoticed.

---

## 14. Open questions

Settle these early; write the answers into this file.

- **Ready-check:** is a player ready automatically after spending the last skill point? Is there a timeout
  (start anyway after 2 minutes)?
- ~~**Lobby:** how does the first day start?~~ Like every other day: when everyone in the café is ready.
- **Mid-shift join:** may a player join while a shift is running, or only between days?
- **Last human disconnects during a shift:** pause forever, or end the shift after a grace period?
- **Money and XP:** money belongs to the café (shared), XP to the player. Keep it like that?
- **Debug keys on the server:** off in production; maybe admin commands behind the password.
- ~~More than one café per server?~~ Yes, as rooms with join codes (see the section near the top).
- **Saving per room:** rooms close when empty, so progress is lost for now. Saving per code is a later step.

---

## 15. When you are stuck

1. **Read the error message from the top.** The first error is usually the real one; the rest follow from it.
2. **Make the problem smaller.** A failing test or a 10-line console example beats guessing in a big game.
3. **Check the threads** (4.5) if the game crashes randomly after network messages arrive.
4. **Log it:** `GD.Print(...)` in Godot, `ILogger` on the server. Print the player id and the command name on both sides.
5. **Use the debugger** (breakpoints in your IDE) instead of adding prints everywhere.
6. **Ask Claude to *explain*, not to *write*.** Paste the error and the code around it and ask "why does this
   happen?", "what is the idea behind a BackgroundService?", or "review my pull request for thread-safety
   problems". You keep ownership of the code, and you learn more.
