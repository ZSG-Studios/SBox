# Keys and mouse from inside the game

For MAIN. How to prove the `blocked` rows of [Status.md](../Team/Status.md) without OS input or window focus.

**Status, 2026-12-22: written from the engine source. The script compiles against the engine and its function and key names resolve; never run in the editor or a game.** Step 1 is a calibration; if it fails, nothing after it means anything.

## How it works

SDL hands every real key and mouse event to the engine's `InputRouter` (`OnKey`, `OnMouseButton`, `OnMousePositionChange`, `OnMouseWheel`, `OnText`). [Drive.cs](../../Tools/Multiplayer/Input/Drive.cs) calls those same methods through `run_csharp`. So bindings, modifiers, chat and text-box focus, hover, click, drag start and drop all take the real path. What is skipped is only Windows → SDL → router.

- **Editor:** `rp_dev_session 1` already stands in for window focus. Never use the `focus` step there.
- **Private-server clients:** the `focus` step sets the engine's focus flag and stops it being recomputed. Use it only on the hidden clients the scripts start.

A PASS means "the game reacts to this key or drag". It does not show that a particular keyboard or mouse delivers it, or how it feels.

## Editor steps

Play must be running with `rp_dev_session 1`, as for any screen check. Paste once in PowerShell; `$editorPid` is the editor you launched.

```powershell
function Drive([string[]]$steps) {
    $repo = "$HOME\Documents\S&Box\darkrp_next"
    $cli = "$HOME\Documents\Codex\2026-12-21\gr\outputs\sbox\game\bin\managed\sbox-cli.exe"
    $quoted = ($steps | ForEach-Object { '@"' + $_.Replace('"', '""') + '"' }) -join ', '
    $path = "$env:TEMP\drn-drive.cs"
    [IO.File]::WriteAllText($path, (Get-Content "$repo\Tools\Multiplayer\Input\Drive.cs" -Raw -Encoding UTF8).Replace('__LINES__', $quoted))
    $json = (@{ path = $path.Replace('\', '/') } | ConvertTo-Json -Compress).Replace(' ', '\u0020').Replace('"', '\"')
    & $cli --connect $editorPid --call run_csharp $json
}
```

Selectors: `type=PanelClassName`, `class=css`, `in=ancestorCss`, `nth=2`, and `text=Words` (last). `find:` lists what matches; use it before a `click:` or `drag:` that fails.

| # | Run | Must see | Rows |
|---|---|---|---|
| 1 | `Drive 'down:w','held:w','up:w'` | `w down=True`. If not, stop and report. | — |
| 2 | `Drive 'tap:m'`, shot, `Drive 'tap:escape'` | menu opens once, then closes | D-01, U5-08, U5-18 |
| 3 | `Drive 'down:tab'`, shot, `Drive 'up:tab'`, shot, `Drive 'tap:o'`, shot, `Drive 'tap:o'` | board while held, gone on release; pinned by O, one copy | U3-39 |
| 4 | `Drive 'tap:1'`, shot, `Drive 'tap:2'`, shot, `Drive 'wheel:-1'`, shot | equipped mark moves | U1-34, U2-26 |
| 5 | `Drive 'chord:alt+2'`, shot, `Drive 'chord:alt+3'`, `Drive 'tap:0'`, `Drive 'chord:alt+1'` | active bar 2, then 3; slot 0 is the tenth; weapon unchanged by a bar switch | U5-29, U6-22 |
| 6 | `Drive 'down:q'`, shot, `Drive 'up:q'`, shot; same for `c` | Q and C follow the hold or toggle preference | U3-27, U5-08 |
| 7 | `Drive 'tap:p'`, shot, `Drive 'tap:p'` | private replies open and close; no F-key in the text | U1-15, D-01 |
| 8 | `Drive 'tap:m','click:text=Inventory'`, then `Drive 'drag:type=DrnDragCell text=Apple>in=inv-bar-cells type=DrnDragCell nth=5'` | Apple on slot 5. Repeat: item → Armor slot, slot → grid, cell → cell, cell → empty space | U2-16, U6-19, U6-22 |
| 9 | `Drive 'click:type=DrnSearch','text:medic'`, shot, `Drive 'tap:m'` | text in the box; the menu stays open | U3-40, U5-18 |
| 10 | Settings · Controls: click a key cell, `Drive 'tap:k'`; then the Party row the same way, `Drive 'tap:escape','tap:k'` | rebinds; K opens what was bound; a clash shows Conflict | D-30, D-64, U2-26 |
| 11 | `Drive 'click:text=Help'`, then each tab with `click:text=Keys`, `Money`, `Building`, `Survival` | each tab's content | U6-43, U6-33 |
| 12 | Jobs: `Drive 'click:text=Jobs','click:text=Apply'` | the result or refusal line | U4-01 |
| 13 | `rp_dev_session` staff pages: Reports → Staff admin; report form: `click:text=Report`, pick, type, review, submit | each step renders and answers | U4-31, U4-32, U6-41, U1-42 |
| 14 | `Drive 'tap:f4'` after console `bind f4 rp_help`; then `unbind f4` | the menu opens. Always unbind: the bind is saved | D-01 |

Journeys U5-24 (new player) and U5-26 (builder) are steps 2, 4, 6, 8 and 12 in order, with `tap:e` for Use. Spawning from the Q menu is a `click:` on the tile; tool and world actions are `mouse:MouseLeft`, `mouse:MouseRight` or `mouse:MouseMiddle` (**not tried**).

## Two players

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-Input.ps1
```

[keys.ps1](../../Tools/Multiplayer/Input/keys.ps1) repeats steps 1–9 on a real client with automatic checks, and adds focus loss. [staff.ps1](../../Tools/Multiplayer/Input/staff.ps1) makes A Owner and checks that B sees no staff tab.

**Staff accounts.** The fixed test SteamIDs are outside the public range, so the server refuses them. `Run-Input.ps1` widens that one check **in the staged copy under `%TEMP%` only**, then uses the normal `rp_staff_assign`. The repository and real servers are unchanged. It runs apart from `Run.ps1`, so normal runs keep refusing.

## Every blocked row

| Rows | Way |
|---|---|
| D-01, U1-15, U5-08 | steps 2, 6, 7, 14 |
| U1-34, U2-26, U5-29, U6-22 | steps 4, 5; `keys.ps1` |
| U2-16, U6-19 | step 8 |
| U3-27 | step 6 |
| U3-39, U3-40 | steps 3, 9; scoreboard sort and search by `click:` |
| U3-38, U5-19, U5-50 | `staff.ps1`, then `click:` on the row's Mute or sanction button |
| U1-42, U4-31, U4-32, U6-41 | step 13; `staff.ps1` |
| U4-01 | step 12 |
| U5-18 | steps 2, 9; `keys.ps1` focus loss; chat with `tap:enter`, `text:…`, `tap:enter` |
| U5-24, U5-26 | journeys above |
| U6-33, U6-43, D-64 | steps 10, 11 |
| U4-37 | **not an input problem**: needs a built client package |

## What cannot be proven this way

| What | Why |
|---|---|
| Voice chat: a real speaking mark, mute heard | needs a microphone and ears |
| Sounds | needs ears |
| Feel: drag smoothness, mouse look, sensitivity | needs a person |
| That Windows delivers a given physical key, keyboard layout, IME or an outside file drag | enters before the router |
| Real alt-tab | `blur` imitates what the engine does on focus loss |
| Real Steam staff account | the public-range check is widened for the test accounts |
| Controller | out of scope (Rulings.md); injectable in principle, not written |
| U4-37 packaged client | release work |
