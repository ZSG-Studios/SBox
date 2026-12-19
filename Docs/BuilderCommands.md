# Trusted builders

Use the prop context menu to share just one object. A trusted builder grant covers **all eligible current and future builds you own** in this scene. Choose the account and right carefully.

1. Enter `rp_builder <SteamID64> axis grant` for axis locks or replace `axis` with `collisions`. Both players must have ready profiles.
2. Check the account, permission and duration in the private response. Confirm with `rp_builder_confirm <code>` within 30 seconds. A replacement request, changed settings or either player reconnecting invalidates the preview.
3. Enter `rp_builder <SteamID64> axis revoke` to remove one permission or `rp_builder clear` to remove all your outgoing builder permissions. Revocation takes effect immediately. Revoke individual prop shares separately.

The [policy](Property/TrustedBuilders.md) checks ownership and connected objects when a tool runs. No delete or duplicate right is granted. The permission expires or ends when either player disconnects. Operators should verify native tool menu visibility, late links, disconnect ordering and actual replication on an isolated host before public use.
