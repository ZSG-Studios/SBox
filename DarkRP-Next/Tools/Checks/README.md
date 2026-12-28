# Editor checks

One runner for the scripts in `Docs/Team/editor-runs/`. It replaces MAIN's `%TEMP%/drn-main/r3/` helpers and `run-all.sh`. It drives the s&box editor, so only Engineering runs it live. For a change run the one script that covers it; every script runs once per release.

```bash
bash Tools/Checks/Run.sh                      # every script (release only)
bash Tools/Checks/Run.sh doors ui-hud         # named scripts
bash Tools/Checks/Run.sh --changed            # anything whose script or covered files differ since its last clean run
bash Tools/Checks/Run.sh --since HEAD~3       # scripts covering files that differ from a git ref
bash Tools/Checks/Run.sh --rows D-41,U5-39    # scripts that declare these rows
bash Tools/Checks/Run.sh --failed             # scripts with a FAIL or NOTRUN last time
bash Tools/Checks/Run.sh --changed --list     # show a selection, run nothing
bash Tools/Checks/Run.sh --dry                # offline: every C# block compiled, no editor
bash Tools/Checks/selftest.sh                 # offline: tests the runner itself
```

A full run takes well over ten minutes (the api script alone does), so start it in the background: a command that is stopped at a time limit takes the runner with it, and no results are written.

The editor is opened without being activated and is left open; the next run reuses it. If another editor already has the project, the runner stops: pass `--pid <id>` to use that one. Play is restarted before each script (`--no-fresh` to skip while debugging).

## Results

Read `.data_drn/runs/checks/last/results.txt`: one line per row ID.

| Word | Meaning |
|---|---|
| `PASS` | Every check for the row passed. It covers only what those checks say, never the whole row |
| `FAIL` | A check ran and the thing was wrong |
| `LOOK` | A person has to judge a shot, or the checks cover part of the row |
| `NOTRUN` | A check did not compile or threw, its control failed, the script did not finish or was edited mid-run, or a declared row got no line |

With several checks for a row the worst wins: FAIL, NOTRUN, LOOK, PASS. Exit code: 1 with any FAIL, else 3 with any NOTRUN, else 0.

Diagnostics stay out of that file: `logs/<script>.log` (everything the script printed), `checks.tsv` (each check), `unread.txt` (lines naming a row and True/False in a shape the parser does not count), `shots/<script>/`.

## Writing a check script

Header lines, read by the runner:

```bash
# rows: D-41 R-21                        row IDs this script prints a verdict for
# covers: Code/Roleplay/Modules/Needs/   files whose change should rerun it (paths or globs)
# manual: ...                            only for a script a person runs in steps
```

Source the library and print a verdict as a line that **starts with the row ID**: `D-41.sprint True stamina 60`, `R-24 LOOK ...`, `U4-15 False (check did not run: ...)`. Words in brackets are never read as the verdict.

```bash
source "$(dirname "${BASH_SOURCE[0]}")/../../../Tools/Checks/lib.sh"
```

Wait on state, not on the clock:

- `wait_for '<C# bool>' 10` returns as soon as the expression is true.
- `settle 3` returns once visible text and positions hold for 0.4 s with no "Loading" text, at most 3 s.
- Keep `sleep` only for things with their own clock: NPC timers, spawns, physics, a day/night change.

Changes under `Core/`, `Client/Interface/Theme/`, `Client/DrnMenu*`, `Localization/`, `lib.sh` or `Drive.cs` rerun everything. `--since` also lists changed code files that no script covers.
