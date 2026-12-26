# Safeguard changelog

## 26 December 2026

- Fixed: props ghosting when you sat on, walked on, held or lightly bumped them. Only the part coming at or lifting a player now turns passable, never for whoever moves it or a player who shared all their builds with them. Sitting in a build no longer lets it ram strangers. Known issues: a tray set down on a moving deck can briefly turn passable, something spawned on or right beside another player can nudge them a little, and adding a loose map prop to a copy with Run makes it impossible to paste. A floor you stand on stays solid whatever is held elsewhere in the build.
- Fixed: parts of your own builds freezing or moving wrong. Builds freeze whole. One build of each player stays loose: the one in use, else the one with the most loose parts. What you hold, sit in or drive is never frozen by your own limit. Parts welded to something frozen are not counted (on springy welds only while they hardly move), and the throw limit acts only for a moment after release. New: Unfrozen parts per player. Freeze-on-throw is now off by default.
- Another player's Duplicator copy leaves out builds that aren't shared with them, also when wired together, and says so, and adding to a copy drops what was closed since.
- A guest's copy now asks the host first, so a left click in that short moment does nothing.
- With Circuit, force parts, latches and plugs leave other players' protected builds alone.
- Less work on servers with hundreds of props.
- Added: a notice whenever Safeguard freezes or removes something of yours, saying why. The lag guard takes loose props first.
- Fixed: being locked out of your own build when the host, an admin, or a player you shared with now or earlier joined something to it. You can now also move, unfreeze and remove the part they joined.
- Fixed: welds, ropes, sliders, motors and hydraulics of a **Build and wire** player disappeared at once.
- Fixed: tools used with the mouse in the context menu, and placing your own parts in front of someone else's build, were refused. A passenger's weapon no longer makes you drop your vehicle.
- Fixed: a physgun mounted in the world could grab and pull anyone's build. It now counts as its owner.
- Added: **Build and wire** under Sharing. Pick a player and they can use the physgun, carry, tools and wiring on one of your builds or all of them, including removing and copying, until you revoke it. Players you share all your builds with are remembered on your computer, also across servers and restarts. Keypad entry stays its own switch and paid builds stay yours.

## 25 December 2026

- Removed: the Axis locks and Collisions choices under Sharing, which changed nothing in Sandbox. Game makers can still grant and check them.
- Corrected the tagged fixtures hint: they resist physgun grabs, and only tagged NPCs take no damage.

## 24 December 2026

- Runs in normal Sandbox again and needs nothing else.
- Gone with the Sandbox Extender: stopping damage and breaking of your props, saving rules with console commands, and the automatic collision guard.
- Other players can't physgun, tool or carry your build. On by default, with a Protect builds switch; the host and admins are exempt.
- Server owners can stop Access's Lockpick and Hackpad from opening other players' locks with the Others can pick locks switch.
- Rules the server owner changes in Utilities are saved and stay after restarts and map changes.
- Fixed: a prop you had welded or roped could not be shared with other players.
- Fixed: the menu buttons and prop protection keep working after another addon loads.
- Game makers: a permission check that fails with an error is now logged once; it still refuses.
- A ground pickup is no longer removed when its expiry record fails or was lost.
- Game makers: hooks can be installed as objects. The delegate forms still work.

## Earlier Workshop build

- Hooks installed by a game can now be objects. The delegate forms still work.
- A ground pickup is no longer removed when its expiry record fails or was lost.

- Sharing now offers a separate Keypad permission. Grant it for one eligible build or across trusted builds so another player can use quick entry without learning your PIN.

- Games can hide Sharing, Server or both in Utilities. The host rejects requests for unavailable controls and omits their data from replies. Existing grants keep their original expiry.
- The Sandbox host now reads each active physgun’s grab and pull targets directly each physics step. This removes the scan of every tracked prop against every active physgun.
- Added coverage for nested restrictions, stale controls and direct requests to disabled sections.

## 2026-12-21 · First Workshop release

- Added scene-based ownership checks and expiring axis-lock and collision grants for individual props or trusted builders.
- Added Utilities controls for player sharing, revocation and admin-only server rules.
- Added ghost rendering, collision rules, fixture protection and pickup handling with configurable `safeguard_*` tags.
- Added an optional Buildkit tool adapter and separate compiled APIs for games that integrate Safeguard directly.

See the [architecture guide](Docs/Architecture.md) for module boundaries and integration examples.
