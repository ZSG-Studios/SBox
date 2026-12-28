# Property journal continuity

The [staged scene adapter](README.md#first-time-vacant-provisioning) requires a read-only continuity comparison for trusted server maintenance. It has no gameplay or command caller. Matching a title history alone cannot authorize a vacancy, establish a player's rights or reconcile funds and purchase intents.

## External evidence

Before comparison, stop other writers, verify the installation and data mount, and recover the complete journal. Obtain the latest approved checkpoint for this installation from a separately protected source. Verify its origin, integrity and freshness independently. A matching old backup and old checkpoint could both be stale. Never promote a local replay, directory listing, client value or the row under inspection into the expected checkpoint.

- For existing history, supply the exact positive global row sequence and the 32 raw bytes of the final canonical row's SHA256 digest. The journal hashes the serialized row data including the previous digest. The complete file wrapper, acquisition count and individual title revision are different values.
- For a verified first installation, supply sequence zero, an explicit empty byte array and `firstInstallApproved: true`. Require an independent installation record confirming no previous title history. Retire this approval after initialization. A missing directory, failed read or absent checkpoint cannot authorize this case.
- If evidence is missing, inconsistent or older than the recovered history, stop. Investigate both sources and reconcile any unconfirmed writes independently. Never truncate rows or silently advance the checkpoint to make it match.

## Comparison lifetime

Use `lookup.CompareContinuity(expectedSequence, expectedTip, firstInstallApproved)` on the current registered scene writer. It returns a match or null and never reveals the local digest. Pass the match as the fourth argument of `VacancyProvision.Observe`. The stage retains it for `Commit`. Neither operation accepts evidence from another writer, even one with identical data. Keep external approval valid through commit.

`PropertyJournal.ContinuityMatch.Compare(journal, expectedSequence, expectedTip)` returns null on mismatch or unavailable state. A match holds only the journal generation. Check `match.IsCurrent(journal)` immediately before relying on it on the same host writer thread. Check the external approval is still current separately. No storage reads, signature verification, approval tracking or automatic checkpoint updates occur here.

Busy journals cannot be compared or validated. A successful append or replay permanently invalidates earlier matches, even if the bytes replay identically. Failed recovery disables comparison until a complete replay succeeds. Changes outside the running journal can remain invisible until replay.

## Isolated QA reproduction

1. Build two valid one-row histories for the same key with different owners. Independently hash the canonical UTF-8 Data object in the first fixture. Its checkpoint should match only that history. A separate identical copy may match independently but cannot reuse the original match.
2. Append another group. Reject the old match and old checkpoint. Compare the new checkpoint against a cold one-row copy and expect rejection. Replay unchanged rows and require a new match.
3. Try null, empty, short and oversized tips, negative sequences and contradictory first-install approval. Only an explicitly approved zero sequence and empty array may match a successfully recovered empty history.
4. During an actor-resolution callback, expect comparison and currentness checks to fail while busy. Throw on a recovery read. Expect all matches unavailable until successful replay and the old match permanently invalid.
5. Stage a priced missing group with explicit first-install evidence. Replace the scene writer without disposing the original. The original must reject comparison, staging and commit. The replacement must reject the original match and stage.
6. Provision the loft in an isolated approved fixture. Use its independently expected sequence-one digest and a false first-install flag to stage a missing studio. Replay unchanged rows before commit. Expect rejection until a fresh comparison and a new stage, then exactly one studio row.
