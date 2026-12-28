# Prop safety settings (Buildkit Safeguard)

Safeguard does the prop safety work (no prop damage, ghosting, anti push/surf/climb, lag guard, throw and pickup limits). Staff with the live settings capability change its rules in play on the Staff page (M > Staff admin > Prop safety); each change is checked by the host and written to the audit log. Those changes last until the server restarts or settings are reloaded. To keep a setting, put it in `darkrp/safeguard.json` in the server's data folder:

```json
{
	"MaxThrowSpeed": 900,
	"Ghosting": 1,
	"MaxUnfrozenPerPlayer": 40
}
```

- Names are Safeguard's rule names (listed in `Modules/Moderation/Shared/DrnSafeguardCatalog.cs`). Values are whole numbers; switches are 0 or 1.
- Settings left out keep Safeguard's defaults. Without the file nothing changes.
- Applied when the server starts and on `rp_settings_reload` (which also undoes later Staff page changes to the listed names).
- A name or value Safeguard refuses is reported in the server log.
- `LockPicking` 0 stops players from opening other players' locks with a lockpick or hackpad (default 1).
- Safeguard's own "Protect builds" rule stays off. DarkRP Next protects builds itself and also allows the friends, party members and staff an owner chose.
- `CollisionSpam` no longer exists. `CollisionSpamPerSecond` alone sets that guard; 0 turns it off.
- `Seconds` and `Limit` (sharing time and recipient limit) come from `darkrp/settings.json`; don't set them here.
