# Diagrams for the presentation

Ready-made pictures for slides. Every diagram exists as **SVG** (sharp at any size, works in PowerPoint
and Keynote) and **PNG** (3× resolution, for Google Slides and anything that rejects SVG) in [`out/`](out/).
The editable sources are plain text in [`src/`](src/) (Mermaid).

## Suggested order

| # | Slide idea | File | One sentence to say |
|---|---|---|---|
| 1 | What did we build? | `01-big-picture` | The game talks to our server; the server runs one separate café per group; both use the same rules library. |
| 2 | How does one action travel? | `02-one-action` | A key press becomes a command, the server checks it on its next tick and tells everybody. |
| 3 | How do you join a friend? | `03-rooms` | Host gets a 4-letter code, friends type it; limits are 4 players, 5 cafés, 3 minutes empty. |
| 4 | How does it get online? | `04-pipeline` | Pull request, GitHub builds a Docker image, a person approves the deploy, the old version stays for rollback. |
| 5 | Does it hold up? | `05-load-test` | 16 players and 12 staff use about 15% of one CPU core. |

Reveal each slide step by step (first the left side, then the arrows, then the right side) instead of showing
the finished picture at once. Keep one idea per slide.

`plan-*.mmd` are the (more technical) versions used in `docs/MULTIPLAYER_PLAN.md`, and `readme-*.mmd` the ones
in the README. The ready check (`plan-10.1-ready-check`) is a good extra slide for questions.

## The diagrams

### 1. What did we build?
![Big picture: game clients, server with separate cafés, shared rules library](out/01-big-picture.svg)

### 2. How does one action travel?
![One action from a key press to every player's screen](out/02-one-action.svg)

### 3. How do you join a friend?
![Hosting, joining with a code and closing a café](out/03-rooms.svg)

### 4. How does it get online?
![From pull request to the live server](out/04-pipeline.svg)

### 5. Does it hold up?
![Load test on the live server](out/05-load-test.svg)

### Extra: how the game is built (also in [ARCHITECTURE.md](../ARCHITECTURE.md))
![The game client, the ICafeSession boundary and its two implementations](out/architecture-client.svg)

### Extra: the next-day ready check (also in [MULTIPLAYER_PLAN.md](../MULTIPLAYER_PLAN.md#101-the-ready-check))
![Ready check: waiting for the others before the next day starts](out/plan-10.1-ready-check.svg)

## Change a diagram and render it again

Edit the file in `src/`, preview it by pasting it into <https://mermaid.live>, then render with Docker
(no Node needed):

```bash
cd docs/presentation
n=03-rooms    # the file name without .mmd
docker run --rm -u $(id -u):$(id -g) -v "$PWD":/data minlag/mermaid-cli -i /data/src/$n.mmd -o /data/out/$n.svg -b white -q
docker run --rm -u $(id -u):$(id -g) -v "$PWD":/data minlag/mermaid-cli -i /data/src/$n.mmd -o /data/out/$n.png -b white -s 3 -q
```

The same text is also pasted into `README.md` and `docs/MULTIPLAYER_PLAN.md` (GitHub draws Mermaid itself), so
change it there too if the diagram appears in them.

The load-test slide is drawn by a small script (`python3 docs/presentation/make_load_chart.py`, needs Pillow);
change the numbers at the top of the script after a new measurement.

## Colours

One palette taken from the game, with dark text on light fills so it stays readable on white and dark slides:
pink = the game (`#ff5fa3`), cyan = the server (`#1fb5d6`), amber = shared library (`#f0a500`),
violet = deployment (`#8b5cf6`), green = success (`#2ecc71`), red = error (`#ef4444`).
