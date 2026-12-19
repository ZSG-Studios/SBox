# Which downtown building is which (thieves.rpdowntown3t)

Scouted by eye in the editor on 2026-12-19 (R1, snapshot 2b428f6): one shot of each of the 25 street entrances, inside shots of the likely ones, and traces for room size, floor and walls. Contact sheets are in `Docs/Team/evidence/downtown/scout-sheet-*.png`. Coordinates are world units; z is the floor. Yaw is degrees (0 = +X, 90 = +Y). "Seen" means the place was looked at in a shot; "traced" means its floor and walls were measured but not seen up close.

## Buildings

| Use | Entrance (door id, floor midpoint) | Why | Inside |
|---|---|---|---|
| **Bank** | pair450 (168, -1264, 0), opens to -Y | Marble banking hall with two brass teller windows in the back wall (seen) | Hall about 950 × 810; floor 0; back wall about y -2112; teller windows near x 378 and x 3 |
| **Gun shop** | door086 (-3520, 2564, 0), opens to +Y | "AMMONATION" sign, barred street windows (seen) | Small lobby x -3832..-3464, y 2604..2816; barred counter window in the back wall (seen) |
| **Hardware store** | pair008 (-2032, 436, 0), opens to -Y | "PARKER Building Materials, Inc" sign over a blue double door (seen) | Warehouse about 690 × 960; the map's own long counter by the +X wall (seen) |
| **Corner shop (general)** | pair015 (-984, 444, 0), opens to -Y | Small shop room with the map's own L counter (seen) | Room about 430 × 220; counter top around y 294 |
| **City Hall** | pair016 (684, -2360, 0), opens to +X | Marble lobby with columns behind a covered portico (seen) | Lobby runs +Y about 800 from the door; corridor beyond x 1100 |
| **Clinic (hospital)** | pair001 (-5944, 1340, 0), opens to -Y | Tiled corridor with orange walls and a lit double entrance (seen). The map names no hospital; this is the most believable | Corridor x -6064..-5872, floor 8, about 820 deep |
| **Jobs office** | pair029 (472, 1908, 0), opens to -Y | Office lobby with a glass partition, under an arched yellow facade (seen) | Room x 256..568, about 300 deep |
| **Police / courthouse** | pair028 (-864, -1220, 0) and pair027, open to -Y | "Downtown Courthouse" sign; the nine barred cells (seen earlier) | Lobby not yet looked at |
| Not used yet | door018 and singlesite2, "Bubble" signs (1124, 1408) | The inside is bare and under construction (seen) | — |

Not found: the theatre, the "Wackdonalds" restaurant and the police-department sign (the map ships their sign models but they are off the scouted street entrances), and any car lot.

## Site values

Each owner gets these in their own format. "Check" marks a value that still needs an editor look before it ships as a built-in default.

- **NPC posts (Places & NPCs):**
  - teller `downtown.bank` (378, -2150, 0) yaw 90, behind the left teller window. Check: the space behind the window was not traced.
  - jobs `downtown.jobcenter` (420, 1700, 0) yaw 90.
  - City Hall desk `downtown.cityhall_desk` (800, -2250, 0) yaw 180. Check.
  - doctor `downtown.doctor` (-5968, 1100, 8) yaw 90.
  - greeter: keep (-1620, 1180, 32). Garage: keep (-1450, 900, 0).
  - police desk: needs a look inside the courthouse lobby.
- **Store sites (Stores):**
  - gun_1 counter (-3600, 2790, 0) yaw -90.
  - hardware_1 counter (-1860, 120, 0) yaw 180. The map already has a counter here; Stores decides whether its counter model is shown.
  - general_1 counter (-984, 250, 0) yaw 90. The map already has a counter here too.
  - Not placed: general_2, gun_2, armour_1, car_1 and the lot.
- **ATMs (Banking with Settings):**
  - Parker Hardware (-1832, 461, 0) yaw 90.
  - Ammonation (-3320, 2557, 0) yaw -90.
  - Corner Shop (-784, 461, -1) yaw 90.
  - Jobs Office (672, 1885, 0) yaw 90. Check: the wall reading was deep.
  - Spawn Corner (-2462, 1322, 0) yaw -90.
  - The sixth is the bank teller's hidden ATM, 32 in front of the teller.
  - Each one: wall 12–16 behind, flat floor, 48 clear in front, at least 150 from a door (Spawn Corner 80).
- **Medical:**
  - Doctors: thieves.rpdowntown3t (-5968, 1100, 8) yaw 90.
  - Station: Position (-5944, 1560, 0), Radius 300.
  - Bay: check. The street east and west of the entrance was traced clear (3000 west), but the kerb line was not seen.
- **Custody (Government):** done; see DowntownCustody.cs.
- **City doors (Government lockdown):** the courthouse entrances, plus City Hall's pair016.
- **Mailboxes and boards (Communication):** anchors are City Hall, the bank, the jobs office and the spawn corner. Exact spots wait for the next Downtown editor slot (R9).
