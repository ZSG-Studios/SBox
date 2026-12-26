# Buildkit | Safeguard: Workshop page

## Change notes (release)

```text
- Fixed: props ghosting when you sit, walk on or hold them. Only the part coming at or lifting a player turns passable, and never for whoever moves it or a player who shared all their builds with them. Sitting in a build no longer lets it ram strangers.
- Fixed: bumping into or leaning on props no longer makes them ghost, and neither does walking on a moving plate.
- A floor you stand on stays solid whatever is held elsewhere in the build.
- Fixed: parts of your own builds freezing or moving wrong. A joined build freezes whole.
- The throw limit acts only for a moment after you let go, and freeze-on-throw is off unless the owner turns it on. New limit: unfrozen parts per player.
- Less work on servers with hundreds of props.
- New: a notice when Safeguard freezes something of yours, saying why.
- New: Build and wire under Sharing. Pick players who may use the physgun, tools and wiring on one of your builds or all of them, until you revoke it. Players you trust with all your builds are remembered.
- Another player's copy of a shared build leaves out builds that aren't shared with them, also when wired together, and says so. Once you take a share back, adding to a copy drops what's closed.
- A guest's copy now asks the host first, so a left click in that short moment does nothing.
- With Circuit, force parts leave other players' protected builds alone.
- Fixed: being locked out of your own build when the host, an admin or a player you shared with joined something to it, and chosen players' welds and ropes disappearing.
- Fixed: mouse tools in the context menu and placing your own parts in front of someone else's build were refused, and a passenger's weapon made you drop your vehicle.
- Fixed: a physgun mounted in the world could pull anyone's build. It now counts as its owner.
- Removed from Sharing: Axis locks and Collisions, which changed nothing in Sandbox. Keypad stays.
- Known issue: a tray set down on a moving deck can briefly turn passable.
- Known issue: something spawned on or right beside another player can nudge them a little, with no damage.
- Known issue: adding a loose map prop to a copy with Run makes it impossible to paste.
```

## Change notes (DEV)

```text
Development build.
- Fixed: props ghosting when you sit, walk on or hold them. Only the part coming at or lifting a player turns passable, and never for whoever moves it or a player who shared all their builds with them. Sitting in a build no longer lets it ram strangers.
- Fixed: bumping into or leaning on props no longer makes them ghost, and neither does walking on a moving plate.
- A floor you stand on stays solid whatever is held elsewhere in the build.
- Fixed: parts of your own builds freezing or moving wrong. A joined build freezes whole.
- The throw limit acts only for a moment after you let go, and freeze-on-throw is off unless the owner turns it on. New limit: unfrozen parts per player.
- Less work on servers with hundreds of props.
- New: a notice when Safeguard freezes something of yours, saying why.
- New: Build and wire under Sharing. Pick players who may use the physgun, tools and wiring on one of your builds or all of them, until you revoke it. Players you trust with all your builds are remembered.
- Another player's copy of a shared build leaves out builds that aren't shared with them, also when wired together, and says so. Once you take a share back, adding to a copy drops what's closed.
- A guest's copy now asks the host first, so a left click in that short moment does nothing.
- With Circuit, force parts leave other players' protected builds alone.
- Fixed: being locked out of your own build when the host, an admin or a player you shared with joined something to it, and chosen players' welds and ropes disappearing.
- Fixed: mouse tools in the context menu and placing your own parts in front of someone else's build were refused, and a passenger's weapon made you drop your vehicle.
- Fixed: a physgun mounted in the world could pull anyone's build. It now counts as its owner.
- Removed from Sharing: Axis locks and Collisions, which changed nothing in Sandbox. Keypad stays.
- Known issue: a tray set down on a moving deck can briefly turn passable.
- Known issue: something spawned on or right beside another player can nudge them a little, with no damage.
- Known issue: adding a loose map prop to a copy with Run makes it impossible to paste.
```

## Page description (release)

```text
[b]Safeguard • Release[/b]  |  [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3860503645]Try Safeguard DEV[/url]  |  [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3862535585]Whole Buildkit collection[/url]

Safeguard records who built what, lets you share your builds or keypad access with chosen players and gives server admins physics and damage controls.

[h2]Your build is yours[/h2]
Other players can't physgun it, pick it up, use the tool gun on it or weld to it. Props can't hurt you by default, but a vehicle someone is driving still can. The host and admins are exempt, and the server owner has one switch to turn the protection off.
Safeguard covers the physgun and Sandbox's tools. Turn on Sandbox's own Prop Protection (sandbox.ownership.checks) to also stop the Inspector (delete, break, ignite) and Sandbox's own wires.

[h2]Share one prop[/h2]
Nothing is shared until you choose it. Sandbox ownership rules still apply.
[list]
[*]Open [b]Utilities → Safeguard → Sharing[/b] and choose a connected builder.
[*]Aim at an eligible, unpaid prop you own and select [b]Refresh[/b]. Under [b]Aimed prop[/b], select [b]Grant[/b] beside [b]Build and wire[/b] or [b]Keypad[/b].
[*][b]Build and wire[/b] lets that player use the physgun, carry, tools and wiring on it and on what you joined to it, including removing and copying, until you revoke it. Players you share all your builds with are remembered for next time. Paid builds are never shared.
[*][b]Keypad[/b] lets that builder use quick entry on a compatible Circuit keypad without learning your PIN.
[*]When you switch props, aim at the new one and refresh before changing access.
[/list]

[h2]Build together[/h2]
[list]
[*]Use [b]Trusted builder[/b] to share either one across all your eligible props, including ones you build later.
[*]Keypad grants expire and Build and wire does not. To end access, check both sections. Revoking a grant on one prop leaves trusted access intact.
[*]To clear every grant you’ve given, choose [b]Revoke all[/b] and confirm.
[/list]

[h2]Manage your server[/h2]
[list]
[*]Admins can open [b]Utilities → Safeguard → Server → Access[/b] to turn build protection on or off, set whether others can pick locks, and set grant duration and recipient limits.
[*]Rules the server owner changes are saved and stay after restarts.
[*]Use [b]Movement[/b] and [b]Damage[/b] to tune ghosting, push protection and throw speeds.
[*]A welded build freezes whole or not at all, one build of each player stays loose, and you are told when something of yours is frozen.
[*]Set physics limits under [b]Guards[/b]. Choose [b]Freeze[/b] over [b]Remove[/b] if you want to preserve builds during slowdowns.
[/list]

[b]Playing with friends?[/b] Use the same edition on the host and clients. Disable the DEV version of this addon before enabling Release.

[b]Testers wanted[/b]
With another builder, grant Keypad on one of your Circuit keypads, then revoke it. Tell us whether quick entry worked and stopped, and what each player could still do. Leave out player IDs.

[b]Found a bug?[/b]
[url=https://github.com/ZSG-Studios/buildkit/issues/new?labels=bug%2CSafeguard&title=%5BSafeguard%5D%20%5BRelease%5D%20&body=Safeguard%20%E2%80%A2%20Release%20%E2%80%A2%20Workshop%203860503892%0Ahttps%3A%2F%2Fsteamcommunity.com%2Fsharedfiles%2Ffiledetails%2F%3Fid%3D3860503892%0A%0AWorkshop%20build%20and%20map%0A%0ASolo%2C%20host%20or%20guest%0A%0ASteps%20to%20reproduce%0A1.%20%0A%0AExpected%20result%0A%0AActual%20result%0A%0AScreenshot%20or%20exact%20error%20text%20%28remove%20private%20information%29%0A]Report a bug on GitHub — Safeguard (Release)[/url]. We’ll resolve all reported issues within 24–48 hours of receiving your report.

Include your build, map, whether you played solo or as host or guest, steps to reproduce, and the expected and actual results. Attach a screenshot or the exact error if possible. Remove private information before posting.

[i]Buildkit by ZSG Studios • s&box Sandbox[/i]
```

## Page description (DEV)

```text
[b]This is a development build.[/b]

[b]Safeguard • DEV[/b]  |  [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3860503892]Get the release version[/url]  |  [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3862535472]Whole Buildkit DEV collection[/url]

Safeguard records who built what, lets you share your builds or keypad access with chosen players and gives server admins physics and damage controls.

[h2]Your build is yours[/h2]
Other players can't physgun it, pick it up, use the tool gun on it or weld to it. Props can't hurt you by default, but a vehicle someone is driving still can. The host and admins are exempt, and the server owner has one switch to turn the protection off.
Safeguard covers the physgun and Sandbox's tools. Turn on Sandbox's own Prop Protection (sandbox.ownership.checks) to also stop the Inspector (delete, break, ignite) and Sandbox's own wires.

[h2]Share one prop[/h2]
Nothing is shared until you choose it. Sandbox ownership rules still apply.
[list]
[*]Open [b]Utilities → Safeguard → Sharing[/b] and choose a connected builder.
[*]Aim at an eligible, unpaid prop you own and select [b]Refresh[/b]. Under [b]Aimed prop[/b], select [b]Grant[/b] beside [b]Build and wire[/b] or [b]Keypad[/b].
[*][b]Build and wire[/b] lets that player use the physgun, carry, tools and wiring on it and on what you joined to it, including removing and copying, until you revoke it. Players you share all your builds with are remembered for next time. Paid builds are never shared.
[*][b]Keypad[/b] lets that builder use quick entry on a compatible Circuit keypad without learning your PIN.
[*]When you switch props, aim at the new one and refresh before changing access.
[/list]

[h2]Build together[/h2]
[list]
[*]Use [b]Trusted builder[/b] to share either one across all your eligible props, including ones you build later.
[*]Keypad grants expire and Build and wire does not. To end access, check both sections. Revoking a grant on one prop leaves trusted access intact.
[*]To clear every grant you’ve given, choose [b]Revoke all[/b] and confirm.
[/list]

[h2]Manage your server[/h2]
[list]
[*]Admins can open [b]Utilities → Safeguard → Server → Access[/b] to turn build protection on or off, set whether others can pick locks, and set grant duration and recipient limits.
[*]Rules the server owner changes are saved and stay after restarts.
[*]Use [b]Movement[/b] and [b]Damage[/b] to tune ghosting, push protection and throw speeds.
[*]A welded build freezes whole or not at all, one build in use is spared, and you are told when something of yours is frozen.
[*]Set physics limits under [b]Guards[/b]. Choose [b]Freeze[/b] over [b]Remove[/b] if you want to preserve builds during slowdowns.
[/list]

[b]Playing with friends?[/b] Use the same edition on the host and clients. Disable the DEV version of this addon before enabling Release.

[b]Testers wanted[/b]
With another builder, grant Keypad on one of your Circuit keypads, then revoke it. Tell us whether quick entry worked and stopped, and what each player could still do. Leave out player IDs.

[b]Found a bug?[/b]
[url=https://github.com/ZSG-Studios/buildkit/issues/new?labels=bug%2CSafeguard&title=%5BSafeguard%5D%20%5BDEV%5D%20&body=Safeguard%20%E2%80%A2%20DEV%20%E2%80%A2%20Workshop%203860503645%0Ahttps%3A%2F%2Fsteamcommunity.com%2Fsharedfiles%2Ffiledetails%2F%3Fid%3D3860503645%0A%0AWorkshop%20build%20and%20map%0A%0ASolo%2C%20host%20or%20guest%0A%0ASteps%20to%20reproduce%0A1.%20%0A%0AExpected%20result%0A%0AActual%20result%0A%0AScreenshot%20or%20exact%20error%20text%20%28remove%20private%20information%29%0A]Report a bug on GitHub — Safeguard (DEV)[/url]. We’ll resolve all reported issues within 24–48 hours of receiving your report.

Include your build, map, whether you played solo or as host or guest, steps to reproduce, and the expected and actual results. Attach a screenshot or the exact error if possible. Remove private information before posting.

[i]Buildkit by ZSG Studios • s&box Sandbox[/i]
```
