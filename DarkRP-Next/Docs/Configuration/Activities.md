# Activities: emotes, AFK, timed events, prize draws and job challenges

File: `darkrp/activities.json` in the server's data folder. Owner: Activities role. Code: [Modules/Activities](../../Code/Roleplay/Modules/Activities).

Every field is optional. With no file the defaults below apply. A section you leave out keeps its defaults, and a section without `List` keeps its default list. Unknown fields, repeated fields, wrong types and out-of-range values are refused: on startup the defaults stay, and `rp_activities_reload` keeps the rules already in force. Players only see features that are on.

Reload while running: `rp_activities_reload` (admin). See what is happening: `rp_activities_status` (admin).

## Top level

| Field | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Master switch. `false` turns off emotes, AFK handling, events, draws and challenges, and hides them. |
| `PaySource` | `"server"` | Who pays rewards. `"server"`: new money, like salary. `"city"`: the city treasury, within the city's daily rewards cap (the Mayor's `city.rewards` budget line, else Business's `RewardsDailyCap`; see [Business.md](Business.md)). A reward past today's cap stays queued and is paid after 00:00 UTC (the player is told once); a reward the treasury can't cover is refused, logged, and the player is told. |
| `Emotes`, `Afk`, `Challenges`, `Events`, `Draws` | see below | One section per feature, each with its own `Enabled`. |

Rewards go to the player's **bank** as one journaled business-ledger entry each (kind Reward), with a fixed receipt per reward, so a retry or restart never pays twice. A reward for a player who is offline waits until they are back.

## Emotes

| Field | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | `true` | | Off: no wheel, no emotes. |
| `CooldownSeconds` | `1.5` | 0–600 | Time between two emotes. |
| `CancelDistance` | `24` | 4–512 | A pose ends once the player moves this many units from where it started. |
| `FaceSeconds` | `8` | 1–120 | How long an expression lasts. |
| `Allowed` | all | emote ids | Only these emotes. Ids: `sit`, `sit2`, `sit3`, `sit4`, `crouch`, `guard`, `smile`, `frown`, `surprise`, `sad`, `angry`, `eyes_closed`. |

Players hold the **Emotes** key (Settings · Controls) and point with the mouse, then let go. Letting go in the middle stands up. `rp_emotes` opens the wheel (click to pick, right click to close); `rp_emotes sit` performs one directly; `rp_emotes stop` stands up. Poses use Sandbox's own citizen animations and end when the player walks, jumps, dies, sits in a seat or drives.

## Afk (inactivity)

| Field | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | `true` | | Off: no warnings, nobody is marked away or kicked. |
| `WarnSeconds` | `600` | 30–86400 | Seconds without moving or looking around before the player is warned. |
| `ActionSeconds` | `900` | at least `WarnSeconds` + 15 | Seconds before `Action` happens. |
| `Action` | `"away"` | `away`, `kick`, `none` | `away`: marked away on the scoreboard; away players earn no challenge or event progress and can't enter draws. `kick`: disconnected. `none`: warning only. |
| `ExemptAdmins` | `true` | | Admins are marked away instead of kicked. |
| `KickMinPlayers` | `0` | 0–1000 | Kick only while at least this many players are online; otherwise mark away. 0 = always. |
| `MovementTolerance` | `8` | 0–256 | Movement (units) that doesn't count as activity. |
| `ReturnToCitizen` | `true` | | When the player is marked away (the `away` action, or an admin or a small server that `kick` doesn't apply to), they are returned to Citizen so their job seat is free. The warning stage never changes the job. `false`: away players keep their job. |
| `KeepJobs` | none | job ids, no `"*"` | Jobs never released for being away, for example `["drn.mayor"]`. |

Moving or looking around is activity, and so is using an emote or entering a draw. Away players come back the moment they move, but a job they lost stays lost: they pick one again on the Jobs page, and the player is told so.

The job change itself is Server's (`GameManager.ReturnToCitizen`): it clears a custom job or commits Citizen, runs the normal job-switch path (salary, job loadout) and leaves business duty as it is. It keeps the job only when the player's profile isn't ready or the change can't be saved; that is logged. It has no exemptions of its own, so list any job that must survive being away (an elected office, police on a long shift) in `KeepJobs`. A kicked player leaves the server, and the job is freed as on any disconnect.

## Challenges (per job, daily or weekly)

`Challenges.Enabled` (default `true`) and `Challenges.List` (at most 64). Each challenge:

| Field | Meaning |
|---|---|
| `Id` | Lower-case id, unique (`a-z`, `0-9`, `.`, `_`, `-`, up to 32). |
| `Title` | 1–60 characters, shown to players. |
| `Jobs` | Job ids that see it. Left out or `[]`: every job except Citizen. `["*"]`: everyone. |
| `Period` | `"daily"` (resets 00:00 UTC) or `"weekly"` (resets Monday 00:00 UTC). |
| `Metric` | What counts (below). |
| `Goal` | 1–100000. |
| `Reward` | 0–1000000, paid once per period. |

Default list: `shift.daily` (work 30 minutes in any job, $250), `shift.weekly` (5 hours, $1,500), `courier.daily` (5 courier deliveries, $300).

### Metrics

| Metric | Counted by |
|---|---|
| `job_minutes` | Activities: each minute alive, not away and not idle long enough to be warned, in the player's current job. |
| `delivery` | Courier deliveries (observed on the host). |
| `sale`, `service`, `fare`, `repair`, `treatment`, `revive`, `arrest`, or any other lower-case id | The module that owns the action, through `DrnActivitiesHost.Record` (see Docs/Architecture.md, "Activities"). A metric nobody reports never progresses. |

Progress is saved in `drn_activities/state.json` (with unpaid rewards and event registrations) and survives restarts and reconnects. Old periods are dropped once paid. Servers that saved to `darkrp/activities-state.json` before have it read once when `drn_activities/state.json` doesn't exist yet; the old file is never changed or deleted, so you can remove it yourself once the new one exists.

## Events (timed)

`Events.Enabled` (default `true`) and `Events.List` (at most 32). An event starts every `EveryMinutes`, counted from 1970-01-01 00:00 UTC plus `OffsetMinutes`, so a period that divides 1440 lines up with the clock every day (120 with offset 60 = 01:00, 03:00, …).

| Field | Default | Meaning |
|---|---|---|
| `Id`, `Title` | | As for challenges. |
| `Description` | `""` | Up to 160 characters. |
| `EveryMinutes` | `120` | 10–10080. |
| `OffsetMinutes` | `0` | 0 to `EveryMinutes` − 1. |
| `DurationMinutes` | `20` | 1 to less than `EveryMinutes`. |
| `Jobs` | every job except Citizen | As for challenges. |
| `Metric`, `Goal` | | What players do during the event. May be left out only for an event that takes registrations: it is then attendance only. |
| `Reward` | `0` | Paid to everyone who reaches the goal during the event. |
| `TopPrizes` | none | Up to 5 amounts for the most progress when it ends (first, second, …); ties go to whoever got there first. |
| `ChallengeBonusPercent` | `100` | 100–500. Challenge progress counts this much while the event runs (200 = double). |
| `RegistrationMinutes` | `0` | 0 to `EveryMinutes` − `DurationMinutes`. 0: no registration, everyone in `Jobs` takes part. Above 0: registration opens this many minutes before the start and stays open until the event ends; a player may cancel until it starts. Only registered players earn the event's progress, rewards, places and challenge bonus. |
| `MaxRegistrations` | `0` | 0 (no limit; the host caps at 2000) to 2000. |
| `AttendancePercent` | `50` | 1–100. A registered player attended when online and not marked away for this share of the event. With registration, only players who attended can win `TopPrizes`. |
| `AttendanceReward` | `0` | 0–1000000, paid when the event ends to every registered player who attended. Needs `RegistrationMinutes` above 0. |

Players register and cancel on the Activities card (Home page) or with `rp_event_register` and `rp_event_cancel`. Registrations and attendance are saved, so a restart during an event keeps them.

Defaults:
- `rush.hour`, every 2 hours from 01:00 UTC for 20 minutes: work 10 minutes for $150, challenges count double. No registration.
- `city.meetup`, every 4 hours from 02:00 UTC for 30 minutes (between rush hours, so the two never overlap), for everyone: register up to 30 minutes before, be in the city for 15 of the 30 minutes, $100 for attending.

Event starts, registration openings, endings and draw results are posted as city event messages (the Events tab of Messages, when Communication's event messages are on); otherwise they show as a toast.

## Draws (prize draws)

`Draws.Enabled` (default `true`) and `Draws.List` (at most 16). A draw opens every `EveryMinutes` (same clock as events) and stays open `OpenMinutes`; winners are drawn when it closes. Entry is free, one per player per draw, from the Activities card or `rp_draw_enter`.

| Field | Default | Meaning |
|---|---|---|
| `Id`, `Title` | | As for challenges. |
| `EveryMinutes` | `60` | 10–10080. |
| `OffsetMinutes` | `0` | 0 to `EveryMinutes` − 1. |
| `OpenMinutes` | `10` | 1 to less than `EveryMinutes`. |
| `Prize` | `500` | 1–1000000, paid to each winner. |
| `Winners` | `1` | 1–10. |
| `MinEntrants` | `2` | At least `Winners`. Fewer entries: nobody wins. |
| `MinPlayMinutes` | `10` | 0–1440 active (not away) minutes this visit before a player may enter. |
| `Jobs` | everyone | Left out or `[]`: everyone. |

Default: `city.lottery`, every hour at :30, open 10 minutes, $500, at least 2 entries.

## Example

```json
{
  "PaySource": "city",
  "Afk": { "WarnSeconds": 300, "ActionSeconds": 600, "Action": "kick", "KickMinPlayers": 40 },
  "Emotes": { "Allowed": ["sit", "sit2", "crouch", "smile", "sad"] },
  "Challenges": {
    "List": [
      { "Id": "medic.daily", "Title": "Treat 5 patients", "Jobs": ["medical.doctor"], "Period": "daily", "Metric": "treatment", "Goal": 5, "Reward": 400 }
    ]
  },
  "Events": { "Enabled": false },
  "Draws": { "List": [ { "Id": "weekend", "Title": "Weekend draw", "EveryMinutes": 1440, "OffsetMinutes": 1200, "OpenMinutes": 60, "Prize": 2500, "Winners": 2, "MinEntrants": 5 } ] }
}
```
