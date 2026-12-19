# Team chat

Use the native **game** text channel and type `/team Meet at the north entrance`. Use lowercase `/team`, one ordinary space and a message. Recipients see the prefix. The party channel uses separate platform routing and never reaches this handler.

The dedicated host selects living players with the same current job anywhere in the active scene. For example, a Courier across town can receive another Courier’s message. A nearby Citizen cannot. **Citizen is a job too.** If everyone is a Citizen, the whole eligible scene can receive a Citizen’s team message.

## Audience and failures

The server uses the native sender and `Rp.Jobs.TryGetCurrent` for each participant. It compares the canonical ID exactly, including the namespace. Built-in IDs are `drn.citizen` and `drn.courier`. Optional jobs require current server approval. Matching display names, proximity, staff membership and party membership grant no team access.

Both ends need current connections, ready profiles, living player objects and enabled Characters and Jobs modules. The host intersects the selected audience with the existing native recipient filter. A sender with no other eligible teammates may see only their own message.

The host reserves text beginning with `/team` regardless of case. It suppresses malformed forms such as `/team`, `/TEAM hello`, `/team  hello` and `/teamwork hello`. An unavailable job, denied sender or disabled module never redirects a team message to proximity or global chat. Text outside that reserved prefix follows the ordinary proximity rules. A misspelling such as `/tem hello` can reach nearby players. System messages without a sender retain their native behavior.

## When membership is checked

The handler captures the eligible connections, players and sessions when the scene receives the message. Each time the engine checks a captured recipient, the handler runs the earlier filter first. If it allows delivery, the handler checks both endpoints again for the original session, a living current player and the same exact job ID. A player outside the initial audience cannot join it later.

The installed s&box source shows this order for dedicated game chat. Paths below are relative to `engine/Sandbox.Engine/Systems`.

1. In `Chat/Chat.cs`, `OnHostReceive` validates the line, runs the active scene’s chat listeners and returns if suppressed. It wraps the resulting recipient predicate in an include filter and calls `Networking.System.Broadcast`.
2. In `Networking/System/NetworkSystem.Send.cs`, `Broadcast<T>` calls `HasBroadcastRecipients` before serialization. This search stops at the first match. Local connections and connections below the default `Snapshot` state do not reach the predicate.
3. If that search succeeds, the byte-stream broadcast calls `CollectRecipients` and evaluates eligibility again. `Channel/Connection.Filter.cs` under the same networking directory invokes the predicate for each candidate it checks. `SendToRecipients` uses the collected list without another job check.

**Keep filters free of side effects.** A connection can be checked more than once for one message. Passing the first search does not reserve delivery. Each collection decision is made individually, so a later callback cannot retract an earlier list entry. The inspected path runs these steps in the same host call. It shows no wait for another update or client acknowledgement. This source trace does not establish live client receipt.

## Policy and privacy

- Both modes share the [roleplay chat policy](Configuration/RoleplayChat.md), the connection session’s last accepted time and the dedicated host’s `rp_chat_reload` command. Only proximity uses the range setting. Suppressed requests do not advance this handler’s cooldown. The platform also applies its own rate limit before host event dispatch.
- The handler validates the full received line and the body separately. The six UTF-16 units in `/team ` count toward the limit. The default roleplay maximum is 256. The current `ProjectSettings/Platform.config` maximum is 255, leaving at most 249 units for the body. A lower roleplay limit can reduce that further. The engine sanitizes, trims and may truncate text before the game sees it. A roleplay maximum below seven leaves no room for a team message.
- **Team chat is logged.** The engine writes accepted text and sender identity to the dedicated console even when a recipient filter limits delivery. Receiving clients can also log displayed text. Native blocking and Steam chat filtering still apply on receiving clients. Server operators, trusted event listeners and recipients may see or retain messages. A recipient filter cannot retract a delivered copy. Do not send secrets or sensitive reports here. Use the [report form](Moderation/README.md) for moderation reports.
- The implementation in `Modules/Communication/Server/GameManager.Chat.Server.cs` limits the native relay. It sends no second message and adds no message-content logs. Other installed host listeners must preserve suppression and intersect existing filters. Verify the complete listener set on the target server.

## Verification

### Current membership and reconnects

For ordinary play, send a fresh line at each step. With A and B in the same optional job, B qualifies for A’s team line. While B is a Citizen, B no longer qualifies. After B rejoins A’s job, a new line can reach B again. Rejoining does not replay earlier messages.

For an **offline filter check**, capture A’s predicate while B is a teammate and C is a Citizen. Invoke it directly at each step below, starting each case from that original setup. Holding a predicate across updates is synthetic. It tests membership rules without modeling an engine queue.

| Change before evaluating the captured predicate | Expected result |
| --- | --- |
| C joins A’s job after selection | C remains outside the original audience. |
| B leaves the job and returns in the same session with the same player | B fails while away and can pass again on return. The check uses current membership, without tracking uninterrupted tenure. |
| The job approval is withdrawn, then restored | While withdrawn, A cannot reach anyone. After reconciliation and fresh admission of both original players in the same sessions under the same ID, both can qualify again. |
| B disconnects and rejoins with the same account and job | The disconnected B fails, and the replacement connection was never selected. Verify a fresh line can reach the replacement. |
| B’s profile closes and reopens on the same connection | The new session fails the old filter even after readmission. Repeat for A instead and expect the entire old audience to fail. |

### Dedicated checks

Use harmless unique text. Allow both rate limits to expire between sends unless testing cooldowns.

1. Put A and B in the same job beyond proximity range. Put C in a different job beside A. A sends a normal line, then a team line. Expect C to receive only the first and B only the second. Verify the prefix, identity and a single copy per eligible recipient.
2. Apply an earlier veto for B and separately suppress the event. Neither case may widen delivery. Block A on B’s client and verify native blocking. Inspect host and receiving-client logs separately. Repeat while all three are Citizens.
3. Change B’s job, kill B, close the session, reconnect, or revoke optional job approval between selection and filter evaluation. Expect the old audience to shrink. Repeat with changes inside the earlier filter and with a stale sender. Verify matching display names with different IDs stay separate.
4. Disable Jobs, then Characters. Expect team denial in both cases. Ordinary proximity still works with Jobs alone disabled. Verify an unapproved optional job never falls back to Citizen. Restore settings and retest.
5. Exercise malformed prefixes, invalid text and the full-line limit. With roleplay maximum 10, `/team abcd` fits and `/team abcde` fails. Test team then proximity and the reverse immediately and at the configured cooldown boundary in simulation. Test native truncation and platform rate limiting separately on a dedicated host.
