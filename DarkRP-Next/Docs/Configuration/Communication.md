# Communication settings

File: `darkrp/communication.json` in the server's data folder. Optional: without it the defaults below apply.
Reload with `rp_comms_reload` (admin). An invalid file is refused with a reason in the console and the current rules
stay. Unknown or repeated fields are refused, so a typo never silently does nothing. Design: [../Communication.md](../Communication.md).

| Field | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | `true` | | Turns all of Communication off. The module switch `Communication` in the main settings also does. |
| `Messages` / `Letters` / `Channels` / `Boards` / `Events` | `true` | | Turn one part off. |
| `RequestIntervalMs` | 250 | 0–10000 | Shortest gap between two requests from one player. |
| `SendIntervalMs` | 1500 | 0–60000 | Shortest gap between two sends (message, channel line, letter, notice). |
| `SendsPerMinute` | 20 | 1–600 | Most sends per player per minute. |
| `MaxBody` / `MaxSubject` | 500 / 60 | 20–2000 / 10–120 | Text limits. |
| `MaxMail` | 200 | 10–2000 | Saved entries per player; oldest read go first. |
| `KeepDays` | 30 | 0–3650 | Entries older than this are deleted (0 keeps them). |
| `MaxBlocked` | 100 | 1–1000 | Block list and mute list size. |
| `LetterMinutes` | 2 | 0–1440 | How long a posted letter takes to reach the mailbox. |
| `LettersInTransit` | 5 | 1–100 | Posted letters one player may have on their way. |
| `UseRange` | 160 | 50–1000 | Units from a mailbox or board, or between players for a handed letter. |
| `BoardPosts` | 24 | 1–200 | Notices per board. |
| `BoardPostsPerPlayer` | 2 | 1–50 | Notices one player may have on one board. |
| `BoardHours` | 48 | 1–2160 | How long a notice stays up. |
| `SpeechPulseSeconds` | 4 | 0–30 | How long the "just spoke" indicator shows (0 off). |
| `VoiceRange` | 1000 | 0, or 200–20000 | Proximity voice: world units a player's voice carries; it fades out to nothing at that distance and isn't sent past it. 0 keeps Sandbox's map-wide voice. |
| `ChannelHistory` | 40 | 0–200 | Recent lines per channel kept in memory for players who join later. |
| `Sites` | `[]` | 64 objects per entry | Mailboxes and bulletin boards to place, per map. |

`Sites` entries: `Map` (the map ident, or `*` for every map), `Mailboxes` and `Boards`, each a list of objects with
`Position` `[x, y, z]`, `Yaw`, optional `Label` and `Model`. Boards also need a unique `Id` (a–z, 0–9, `-`, `_`, up to
32): notices are saved under it, so keep it when you move a board.
Without `Model` a mailbox is the street collection box. `"Model": "models/drn/comms/mailbox_personal.vmdl"` gives the small
personal mailbox on a post, for a house or a shop.

```json
{
  "LetterMinutes": 3,
  "Sites": [
    {
      "Map": "thieves.rpdowntown3t",
      "Mailboxes": [ { "Position": [ 120, -340, 8 ], "Yaw": 90, "Label": "Harbour Street mailbox" } ],
      "Boards": [ { "Id": "city-hall", "Position": [ 900, 200, 8 ], "Yaw": 180, "Label": "City Hall board" } ]
    }
  ]
}
```

On the downtown map (`thieves.rpdowntown3t`) four mailboxes (bank, jobs office, City Hall, spawn) and three boards (ids
`cityhall`, `jobs`, `spawn`) are placed by default. A `Sites` entry naming that map replaces them; a `*` entry adds to
them.

A map or an NPC desk may also carry the `DrnMailbox` or `DrnBulletinBoard` component directly; a board needs its
`BoardId` set. Saved data: `drn_comms/accounts/<SteamID64>.json` and `drn_comms/boards/<id>.json` (back these up with
the rest of the data folder).
