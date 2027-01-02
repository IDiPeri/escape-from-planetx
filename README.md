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

## Play together on a LAN

1. **Host:** tick **Open this game to the local network** when you start, or press Esc during a game and choose
   **Open to LAN**.
2. **Everyone else:** choose **LAN games** in the main menu and click **Join**.

Everyone crash-lands in a ship of their own, far from the others. The game does not pause while it is open to the LAN, and
it ends for everybody when the host leaves. Nobody listed? See
[the setup guide](docs/setup-guide.md#9-play-on-a-lan).

## How the code is organised

| Folder | Contents |
|---|---|
| `Assets/Scripts/Core` | All rules and state. No Unity code. Numbers to tune are in `Balance.cs`. |
| `Assets/Scripts/Net` | Finding, hosting and joining games on the LAN |
| `Assets/Scripts/Game` | Graphics, camera, input and interface. It reads the state and sends commands. |
| `Assets/Editor` | Project setup and the **Planet X** menu |
| `Assets/Tests` | Tests for the rules and for LAN games |
| `Tools/Blender` | Scripts that make the rocks, ground, plants, machines and pilot |
| `Installer` | WiX project that turns the Unity build into an `.msi` |

Rocks, cliffs, ground, plants, machines and the pilot come from Blender scripts. `PilotRig.cs` moves the pilot. You
only need Blender to change them. See [how the visuals are made](docs/advance-visuals-prompts.md).

## Action logs

Every game writes a log of what the player did, to help find steps that the interface could combine. The files stay on
the PC, are never sent anywhere and contain no player names. The newest 100 are kept.

- **Where:** `%USERPROFILE%\AppData\LocalLow\Planet X\Escape from Planet X\ActionLogs`, or **Planet X > Open Action Logs** in
  Unity.
- **Format:** one CSV file per game, one row per action. It opens in Excel.
- **Columns:** the action, how it was given (`panel`, `key`, `right-click`...), its target, what the pilot was carrying, and
  how far away the target and the camera were. `Event...` rows are messages from the game, including refused orders.
  `OrdersDone` marks the moment the pilot has nothing left to do.
- **Not logged:** scrolling, zooming and turning the camera. `camera_distance` shows how far the player had looked away.

Findings and plans based on the logs are in [`docs/improvements`](docs/improvements).

LAN players each log their own actions on their own PC. The code is in `ActionLog.cs` and `ActionLogFiles.cs`.

## How LAN games work

- **One PC hosts.** Its simulation decides everything. The others send their `Command`s and get the state back ten times
  a second. See `LanHost.cs`, `LanClient.cs` and `Simulation.Snapshot.cs`.
- **Finding a game:** the host announces it over UDP port 47810.
- **Joining:** TCP port 47811, or any free port if that one is taken. The announcement says which.
- **Each player has their own** ship, rover, batteries, generators, materials and map. Vents and ore are shared.
- **New ships land at a random place**, at least 70 m from every other ship if the map has room
  (`Balance.JoinMinDistance`). Up to four can play (`Balance.MaxPlayers`).
- **If you leave, your things stay.** Join again from the same PC and you get them back, as long as the host keeps the
  game open and nobody needed your place in a full game.
- **All PCs need the same version.** Raise `ServerBeacon.ProtocolVersion` when you change what is sent.

The connection is not encrypted and there is no password, so open games only on networks you trust.
