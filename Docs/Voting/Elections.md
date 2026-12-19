# Mayor elections

Run `rp_election_open` from the dedicated host to read the [election policy](../Configuration/ElectionPolicy.md) and start nominations. Characters and Voting must be enabled. Only one nomination or ballot can occupy the voting slot. An existing term blocks a new election but permits advisory polls.

The winner is the city **Mayor** (`Rp.CityOffice`). With no Mayor in office, nominations also open by themselves after `AutoElectionDelaySeconds` (default 180 s) once at least `MinimumElectorate` players are online, unless `AutoElection` is false in `darkrp/government.json` (see [Laws](../Laws.md#city-government)). With no Mayor the default city budget applies. The Mayor sets the budget (Business), appoints department heads, and has the powers listed in [Laws](../Laws.md#city-government).

Enter `rp_candidate` to stand under your current display name. The server accepts one entry per ready account and requires a unique plain name of at most 48 UTF-16 units. At nomination close the host removes absent accounts and freezes the ready electorate. At least two candidates and the configured minimum electorate are required.

Use `rp_ballot` or `rp_vote` as for a poll. The host uses Voting duration and rounded-up turnout quorum at ballot opening. A tie, missed quorum or absent winner leaves the office vacant. The winning account serves until its term expires, it loses its ready session or the scene ends. The office carries no staff or lawmaking rights. No automatic rerun occurs.

QA should test host rejection, simultaneous advisory and election opens, duplicate nominees, the exact nomination deadline, late join, stale ballot codes, disconnect at close, term expiry, module disable and restart. Verify ballot privacy and name rendering with real clients.
