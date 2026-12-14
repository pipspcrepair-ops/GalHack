"""maker.py: the resource packet for discussing, briefing or making anything in GalHack.

Owner, 14 Dec 2026: "Make sure you set it up some ANYTHING that needs to make a place or core
structure can see our lessons and requirements and rules, so they don't get ignored"; "we need a
proper directory that points agents to resources they need when discussing it".

  python tools/maker.py <topic or what is made>  the packet: the make flow, every matching entry of
                                                 resource-directory.md with live line numbers, the
                                                 shared entries (signs and symbols, looks, house rules),
                                                 poi-kinds-spec rows, lessons-check verdicts, rulings
  python tools/maker.py --topics <text>          one line per matching directory entry (docfind hook)
  python tools/maker.py --check                  every directory item that no longer resolves
  python tools/maker.py --hook                   PreToolUse on Agent: parks the packet for a making brief
  python tools/maker.py --start                  SubagentStart: hands the parked packet to the new agent
"""
import io, json, os, re, sys

sys.stdout.reconfigure(encoding="utf-8")
TOOLS = os.path.dirname(os.path.abspath(__file__))
DOCS = os.path.dirname(TOOLS)
DOCS2 = "G:/GalHack-docs"
DIRECTORY = os.path.join(DOCS, "resource-directory.md")
sys.path.insert(0, TOOLS)
import docfind  # noqa: E402

MAKE = (r"design|designs|build|builds|building|make|makes|making|generate|generator|lay ?out|layout|"
        r"redo|rebuild|redesign|greyed|blockout|block-out|plan|plans|interior|floor ?plan|rooms|form|forms")
FIELDS = ("rules", "lessons", "references", "tools")


def read(path):
    with io.open(path, encoding="utf-8", errors="replace") as f:
        return f.read().splitlines()


# ---------- the directory ----------

def entries():
    """[(group, title, words, {field: [items]})] from resource-directory.md."""
    out, group, cur = [], "", None
    for line in read(DIRECTORY):
        if line.startswith("## "):
            group = line[3:].strip()
        elif line.startswith("### "):
            cur = [group, line[4:].strip(), [], {}]
            out.append(cur)
        elif cur and line.startswith("words:"):
            cur[2] = [w.strip().lower() for w in line[6:].split(",") if w.strip()]
        elif cur:
            m = re.match(r"- (\w+): (.*)", line)
            if m and m.group(1) in FIELDS:
                cur[3][m.group(1)] = [i.strip() for i in m.group(2).split(";") if i.strip()]
    return out


def word_re(w):
    return re.compile(r"\b" + re.escape(w).replace(r"\ ", r"[ -]?") + r"(e?s)?\b", re.I)


def matching(text):
    """Entries named in the text, best first (most distinct words)."""
    scored = []
    for e in entries():
        n = sum(1 for w in e[2] if word_re(w).search(text))
        if n and not e[0].startswith("Shared"):
            scored.append((n, e))
    scored.sort(key=lambda s: -s[0])
    return [e for n, e in scored]


def locate(path):
    for root in (DOCS, DOCS2):
        p = os.path.join(root, path)
        if os.path.exists(p):
            return p.replace("\\", "/")
    return path if os.path.exists(path) else None


def resolve(item):
    """(text to print, ok). 'file > heading' gets its live line number; paths are checked; prose passes."""
    if " > " in item:
        f, head = item.split(" > ", 1)
        p = locate(f.strip())
        if not p:
            return item + "   [MISSING FILE]", False
        h = head.strip().lower()
        for i, l in enumerate(read(p), 1):
            s = l.strip()
            if (s.startswith("#") or s.startswith("- **") or s.startswith("**")) and h in s.lower():
                return "%s:%d  %s" % (p, i, head.strip()), True
        return "%s  > %s   [SECTION NOT FOUND]" % (p, head.strip()), False
    path = re.sub(r"\s*\(.*\)$", "", item)
    if " " in path or path.startswith("python "):
        return item, True
    p = locate(path)
    return (p + item[len(path):], True) if p else (item + "   [MISSING]", False)


def sections(path):
    """A doc named whole opens into its top sections, so none of it is skipped."""
    out = []
    for i, l in enumerate(read(path), 1):
        if l.startswith("## "):
            out.append("%s:%d  %s" % (path, i, l[3:].strip()[:80]))
    return out[:30] + (["... %d more sections" % (len(out) - 30)] if len(out) > 30 else [])


def show_entry(e, out):
    out.append("## " + e[1] + ("  (" + e[0] + ")" if e[0] else ""))
    for f in FIELDS:
        for item in e[3].get(f, []):
            text, ok = resolve(item)
            out.append("- %s: %s" % (f, text))
            if ok and f in ("rules", "lessons") and " > " not in item and text.endswith(".md"):
                out.extend("    " + x for x in sections(text))


def check():
    bad = 0
    for e in entries():
        for f in FIELDS:
            for item in e[3].get(f, []):
                text, ok = resolve(item)
                if not ok:
                    bad += 1
                    print("%s / %s: %s" % (e[1], f, text))
    print("%d unresolved" % bad)
    text = io.open(DIRECTORY, encoding="utf-8").read()
    want = [f for f in os.listdir(DOCS) if f.endswith(".md")]
    want += ["research/" + f for f in os.listdir(os.path.join(DOCS, "research")) if f.endswith(".md")]
    refs = os.path.join(DOCS2, "floorplan-refs")
    want += ["floorplan-refs/" + f for f in os.listdir(refs) if re.match(r"\d\d-.*\.md$", f)]
    photos = os.path.join(DOCS2, "reference-photos")
    want += ["reference-photos/" + f for f in os.listdir(photos) if os.path.isdir(os.path.join(photos, f))]
    want += [f for f in os.listdir(DOCS2) if os.path.isdir(os.path.join(DOCS2, f)) and not f.startswith(".")]
    missing = [w for w in want if w not in text]
    for w in missing:
        print("NOT IN THE DIRECTORY: " + w)
    print("%d docs, lessons files or reference folders not in the directory" % len(missing))
    return bad + len(missing)


# ---------- the packet ----------

def flow():
    lines = read(os.path.join(DOCS, "working-rules.md"))
    start = next(i for i, l in enumerate(lines) if l.startswith("**How anything gets made**"))
    end = next(i for i in range(start + 1, len(lines)) if lines[i].strip() == "" and i > start + 3)
    return lines[start:end]


def terms_of(es, text):
    return [w for e in es for w in e[2] if word_re(w).search(text)]


def poi_rows(terms):
    pats = [word_re(t) for t in terms if t not in ("poi", "pois", "building", "buildings", "base")]
    out = []
    for i, l in enumerate(read(os.path.join(DOCS, "poi-kinds-spec.md")), 1):
        if l.startswith("| ") and not l.startswith("| #") and any(p.search(l[:120]) for p in pats):
            out.append("poi-kinds-spec.md:%d  %s" % (i, l[:160]))
    return out[:8]


def check_verdicts(terms):
    path = os.path.join(DOCS, "lessons-check.md")
    if not os.path.exists(path):
        return []
    pats = [word_re(t) for t in terms]
    return ["lessons-check.md:%d  %s" % (i, l[:200]) for i, l in enumerate(read(path), 1)
            if re.search(r"LOST|THIN|NO LESSON", l) and any(p.search(l) for p in pats)][:8]


def heading_sweep(terms, es):
    """Headings in every doc (docs branch and lessons) naming the topic's words, minus those already listed."""
    listed = set()
    for e in es:
        for f in FIELDS:
            for item in e[3].get(f, []):
                listed.add(resolve(item)[0].split("  ")[0])
    pats = [word_re(t) for t in dict.fromkeys(terms) if len(t) > 3]
    if not pats:
        return []
    files = [os.path.join(DOCS, f) for f in sorted(os.listdir(DOCS)) if f.endswith(".md") and f not in ("docs-map.md", "resource-directory.md", "decisions-verbatim.md")]
    refs = os.path.join(DOCS2, "floorplan-refs")
    files += [os.path.join(refs, f) for f in sorted(os.listdir(refs)) if re.match(r"\d\d-.*\.md$", f)]
    out = []
    for path in files:
        p = path.replace("\\", "/")
        for i, l in enumerate(read(path), 1):
            if l.startswith("#") and any(q.search(l) for q in pats) and "%s:%d" % (p, i) not in listed:
                out.append("%s:%d  %s" % (p, i, l.lstrip("# ").strip()[:90]))
    return out[:25] + (["... %d more: python G:/GalHack-wt/docs-staging/tools/docfind.py %s" % (len(out) - 25, " ".join(list(dict.fromkeys(terms))[:4]))] if len(out) > 25 else [])


def rulings(terms):
    keys = list(dict.fromkeys(terms))[:4]
    if not keys:
        return []
    out = []
    for path, hits in docfind.search([word_re(k).pattern for k in keys]).items():
        if os.path.basename(path) != "decisions.md":
            continue
        for ln, head, text in hits[:10]:
            out.append("decisions.md:%d  %s" % (ln, text.strip()[:170]))
    return out[:10]


def packet(text, making=True):
    es = matching(text)
    terms = terms_of(es, text)
    out = ["=== GalHack RESOURCE PACKET (tools/maker.py from resource-directory.md; owner 14 Dec: lessons, requirements and rules must not be ignored) ===",
           "Topics matched: " + (", ".join(e[1] for e in es) or "none; read resource-directory.md and pick the entries yourself")]
    if making:
        out += ["", "THE FLOW. Show your answers to steps 1 to 6, citing the lesson sections, before building anything:"]
        out += flow()
    out += ["", "READ THESE IN FULL (file:line). Lessons are the studies we paid for; the proof measures against their numbers:"]
    for e in es[:4]:
        show_entry(e, out)
    rows = poi_rows(terms)
    if rows:
        out += ["", "## poi-kinds-spec rows"] + ["- " + r for r in rows]
    ver = check_verdicts(terms)
    if ver:
        out += ["", "## lessons-check verdicts (a LOST or THIN lesson is restored, not repeated)"] + ["- " + v for v in ver]
    sweep = heading_sweep(terms, es)
    if sweep:
        out += ["", "## Every other doc section whose heading names it (from all docs; skim each)"] + ["- " + x for x in sweep]
    rul = rulings(terms)
    if rul:
        out += ["", "## Owner rulings naming it (decisions.md wins over everything)"] + ["- " + r for r in rul]
    out += ["", "SHARED BY EVERYTHING:"]
    for e in entries():
        if e[0].startswith("Shared"):
            show_entry(e, out)
    out += ["", "Also: nothing the owner did not ask for; no written logs or dialog. Search: python G:/GalHack-wt/docs-staging/tools/docfind.py <terms>",
            "=== end of packet ==="]
    return "\n".join(out)


def topics(text):
    es = matching(text)
    return ["%s: python G:/GalHack-wt/docs-staging/tools/maker.py %s" % (e[1], e[2][0]) for e in es[:3]]


# ---------- hooks ----------

PENDING = os.path.join(os.environ.get("TEMP", TOOLS), "galhack-maker")


def pending_path(data):
    return os.path.join(PENDING, re.sub(r"[^\w-]", "", data.get("session_id") or "none") + ".txt")


def hook():
    """PreToolUse on Agent: when a GalHack brief makes something, park its packet for SubagentStart.
    (A PreToolUse rewrite of the prompt is not applied without a permission decision, so the packet goes
    in as the new agent's start context instead; tested 14 Dec.)"""
    try:
        data = json.load(sys.stdin)
    except ValueError:
        return
    prompt = (data.get("tool_input") or {}).get("prompt") or ""
    cwd = (data.get("cwd") or "").replace("\\", "/").lower()
    galhack = "galhack" in cwd or re.search(r"galhack", prompt, re.I)
    if not (galhack and re.search(r"\b(%s)\b" % MAKE, prompt.lower()) and matching(prompt)):
        return
    os.makedirs(PENDING, exist_ok=True)
    with io.open(pending_path(data), "a", encoding="utf-8") as f:
        f.write(packet(prompt) + "\n\x00\n")


def start():
    """SubagentStart: hand the oldest parked packet to the agent that is starting."""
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
    if len(first) > 9000:
        # Claude Code shows only a ~2,000-character preview of longer context, plus the file it saved.
        first = ("READ THIS WHOLE PACKET FIRST. It is %d characters; if you see only a preview, open the saved file "
                 "named with it and read every line before any other work. Its sections: the make flow, the rules, "
                 "lessons and references for your topic, every other doc section naming it, and the owner's rulings.\n\n"
                 % len(first)) + first
    print(json.dumps({"hookSpecificOutput": {"hookEventName": "SubagentStart", "additionalContext": first}}))


if __name__ == "__main__":
    args = sys.argv[1:]
    if args == ["--hook"]:
        hook()
    elif args == ["--start"]:
        start()
    elif args == ["--check"]:
        sys.exit(1 if check() else 0)
    elif args[:1] == ["--topics"]:
        print("\n".join(topics(" ".join(args[1:]))))
    elif args:
        print(packet(" ".join(args)))
    else:
        print(__doc__)
