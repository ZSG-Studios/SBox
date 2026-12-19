# Temporary elected office

**The policy defaults to enabled.** Run `rp_election_open` on the dedicated host to load the policy and start nominations for [city representative](../Voting/Elections.md). Characters and Voting must both be enabled. An active nomination, ballot or term blocks a new election. An existing term still permits advisory polls.

## Operator settings

Use the optional server file `darkrp/election-policy.json` in `FileSystem.Data` across maps. See the [defaults](election-policy.example.json), [disabled example](election-policy.disabled.json) and [schema](election-policy.schema.json). The main settings commands do not reload this file.

| Field | Default | Accepted values | Purpose |
| --- | --- | --- | --- |
| Enabled | true | true or false | Permit election ballots subject to Voting and server checks |
| NominationSeconds | 60 | 10–600 | Time to accept nominations before the ballot |
| TermSeconds | 1,800 | 60–86,400 | Time in office from the start of the term |
| MinimumCandidates | 2 | 2 through `MaxCandidates` | Minimum distinct candidates still eligible when voting opens |
| MaxCandidates | 6 | 2–6 | Maximum distinct candidates, within the ballot display limit |
| MinimumElectorate | 3 | 2–64 | Minimum distinct eligible accounts at ballot opening |

Keep `Modules.Characters`, `Modules.Voting`, `VoteDurationSeconds` and `VoteQuorumPercent` in the [main voting settings](README.md#civic-voting). Check the effective map values with `rp_settings_status`. Both modules default to enabled. The host rounds the turnout requirement up to a whole voter.

| Settings at ballot opening | Ballot duration | Quorum | Votes required from seven eligible accounts |
| --- | ---: | ---: | ---: |
| [Built-in defaults](settings.example.json) | 60 seconds | 50% | 4 |
| [Civic votes preset](Presets/civic-votes.json) | 90 seconds | 60% | 5 |

To preview the candidate requirement offline, consider `{"MinimumCandidates":3,"MaxCandidates":4}`. With seven eligible accounts, two remaining candidates cancel the election. Three or four allow the ballot to open if the other checks pass. The turnout figures above stay the same. Reversing the field order gives the same result. A minimum of five with a maximum of four rejects the entire file, even when elections are disabled.

Nominations, voting and the elected term run separately. The default 60 seconds of nominations precede the ballot. Neither period consumes any of the 1,800-second term.

Use exact field names, a JSON boolean and plain integer literals. Unknown or repeated fields fail, even when disabled. Each successful load replaces the policy. Omitted fields use defaults, so keep `Enabled` false in every file intended to pause elections. Loading `{}` restores defaults and enables the policy.

## Elections and advisory polls

The two host commands share one voting slot. Each starts a real cycle when accepted.

- `rp_election_open` starts nominations without a proposal ID or approval file. The [disabled election policy](election-policy.disabled.json) blocks new nominations while leaving advisory polls available.
- `rp_poll_open willowquay.riverside` opens an advisory poll when the [Willow Quay proposal](../../Examples/Addons/WillowQuay/Assets/willowquay/polls/riverside.drnpoll) is mounted, at least one eligible voter is present and the host has installed the [matching approval](proposal-approvals.example.json) in `darkrp/proposal-approvals.json`. The question and ordered choices must match exactly. A missing file or [empty allowlist](proposal-approvals.empty.json) approves no polls. The election minimum electorate does not apply.

Disabling Voting on the [selected map](Maps/voting-paused.json) or disabling Characters stops both kinds of voting and clears the office on the next voting update. To pause new elections while preserving a current term and allowing advisory polls, set `Enabled` to `false` in the election policy.

## Apply edits and run a cycle

The host reads this file when a new election can start. A missing initial file uses defaults. Invalid input or a read failure stops that attempt even if a previous policy remains in memory. Deleting a previously loaded file also blocks opening. Correct the file and retry `rp_election_open`. Set `Enabled` to false to prevent the next cycle. Editing this file during a cycle does not change its deadlines.

Ready players enter `rp_candidate` during nominations. Each account may stand once under a plain public display name of up to 48 UTF-16 units. Names must be unique even when compared without regard to case. At nomination close the host removes absent candidates and freezes the ready electorate. The election cancels if the remaining candidate count falls below `MinimumCandidates` or the eligible account count falls below `MinimumElectorate`. Otherwise the ballot uses the current main voting duration and quorum. Changing the main duration or quorum during nominations can therefore affect the upcoming ballot. Once voting opens, those values are fixed for that ballot.

Close other menus and enter `rp_ballot` in the player console to view the choices. Alternatively, enter `rp_vote` without arguments to receive the current ballot code and numbered choices in private replies. Wait at least 0.25 seconds, then use `rp_vote <code> <number>` with the displayed 32-digit hexadecimal code and a listed choice starting at 1. Look for `Vote recorded.` Only accounts in the opening electorate can vote, once per ballot. Reconnecting grants no extra vote.

A tie, insufficient turnout or a winner without a ready session leaves the office vacant. The temporary term starts at the result and ends at expiry, loss of the holder’s ready session, scene end or shutdown of Characters or Voting. No automatic rerun occurs. The title grants no staff access, lawmaking powers, job, payment or other privileges.

## QA reproduction

1. Try opening from a player and during an advisory ballot. Neither should start nominations. On an idle host, try malformed JSON, then correct the file and retry.
2. With default limits, nominate two ready accounts. With only two eligible accounts the election cancels. Repeat with three and check the frozen ballot, quorum and one vote per account.
3. Use a 60-second term. Verify expiry, holder departure and module shutdown separately. Check that the winner gains no staff capabilities and a new election requires another host command.
