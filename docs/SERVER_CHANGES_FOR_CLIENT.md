# Server changes the client is waiting for

> **Status: done.** All three changes below are in the server (`RoomService.cs` sends `"Event"` before the
> snapshot; `CafeHub.cs` has the commands and `SetReady`). This file is kept as a record. The code
> snippets refer to `CafeService.cs`, which was later replaced by `CafeRoom` / `RoomService` for rooms.
> The last section says how the old "known gaps" were solved (real level, sprinting, ready check) and how
> to **export the level again**. What is still open: [MULTIPLAYER_PLAN.md](MULTIPLAYER_PLAN.md#progress).
>
> **From:** the client side (branch `m2-server-session`)
> **For:** the server person

The client's `ServerCafeSession` (`maid-in-lan/scripts/Game/ServerCafeSession.cs`) now expects the
messages below. All of them were tried on a throwaway copy of the server with exactly the code shown
here, so it should work when you copy it in.

---

## 1. Send events as `"Event"` with the whole `CafeEvent`

**Why:** today the server sends `"EventRaised"` with a text (`"A customer arrived. (customer 4)"`).
The game cannot do anything with a text: it needs the `CafeEventType`, the `PlayerId`, the `Amount`…
to show floating "+$" text, play sounds, show "Your hands are full." **only to the player who pressed
the button**, and to redraw the build and staff screens.

**What the client expects:** a message called `"Event"` with one `CafeEvent` argument.

**Order matters:** send the events of a tick **before** the snapshot of that tick. The client holds an
event back until the next snapshot arrives and only then shows it, so the screens already show the
result (for example the new PC) when they react to the event. If a snapshot overtakes its events,
the screen redraws with the old state.

That is why the events are collected in a list during the tick and sent with `await`, one after the
other. (Several `SendAsync` calls that are *not* awaited may overtake each other.)

In `CafeService.cs`, replace the `EventRaised` handler:

```csharp
// Collect what happens during a tick; it is sent after the tick, in order.
var events = new List<CafeEvent>();
session.EventRaised += e =>
{
    Console.WriteLine(e.Message);
    events.Add(e);
};
```

and in the loop, right after `session.Update(1.0 / 30);`:

```csharp
// Events first, then (maybe) the snapshot, so the client always gets them in that order.
foreach (var e in events) await hub.Clients.All.SendAsync("Event", e);
events.Clear();
```

Sending every event to everybody is fine: the client itself filters out rejections and level-ups that
are meant for another player (it looks at `PlayerId`).

The old `"EventRaised"` text message can be removed afterwards. (The client still prints it to the
Godot output for now, so keeping it a little longer doesn't hurt.)

## 2. Hub methods for the remaining commands

The client already sends these. Same pattern as `TakeOrder`: only enqueue, take the player id from the
connection, **never** from the message.

| Message | Arguments | Calls |
|---|---|---|
| `SpendSkillPoint` | `Skill skill` | `session.SpendSkillPoint(me, skill)` |
| `HireStaff` | `int candidateId` | `session.HireStaff(candidateId, me)` |
| `FireStaff` | `int staffId` | `session.FireStaff(staffId, me)` |
| `BuyPc` | `string slotId` | `session.BuyPc(slotId, me)` |
| `UpgradeSlot` | `string slotId` | `session.UpgradeSlot(slotId, me)` |
| `BuyDecor` | `string slotId, DecorItem item` | `session.BuyDecor(slotId, item, me)` |
| `SetReady` | `bool ready` | see section 3 |

Copy into `CafeHub.cs`:

```csharp
public void SpendSkillPoint(Skill skill)
{
    int me = PlayerId;
    queue.Commands.Enqueue(session => session.SpendSkillPoint(me, skill));
}

public void HireStaff(int candidateId)
{
    int me = PlayerId;
    queue.Commands.Enqueue(session => session.HireStaff(candidateId, me));
}

public void FireStaff(int staffId)
{
    int me = PlayerId;
    queue.Commands.Enqueue(session => session.FireStaff(staffId, me));
}

public void BuyPc(string slotId)
{
    int me = PlayerId;
    queue.Commands.Enqueue(session => session.BuyPc(slotId, me));
}

public void UpgradeSlot(string slotId)
{
    int me = PlayerId;
    queue.Commands.Enqueue(session => session.UpgradeSlot(slotId, me));
}

public void BuyDecor(string slotId, DecorItem item)
{
    int me = PlayerId;
    queue.Commands.Enqueue(session => session.BuyDecor(slotId, item, me));
}
```

The enums (`Skill`, `DecorItem`) arrive as numbers. That works as long as both sides use the default
JSON settings, as they do now. If one side ever switches to "enums as strings", the other must too.

## 3. Stop starting the next day automatically: `SetReady`

**Why:** today `CafeService` calls `session.StartShift()` as soon as a day ends. The players never see
the end-of-day summary, so they can never spend skill points, hire or build (all of that is only
allowed between days).

**What the client does:** the summary screen's "Next shift" button now sends `SetReady(true)` instead
of starting the day itself. The client also no longer calls `StartShift` when it joins: it shows
whatever phase the server is in.

1. In `CafeService.cs`, **delete** this line:
   ```csharp
   if (session.State.Phase == ShiftPhase.Ended) session.StartShift();
   ```
2. Add to `CafeHub.cs`. Simple rule for now: **the first player who presses Ready starts the day**. The
   real ready-check (everyone must be ready) is milestone 4, see `MULTIPLAYER_PLAN.md` 10.1.
   ```csharp
   public void SetReady(bool ready)
   {
       if (!ready) return;
       queue.Commands.Enqueue(session =>
       {
           if (session.State.Phase == ShiftPhase.Ended) session.StartShift();
       });
   }
   ```
   (Pressing it during a running day does nothing, which is what we want.)

The very first day is still started by the server itself at startup, as today.

---

## Status: all of the above is done, and so are the old "known gaps"

- **The real level (M0-6):** the server loads `server/MaidInLAN.Server/level.json`: the slots of the game
  (`pc1`…`pc8`, lounge spots) and the walkable floor, so building and hired staff work like in single player.
  After you change the level in Godot (move furniture, add a PC spot, change a service point), export it again and commit the file:

  ```bash
  godot --headless --path maid-in-lan res://scenes/dev/ExportLevel.tscn
  ```

  It prints `LEVEL OK` when the door, counter and every PC can be reached. The floor is measured with every
  spot built, so staff never walk through furniture that is built later. If the server and the game have different
  levels, the slot ids no longer match and building is rejected.
- **Sprinting:** the game sends `SetMovement(isMoving, wantsToSprint)` when the keys change; the server owns the stamina.
  Because the speed comes from the snapshot (10 per second), sprint starts and stops a fraction of a second late online.
- **Ready check:** a new day starts when every human player is ready (`SetReady`). Hired staff do not count.
  A player who leaves no longer blocks the others. Nobody can be kicked yet, so an AFK player blocks the day.
- **Leaving:** when a player goes back to the title screen, the client closes its connection and the server removes
  the player; a carried order returns to the counter.
