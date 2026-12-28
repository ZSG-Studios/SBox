# Align changelog

## 26 December 2026

- A welded Circuit part or sign stays where you align it, instead of being pulled back by its weld.
- Parts, signs and turret mounts welded on a prop move with it when you align it.
- A prop joined to something that stays is not aligned.
- A move or undo that would put a prop inside a player is refused.
- Undo puts an aligned part back on the craft it is welded to, even after the craft has moved.
- A weld you made with the Weld tool is left as it was when you align a part.
- A prop whose weld partner was deleted aligns again.
- Aligning a prop with many parts on it no longer stalls a busy server.

## 24 December 2026

- Runs in normal Sandbox again and needs nothing else.
- Align keeps working after scripts reload in a running game.
- Game makers: check permissions with a rule object, `AlignBuildGuard.Use( rule )`. `Install( func )` still works.

## Earlier Workshop build

- The host limits how many requests it takes, so a busy server may ask you to try again. Undo puts moved props back.
- Games can disable Align or individual actions. The settings sheet offers the remaining actions and keeps the saved selection. If that selection is blocked, choose another action under **Primary does**.
- The host rechecks the selected action after permission callbacks. If the action changes or becomes unavailable, the prop stays put and no undo entry is added.

- Select **Secondary picks** to mark reference geometry, then choose **Primary does** to move a prop. The host checks the clicked part and the movable root before applying a change.
- [Host permission API](Docs/Architecture.md#host-permission-hook) documents the optional Safeguard integration.
