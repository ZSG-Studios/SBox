# Screenshots for the DarkRP Next pages

Taken in the test pass from the final build. One set serves both the release and the DEV page.

**Every picture:** 1920x1080 PNG, set with the editor's own view size (`view 1920 1080`), interface scale 100%, default
theme, English. Neutral display names such as "Alex" and "Sam". No account names, test items ("Test vest", "Dev General
Store"), staff pages, console or editor frame.

| # | File | Screen | Must be visible |
|---|---|---|---|
| 1 | `02-street.png` | A Downtown street in daylight, no menu | Buildings, HUD, one or two people |
| 2 | `03-night-rain.png` | The same area at night in rain | Street lights, wet weather |
| 3 | `04-jobs.png` | M, Jobs | Several job cards, one selected with its details |
| 4 | `05-store.png` | Inside a store at the counter | The clerk and the shop page or prompt |
| 5 | `06-building.png` | M, Property, or the door card | A building with rooms, one rented |
| 6 | `07-atm.png` | ATM screen | Balance and the deposit and withdraw buttons, a small amount |
| 7 | `08-inventory.png` | M, Inventory | Equipment, item grid and hotbars |
| 8 | `09-party.png` | In play with a party of two or more | The party card and the other player in view |
| 9 | `10-build.png` | Q, Props | The category list and prop tiles |
| 10 | `11-city.png` | M, City | An election or the city budget |
| 11 | `12-scoreboard.png` | Scoreboard | Real players from the two-player run |
| 12 | `13-car.png` | A car at the car lot or on the road | Only if the new cars are in |

- Pictures 8 and 11 need the two-player run on a dedicated server.
- After the loading picture, order them on the page: 1, 3, 5, 4, 9.
- The covers are ready in `presentation/`: `thumb-square.png` 512x512, `thumb-wide.png` 1280x720, `thumb-tall.png` 720x1080.
- Keep `presentation/screenshots/01.png`. It is drawn art (1672x941), and the engine shows it behind the loading screen
  before our own code runs. Do not replace or rename it. **Upload it first** on each sbox.game page: a published package shows its first
  screenshot there. Add the game pictures after it, named `02-` onwards.
- Buildkit's pictures, Sign and Surface included, are listed in its own `Docs/Workshop/Publishing.md`.
