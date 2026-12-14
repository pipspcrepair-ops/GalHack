"""maker.py: the packet anything that makes a place or core structure must read first.

Owner, 14 Dec 2026: "Make sure you set it up some ANYTHING that needs to make a place or core
structure can see our lessons and requirements and rules, so they don't get ignored".

  python tools/maker.py <what is being made>   print the packet (e.g. "office tower", "mining ship")
  python tools/maker.py --hook                 PreToolUse hook on the Agent tool: reads the call on
                                               stdin and, when the brief makes a place or structure,
                                               appends the packet to the agent's prompt.

The packet holds: the make flow (working-rules.md), the rule docs for the category, every lesson
section whose heading names the kind (floorplan-refs 01-18, ship-forms.md), the kind's row in
poi-kinds-spec.md, lessons-check.md's verdict if any, and the owner's rulings naming it.
It points at sections by file and line; the maker reads them in full.
"""
import io, json, os, re, sys

sys.stdout.reconfigure(encoding="utf-8")
TOOLS = os.path.dirname(os.path.abspath(__file__))
DOCS = os.path.dirname(TOOLS)
REFS = "G:/GalHack-docs/floorplan-refs"
sys.path.insert(0, TOOLS)
import docfind  # noqa: E402

# Words that name a core structure (craft-design-rules.md) or a place (poi-kinds-spec.md).
CORE = r"ship|ships|craft|vessel|hovercraft|hover ?bike|frigate|carrier|fighter|freighter|corvette|cruiser|shuttle|lander|hulk|station|player base|flying base|blueprint|capital"
PLACE = (r"poi|pois|place|places|dungeon|building|buildings|tower|towers|skyscraper|city|cities|town|village|"
         r"settlement|mine|airport|airstrip|spaceport|launch site|hospital|clinic|church|temple|factory|"
         r"warehouse|farm|house|apartment|hotel|motel|gas station|fuel station|port|dock|shipyard|prison|"
         r"school|lab|laboratory|dark site|bunker|outpost|camp|fort|npc base|enemy base|base|office|"
         r"shop|store|market|mall|police|fire station|radio station|power plant|steelworks|refinery|"
         r"rail yard|sewage|water works|wind farm|ruin|ruins|vault|precursor|crash site|wreck")
MAKE = (r"design|designs|build|builds|building|make|makes|making|generate|generator|lay ?out|layout|"
        r"redo|rebuild|redesign|greyed|blockout|block-out|plan|plans|interior|floor ?plan|rooms|form|forms")
SKIP_TERMS = {"place", "places", "building", "buildings", "poi", "pois", "form", "forms", "base"}


def read(path):
    with io.open(path, encoding="utf-8", errors="replace") as f:
        return f.read().splitlines()


def flow():
    lines = read(os.path.join(DOCS, "working-rules.md"))
    start = next(i for i, l in enumerate(lines) if l.startswith("**How anything gets made**"))
    end = next(i for i in range(start + 1, len(lines)) if lines[i].strip() == "" and i > start + 3)
    return lines[start:end]


def kind_terms(text):
    low = text.lower()
    found = []
    for pat in (CORE, PLACE):
        for m in re.finditer(r"\b(%s)\b" % pat, low):
            t = m.group(1)
            if t not in found:
                found.append(t)
    return found


def category(terms):
    core = any(re.fullmatch(CORE, t) for t in terms)
    place = any(re.fullmatch(PLACE, t) for t in terms)
    return core, place


def stem(t):
    t = t.replace(" ", r"[ -]?")
    return t[:-1] if t.endswith("s") and len(t) > 4 else t


def lesson_sections(terms):
    """Headings in the lesson files that name one of the terms, with line numbers."""
    files = [os.path.join(REFS, f) for f in sorted(os.listdir(REFS)) if re.match(r"\d\d-.*\.md$", f)]
    files += [os.path.join(DOCS, "ship-forms.md")]
    pats = [re.compile(r"\b" + stem(t), re.I) for t in terms if t not in SKIP_TERMS]
    hits = []
    for path in files:
        try:
            lines = read(path)
        except OSError:
            continue
        for i, l in enumerate(lines):
            if l.startswith("#") and any(p.search(l) for p in pats):
                hits.append("%s:%d  %s" % (path.replace("\\", "/"), i + 1, l.lstrip("# ").strip()))
    return hits


def poi_rows(terms):
    path = os.path.join(DOCS, "poi-kinds-spec.md")
    pats = [re.compile(r"\b" + stem(t), re.I) for t in terms if t not in SKIP_TERMS]
    out = []
    for i, l in enumerate(read(path)):
        if l.startswith("| ") and not l.startswith("| #") and any(p.search(l[:120]) for p in pats):
            out.append("poi-kinds-spec.md:%d  %s" % (i + 1, l[:160]))
    return out[:8]


def check_verdicts(terms):
    path = os.path.join(DOCS, "lessons-check.md")
    if not os.path.exists(path):
        return []
    pats = [re.compile(r"\b" + stem(t), re.I) for t in terms if t not in SKIP_TERMS]
    return ["lessons-check.md:%d  %s" % (i + 1, l[:200]) for i, l in enumerate(read(path))
            if re.search(r"LOST|THIN|NO LESSON", l) and any(p.search(l) for p in pats)][:8]


def rulings(terms):
    keys = [t for t in terms if t not in SKIP_TERMS][:4]
    if not keys:
        return []
    res = docfind.search([r"\b" + stem(k) for k in keys])
    out = []
    for path, hits in res.items():
        if os.path.basename(path) not in ("decisions.md", "DESIGN.md", "world-layers.md", "craft-design-rules.md"):
            continue
        for ln, head, text in hits[:5]:
            out.append("%s:%d  %s | %s" % (os.path.basename(path), ln, head, text.strip()[:150]))
    return out[:14]


def packet(text):
    terms = kind_terms(text)
    core, place = category(terms)
    if not (core or place):
        place = True
    out = ["=== GalHack MAKER PACKET (tools/maker.py; owner 14 Dec: lessons, requirements and rules must not be ignored) ===",
           "Kind words found: " + (", ".join(terms) or "none"),
           "", "THE FLOW. Show your answers to steps 1 to 6, with the lesson sections cited, before building anything:"]
    out += flow()
    out += ["", "RULE DOCS (read the sections in full; paths are in G:/GalHack-wt/docs-staging unless shown):"]
    if core:
        out += ["- craft-design-rules.md: all of it. Section 9 is the core structure spec sheet: one line per row of the",
                "  component directory (device-sizes-table.md '## Component directory'), never from memory.",
                "- ship-forms.md, stock-blueprints-proposal.md, device-sizes-table.md, one-metre-grid.md, shape-list.md",
                "- G:/GalHack-docs/floorplan-refs/09-empyrion-ship-plans.md and 04-sealed-ships-eras.md",
                "- Check what is built: python G:/GalHack-wt/docs-staging/tools/components.py"]
    if place:
        out += ["- poi-kinds-spec.md: 'Rules every kind follows', 'Lessons from Empyrion, 7 Days to Die and Cataclysm',",
                "  'One scale rule', the kind's row, '6. Proof'",
                "- place-patterns.md (per category, 6. Generator checklist, 7. The standard a redone place must pass)",
                "- sealed-places-spec.md where the air is bad; world-layers.md for gravity, air and danger",
                "- G:/GalHack-docs/floorplan-refs/12-layout-digest.md 'Rules for the generator' for the building type"]
    secs = lesson_sections(terms)
    out += ["", "LESSON SECTIONS NAMING THIS KIND (read each in full and cite it):"]
    out += ["- " + s for s in secs[:25]] or ["- none found by heading: search floorplan-refs 01-18 and ship-forms.md yourself, and say so in the brief"]
    rows = poi_rows(terms) if place else []
    if rows:
        out += ["", "POI-KINDS-SPEC ROWS:"] + ["- " + r for r in rows]
    ver = check_verdicts(terms)
    if ver:
        out += ["", "LESSONS-CHECK VERDICTS (a LOST or THIN lesson must be restored, not repeated):"] + ["- " + v for v in ver]
    rul = rulings(terms)
    if rul:
        out += ["", "OWNER RULINGS AND DESIGN LINES NAMING IT (decisions.md wins over everything):"] + ["- " + r for r in rul]
    out += ["", "Also: nothing the owner did not ask for; no written logs or dialog; nothing floats; zero overlap; no z-fighting;",
            "no locked doors; the owner's greyed-form gate before detail. Full search: python G:/GalHack-wt/docs-staging/tools/docfind.py <terms>",
            "=== end of packet ==="]
    return "\n".join(out)


PENDING = os.path.join(os.environ.get("TEMP", TOOLS), "galhack-maker")


def pending_path(data):
    return os.path.join(PENDING, re.sub(r"[^\w-]", "", data.get("session_id") or "none") + ".txt")


def hook():
    """PreToolUse on Agent: when the brief makes a place or structure, park its packet for SubagentStart.
    (A PreToolUse rewrite of the prompt is not applied without a permission decision, so the packet goes in
    as the new agent's start context instead; tested 14 Dec.)"""
    try:
        data = json.load(sys.stdin)
    except ValueError:
        return
    prompt = (data.get("tool_input") or {}).get("prompt") or ""
    cwd = (data.get("cwd") or "").replace("\\", "/").lower()
    galhack = "galhack" in cwd or re.search(r"galhack", prompt, re.I)
    if not (galhack and re.search(r"\b(%s)\b" % MAKE, prompt.lower()) and kind_terms(prompt)):
        return
    os.makedirs(PENDING, exist_ok=True)
    with io.open(pending_path(data), "a", encoding="utf-8") as f:
        f.write(packet(prompt) + "\n\x00\n")


def start():
    """SubagentStart: hand the parked packet (oldest first) to the agent that is starting."""
    try:
        data = json.load(sys.stdin)
    except ValueError:
        return
    path = pending_path(data)
    if not os.path.exists(path):
        return
    with io.open(path, encoding="utf-8") as f:
        parts = [p for p in f.read().split("\n\x00\n") if p.strip()]
    if not parts:
        return
    first, rest = parts[0], parts[1:]
    if rest:
        with io.open(path, "w", encoding="utf-8") as f:
            f.write("".join(p + "\n\x00\n" for p in rest))
    else:
        os.remove(path)
    print(json.dumps({"hookSpecificOutput": {"hookEventName": "SubagentStart", "additionalContext": first}}))


if __name__ == "__main__":
    if sys.argv[1:] == ["--hook"]:
        hook()
    elif sys.argv[1:] == ["--start"]:
        start()
    elif len(sys.argv) > 1:
        print(packet(" ".join(sys.argv[1:])))
    else:
        print(__doc__)
