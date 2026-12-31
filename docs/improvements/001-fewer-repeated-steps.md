# 001: Fewer repeated steps

| | |
|---|---|
| **Status** | Proposed. Nothing is built yet. |
| **Date** | 2026-12-30 |
| **Based on** | The action log of one won solo game (planet 199125, 21 minutes, 489 player actions) |
| **First step** | Improvements 1 to 3, then compare a new game with the numbers below |

## Problem

Players do by hand what the game would already do for them, because nothing on screen says so. Other steps nearly always
come in pairs, but need several clicks.

This is one game by one player. Treat the smaller patterns as hints until more logs confirm them.

## What the log shows

1. **Leaving the rover for jobs it can do itself.** From the driver's seat, a right-click can place a generator, connect or
   collect a battery, and install one in the ship. The player still made 21 trips on foot that were not for mining. These
   took about 27% of the game, and roughly 135 of their 178 actions were avoidable. The true number is a little lower,
   because the rover cannot reach every vent.
2. **Selecting the pilot before giving orders.** This happened 62 times and is never needed: right-click orders always go
   to the pilot. Selecting made up 137 of the 489 actions.
3. **One battery per visit to the ship**, 7 times out of 7. The rover holds three.
4. **Steps that come in pairs:**

   | Steps | How often |
   |---|---|
   | Take battery from rover, then connect it | 12 of 16 |
   | Take generator from rover, then place it | 8 of 10 |
   | Disconnect battery, then pick up generator | 5 of 6 |

5. **11 rocks hit**, 66% rover damage in total. The route planner ignores rocks.
6. **No keyboard shortcuts, mini map orders or queued orders were used.** Only the help page explains them.

## Improvements

### 1. Show what a right-click will do

- Show a short label next to the pointer, for example "Place generator (from the rover)".
- If the order is not possible, show the reason, for example "Too far for the rover. Get out to reach it."
- The label and the click must use the same decision, so that they never disagree.

Solves findings 1 and 2.

### 2. Use the rover's cargo when on foot

- Right-clicking a vent or generator while the rover is close by fetches the needed generator or battery from it, then
  does the job.
- To decide: how close the rover must be.

Solves the first two pairs in finding 4.

### 3. Combined buttons

| Button | Where | What it does |
|---|---|---|
| Load 3 batteries | Ship | Fills the free battery places in the rover (the number changes to match) |
| Connect all | Generator | Connects every carried battery that needs charging, up to the free sockets |
| Install all full | Ship | Installs every full battery carried |
| Pack up | Generator | Disconnects the batteries and picks up the generator |

The single buttons stay. Each combined button should queue the existing orders, so the game rules and LAN play do not
change.

Solves finding 3 and the last pair in finding 4.

### 4. Steer around known rocks

The rover's route avoids rocks the player has already seen. **Drive straight** still goes over them.

Solves finding 5.

### 5. Always show Get in / Get out

Keep this button, with its **B** shortcut, at a fixed place in the side panel, whatever is selected.

Helps with findings 1 and 6.

## How to tell whether it worked

Play a full game after improvements 1 to 3 and compare its action log:

| Measure | Before | Goal |
|---|---|---|
| Player actions in a won game | 489 | Under 300 |
| Trips on foot without mining | 21 | Under 7 |
| Times the pilot was selected | 62 | Under 15 |
| Batteries taken per visit to the ship | 1 | 2 or more |
| Rocks hit (after improvement 4) | 11 | Under 4 |

The goals are estimates. Planets differ, so compare several games if possible.
