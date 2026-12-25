# U6-41: the staff member journey (UI-Plan "Staff member", exit 59 and 60)

2026-12-23. The live steps are in `Tools/Multiplayer/Input/staff.ps1` (two players, staff check widened in a staged copy);
none of them was run for this note.

| Step | Offline | Live step |
|---|---|---|
| Receive a report | ReportQueue, StaffApp (queue lists reports) | `staff.ps1`: B's report is accepted, A's queue picture. The new-report alert to A is not stepped |
| Open the correct case | StaffApp (chosen case shows its people and reason) | `staff.ps1` claims it and clicks its row |
| Respond | ReportQueue, StaffApp | `staff.ps1`: reply recorded on the case |
| Navigate history | StaffApp (case history listed) | `staff.ps1`: history button, closed case in A's history |
| Return to the selected case | none | `staff.ps1` U6-41 check (added, never run) |
| Revoked permissions remove access | StaffApp, StaffRows, StaffView | `staff.ps1`: no history, tabs or scoreboard tools after revoke |

`ServerTests/StaffApp` does not compile as it stands (its stand-in `AddText`, `AddIcon` and `Navigate` are instance
methods, the game's are static). With those three made static on a copy, it passes 77 checks.

**Can U6-41 close?** No: run `Run-Input.ps1 -Only staff` and judge its pictures; a real Steam staff account stays with the user.
