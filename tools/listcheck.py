"""Fails when root-fix-tasks.md leaves a finished task's row with no state.

A finished task's section is its stub line plus any rows still under it. Each such row must say OPEN, PARKED or REFERENCE, with a date;
a finished row belongs in root-fix-history.md. Run before every commit that touches the list: python tools/listcheck.py
"""
import io, os, re, sys

root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
lines = io.open(os.path.join(root, 'root-fix-tasks.md'), encoding='utf-8').read().split('\n')
task, bad, seen = None, [], 0
for n, l in enumerate(lines, 1):
    if re.match(r'\*\*[TFU]\d|#', l):
        task = l[:60] if 'the whole task is in [root-fix-history.md]' in l else None
    elif task and re.match(r'(- |  - )\*?\*?', l) and not l.startswith('- **Still open under'):
        seen += 1
        if not re.search(r'\b(OPEN|PARKED|REFERENCE) \d+ \w{3}', l):
            bad.append((n, task, l.strip()[:90]))
for b in bad:
    print('no state: line %d, %s: %s' % b)
print(f'{seen} rows under finished tasks, {len(bad)} with no state')
sys.exit(1 if bad else 0)
