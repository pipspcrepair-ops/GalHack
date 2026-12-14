"""components: check device-sizes-table.md's component directory against the device data.

Usage:  python tools/components.py [worktree ...]     (default: G:/GalHack-wt/blocks and G:/GalHack-wt/batch)

For each worktree it reports, per directory row, which data ids exist, and fails on:
  - an id the directory names that is in no data file there;
  - a placeable component in the data that no directory row names.
Exit code 1 when the directory and proto/blocks disagree.
"""
import io, json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = [  # where placeable components live
    "prototypes/building/data/components.json",
    "shared/Items/data/building-parts.json",
    "prototypes/physics-sandbox/data/vessel-parts.json",
    "prototypes/building/data/living.json",
    "shared/Items/data/items.json",
]
NOT_DEVICES = {"wall", "floor", "window", "slope", "block", "stair"}  # hull shapes are blocks, not catalogue devices


def directory():
    rows, on = [], False
    for line in io.open(os.path.join(ROOT, "device-sizes-table.md"), encoding="utf-8"):
        if line.startswith("## Component directory"):
            on = True
        elif on and line.startswith("## "):
            break
        elif on and line.startswith("| ") and not line.startswith("| Catalogue") and not line.startswith("| ---"):
            cells = [c.strip() for c in line.strip().strip("|").split("|")]
            rows.append((cells[0], cells[1], re.findall(r"`([^`]+)`", cells[2]), cells[3]))
    return rows


def ids_in(tree):
    found = {}
    for rel in DATA:
        p = os.path.join(tree, rel)
        if not os.path.exists(p):
            continue
        text = io.open(p, encoding="utf-8").read()
        for m in re.finditer(r'"id"\s*:\s*"([^"]+)"', text):
            found.setdefault(m.group(1), rel)
        if rel.endswith(("components.json", "building-parts.json")):
            try:
                d = json.loads(re.sub(r"(?m)^\s*//.*$", "", text))
                for c in d.get("components", []):
                    found[c["id"]] = rel + " (" + c.get("function", "?") + ")"
            except Exception:
                pass
    return found


def check(tree, rows):
    found = ids_in(tree)
    named = {i for r in rows for i in r[2]}
    bad = 0
    print(f"\n== {tree}")
    for cat, comp, ids, todo in rows:
        have = [i for i in ids if i in found]
        miss = [i for i in ids if i not in found]
        state = "built" if ids and not miss else ("PART" if have else ("not built" if not ids else "MISSING"))
        if miss:
            bad += 1
        print(f"  {state:9} {cat:13} {comp:42} {('missing: ' + ' '.join(miss)) if miss else ''}{('  [' + todo + ']') if todo not in ('—', '') else ''}")
    extra = sorted(i for i, src in found.items()
                   if i not in named and ("(" in src) and not any(w in src for w in NOT_DEVICES))
    for i in extra:
        print(f"  UNLISTED  {i}  ({found[i]}): add it to the directory or say why it isn't a component")
    return bad + len(extra)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    trees = sys.argv[1:] or ["G:/GalHack-wt/blocks", "G:/GalHack-wt/batch"]
    rows = directory()
    print(f"{len(rows)} directory rows")
    fails = [check(t, rows) for t in trees if os.path.isdir(t)]
    sys.exit(1 if fails and fails[0] else 0)
