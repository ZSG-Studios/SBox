# Inspect a property

Stand within 110 units of a door, aim at its collider and enter `rp_property`. The host traces from the current player's eyes. The reply shows the group name, stable ID and optional configured price privately. Inspection makes no purchase, claim or transfer. A displayed price alone says nothing about availability.

Place one PropertyDoorMarker on the same object as the door collider. A child collider or unrelated object in front will prevent a match. Match the marker keys to the mounted group exactly. The map must have a single loaded launch instance. On a dedicated host, use `rp_property_refresh` to validate markers, groups and the optional price file after changes.

Check the response with another player observing. Cover a disabled property module, an obstructed door, an out-of-range player, duplicate keys, a removed marker and a transition to a map without bindings. Confirm no account identifiers appear in the response.

## Compiled integrations

Server modules can call `DarkRPNext.Api.Rp.Property.CanUse(actor, door)` or `CanLock(actor, door)` with the current connection and the exact marked game object. Check reach, line of sight and player readiness on the host, then ask for the relevant right immediately before each operation. Never cache a result across a delay. Missing titles, unavailable storage and unbound doors deny both operations. The public checks grant no automatic staff override.

Use `rp_property_recover` on the dedicated host after correcting an underlying storage problem. This rereads title history and never creates a title. Use `rp_property_refresh` separately for map markers and price data.

## Change access on an existing title

As owner, aim directly at a marked door and enter `rp_access <SteamID64> <use|lock> <grant|revoke>`. Review the private group, account and right. Aim at the same door and enter `rp_access_confirm <code>` within 30 seconds. Start again if the session, binding or title changes. A new preview replaces your previous code.

The recipient must be online and ready for a grant. Revoke a right even while they are offline. The change applies to the group. Check each right separately through the compiled integrations above. Confirmation updates the title journal without creating a title, moving money or operating a physical door.
