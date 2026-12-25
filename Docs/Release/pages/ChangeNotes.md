# Change notes for this release

Compared with the first upload of 21 December 2026 (commit `9eaff7ed`). The box only lists what is new in the code and
makes no promise about lines nobody has seen: fixes and Sandbox changes that have not been seen are left out. The table
below says what has not been seen.

## Release box

```text
This is a large update and much of it is new. Not all of it has been tried in the game yet; please report what breaks.

[h2]City and property[/h2]
[list]
[*]You now buy whole buildings instead of single units. Make rooms from the doors, rent them out by the hour up to a week at a time, and choose who can open or lock them.
[*]Units that became part of a building are meant to be released, with the price you paid going back to your bank.
[*]Downtown has new doors, garage shutters, windows that break and can be upgraded, and new manhole covers. Window upgrades you already bought should carry over.
[*]Day and night, clouds and rain.
[*]Keypads with a PIN on doors.
[*]New mailboxes and notice boards in post office style.
[/list]

[h2]Cars[/h2]
[list]
[*]The car lot sells two hatchbacks and two pickups.
[*]Jobs have their own vehicles: police pickup, taxi, box truck, ambulance and service van.
[*]The buggy is no longer sold.
[*]Passenger seats: the owner and people they share with can always ride. Others can ride only while one of them is driving.
[/list]

[h2]Building[/h2]
[list]
[*]DarkRP Next now has Sandbox and Buildkit's tools built in: Access, Align, Blueprint, Circuit, Safeguard, Stack, Sign, Surface and the Kestrel turret. You do not need any add-on to join.
[*]Sandbox's models and sounds load from your own s&box.
[*]Wheel power now follows the wheel's weight. Set an older wheel's power to 0 to use it.
[*]The spawn menu has a flat list of prop categories with many more building props, its own Cleanup tab, and follows your color theme.
[*]The Remover is a normal tool in the tool list.
[*]The Wire panel's keys follow Settings, under Controls.
[*]Blueprints leave out parts you are not allowed to use.
[*]The owner of a bought door can add a handle to it.
[*]Circuit no longer has the microphone, natural voices, voice command or web requests in chips, and weapons no longer damage its parts. In older builds, those parts should become an unlit Indicator named "Removed" and keep their wires.
[/list]

[h2]Players[/h2]
[list]
[*]Five levels of body armor, visible on your character.
[*]Kill messages show on screen.
[*]Stamina drains half as fast when you sprint. When you are tired, you get hungry and thirsty faster.
[/list]

[h2]Menus and screen[/h2]
[list]
[*]New HUD, party card, chat box and Esc menu, and one style for all notices.
[*]The city menu fills the whole screen. Payments, Party and Jobs pages are redone.
[*]ATM: recent activity has its own tab, and "Deposit all cash" deposits at once.
[*]Large amounts of money are shortened. New item icons.
[/list]

[h2]Staff and server owners[/h2]
[list]
[*]A Logs tab for staff: search records of chat, messages, money, property, combat, building and staff actions by player and time, with a live view. Kept 30 days by default. Reading them needs a permission and is recorded. Discord forwarding is off by default.
[*]Staff can watch a player in first or third person, or use a free camera.
[*]Limits you set for the add-ons are taken over once, and a changed limit is saved at once.
[*]A new switch sets whether others can pick locks.
[*]Your server needs an s&box install.
[*]Back up your server's data folder before updating. The save format changed and an older version may refuse the new saves.
[/list]
```

## DEV box

Put this line above the same text:

```text
Test version of the next release. Please report what breaks, with the steps.
```

Voice-to-text logging is **not** in this release and must not be mentioned.

## Not seen in the game yet

| Line | State on 24 December |
|---|---|
| Cars: the car lot, job vehicles, buggy, passenger seats | compiled, not seen |
| Mailboxes and notice boards | not seen |
| The move back to the official Sandbox, the eight tools and the Kestrel turret inside DarkRP Next, joining with no add-on | not seen |
| Wire panel keys, blueprint parts, door handles, kill messages, the removed Circuit features on old builds | compiled, not seen |
| Server owners: add-on limits taken over, the lock picking switch | compiled, not seen |
| Wheel power, downtown windows and kept upgrades | compiled; window suites pass on a copy, not seen |
| Renting rooms between two players, and the refund for old units | seen with stand-ins only; refund not seen on real old saves |
| Doors and shutters by day | lighting changed since the last pictures |
| Armor shape on both bodies | being refitted |
| Stamina and hunger rates | not seen |
| Left out of the box until seen: shotgun reload time, NPC vehicle entry, fall sounds | compiled, not seen |
| Left out of the box until seen: dropped items after a restart, stuck on manhole covers, Circuit port list, first chip and log fixes | compiled, not seen |
| New HUD, party card, "Deposit all cash" | latest version not seen |
| Hearing voice while watching (not in the box) | in the code, not checked with two players; add "You hear voice from where they stand." only after it is |
| Remover on another player's prop | needs two players |
| Older version refuses new saves; the server's own copy | read from the save format check (2 to 3), not tried |
