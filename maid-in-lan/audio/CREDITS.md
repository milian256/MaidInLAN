# Audio credits

All sounds and music in this folder are **CC0 (public domain)** and come from
[OpenGameArt.org](https://opengameart.org). CC0 doesn't require credit, but we give it anyway.
Files were renamed to describe what they're used for. The content is unchanged, except for the
three `order_taken_*` pops: the original plop was a very bright click that got tiring, so these are
lower-pitched (8-20 %) and low-pass filtered (about 1.7 kHz) versions of the two original plops.

| Our file(s) | Original file | Source pack | Author |
|---|---|---|---|
| `music/cafe_lofi.ogg` | `chilllofir-loop.ogg` | [Chill Lofi Inspired (loop edit)](https://opengameart.org/content/chill-lofi-inspired-loop-edit) | qubodup |
| `music/title_ambient.ogg` | `Ambient-Loop-isaiah658.ogg` | [Ambient Relaxing Loop](https://opengameart.org/content/ambient-relaxing-loop) | isaiah658 |
| `sfx/footsteps/wood_01..03.ogg` | `wood01..03.ogg` | [Different steps on wood, stone, leaves, gravel and mud](https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud) | TinyWorlds |
| `sfx/order_taken_1.ogg`, `_2.ogg` | `plop_01.ogg`, softened and pitched down (see above) | [100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx) | rubberduck |
| `sfx/order_taken_3.ogg` | `plop_02.ogg`, softened and pitched down (see above) | 100 CC0 SFX | rubberduck |
| `sfx/order_picked_up.ogg` | `plop_02.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/order_ready.ogg` | `bell_02.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/shift_started.ogg` | `bell_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/staff_hired.ogg` | `bell_03.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/shift_ended.ogg` | `gong_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/customer_arrived.ogg` | `door_open.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/staff_fired.ogg` | `door_close_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/equipment_broke.ogg` | `glass_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/equipment_repaired.ogg` | `tools_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/built.ogg` | `wooden_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/ui_click.ogg` | `switch_01.ogg` | 100 CC0 SFX | rubberduck |
| `sfx/coin.ogg` | `retro_coin_01.ogg` | [50 CC0 retro / synth SFX](https://opengameart.org/content/50-cc0-retro-synth-sfx) | rubberduck |
| `sfx/customer_wants_order.ogg` | `synth_beep_02.ogg` | 50 CC0 retro / synth SFX | rubberduck |
| `sfx/rejected.ogg` | `synth_beep_01.ogg` | 50 CC0 retro / synth SFX | rubberduck |
| `sfx/level_up.ogg` | `power_up_01.ogg` | 50 CC0 retro / synth SFX | rubberduck |
| `sfx/goal_completed.ogg` | `power_up_03.ogg` | 50 CC0 retro / synth SFX | rubberduck |
| `sfx/customer_angry.ogg` | `retro_die_01.ogg` | 50 CC0 retro / synth SFX | rubberduck |
| `sfx/goal_failed.ogg` | `retro_die_03.ogg` | 50 CC0 retro / synth SFX | rubberduck |

## Swapping a sound

Replace the `.ogg` file but keep its name, and the game picks the new one up with no code changes.
The mapping from game events to sounds is in `scripts/Audio/AudioManager.cs` (`SoundForEvent`).
