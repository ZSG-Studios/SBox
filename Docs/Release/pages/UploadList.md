# Upload list: Buildkit first, then DarkRP Next

Treat every upload as live at once. **You** is the owner of the accounts; **MAIN** is the coordinating chat. Nothing is
pushed or uploaded without your yes **right before** that step: one yes for each GitHub push, each Steam upload and each change to Required items.

## 0. Before the first upload

| # | Step | Who |
|---|---|---|
| 0.1 | Final code in, the one full test pass done, screenshots taken | MAIN assigns |
| 0.2 | Take out lines that failed: [ChangeNotes.md](ChangeNotes.md), [darkrp_next.md](darkrp_next.md), [../ReleaseNotes.md](../ReleaseNotes.md) | MAIN |
| 0.3 | Decide the open questions at the end of this list | You |
| 0.4 | Commit both projects. The locks in DarkRP Next must name the official Sandbox commit and the Buildkit commit that will be public | MAIN, Buildkit MAIN |
| 0.5 | Run the release checks and build the upload copies from those commits | MAIN assigns, Buildkit |
| 0.6 | Before any Steam upload: no Sandbox asset files in the package, the server bundle or the GitHub copy (AGENTS.md, Safety). Players load them from their own s&box | MAIN assigns |
| 0.7 | After every s&box release, also later ones: `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Compare-Installed.ps1`, before players get the update | MAIN assigns |

## 1. Buildkit

The Buildkit steps and texts are in its `Docs/Workshop/Upload-Steps.md`. It goes first: DarkRP Next's source fetches the
tools and the turret from Buildkit's public repositories.

| # | Step | Who |
|---|---|---|
| 1.1 | **Say yes**, then push Buildkit to GitHub | You, then Buildkit MAIN |
| 1.2 | Sign in to Steam and sbox.game with the account that owns the items; accept an agreement if one is shown | You |
| 1.3 | **Say yes**, then upload the DEV addons | You |
| 1.4 | Run Buildkit's check of the DEV versions | You and a friend |
| 1.5 | **Say yes**, then upload the release addons | You |

## 2. DarkRP Next on GitHub

The Steam page links to the source code and the hosting guide, so this comes before the Steam upload.

| # | Step | Who |
|---|---|---|
| 2.1 | Make the public copy with `Tools/Release/New-PublicSnapshot.ps1` and read its scan: no blocking finding | MAIN assigns |
| 2.2 | In a clean clone of that copy, run the setup command from [Hosting.md](../Hosting.md) and open the project once | MAIN assigns |
| 2.3 | **Say yes**, then push DarkRP Next | You, then MAIN |

## 3. DarkRP Next DEV on Steam

| # | Step | Who |
|---|---|---|
| 3.1 | **Say yes** | You |
| 3.2 | Open the DEV upload copy in the s&box editor, **Publish..**, check organisation `zsg`, name `darkrp_next_dev`, title `[DEV] DarkRP Next` and the file list (Sandbox's code, the eight tools and the turret must be in it) | You |
| 3.2a | Last check before publishing, on the project file you just opened (put its folder for `<upload copy>`): `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-PublishProject.ps1 -Project "<upload copy>\darkrp_next_dev.sbproj" -Channel DEV`. Publish only if it ends `OK TO PUBLISH` | MAIN assigns |
| 3.3 | Item 3860518432: DEV description, DEV change notes, covers, screenshots. Publish | You |
| 3.3a | **Done 2026-12-24:** the Extender is off the DEV item's Required items; nine add-ons are left. Before the upload, only read the list back | MAIN |
| 3.4 | Start a dedicated server for `zsg.darkrp_next_dev` | MAIN assigns |
| 3.5 | In normal Steam s&box: find it, press Play, see the server, join. Then a second person | You and a friend |
| 3.6 | Loading screen, map, HUD, M and Q menus, cars, mailboxes, one Buildkit tool each, sounds; no pink or ERROR models | You |
| 3.7 | Take a job, use an ATM, buy a building, rent a room | You and a friend |
| 3.8 | Restart the server: money, items and property are still there | MAIN assigns |

Anything wrong: stop, tell MAIN, fix, upload DEV again with a new yes.

## 4. DarkRP Next release on Steam

| # | Step | Who |
|---|---|---|
| 4.1 | Back up the data of any running DarkRP Next server | Server owner |
| 4.2 | **Say yes** | You |
| 4.2a | Open the release upload copy in the editor, then, last before publishing: `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-PublishProject.ps1 -Project "<upload copy>\darkrp_next.sbproj" -Channel Release`. Publish only if it ends `OK TO PUBLISH` | MAIN assigns |
| 4.3 | Item 3860524690 (`zsg.darkrp_next`): release description, change notes, covers, screenshots. Publish | You |
| 4.3a | **Done 2026-12-24:** the same for the release item. Before the upload, only read the list back | MAIN |
| 4.4 | Update the server to the same release, start it, join once from normal Steam s&box | MAIN, You |
| 4.5 | Open both DarkRP Next pages and click every link | You |

**Going back:** upload the previous build to the same item. A server also needs its backup from 4.1, because the old version
may refuse the new saves. Going back has not been tried.

## Only you can do

- Sign in, accept agreements, press publish, choose public or unlisted.
- Give each yes above, right before the step.

## Only you can decide

1. **Car models.** No licence was found for danduw's four car models. Ask the author, or accept using them as s&box cloud
   models with credit.