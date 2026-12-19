# Settings shot list
Commit the code is at: HEAD
UI-Matrix rows: `Garage · My fleet`, `Garage · Find`, `Garage · Guest drivers`, `Garage · Borrowed passes`

Settings owns the Garage page (`Modules/Vehicles/Client/DrnGaragePage*`). Settings · Controls (the rebinding screen) is Client UI's page and is in `client-ui.md`.

## Setup (once)
- console: `rp_dev_session 1` (the dev garage answers with a throwaway fleet of three cars)
- open M, rail "garage"

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| G01 | Garage · loading (forced) | console: `rp_dev_page_state garage loading` | The page shell (title "Garage", tabs) with the loading state centred; no rows, no old text. It stays loading (no timeout). |
| G02 | Garage · error (forced) | console: `rp_dev_page_state garage error` | Error state: cloud_off icon, "Your garage couldn't load", and a Retry button. |
| G03 | Garage · Retry works | console: `rp_dev_page_state garage off`, then click Retry if the error is still shown | The fleet of three dev cars appears; the first can be selected. |
| G04 | Garage · populated, one selected | click the first car | Detail card on the right with Take out, Locate, Pin. The selected row keeps its size (accent border and check mark only). |
| G05 | Garage · pinned first | click Pin on the second car | The pinned car moves to the top with a push_pin icon; the button reads Unpin. Survives closing and reopening M. |
| G06 | Garage · gone vehicle | select car 3, then console: `rp_dev_garage_remove 3`, then click the Fleet tab (it lists again) | The detail area reads "That vehicle is no longer in your garage."; no stale card. |
| G07 | Garage · scrolled to the bottom | Fleet tab at 1024×768 | The last row and the detail actions are reachable; nothing clipped under the rail. |
| G08 | Garage · Guests and Borrowed tabs | click each tab | "No passes given" and "Nothing borrowed" empty states, centred. |
| R01 | Ambulance in the world (R-04) | console: `rp_dev_garage_remove reset`, `rp_dev_garage_prefab prefabs/drn/vehicles/ambulance.prefab`; Garage, select a car, Take out | A white ambulance stands on clear ground in front of the player on all four wheels (no sinking, no floating, no wheel off the body), lightbar on the roof. |
| R02 | Service van in the world (R-04) | console: `rp_dev_garage_prefab prefabs/drn/vehicles/service_van.prefab`; Garage, select another car, Take out | The van stands on all four wheels the same way. |
| R03 | Ambulance from behind the wheel (R-04) | run_csharp: seat the local player in the ambulance's driver seat (`BaseChair` under `driver_seat`) | The third-person camera sits behind and above the ambulance; the player model sits in the cab. |

After the forced shots run `rp_dev_page_state clear`. Then `rp_dev_garage_remove reset` and `rp_dev_garage_prefab vehicles/buggy/buggy.prefab`.

## Buttons to click (through their handlers)
- Retry (G03), Take out and Park on the first dev car, Locate, Pin and Unpin, the search box on Find.

## Not seen here (needs real keys, focus or a second player)
- Lending a guest pass to another player and the Borrowed list filling: needs a second player.
- Driving the ambulance or van (throttle, steering): needs real keys. Party members driving a party member's car, the owned-car guard ejecting a stranger, and the EMS and service-van driver checks: need a second player on a dedicated host.
- The drop-held-weapon key and other rebinds acting in play: need real keys.
