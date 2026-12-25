# Standalone export (separate release milestone)

[Docs/Plan.md](../Plan.md) keeps a standalone export (DarkRP Next as its own Steam game, outside the s&box platform) as a **separate milestone after the platform release**. This page says what it would take and what blocks it today. **No export has been made**, and none should be made until the blockers below are cleared by the user. Owner: Platform & Release.

Source: the s&box docs on [exporting](https://sbox.game/dev/doc/exporting) and [standalone code](https://sbox.game/dev/doc/exporting/standalone-code), read 2026-12-18. The exporter is in preview, so re-read them before starting.

## What the engine requires

| Requirement | What it means for us |
|---|---|
| **Approval and a standalone licence.** Each game is approved individually by Valve, and distributing an exported build needs a standalone licence from Facepunch. Having the exporter or a store page doesn't grant permission. | A human decision and an application by the user. Nothing in this repository can do it. |
| **A Steam store page and Steam App ID.** The export wizard asks for an App ID, and the approval request starts from the store page. | The user would create the Steam app; it's a separate product from any s&box package ID. |
| **Steam first.** It must release on Steam before, or at the same time as, any other store. PC only. | Fine for a PC roleplay game. |
| **Replace the default player models and clothing.** The stock human models and clothing (and the retired Citizen ones) are placeholders only. | DarkRP Next uses Sandbox's player and clothing. An export needs our own player model, clothing and the job uniforms rebuilt on them: real Assets work. |
| **Code is compiled with `STANDALONE` defined and the API whitelist off** for exported builds. | Our code already passes the whitelist, so this only removes limits. Don't turn on "Disable Whitelist" in project settings: that would stop the game being published on the s&box platform. Use `#if STANDALONE` for anything export-only. |

## What it would change in DarkRP Next

- **Servers.** On the platform, operators run `sbox-server` with the local bundle ([Hosting.md](Hosting.md)) and server-only code stays out of what players receive. How dedicated servers, `*.Server.cs` and `#if SERVER` behave for an exported game is **not documented** yet; it has to be proved on an export before we promise operators anything. If exported clients would carry the server code, the server/client split needs a new design before any export ships.
- **Addons.** Workshop addons name `ParentPackage` = the s&box game package. Whether an exported game can load Workshop addons is not documented; until it is, assume an export runs without them and that addon content must be built in.
- **Sandbox base.** DarkRP Next runs on the official Sandbox gamemode, with our own small hooks, as its core layer. An export ships that code inside our product, so Sandbox's licence terms for redistribution must be checked first.
- **Assets.** Map (`thieves.rpdowntown3t`), Facepunch and cloud assets are referenced as packages today. An export must include them or replace them, and each must allow redistribution.
- **Release IDs.** The platform release ID question (all IDs are `local.*` today) is separate. An export gets its own Steam App ID on top.

## Blockers today

1. **No platform release yet.** The plan orders the platform release first: a chosen public release ID, packaged verification on a clean client through Workshop, and 64-player qualification. None is done, by design (nothing has been published).
2. **User decisions:** whether to apply for a standalone licence at all, the Steam app, and pricing.
3. **Player model and clothing replacement** (Assets), plus a redistribution review of the map, Facepunch/cloud assets and the Sandbox base.
4. **Unknown server model for exports**, see above. It needs a proof-of-concept export once approved.

## When it's unblocked

1. User applies (store page, then the request to Facepunch) and gets the licence.
2. Replace player models and clothing; finish the redistribution review.
3. In the editor: Project → Export…, with the icon, splash screen and the Steam App ID; output into `Exports/` (git-ignored), never into the shared tree.
4. On the export: rerun `Tools/Release/Test-ClientArtifact.ps1`'s scan on the exported assemblies (`--scan-assembly`), check how servers run, and run the 64-player measurement again.
5. Only then decide on store release. Uploading or releasing stays a human step.
