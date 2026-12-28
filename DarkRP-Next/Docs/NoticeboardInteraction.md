# Read a map notice

A successful `rp_read` request opens the heading and full notice in a private, scrollable reader. If the reader cannot open, the answer appears in local chat. The local console retains the complete reply. Unavailable and out-of-range notices use ordinary command feedback.

Mount [Quayside](Addons/Noticeboards.md). Place the marker and its explicit collision target beneath the single loaded launch map instance. These objects must stay under map control. The host checks ancestry at read time. It cannot establish original authorship of reparented objects. Keep player builds outside that hierarchy.

A living player with a ready character can look at the marked object within 110 units and enter `rp_read`. The host traces the first hit, discovers current public assets and returns the heading and message privately. The command takes no board ID, text or position. Reading grants no permissions or rewards.

Verify with an observer. Try a blocked trace, an unmarked child, a player copy outside the map, two markers targeting the same object, an unloaded asset and a map transition. Each should leave the notice unread. Verify long messages in the client and confirm the installed map preserves the expected hierarchy. The independent `rp_notices` browser still lists public assets without a map target.

## Optional server rules

A compiled extension can use [the notice admission API](Addons/Rules.md) to veto a host read. The host checks the first trace and binding before invoking observers. On return it verifies the reader, current session and living player, then repeats the trace and compares the target and content. A veto, failed rule or changed target withholds the text. Dispose the registration to stop applying its restriction. The asset and local browser remain public, so keep sensitive text out of notice packs.
