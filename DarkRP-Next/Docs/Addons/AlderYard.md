# Alder Yard print exchange

Run **rp_notice_toggle alder** in focused gameplay to preview the print exchange. The reader follows the local s&box language setting. The standard notice browser still sees the English board. Opening the card or the scripted previews closes it, and holding any DarkRP Next shortcut hides it. The sample has no command, network message, reward or server action.

## Pack layout

Compile [AlderYardPresentation.cs](../../Examples/Addons/Compiled/AlderYardPresentation.cs) into the parent game's shared code before building the parent. Keep the adapter out of the public pack. The installed public script resolver does not expose the focus, resource and language APIs used by this example. The reader registers the client callback and calls `CityExamples.AlderYardPresentation.TryDrawHeld(Scene, "alderyard.prints", this, held)`. Update the parent adapter before distributing this reader. It checks the exact reader, both connections and the mounted board again before drawing. The reader remembers only whether it drew on the previous update. Older callers of `Draw` have no reader identity or fresh-press tracking.

Copy [AlderYard](../../Examples/Addons/AlderYard) as a separate addon project. Give it a unique package identity and set `Metadata.ParentPackage` to the actual game package. The [manifest](../../Examples/Addons/AlderYard/alderyard_board.sbproj) lists three paths relative to `Assets`, separated by newlines. Keep all three in the package.

| Source path | Role |
| --- | --- |
| [alderyard/prints.drnboard](../../Examples/Addons/AlderYard/Assets/alderyard/prints.drnboard) | Schema 1 board with literal English prompt, title and message |
| [alderyard/prints.lang](../../Examples/Addons/AlderYard/Assets/alderyard/prints.lang) | Native language asset with English and French strings |
| [alderyard/AlderYardReader.csx](../../Examples/Addons/AlderYard/Assets/alderyard/AlderYardReader.csx) | Public scene listener for the parent adapter |

Use the source paths in the manifest and in resource lookups. The engine compiles the language resource as `.lang_c` and resolves it through `.lang`. Keep generated files out of the example. The public script stays under Assets even with `IncludeSourceFiles` false. Do not put compiled gameplay code, private configuration or secrets in the pack.

For the unchanged example, repeat the [parent check](ReleaseChecklist.md#check-the-parent-before-enabling-readers) with `-IncludeAlderYard` after every adapter rebuild. Verify the separate language asset against its reviewed package digest. The base and paired overlays exclude all three Alder files.

### Adapt the pack and add or remove translations

1. In a private copy, give the addon a new identity and keep its parent game reference. For example, use `willow.swap` as the board ID, the reader argument, the adapter’s accepted ID and the language file’s `@prefix`. Keep the English prompt, heading and body in the board itself.
2. Rename the script and its class to `WillowReader.csx` and `WillowReader`. Rename the parent adapter to `WillowPresentation` and update the reader call. In the adapter update **both** board lookups, the language lookup, prefix check, phrase keys and raw-key comparison. The two keys are `willow.swap.heading` and `willow.swap.message`.
3. Put the files under `Assets/willow/`. For the localized version, set the manifest field to `"Resources": "willow/swap.drnboard\nwillow/swap.lang\nwillow/WillowReader.csx"`. To ship only the English fallback, omit `swap.lang` from the folder **and** its entry from `Resources`. Restore both together to add translations again. Keep the board and reader in either version.
4. Build the parent with your adapter and compile the renamed reader against that build. The sample checker uses fixed Alder Yard names and paths. Verify the new reader and adapter directly. Test one rp_notice_toggle alder pack at a time because each reader draws independently.

## Translation and fallback

The language asset uses `@prefix` set to `alderyard.prints`. Its root tokens `heading` and `message` each map language codes to literal strings. For another language add the same supported code to both tokens. Preserve the English board as a standalone fallback. For another pack change the paths, script class, ID, prefix and fixed keys together.

The reader looks up `alderyard.prints.heading` and `alderyard.prints.message` with `Language.GetPhrase` and no substitution data. It checks both results against the fixed language resource for `Language.SelectedCode`. A missing resource, unsupported code, missing token, raw key, conflicting translation or invalid line restores **both** English fields. The reader never constructs paths from a locale or treats text as a format string.

A missing, invalid or ambiguous board suppresses the card. Use distinct paths and namespaced IDs. A file hidden by path shadowing cannot be detected this way. The preview accepts up to 48 UTF-16 units for the prompt, 32 for the heading and 96 for the message. It excludes angle brackets, braces, controls, format characters, surrogate pairs and unusual whitespace. Use a viewport of at least 320 × 240 and check wrapping. rp_notice_toggle alder is an independent shortcut outside the rp_notice_preview selection system.

## Input and lifetime

Start with a fresh open of rp_notice_toggle alder in connected gameplay. The card stays while it is open. A held DarkRP Next shortcut, another preview opening, text focus, suppressed input or an unavailable board hides the card. Close and open rp_notice_toggle alder again after an interruption. The reader never stores translated text or private replies.

## Verification

1. On a clean client with the example mounted, select English in s&box language settings. Open private replies and verify only they show. Close them, then open rp_notice_toggle alder and expect “Alder Yard print exchange”. Close it to hide the card.
2. Select French and allow the engine language catalog to refresh. Expect “Échange d’estampes à Alder Yard” and a French message. A second client using English should stay in English.
3. In separate test copies remove the French message, one whole token or the language asset. Reload the reader and open rp_notice_toggle alder again. Expect both English lines even if French phrases remain cached. Restoring just the language resource during a visible card can restore French while held once the catalog refreshes. Removing the board hides the card. After restoring the board or replacing the reader, close rp_notice_toggle alder and open it again. Recreate the scene without the pack and check that no listener remains.
4. With a private confirmation available, open rp_notice_toggle alder and open private replies. Verify only replies remain. Collapse them without closing rp_notice_toggle alder. Repeat with chat, a city menu, rp_notice_card and rp_notice_preview. Expect no Alder card until rp_notice_toggle alder is opened again.
5. Open rp_notice_toggle alder before joining, across disconnect and reconnect, then across pack removal and restoration. Check for no card during each transition and exactly one on the next fresh press. Verify the second client sees no change.
6. In a disposable fixture, interrupt board enumeration after the first result. Expect no card until it is opened again. Then keep the board available and interrupt the language lookup, switch language between phrases or withdraw the language asset during lookup. Expect both English board lines together and no exception text. Restore French while keeping rp_notice_toggle alder open and expect both French lines on the next update.

The original and renamed examples compiled against installed assemblies. The [offline scripting check](Noticeboards.md#script-compatibility) bound the original typed adapter with a null scene and reloaded the script alongside Bell Square. Scene and language simulations checked the text passed to the HUD for both examples. Verify actual resource packaging, input, rendering and live language changes on a clean client.
