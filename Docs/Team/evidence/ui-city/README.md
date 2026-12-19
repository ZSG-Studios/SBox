# UI City evidence (Steam sbox-dev 26.12.17, `minimal`, `rp_dev_session 1`, 2026-12-18)

Opened through the real M menu (CityHelp → CityHelpPageHost) and driven only through sbox-cli.
The menu was kept open by setting the engine's in-process focus flag; no real key or mouse input was used.

**Size:** the UI was laid out at the editor play view, 1537×829. The PNGs are that frame scaled to 1280×720 by `camera_screenshot`, so they are not 1280×720 or 1920×1080 layout checks. See `editor-view-size.md` in the shared notes.

**Test rig:** `minimal` has no property doors, and door status is only published on a dedicated server.
Property shots therefore use 8 runtime-only doors created in the play scene with `PublishStatus`. They
include doors you own (Corner Shop, one in front of the camera), doors for sale, other owners' doors
(one with an offline owner) and City Hall. They vanished when play stopped.

| Shot | Shows |
|---|---|
| 01-property-yours-facing | Yours tab, door-in-front card (Yours, Locked, Unlock) |
| 02-property-for-sale | For sale tab, sorted by price |
| 04-property-all-bottom | All tab; everything fits, nothing below the last card |
| 05-property-unlock-refused | Unlock pressed: the editor host refuses, and after 3 s the one-line note shows |
| 06-city-top | Laws (error state: the dev session doesn't answer law requests), Elections and polls |
| 07-city-bottom | Scrolled to the end: Notices is the last card, nothing below it |
| 08-city-request-sent | "Show" pressed: one sent line inside the card |

Found and fixed during the check: `drn-grid cols-2` wrapped the two City cards (reported to Theme); City is now
one column. The laws error line no longer explains the UI.
Not verified: law list with real IDs, real lock/unlock on a dedicated server, Vote opening the ballot panel.

## Second pass (Steam sbox-dev, 2026-12-18 06:25–06:35, after c9b6e66, d3ee345 and ce7cc03)

The pages were opened with CityHelp's `Navigate` through reflection. The rail highlights the open page (Client UI 949a4a8).

| Shot | Shows |
|---|---|
| 09-city-summary-laws | Server data from the dev session: representative, term countdown, 3 laws with their text, the open poll with Vote (the page's only primary), Elections and Notices side by side, one button style |
| 11-property-buy-button | For-sale door in front of you: Lock, plus Buy · price as the primary |
| 12-property-buy-offer | Buy pressed: one offer line with Cancel and Buy. The dev session quotes its test apartment at $1,000 |
| 13-property-bought | Confirmed: "You bought Dev test apartment." The test door still reads For sale because the dev purchase doesn't touch it |
| 14-property-sell-offer | Your own door: Sell pressed, "You get $500 back." |
| 15-property-sold | Confirmed: "Sold Dev test apartment. $500 refunded." |

Also seen: Sell before owning the dev apartment shows "You don't own this property." (the NotOwner reason).
Both pages fit without scrolling at 1537×829, so the bottom of each page is in the same shot.
Not verified: a real dedicated-server purchase changing the synced door status, Vote opening the ballot, and
a law list long enough to page.

## Round two (Steam sbox-dev, 2026-12-18 10:20–11:50, snapshots e6079cb and then fe1ed6e)

The editor was started with `Tools/EditorSnapshot.ps1 -Launch`, minimised and never focused. No focus hold was used:
the M menu stays open while unfocused in the dev session (Client UI c7cb075). Pages were opened with `CityHelp.ShowPage`
and `DrnCityPage.OpenNotices`. Buttons were pressed with synthetic clicks through sbox-cli `run_csharp`. Shots 20–39
use the editor play view (1567×845, PNG scaled to 1280×720). Shots 40–61 use Theme's `rp_dev_viewport W H` and are
cropped to that frame. Property uses the runtime-only test doors (see above). The local notices in 28–32 and 41–61
are six in-memory test notices, because this project mounts no notice packs.

Found in this pass and fixed (c015ded, f663a78, fe1ed6e). Shots 20–22, 29, 33, 35 and 61 are after the fixes;
40–60 are before fe1ed6e.
- City countdowns didn't count down. They now run from the last reply, and the page refreshes once when one ends (20 → 21).
- Vote closed the menu without opening the ballot (the ballot only opens over an idle screen). It now waits 0.15 s (22).
- The representative's name was cut to "Test…" in the stat card. It is now the first row of Elections (20).
- A long notice hid its heading, and at 4:3 the prompt overlapped it. The heading and prompt are now fixed and only the message scrolls (29, 61).
- Property's loading state used the error text. It now says "Checking who owns each door…" (33).
- Property opened on For sale when door status arrived late. It now switches to Yours once status arrives, unless you chose a tab (35).
- An old deal note outlived a lock press or a change of door. The newest action's note now wins.

| Shot | Shows |
|---|---|
| 20, 21 | Overview: two stats, representative row, poll with Vote, election, laws; the countdown 6 s later |
| 22 | Vote → CivicBallotPanel (dev ballot, 3 choices) |
| 23 | After voting: "1 new reply". The replies read "Vote recorded.", then on a second vote "You have already voted." |
| 24, 25, 26 | `rp_dev_laws` 14 (law 4, 212 chars, wraps to two lines), 40 scrolled to the bottom (card ends, nothing below), 0 (empty state) |
| 27–32 | Notices: no local notices with Retry; list; long notice picked (row and slot keep their size); search; no match; volunteer confirm in the same row (41 px, unchanged) with the page bottom |
| 33–39 | Property: loading, error with Retry (Retry → loading → error), status arrives → Yours, All tab bottom, Sell refused (NotOwner, one note line), Buy offer in the button row (card stays 96 px), bought |
| 40–51 | 1280×720, 1920×1080, 1024×768 (4:3), 2560×1080 (21:9): City, Notices, Property |
| 52–60 | 1920×1080 at interface scale 130%, Gray palette, and Golden Dawn with high contrast |
| 61 | 1024×768 Notices after the fix |

Buttons clicked once each:
- City Overview: Vote, the ballot's Close, Show is from the first pass. Stand is not shown, because the dev session is in Term.
- Notices tab: Read ×3, Ask, Check, Join, Waiting list, Leave, My result, Withdraw, Volunteer → Cancel, Volunteer → Volunteer, Retry. Each shows "Sent. The answer arrives in your messages (P)."
- Property: Yours, For sale and All tabs, Unlock, Sell, Buy, Cancel and confirm Buy, Retry.

Not seen:
- Real keys (typing into search was set through the TextEntry; M, Esc and the mouse wheel used real input only through reflection).
- Lock or unlock actually changing on a real door, and dedicated-server door status after a purchase.
- A notice pack from disk, and answers to the event requests (the dev session has no event).
- Stand.
- 1280×720 and 1920×1080 give the same layout (the menu is 1080 units high).

Seen and reported to Theme: in high contrast, at 130% and at 4:3, the Notices `drn-grid cols-2` stacks the detail
below the list (52/53, 59, 47). Stacked is allowed by the Pages rules.

## Notices re-shoot (2026-12-18, snapshot at 8e309f2, rp_dev_viewport, cropped)

This replaces 44, 59, 53 and 47/61 for City · Notices. The list and the chosen notice now sit side by side at every size, scale and contrast. Measured at 1920×1080: the list is 311 units wide and the slot 338. The message box is five lines at line height 1.4, so it always ends between lines.

| Shot | Shows |
|---|---|
| 62 | 1920×1080, default look (replaces 44) |
| 63 | 1920×1080, Golden Dawn with high contrast (replaces 59) |
| 64 | 1920×1080 at 130% interface scale (replaces 53) |
| 65 | 1024×768 (replaces 47 and 61) |

Still open:
- A notice longer than five lines can't be scrolled to read the rest: the wheel leaves the text where it is.
- At 1024×768 the selected row's title "Night market moves to the harbour" wraps to two lines inside the row.

## Notices 4:3 and scrolling (2026-12-18, snapshot at 8a1fc78 with b5a292a and 70878d8)

| Shot | Shows |
|---|---|
| 66 | 1024×768 (replaces 65): the list takes 3/5 of the row (374 wide, detail 275), so the selected title stays on one line inside its row |
| 67 | The same notice after three wheel ticks: the message scrolls to its end (text 383 tall in an 87 box, offset 296) |

At this width the detail heading wraps to two lines, and the five-line message box still fits the 200-unit slot. Still not seen: a notice pack from disk, and answers to event requests.

## Notice scrolling (2026-12-18, HEAD with cc9412b)

| Shot | Shows |
|---|---|
| 68 | Editor view (1567×845, no preview): the long test notice scrolled to its last line, "…stalls open at dusk and close at midnight." (replaces 67) |
| 69 | Same at `rp_dev_viewport 1920 1080`: scrolled to the last line |
| 70 | `rp_dev_viewport 1024 768`: the scroll range is the same (text 249×273, max 163), but the text is drawn wrapping narrower than its laid-out width, even the heading, so the last lines stay hidden. This is a preview artifact: the layout numbers are identical to 68 and 69. Not seen on a real 4:3 window |

The label measures the same before and after a re-pick (fresh label, same 249×273), so a label measured once at a wider width isn't the cause.

## Round 3 (2026-12-18, HEAD with 0a1bc0c; `rp_dev_viewport 1024 768` set before the menu opened)

| Shot | Shows |
|---|---|
| 71 | Fresh open at 4:3: the message box sits 16 px below the prompt (prompt 360–373, box 389–491) |
| 72 | The same, scrolled to the end (171): the text still stops at "…car park while the square is". The heading's box is one line tall (334–352, 249 wide), but it's drawn on two lines |

So the 4:3 preview cut-off reproduces on a fresh open, not only after a live size switch. Sent to Theme. 16:9 (68, 69) reaches the last line.
