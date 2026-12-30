# Escape from Planet X

<img src="Assets/Art/Icon/AppIcon.png" width="128" align="right" alt="A crashed spaceship on a blue-gray planet">

A real-time strategy game in C# and Unity 6.3. Your spaceship has crashed and its batteries are dead. Find steam vents,
turn their steam into power, repair the ship and fly home.

**First time here? Follow the [setup guide](docs/setup-guide.md).** It covers Unity 6.3, Visual Studio 2022 and building
the game.

## How to play

1. Take dead batteries from the ship and load them into the rover.
2. Find a steam vent, place a generator on it and connect up to three batteries.
3. Watch the five bars. A full battery that is still connected glows softly.
4. Mine iron and copper to build more generators and to repair the rover and the ship.
5. Put all six full batteries back in the ship, repair its hull to 100% and blast off.

You can launch early, but the ship only hops to a random place, probably takes damage and drains its batteries.

| Input | Action |
|---|---|
| Left click | Select. The options appear in the side panel. |
| Right click | Move, or do the obvious thing with the target |
| Shift + right click | Add to the queue |
| Ctrl + right click, or G then click | Drive straight, even over a cliff |
| WASD, arrows, screen edge, middle drag | Move the camera |
| Wheel, Q / E, R / F, Home | Zoom, turn, tilt, reset |
| 1 / 2 / 3 | Go to pilot, rover, ship |
| B, X, Space, Esc | Board or leave the rover, stop, pause, menu |

## How the code is organised

| Folder | Contents |
|---|---|
| `Assets/Scripts/Core` | All rules and state. No Unity code. Numbers to tune are in `Balance.cs`. |
| `Assets/Scripts/Net` | LAN server discovery over UDP port 47810 |
| `Assets/Scripts/Game` | Graphics, camera, input and interface. It reads the state and sends commands. |
| `Assets/Editor` | Project setup and the **Planet X** menu |
| `Assets/Tests` | Tests for the rules and for LAN discovery |

There are no imported models. All shapes are built in `Models.cs`.

## LAN status

The game is single player. These parts are ready for multiplayer:

- **Discovery works.** A game can announce itself, and **LAN games** in the main menu lists the ones it hears.
- **Everything a player does is a `Command`** that can be sent over a network.
- **The simulation runs in fixed steps from a seed** and supports several astronauts.
- **`IGameSession`** is the place to add a LAN host and a LAN client.

Still to do: the connection between host and client, joining, and keeping clients in step.
