# Gameplay guide

Everything about progression, staff and building. The controls and the basic loop are in the
[README](../README.md#how-to-play).

## Serving

Some maid-café specialities need a **hand step** first (heart bubble on the counter): **hold E** at the
counter to draw the ketchup heart on omurice, pour the latte heart or layer the parfait.

After serving a speciality (melon cream soda, heart latte, omurice, cake, parfait) press **E** again
within 1.5 s: **"Moe moe kyun!"** gives an extra $3 tip and mood. Hired staff don't do that part.

## Progression

Saved automatically at the end of every day (*Continue* on the title screen). Quitting in the middle of a
day does not save that day.

- **Daily goals:** three per day (right side of the screen), e.g. "Serve 6 orders". They pay money and prestige.
- **Prestige** (star in the top bar): the café's reputation. New levels mean more customers, higher prices,
  new menu items (energy drink at Lv 2, noodles at Lv 3) and "pro gamers" (black and gold: impatient, big tips).
- **Kitchen** (Build screen): buy a tea kettle, rice cooker, drinks fridge, espresso machine, stove or dessert
  fridge to put maid-café food on the menu: green tea, onigiri, melon cream soda, heart latte, omurice,
  strawberry cake, parfait, and in the evening (from 18:00) beer and Zero Lemon Sour. Each needs a café level too.
- **Employee level:** you earn XP for taking orders, serving and repairing. Each level gives a skill point
  to spend on the end-of-day screen: Speed, Repair, Service (tips) or Stamina.

## Staff

End-of-day screen → *Staff*: hire up to 3 AI employees from the day's applicants.
**Servers** (maroon uniform) take orders, fetch them from the counter and serve them; **technicians** (blue)
repair PCs and reboot the router. Each has a walking speed, a work skill and a daily wage that is paid at
closing time; cash can go negative if you hire too many.

## Building

End-of-day screen → *Build*; the café shows every slot, empty spots get a dashed outline.

- **New PCs** for the 4 empty spots (PC 7–10). Each extra PC costs more than the last.
- **Upgrades** (level 1–3): PCs break less and earn a higher session fee; the counter prepares orders
  faster; the router crashes less.
- **Lounge furniture**: plant, beanbag, arcade cabinet, vending machine. Furniture adds *comfort*
  (+3% customer patience per point, max +30%); arcade and vending machines also earn money every day.

## Debug keys

Only when run from the editor / debug builds: F1 spawn customer · F2 break a busy PC · F3 crash router ·
F4 make a customer order now · F5 end the day. All café events are printed to the Output panel.
