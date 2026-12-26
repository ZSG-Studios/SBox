# Kestrel | Turret Mount changelog

## 1.3.1 (not uploaded yet)

- The mount eases into and out of a swing, keeps pace with a moving target, and looks smoother for other players. (not yet checked in game)
- A target behind cover for under half a second is no longer dropped: the mount swings on at the pace it was moving, so the lock is usually still good when it comes out. It still fires only with a clear line. (not yet checked in game)
- Its own rocket no longer counts as something in the way. (not yet checked in game)
- A knocked down NPC is aimed at where its body lies, and by its head again when it stands up. (not yet checked in game)
- A target whose head is out of sight, or that is knocked over, is aimed at by the middle of its body. (not yet checked in game)
- The mounted gun itself never counts as cover, and stays inert while mounted. (not yet checked in game)
- **Ammo** no longer reads 0 for a mounted gun, which does not run dry. (not yet checked in game)
- If the mount's files do not load, it says why once in the console and waits longer between tries instead of trying four times a second. (not yet checked in game)
- Moving the mount with the physgun welds it to what you put it on, and a frozen mount unfreezes when that build starts to move. (not yet checked in game)

## 1.3.0 (2026-12-26)

- **Easy wiring:** on a newly placed mount, one button on **Fire** is enough. Your own wires arm it, so you only mount a gun. It finds targets itself, or uses **Target**, **Aim**, or **Yaw** and **Pitch** when you wire them. Mounts from older saves work as before; turn on **Easy wiring** in their settings to use it.
- **Filter:** wire a Player Filter from Circuit in, and the turret only targets the players it lets through, plus hostile NPCs. It never targets its owner.
- **Use** switches a wired turret off, and it stays off, through saves too, until Use again or **Enable** going from off to on.
- Aim at the mount, or read it with Wire, to see why it is not firing, such as "Waiting for Fire" or "Switched off by hand".
- New inputs: **HoldFire** aims without firing, **Rest** turns back to the middle, and **TargetPlayers** switches players on or off as targets.
- The mount is placed only from Circuit's parts list (Q → Circuit). It is no longer in Sandbox's Entities tab.
- Without Buildkit | Circuit a new mount cannot be placed. Saved mounts still load and work.
- Placing it from Circuit is checked against Sandbox's spawn limits and the game's spawn rules.

## 1.2.0 (2026-12-24)

- Runs in normal s&box Sandbox again and needs nothing else. Sandbox Extender is no longer used.
- No feature of the mount is removed.

## 1.1.0 (uploaded 2026-12-24)

- Needs Sandbox Extender. It no longer loads in normal Sandbox.
- Works with Buildkit | Circuit: the turret carries its own Circuit part, so you can wire it, steer it and read it back.
- The mount keeps its Signal and player-targeting mode when a gun is mounted or removed.
- The base has a new recessed nameplate.
- The Circuit part stays after the scripts are rebuilt in the same session.

## 1.0.0

First Workshop release (last updated 2026-12-21).
