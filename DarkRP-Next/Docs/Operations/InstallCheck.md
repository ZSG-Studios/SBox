# Install check

`Test-DrnInstall.ps1` checks a server before you start it: the game files, your configuration and the saved data. It only reads. Exit code 0 means no errors (warnings allowed); 1 means at least one error, listed as `ERROR` lines.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Test-DrnInstall.ps1 -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next" -EngineDir "D:/sbox-server"
```

Each part is optional: give `-InstallRoot`, `-DataRoot`, `-EngineDir` or any mix.

## Game files (`-InstallRoot`)

- Exactly one `.sbproj`, valid JSON, `Ident` `darkrp_next`, `Type` `game`.
- Its `MenuScene`, `StartupScene` and `SystemScene` exist under `Assets/`.
- `Code/Roleplay`, `Localization/en` and `ProjectSettings` exist.
- With `-Manifest <manifest.json>` from an install backup of the release you meant to install (`Backup-DrnData.ps1 -Kind Install`, or the install backup inside a [rollback point](Rollback.md)), every file must be present with the same SHA-256. Missing or changed files are errors; extra files are warnings.

## Engine (`-EngineDir`)

- `sbox-server.exe` is in the folder.

## Configuration

Every file under `darkrp/` must be valid JSON. Each `darkrp/<name>.json` with a matching `Docs/Configuration/<name>.schema.json` is checked against that schema (types, ranges, allowed values, unknown names; names are case-sensitive), and each `darkrp/maps/<id>.json` against `settings.schema.json`. Files without a schema are only checked as JSON; the server checks them when it loads them. The schema folder is taken from `<install>/Docs/Configuration`, else from the checkout the script runs from, else `-SchemaDir`.

This is the offline pre-flight. The in-game checks still apply: `rp_settings_preview`, `rp_settings_doctor` and each file's reload command ([SettingsDoctor.md](../Configuration/SettingsDoctor.md)).

## Saved data

Offline copies of the server's own load rules, so a damaged file shows up before the server refuses it:

| Data | Checked |
|---|---|
| `drn_layouts`, `drn_equipment`, `drn_item_favorites`, `drn_item_returns`, `drn_addon_limits` | Account folder names; each slot's header, SHA-256 digest and revision parity; the two slots are consecutive revisions, and a lone slot is revision 1 |
| `drn_transfers` | Files `0.json` … `N.json` with no gap, valid JSON, a positive `Version` (1–4 known; a newer one is a warning, since an older server refuses it), `Index` matching the file name |
| `drn_profiles/<account>` | Row names, valid JSON. A missing sequence that isn't a transfer leg this check recognises is a **warning**: the server decides on load |
| `drn_property/titles`, `intents`, `funds` | Zero-padded names from 1 with no gap, valid JSON; `checkpoint` names and JSON |
| `drn_stores`, `drn_vehicles` | Zero-padded row names, valid JSON, `Seq` matching the name |
| `drn_business`, `drn_city_budget` | Revision file names, valid JSON |
| Anything else | Listed as "not checked by this tool" so nothing is silently skipped |

It does not replay balances or receipts: that needs the server's code. Start the server and read its console for the final word.

## What to do with an error

- **Configuration**: fix the named file and property, or move the file out of `darkrp/` to fall back to the shipped default.
- **Saved data**: don't edit history files. Restore the most recent backup whose `integrity.txt` is clean ([Backup.md](Backup.md#restore)), or roll back ([Rollback.md](Rollback.md)).
- **Game files**: reinstall the release, or restore the install backup from your rollback point.
