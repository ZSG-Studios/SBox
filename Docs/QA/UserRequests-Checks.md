# Checks for the user's requests (23 December)

One short check per row of [User-Requests.md](../Team/User-Requests.md), each run once. Run only after MAIN says the batch is in the tree: none of this has been run or seen yet. Written from the held patches' own wording, so correct a label here if the screen differs. A row passes only when the proof is seen (screenshot or heard) and judged.

Needs: **1** = one player, **2** = two players, **S** = staff, **DT** = Downtown map.

| # | Request | Do | Proof | Needs |
| --- | --- | --- | --- | --- |
| 1 | Payments page | M → Payments. Send a payment; try too much money and no recipient. | Clean page; the money moves once; each refusal reads in plain English. | 2 |
| 2 | Party pages | M → Party. Create, invite B; B presses P or opens Party and joins. B takes damage, changes job, walks away. | The invite notice appears; each member shows job, health and distance, and all three update. Kick, leader transfer and leave work. | 2 |
| 3 | One notification system | Cause several at once: pay B, get paid, a building refusal, a party invite, a city announcement. Settings · Notifications → Important only, repeat. | Every message is a card in one stack; repeats merge; only the newest few show; no old toast or second notice anywhere. Important only drops chatter and keeps payments. | 2 |
| 4 | Props menu flat | Q → Props. | One flat list, no building-props sub tabs. | 1 |
| 5 | Props list contents | Q → Props. Scroll everything, open the Steel group, spawn the largest-looking items. | No vehicle parts in Steel; nothing larger than 512 units; furniture and decor are listed and spawn with their models (no error boxes). | 1 |
| 6 | Buildings, rooms, rent | DT. Buy a building on the Property page from any of its doors. Create room, set rent, Offer to B; B accepts. Give and remove rights; lock and unlock with Keys. Wait one rent interval, once with B unable to pay. | Every door belongs to a building; B can use only the room's doors; rent moves from B's bank to the owner; unpaid shows Rent overdue, then B is evicted. Survives a server restart. | 2, DT |
| 7 | Remover a normal tool | Q → Tools. | Remover sits in the list with the other tools, no button of its own. It removes your own prop and is refused on B's and on city property. | 2 |
| 8 | Our theme in Sandbox UI | Settings → Appearance: change colour theme. Open Q, C and a Sandbox popup. | They follow the chosen colours; no Sandbox light/dark switch; all text readable. | 1 |
| 9 | Manhole covers | DT. Stand at each manhole; open and close one. | Covers look like Downtown, sit level with the road when closed, no gap or flicker. | 1, DT |
| 10 | Official doors | DT. Walk the doors: open, close, lock. | Every formerly custom door is a stock s&box door, fits its frame, none black, missing or doubled. | 1, DT |
| 11 | Skills installed | Nothing to click. | Marked done. | — |
| 12 | Spectate | S → Staff admin → pick B → Spectate. B talks far from S and walks; stop spectating. | Third-person view behind B; S hears B's voice and what B hears; after stopping, S hears from their own place again and B notices nothing. | 2, S, voice |
| 13 | Bank activity tab | Use an ATM. Look at Account, then Activity. | Recent activity appears only on the Activity tab. | 1 |
| 14 | Admin logging | Do a sanction, a payment, a spawn, a join and leave. Staff admin → Logs: search by name, filter a category and a time, page Older and Newer. | Each action is listed with who, what and when; filters and search narrow correctly; an empty result says so. A non-staff player cannot open it. | 2, S |
| 15 | UI fills the screen | Open every M page at 1920×1080 and 2560×1080. | The menu reaches the screen edges with no empty side bands; nothing is cut off or stretched out of shape. | 1 |

## Also, for "no warnings or errors, tested and validated"
- Full compile with no errors and none of our warnings.
- `Tools/Test-All.ps1` with no failing suite.
- Every shot above looked at, then the client tester opened for the user.
