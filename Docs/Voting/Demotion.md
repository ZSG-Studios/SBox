# Demotion votes

Players can vote a job holder back to Citizen. Host code: `Code/Roleplay/Modules/Voting/Server/GameManager.Demotion.Server.cs`; settings `Demote*` in `darkrp/government.json` (see [Laws.md](../Laws.md), "City government").

## Rules

| Step | Rule | Refusal |
|---|---|---|
| Start | `DemoteEnabled`; the starter is not in custody; at least `DemoteMinPlayers` players online; no other demotion vote running | `Disabled`, `InCustody`, `TooFewPlayers`, `Busy` |
| Target | Online, not the starter, holds a job other than Citizen, not staff (`drn.admin.view`) and not the Mayor (the Mayor leaves office by election) | `NotOnline`, `Self`, `NoJob`, `Exempt` |
| Reason | Plain text, 5..120 characters | `InvalidInput` |
| Cooldowns | `DemoteCooldownSeconds` per starter, `DemoteTargetCooldownSeconds` per target, from the start of their last vote | `Cooldown` |
| Ballots | Everyone online but the target, once, final; the starter counts as yes | `AlreadyVoted`, `Self`, `NotActive` |
| Close | After `DemoteSeconds`, or as soon as every eligible player (counted at the start) has voted | |
| Result | Counts only with at least `DemoteQuorumPercent` of eligible voters, minimum 2; passes when yes beats no. The target goes back to Citizen through `ReturnToCitizen` with the reason | |
| Cancelled | The target leaves the city or the job, becomes exempt, or votes are turned off | |

Every start and end is written to `drn_government/audit.log`. The start is announced in chat; the outcome is announced and posted as a city event (`DrnCommsHost.PostEvent`).

## For UI

- Start: `GameManager.RequestGovernmentAction(DrnGovernmentAction.Demote, targetConnectionId, reason, 0, 0, request)`.
- Vote: `RequestGovernmentAction(DrnGovernmentAction.DemoteVote, Guid.Empty, "", 1 /* yes */ or 0 /* no */, 0, request)`.
- State: `DrnGovernmentStatus.Demotion` (`DrnDemotionVote?`): target account and name, job, reason, starter, seconds left, yes, no, ballots needed, and `MyVote` (-1 not voted, 0 no, 1 yes, 2 the target). The host pushes the status to everyone on start, on each ballot and at the end.
- Editor dev session: `rp_dev_gov demote 1` shows a 60 s vote on a sample taxi driver; Demote and DemoteVote are answered in memory.
