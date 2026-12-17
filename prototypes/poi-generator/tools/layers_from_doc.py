#!/usr/bin/env python3
r"""The mechanical pass from world-layers.md on the pushed docs branch (origin/docs) to data/world-layers.txt (section 8.1 of that file).

  python layers_from_doc.py            fetch the docs branch and write data/world-layers.txt
  python layers_from_doc.py --check    fetch it and fail when data/world-layers.txt differs from the rebuild (the gate)

Every fenced `layers` block goes across as it stands, one record to a line. The doc is the source and this tool
the only writer of the data file: edit the doc, push it, and run this. Three things change on the way, all owner's
decisions in section 11: The Old Ground loses its old id, and two family ids take their new names. `oldtype` is a
record of where old world types went and no use to the game, so it stays behind.
"""
import difflib
import pathlib
import re
import subprocess
import sys

DOC = "origin/docs:world-layers.md"
RENAMES = {"barrow_downs": "old_ground", "yurt_camp": "felt_camp", "church_chapel": "shrine_hall"}
LEFT_BEHIND = {"oldtype"}

HEADER = r"""# World layers: every table of world-layers.md (docs branch, G:\GalHack-docs), one record to a line, fields split by ' | '.
# Written by tools/layers_from_doc.py: edit the doc and run that, not this file.
# A world is whatever its layers add up to, and no generator names a value from here.
# off <reason>: a value whose signature isn't built (docs/layer-coverage.md). Never rolled, never offered by the new-game pickers; a test or --layer can still force it. Take the field off when it is built.
# later <kind:ref ...>: references to places, tags, stamps and values that aren't built yet, kept out of the working fields so every value that is on names only what exists. Move them back when they are built.
"""


def doc_text(repo):
    git = ["git", "-C", str(repo)]
    subprocess.run(git + ["fetch", "-q", "origin", "docs"], check=True)
    return subprocess.run(git + ["show", DOC], check=True, capture_output=True).stdout.decode("utf-8")


def rebuild(doc):
    """The data file's text and its record count."""
    out = [HEADER]
    count = 0
    word = re.compile(r"\b(" + "|".join(RENAMES) + r")\b")
    for block in re.findall(r"```layers\n(.*?)```", doc.replace("\r\n", "\n"), re.S):
        lines = [l.strip() for l in block.splitlines()]
        lines = [word.sub(lambda m: RENAMES[m.group(1)], l) for l in lines if l and not l.startswith("#") and l.split()[0] not in LEFT_BEHIND]
        if lines:
            out.append("\n".join(lines) + "\n")
            count += len(lines)
    return "\n".join(out), count


def main():
    here = pathlib.Path(__file__).resolve().parent
    target = here.parent / "data" / "world-layers.txt"
    if sys.argv[1:] not in ([], ["--check"]):
        sys.exit(__doc__)
    text, count = rebuild(doc_text(here))
    if not sys.argv[1:]:
        target.write_text(text, encoding="utf-8", newline="\n")
        print(f"{count} records to {target}")
        return
    have = target.read_text(encoding="utf-8") if target.exists() else ""
    diff = list(difflib.unified_diff(have.splitlines(), text.splitlines(), "data/world-layers.txt", DOC, n=0, lineterm=""))[2:]
    if diff:
        print(f"data/world-layers.txt differs from a rebuild of {DOC} in {max(sum(1 for d in diff if d[:1] == s) for s in '+-')} lines:")
        print("\n".join(d[:160] for d in diff[:6]))
        sys.exit(1)
    print(f"data/world-layers.txt matches a rebuild of {DOC} ({count} records)")


main()
