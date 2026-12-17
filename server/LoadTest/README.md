# Load test for the online café

Fake players (bots) host and join cafés and play them at the same time, like real players would:
each bot sends its position 15 times a second and takes orders, picks them up, serves them and repairs
PCs and the router through the normal hub methods. The test measures what a player would notice and
prints `PASSED` or `FAILED` (exit code 0 / 1).

## Run it

From the repository root, in two terminals:

```bash
dotnet run --project server/MaidInLAN.Server -c Release     # the server, on http://localhost:5009
dotnet run --project server/LoadTest -c Release              # 5 cafés × 4 bots for 60 s
```

Useful options (`--help` lists all):

| Option | Default | Meaning |
|---|---|---|
| `--rooms N` | 5 | cafés to open (the server allows 5) |
| `--players N` | 4 | players per café, host included (the server allows 4) |
| `--seconds N` | 60 | how long the bots play |
| `--think-ms N` | 800 | average pause between two actions of one bot; `0` = as fast as possible (50 ms) |
| `--url URL` | `http://localhost:5009/cafe` | another server |
| `--allow-remote` | off | needed for any server that is not your own computer |

Asking for more than the limits (e.g. `--rooms 6 --players 5`) checks that the server refuses the extra
players; those refusals are expected and don't fail the test.

**Run it twice in a row?** Cafés stay open for 3 minutes after their last player leaves, so they still use
the 5 slots. Wait, or restart the server.

**Against the real server:** it takes all 5 café slots and real players can't host while it runs. Only do
it when nobody is playing, with `--url https://…/cafe --allow-remote`.

## What it measures

| Line | Good value | Fails when |
|---|---|---|
| Snapshots/s | 10 (the server sends every 3rd tick) | a bot gets fewer than 9 |
| Snapshot gaps | about 100 ms | one gap is over 500 ms (a visible freeze) |
| Command answered | time from sending a command to its event; up to 33 ms is waiting for the next tick | 95% take longer than 250 ms (`--max-command-ms`) |
| Commands refused | many is normal: several bots go for the same customer | never |
| No answer in 5 s, disconnects, errors | 0 | any |

Snapshot size is printed too (about 3–4 KB with the 6 placeholder PCs).

## Results on a developer PC (December 2026, local server, Release)

20 bots (5 × 4), 40 s, `--think-ms 0`: 10.1 snapshots/s for every bot, largest gap 111 ms, commands
answered in 19 ms (median) / 34 ms (95%), snapshots 3.4 KB, no errors. Locally the server is far from
its limit; the interesting run is against the real server over the internet.

## Results on the real server (December 2026)

16 bots in 4 cafés, run from a computer outside the server's network, two game days (180 s each). The bots
took orders, picked them up, served them and repaired PCs; between the days they hired 3 staff per café, bought
PCs and pressed *Next day*. The server's process list was sampled while they played:

- **CPU of the game server:** 13-17% of one core (2% when idle); hired staff made no measurable difference.
- **Memory:** 106 MB idle, 114 MB under load. The host has 4 GB.
- **What a player would notice:** snapshots every 99 ms (95% under 106 ms, worst 283 ms once), a position
  report visible in a snapshot after a median of 80 ms (95% under 112 ms). No errors, nobody disconnected.

![Load test on the live server: CPU, memory, snapshot gap and round trip](../../docs/presentation/out/05-load-test.svg)

The chart is drawn by [`docs/presentation/make_load_chart.py`](../../docs/presentation/make_load_chart.py).
