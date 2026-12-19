# Bell Square reading club

The sample in `Examples/Addons/BellSquare` pairs a public book swap notice with a local read-on-demand card. Run **rp_notice_card** during gameplay to open the notice and run it again to close it. Players bind it with `bind <key> rp_notice_card`; F-keys never reach game input, so there is no default key. The regular `rp_notices` browser can also read the asset independently.

## How it works

The [manifest](../../Examples/Addons/BellSquare/bellsquare_board.sbproj) lists [bellsquare/club.drnboard](../../Examples/Addons/BellSquare/Assets/bellsquare/club.drnboard) and [bellsquare/BellSquareReader.csx](../../Examples/Addons/BellSquare/Assets/bellsquare/BellSquareReader.csx) relative to `Assets`. The [parent check](ReleaseChecklist.md#check-the-parent-before-enabling-readers) always compiles this public reader. Package the board and script separately from the base and paired stages. Keep the compiled adapter in the parent game and private data out of the pack.

The script derives from `Sandbox.GameObjectSystem` and registers a scene-owned `StartUpdate` listener with `Listen`. This follows the installed engine's `ScriptLoadingTests.SceneSystems.cs` fixture. The callback passes the previous draw result to the compiled adapter. A fresh open of rp_notice_card starts the card. No component placement or permanent panel is needed.

Update the parent before the script. Bell Square uses `DarkRPNext.NoticeboardPresentation.TryDrawHeld(Scene, "bellsquare.club", this, held)`. It returns true after drawing and checks the exact registered reader, endpoints and asset again after lookup. The older `Draw(Scene, "bellsquare.club")` remains available without reader identity or fresh-press tracking. It draws one HUD frame from the fixed mounted path. It accepts no text, paths, commands or player identifiers from the caller. It checks for active local and host connections, the active gameplay scene, focus, held key, camera, minimum 320 × 240 viewport and schema 1. The preview accepts plain prompts, headings and messages of at most 48, 32 and 96 UTF-16 units respectively. Other IDs, invalid content and missing assets produce no drawing. This allowlist applies only to this adapter. It does not authenticate the mounting package or restrict other engine APIs.

For a different board ID use the separate [Pine Steps preview (rp_notice_preview)](Noticeboards.md#scripted-preview-with-pine-steps). Only one preview is open at a time: opening one closes the other. Holding any DarkRP Next shortcut hides both.

This is a local keyboard shortcut. It has no world-distance check, server action, grant, reward, network message or persistent state. Input bindings, other overlays and suppressed input can prevent the shortcut. Releasing the key stops drawing on the next frame.

## Isolated verification

Run `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` with PowerShell 7.7 and `FACEPUNCH_ENGINE` set. Check for the engine and separate script reference compile passes. The runner checks the manifest and exact asset set, compiles the unmodified script as ordinary C# against the SDK and engine assemblies, and exercises the script and adapter with test doubles. Without the engine path, those engine reference checks are skipped. Neither C# compilation nor simulated callbacks establish script runtime exposure, packaging, rendering or hotload.

## Clean-client acceptance for the coordinator

1. Use a game build containing the adapter. Match the addon parent to the target game identity. The sample targets `local.darkrp_next`. Record the game, engine and pack revisions.
2. Start with a clean client without loose example files. Verify rp_notice_card alone shows no Bell Square notice. Mount the approved test package before creating a fresh gameplay scene. Confirm both the script and board are present and check script diagnostics for binding errors.
3. Join the dedicated server with two clients. Confirm the book swap appears in `rp_notices`, then close the browser. Open rp_notice_card on one client. Expect a single readable card on that client only. Close rp_notice_card and confirm it disappears. Verify focus loss and focused text input suppress the card. Check normal and narrow viewports. Open rp_notice_card through join, disconnect, chat focus and pack replacement. Expect no card until it is opened again. Open rp_notice_card while rp_notice_preview is open and check that the previews close and only Bell Square appears.
4. Reconnect and recreate the scene. Confirm the shortcut still draws once. Remove the pack and create another fresh scene. Verify the card and notice are gone. Record any stale listener, script error or visible effect on the other client. Test live mount and hotload separately if required.

Seeing the asset in the notice browser verifies content discovery only. Record the rp_notice_card result separately before claiming script support.
