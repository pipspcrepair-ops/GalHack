"""Fails when root-fix-tasks.md leaves a row with no state. Run before every commit that touches the list: python tools/listcheck.py

Two kinds of row must say OPEN, PARKED, REFERENCE, NOTE or DONE:
- every row still under a finished task (a finished row belongs in root-fix-history.md);
- every dated report from the Director or the designer, under any task. One that ends in a colon is a heading: its child rows are judged.
It also fails on a row that says "not merged" and names only commits already on origin/main.
"""
import io, os, re, subprocess, sys

root = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
lines = io.open(os.path.join(root, 'root-fix-tasks.md'), encoding='utf-8').read().split('\n')
STATE = re.compile(r'\b(OPEN|PARKED|REFERENCE|NOTE|DONE|PARTLY|SETTLED)\b|[Cc]losed by|— open')
REPORT = re.compile(r'\((?:Director|designer|owner|Planning)[^)]*\d+ (?:Nov|Dec)')
finished, task, bad, seen = False, '', [], 0


def on_main(h):
    return subprocess.run(['git', '-C', root, 'merge-base', '--is-ancestor', h, 'origin/main'], capture_output=True).returncode == 0


for n, l in enumerate(lines, 1):
    if re.match(r'\*\*|#', l):
        finished, task = 'the whole task is in [root-fix-history.md]' in l, l[:50]
    if not re.match(r' *- ', l):
        continue
    report = REPORT.search(l[:260]) and re.search(r'Director, |designer, ', l[:260])
    under = finished and re.match(r'(- |  - )', l) and not l.startswith('- **Still open under')
    if under or report:
        seen += 1
        if not STATE.search(l) and not l.rstrip().endswith(':'):
            bad.append((n, task, 'no state', l.strip()[:90]))
    if re.search(r'\bnot merged|unmerged|unpushed', l):
        hashes = [h for h in re.findall(r'\b[0-9a-f]{8,9}\b', l) if re.search('[a-f]', h)]
        if hashes and all(on_main(h) for h in hashes):
            bad.append((n, task, 'says not merged, but is on main', l.strip()[:90]))
for b in bad:
    print('line %d, %s: %s: %s' % b)
print(f'{seen} rows judged, {len(bad)} wrong')
sys.exit(1 if bad else 0)
