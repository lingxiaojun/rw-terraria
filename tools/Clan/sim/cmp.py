# cmp.py 标签A 标签B：逐场景对比两组 scen.sh 的结果（死猫、吃到的格数、report.py 的异常数）
import csv, glob, os, re, subprocess, sys
from collections import defaultdict
H = os.path.dirname(os.path.abspath(__file__))
D = os.path.join(H, '..', '..', '..', 'local', 'Clan', 'sim')

def one(txt):
    out = open(txt, encoding='utf-8', errors='replace').read()
    m = re.findall(r'猫死(\d+)', out); dead = int(m[-1]) if m else -1
    tr = txt[:-4] + '.trace.csv'; ate = 0; first = {}; last = {}
    if os.path.exists(tr):
        for r in csv.DictReader(open(tr, encoding='utf-8', errors='replace')):
            if not (r.get('stomach') or '').isdigit(): continue
            first.setdefault(r['who'], int(r['stomach'])); last[r['who']] = int(r['stomach'])
        ate = sum(last[k] - first[k] for k in last)
        rep = subprocess.run([sys.executable, os.path.join(H, '..', 'rec', 'report.py'), tr], capture_output=True, text=True, encoding='utf-8', errors='replace').stdout
        bad = {k: int(v) for k, v in re.findall(r'== (\S+)：异常 (\d+)', rep)}
    else: bad = {}
    return dead, ate, bad

res = defaultdict(dict)
for tag in sys.argv[1:3]:
    for txt in sorted(glob.glob(os.path.join(D, 'runs', tag + '_*.txt'))):
        _, scen, seed = os.path.basename(txt)[:-4].rsplit('_', 2)
        res[scen].setdefault(tag, []).append(one(txt))
for scen in sorted(res):
    for tag in sys.argv[1:3]:
        rows = res[scen].get(tag, [])
        bad = defaultdict(int)
        for _, _, b in rows:
            for k, v in b.items(): bad[k] += v
        print(f"{scen:6} {tag:5} 死{[r[0] for r in rows]} 吃{[r[1] for r in rows]} " + ' '.join(f"{k}{v}" for k, v in sorted(bad.items()) if v))
