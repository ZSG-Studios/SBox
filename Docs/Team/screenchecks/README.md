# Screen Check shot lists

DRN · Screen Check runs one long editor session from a HEAD snapshot and takes screenshots for every UI role, so roles don't each need an editor turn just to shoot. Screen Check owns this folder and `Docs/Team/evidence/screencheck/`; it writes no game code.

**Each role commits its own `Docs/Team/screenchecks/<role>.md`** (one writer per file: only that role edits it after the first commit). Screen Check reads the list at HEAD when its batch starts; only committed code and lists are shot. Ask the Coordinator for your own editor slot only if you need to iterate on code.

## What goes in a list

```markdown
# <Role> shot list
Commit the code is at: <sha or "HEAD">
UI-Matrix rows: <exact row names in Docs/QA/UI-Matrix.md>

## Setup (once)
- console: rp_dev_session 1, rp_dev_<...> ...
- run_csharp: <short probe, or a path under side-session-notes/ or Tools/>

## Shots
| id | Screen · state | How to reach it (rp_dev_* / run_csharp / open command) | What must be true (pass rule) |
|---|---|---|---|
| 01 | Jobs · loading (forced) | open M, rail "jobs"; run_csharp: ... | spinner centred, no old text |

## Buttons to click (through their handlers)
- ...

## Not seen here (needs real keys, focus or a second player)
- ...
```

Every shot is taken, by default, at `rp_dev_viewport 1920 1080`, `1024 768` and `2560 1080`, interface scale 130%, one non-default theme (Gray or Golden Dawn) and high contrast, as the UI-Matrix rule in CLAUDE.md asks. Say if a shot needs fewer (for example a state already seen at every size).

## What Screen Check reports back

Shots go to `Docs/Team/evidence/screencheck/<role>/` with a README row each: file, layout size and drawn size from `rp_dev_viewport`, look (theme, contrast, scale), state, pass or fail and why. Screen Check then tells the role what looks wrong against CLAUDE.md's UI rules (spacing, centring, selection that resizes, outlines or halos, old text, clipping, the scrolled bottom) and tells QA v2 and Release Audit which UI-Matrix rows are seen. Fixes are re-shot in the next batch. Anything needing real keys, focus or a second player stays "not seen" and goes on the Coordinator's local run list.
