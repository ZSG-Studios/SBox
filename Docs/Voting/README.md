# Civic ballots

`DarkRPNext.CivicBallots<TChoice>` lives in `Code/Roleplay/Modules/Voting/Server`. It runs in memory on the host game thread. It has no command, RPC, persistent storage, automatic tick or authority to apply a civic decision. Dropping the scene and its owner discards the ballots.

## Host integration

1. Keep one collection for each scope that shares an active ballot limit. The owner chooses the limit. Zero disables openings and a negative value is invalid.
2. Resolve eligible positive account IDs from trusted server state when opening. Keep the returned handle until the outcome is collected. Opening copies the electorate and ordered choice IDs. Duplicate accounts collapse. A disconnected voter keeps the same place on reconnect. Later arrivals outside that electorate cannot vote.
3. Use immutable IDs with stable equality, such as an enum or exact string. Provide at least two distinct options. Null or blank strings are invalid. Keep display labels separate.
4. Pass absolute seconds from the same nondecreasing server clock to every call. Call `Advance` on the host tick, including quiet periods. `Open` and `Cast` also advance time. The first observation at or after the deadline seals the tally and frees capacity, even before the result is collected.
5. Route votes through the collection's `Cast`. Verify the active connection and ready profile first. Resolve the account on the host. Never accept voter identity, eligibility, time or policy from a client. Keep participation and rejection details private.

A host might choose two active polls, 60 seconds and a minimum of two participants and two votes for the leading option. The following fragments illustrate those choices. The collection and poll handle must survive between calls.

```csharp
var votes = new CivicBallots<string>( maxActive: 2 );
var now = RealTime.NowDouble;
var poll = votes.Open( eligibleAccountIds, new[] { "park", "library" },
    now, now + 60, minimumTurnout: 2, winningQuota: 2 );
```

`Open` returns null for invalid inputs or exhausted capacity. After a successful opening, a host handler can use the issued ID and an authenticated account.

```csharp
var status = votes.Cast( submittedBallotId, authenticatedAccountId,
    submittedChoice, RealTime.NowDouble );
```

During the tick, collect each retained handle once. For a closed ballot, a matching ID consumes the result. Early, stale and repeat reads return null. Release the handle after collection. The owner must separately decide how to persist or apply any outcome. Collection alone provides no crash recovery.

```csharp
if ( votes.Advance( RealTime.NowDouble ) && poll is not null
    && poll.TakeResult( poll.Id ) is { } result )
{
    if ( result.WinnerIndex is int index )
        Log.Info( $"Winning option {result.Choices[index]}" );
    else
        Log.Info( $"Ballot closed with {result.Outcome}" );
}
```

## Decisions at close

The minimum turnout and winning quota are absolute integer counts. Each defaults to one and must be between one and the distinct electorate size. Every accepted vote counts once. There is no early close or random tiebreak. Choices and totals keep opening order.

| First matching condition | Outcome |
| --- | --- |
| No votes | NoVotes |
| Participation below minimum turnout | NoQuorum |
| Multiple choices share the lead | Tie |
| Unique leader below winning quota | BelowQuota |
| Unique leader meets quota | Won, with a zero-based winner index |

## QA examples

Use a controllable clock and a collection with capacity one. Open at 10 with deadline 20, accounts `[11, 11, 22, 33]` and choices `[A, B, C]`. Start each case with fresh state unless the steps specify otherwise.

| Exercise | Expected observation |
| --- | --- |
| Replace 11 with 44 in the source and change A to D after opening | Eligible count stays three. 44 is ineligible. D is unknown. 11 can still vote A. |
| Vote A as 11, reconnect as 11 and try B | Accepted then AlreadyVoted. Totals remain [1, 0, 0]. |
| Supply an unknown ID or an invalid choice, then submit a valid vote | No vote consumed by either rejection. |
| Open another ballot at 19, vote at 19.999 and attempt another vote exactly at 20 | Second opening fails. First vote counts. The deadline call returns Closed. Later casts on that ID return StaleBallot. |
| Open at 20 before collecting the old result | Capacity is available. The new ID cannot collect the old result. The old handle returns its result once with the correct ID. |
| Advance to 20 with no votes | NoVotes, no winner. |
| Set minimum turnout to three with votes A and B | NoQuorum takes precedence over Tie. |
| Set winning quota to two with votes A and B | Tie. With votes C, A, C the result is Won at index 2. |
| Set winning quota to three with votes A, A, B | BelowQuota. No winner index. |
| Request a threshold of four, duplicate choices, an empty electorate or an immediate close | Opening fails without using a slot. |
| Advance to 15, then submit at 14, NaN or infinity | InvalidTime. A valid vote at 15 can still count. |
| Dispose the owner and create a new collection | Old IDs have no effect. No account list or selections are published. |
