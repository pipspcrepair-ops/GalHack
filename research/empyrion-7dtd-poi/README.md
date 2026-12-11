# Empyrion and 7 Days to Die place inspector

Reads **Empyrion – Galactic Survival** blueprints (`.epb`) and **7 Days to Die** prefabs straight from the installed
games, read-only, and shows their floor plans, block shapes and figures, for comparing with the Cataclysm ones in
`../cdda-poi/`. It needs Python 3 with numpy and Pillow.

**Reference only.** Both games are commercial: nothing from them is in git, and nothing may be copied into GalHack.
Take rules and numbers, never layouts. `data/` holds only our own counts, measured from the games.

## The viewer

Double-click `view.cmd`, or run `python research/empyrion-7dtd-poi/inspector.py` and open http://127.0.0.1:8770/.
It reads the games from `Z:\Steam\steamapps\common\`; set `EMPYRION_DIR` or `SDTD_DIR` to read another install
(the game's own folder), and `PORT` for another port. It listens on this machine only.

## Files

| File | What it does |
| --- | --- |
| `inspector.py`, `page.html`, `view.cmd` | the viewer: both games' lists, plans and block shapes |
| `epb.py` | Empyrion `.epb` reader; `shapes.py`, its block shapes and rotations |
| `sd7.py` | 7 Days to Die prefab reader |
| `stats.py` | writes `data/09-empyrion-stats.csv` |
| `run.py`, `interior.py` | Empyrion deck plans and interior counts |
| `interior2.py`, `render_decks.py` | the 1 m grid figures (`../../grid-figures.md` section 6) and deck-slice plans |
| `c7.py`, `c7b.py` | 7 Days to Die ceiling heights and stairs, for the 1 block = 1 m check |
| `data/` | `09-empyrion-stats.csv` and `10-7dtd-prefab-stats.csv` |
| `09-empyrion-ship-plans.md`, `10-7dtd-prefabs.md` | what the readers found |

Plans and figures go to `.tools-local/empyrion/`, which git ignores; don't commit them. The older plan images stay
local in `floorplan-refs/images/09-empyrion/`.
