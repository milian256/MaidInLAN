# Online play

How to play MaidInLAN with friends, and what to know when running or changing the server.
(The short version is in the [README](../README.md#online-play).)

## Hosting and joining

- **Host online café** asks the server for a new café and shows its **code** in the HUD. Friends type the
  code and press **Join with code**. Up to 4 players per café, up to 5 cafés on the server at once.
- A new café waits in a **lobby** that shows the code. Day 1 starts when every player has pressed
  *Open the café*. Between days everyone builds, hires and spends skill points; the next day starts when
  **every player** has pressed *Next day* (both screens show "2/3 ready").

## Which server does the game use?

- The game connects to our server (`ServerAddress` in `scripts/UI/TitleScreen.cs`).
- To test against a local server instead, start it (`dotnet run --project server/MaidInLAN.Server`, it listens
  on `http://localhost:5009`) and start Godot with the environment variable `MAID_SERVER=localhost:5009`.
- `server/TestClient` is a small console client: `dotnet run --project server/TestClient -- create` or
  `-- join ABCD` (add a URL like `http://localhost:5009/cafe` to pick the server).

## Thrown out? Rejoin and saves

- The title screen remembers the last code: press **Rejoin** and you get your own player back
  (same XP and skills). Your game keeps a secret player id in its user folder (`player_token.txt`) for that.
  A café closes 3 minutes after the last player leaves; until then everyone who left can rejoin.
- **Online saves:** at the end of every day the **host's** game keeps the café (`online_cafe.json`, separate from
  the single-player save). *Host saved online café* opens it again with a new code; friends who join get their
  own player back. Hosting a *new* online café replaces that save at the end of its first day.
- Two game windows on one PC share the player id. Start the second one with `MAID_PLAYER=2`, or it takes over
  the first one's player.

## Changing the level

The server plays the same level as the game, loaded from `server/MaidInLAN.Server/level.json`. **After
changing the level in Godot, export it again** and commit the file, or building online is rejected:

```bash
godot --headless --path maid-in-lan res://scenes/dev/ExportLevel.tscn    # prints LEVEL OK
```

## Load test

`server/LoadTest` plays many bots at once to check the server (see its [README](../server/LoadTest/README.md),
results on the real server in the [load-test chart](presentation/out/05-load-test.svg)).

## Not working online yet

A player who doesn't press ready blocks everybody; debug keys do nothing. Details and the plan:
[MULTIPLAYER_PLAN.md](MULTIPLAYER_PLAN.md).
