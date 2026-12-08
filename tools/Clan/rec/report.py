# report.py 录像目录|sim 的 runs/名字.trace.csv [项=阈值 ...]：读 trace.csv（录像还读 ticks.csv），逐项报"异常"和"已解释"，每段带拍和帧号；末尾是概况（进房、钻管道、领头猫出房时族人在哪、离屏、攥食物、事件）
# 阈值缺省见 LIM，例：python report.py runs/rec-cycle-x still=300
import sys, os, re, csv, collections
sys.stdout.reconfigure(encoding="utf-8")

# gd=1：没进展按 gdist（到目标的格距）判断，不看导航的剩余估计，新旧导航可比
LIM = dict(flip=600, stall=300, wait=300, rate=0.3, go=600, flash=40, cause=200, hungry=1000, gd=0)
FOOD = {'DangleFruit', 'GooieDuck', 'FlyLure', 'SlimeMold', 'WaterNut', 'JellyFish', 'Mushroom', 'EggBugEgg'}
STEP = {'Normal': 'Settle', 'Scouting': 'Scout', 'Retreating': 'Retreat'}

def phase(p):
    mode, _, step = p.partition('/')
    return 'Sleep' if mode == 'Sleep' else STEP.get(step, step) if step else p

def load(path):
    trace = path if path.endswith('.csv') else os.path.join(path, 'trace.csv')
    cats, foes, hits, deaths, unreach, food, throws = [], [], [], [], [], [], []
    lines = open(trace, encoding='utf-8-sig', errors='replace').read().splitlines()
    head = lines[0].split(',')
    for r in csv.reader(lines[1:]):
        if not r or not r[0].lstrip('-').isdigit(): continue
        t, kind = int(r[0]), r[1]
        if kind == '事件':
            m = re.match(r'(\S+) 受击 来自(\S*)', r[2])
            if m: hits.append((t, m[1], m[2]))
            m = re.match(r'(\S+) 投 向(\S*) (.*)', r[2])
            if m: throws.append((t, m[1], m[2], m[3]))
        elif kind == '死亡': deaths.append(dict(t=t, who=r[2], room=r[3], info=r[6] if len(r) > 6 else ''))
        elif kind == '不可达': unreach.append((t, r[2], r[3]))
        elif kind == '怪': foes.append((t, r[2], r[3], r[4], r[5]))
        elif kind == '食': food.append((t, r[2], r[3], len(r) > 6 and r[6] == '被拿'))
        elif kind == '账': continue
        else: cats.append(row(head, r, t))
    return cats, foes, hits, deaths, unreach, food, throws

def row(head, r, t):
    d = dict(zip(head, r))
    off = d['behavior'] == '离屏'
    return dict(t=t, who=d['who'], room=d['room'], x=None if off else int(d['x']), y=None if off else int(d['y']), beh=d['behavior'], grasp=d['grasp'], node=d['node'], door=d['door'],
                head='领' in d['head'], van='先' in d['head'], hold=d['door'].endswith('等'), stomach=int(d['stomach'] or 0), phase=phase(d['phase']), mode=d['phase'].split('/')[0], goal=d['goal'], grabbed=d['grabbed'], plan=d['plan'],
                nav=d['nav'], off=off, anchor=d['anchor'], carry=d['carry'], bed=d['bed'], sleep=d['sleep'] == '1', lost=d['lost'] == '1',
                unseen=float(d['unseen']) if d['unseen'] else None, hungry=d.get('hungry'), job=d.get('job'), worm=d.get('worm') or '', cap=int(d['roomCap']) if d['roomCap'] else None,
                gd=int(d['gdist']) if d.get('gdist') else None)

def frames(path):
    tk = os.path.join(path, 'ticks.csv')
    if path.endswith('.csv') or not os.path.exists(tk): return [], (lambda t: '-')
    rows = list(csv.DictReader(open(tk, encoding='utf-8-sig')))
    m = {int(x['clock']): int(x['frame']) for x in rows}
    return rows, (lambda t: m.get(t, m.get(t + 1, '-')))

class Out:
    def __init__(self, fr): self.items = collections.OrderedDict(); self.fr = fr
    def add(self, item, bad, a, b, text):
        self.items.setdefault(item, ([], []))[0 if bad else 1].append(f'拍{a}–{b}（帧{self.fr(a)}–{self.fr(b)}） {text}')
    def show(self):
        for k, (bad, ok) in self.items.items():
            print(f'== {k}：异常 {len(bad)}，已解释 {len(ok)}')
            for s in bad: print('  异常 ' + s)
            for s in ok: print('  已解释 ' + s)

def why(seg):
    # 一段卡住期间导航串里最常见的：当前边、失败计数的增长、"等"的行数、目标档、族群阶段
    edge, tier, ph = collections.Counter(), collections.Counter(), collections.Counter()
    fails = []
    for r in seg:
        m = re.search(r' 边(\S+)', r['nav']); edge[m[1] if m else '-'] += 1
        m = re.search(r' 失败(\d+)', r['nav'])
        if m: fails.append(int(m[1]))
        m = re.search(r'目标档(\S+)', r['nav']); tier[m[1] if m else '-'] += 1
        ph[r['phase']] += 1
    top = lambda c, n: ' '.join(f'{k}×{v}' for k, v in c.most_common(n))
    wait = sum(b['t'] - a['t'] for a, b in zip(seg, seg[1:]) if a.get('state') == '等')
    return (f'\n      边 {top(edge, 3)}\n      失败 {f"{fails[0]}→{fails[-1]}" if fails else "-"} 等{wait}拍'
            f'\n      档 {top(tier, 2)} 阶段 {top(ph, 2)}')

def changes(seq):
    out = []
    for t, v in seq:
        if not out or out[-1][1] != v: out.append((t, v))
    return out

spans_c = []

def main():
    path = sys.argv[1]
    for a in sys.argv[2:]:
        k, v = a.split('='); LIM[k] = type(LIM[k])(v)
    cats, foes, hits, deaths, unreach, food, throws = load(path)
    tick_rows, fr = frames(path)
    o = Out(fr); end = max(c['t'] for c in cats)
    by = collections.defaultdict(list)
    for c in cats: by[c['who']].append(c)
    heads = sorted((c for c in cats if c.get('head')), key=lambda c: c['t'])
    anchor, last = {}, None
    for c in heads:
        last = c['anchor'] or c['room'] or last
        anchor[c['t']] = last
    def anc(t):
        return anchor.get(t) or anchor.get(t - 1) or anchor.get(t + 1)
    life = {c['t']: c for c in heads}

    # 去留翻转：同一个 Anchor 里 Phase 或领头猫的 Door 在 flip 拍内 A→B→A；和 Phase 翻转重叠的 Door 翻转是同一次，不另记。
    # Retreat、Depart 算同一个"走"；门为空不算一扇门
    spans = []
    for what, key in (('Phase', 'phase'), ('Door', 'door')):
        seq = []
        for c in heads:
            v = '走' if key == 'phase' and c[key] in ('Retreat', 'Depart') else c[key]
            if key == 'phase' or v: seq.append((c['t'], (anc(c['t']), v)))
        ch = changes(seq)
        for i in range(1, len(ch) - 1):
            (ta, a), (tb, b), (tc, cc) = ch[i - 1], ch[i], ch[i + 1]
            if a == cc and a[0] == b[0] and tc - tb <= LIM['flip']:
                if what == 'Door' and any(u <= tc and tb <= v for u, v in spans): continue
                spans.append((tb, tc))
                ok = any(tb - LIM['flip'] <= u[0] <= tc for u in unreach)
                ate = what == 'Phase' and b[1] == 'Settle' and any(max((r['stomach'] for r in by[w] if tb <= r['t'] <= tc), default=0) > max((r['stomach'] for r in by[w] if r['t'] <= tb), default=99) for w in by)
                o.add('去留翻转', not (ok or ate), tb, tc, f'{b[0]} {what} {a[1] or "无"}→{b[1] or "无"}→{cc[1] or "无"}' + ('（不可达后重新出发）' if ok else '（停下吃东西）' if ate else ''))

    # 没进展。猫这一层：目标不变、没到，stall 拍里导航的剩余估计降得不到 stall×rate（原地站、来回走、挤来挤去、绕远都算）；
    # 族群这一层：定了要走（Depart、Retreat），go 拍还没离开所在房。领头猫在等别的房的族人进房算已解释
    tick = collections.defaultdict(list)
    for c in cats: tick[c['t']].append(c)
    def waits(r): return r['head'] and any(q['room'] != r['room'] for q in tick[r['t']] if q['who'] != r['who'])
    NAV = re.compile(r'^(\S+) 剩余(\S+)')
    def num(v):
        try: return float(v)
        except ValueError: return float('inf')
    for who, rs in by.items():
        rs = [r for r in rs if not r['off'] and not r['grabbed'] and r['room'] and not r['sleep']]
        for r in rs:
            m = NAV.match(r['nav']); k = re.search(r' 目标(\S*)$', r['nav'])
            r['state'], r['left'], r['target'] = (m[1], num(m[2]), k[1] if k else '') if m else ('', float('inf'), '')
            if LIM['gd'] and r['gd'] is not None: r['left'] = r['gd']
        bad, j = [], 0
        for i, r in enumerate(rs):
            j = max(j, i)
            while j < len(rs) and rs[j]['t'] - r['t'] < LIM['stall']: j += 1
            if j >= len(rs): break
            seg = rs[i:j + 1]
            if not r['target'] or any(x['target'] != r['target'] or x['state'] == '已到' or x['goal'].startswith('Eat') for x in seg): continue
            gain = r['left'] - min(x['left'] for x in seg)
            if not gain >= (1 if LIM['gd'] else LIM['stall'] * LIM['rate']): bad.append((i, j))
        for i, j in bad:
            if spans_c and spans_c[-1][1] >= i: spans_c[-1] = (spans_c[-1][0], j)
            else: spans_c.append((i, j))
        for i, j in spans_c:
            seg = rs[i:j + 1]
            ok = sum(1 for x in seg if waits(x)) > len(seg) / 2
            lefts = [x['left'] for x in seg]
            o.add('没进展', not ok, seg[0]['t'], seg[-1]['t'], f'{who} {seg[0]["room"]} 目标{seg[0]["target"]} {seg[-1]["t"] - seg[0]["t"]}拍 {"格距" if LIM["gd"] else "剩余"}{lefts[0]:.0f}→{lefts[-1]:.0f}（最低{min(lefts):.0f}）' + ('（等族人进房）' if ok else '') + why(seg))
        spans_c.clear()
    run = None
    for c in heads + [None]:
        going = c is not None and c['phase'] in ('Depart', 'Retreat') and c['room']
        if going and run and c['room'] == run['room']: last_c = c; continue
        if run and last_c['t'] - run['t'] > LIM['go']:
            o.add('没进展', True, run['t'], last_c['t'], f'族群 定了走却没离开 {run["room"]} {last_c["t"] - run["t"]}拍 去{last_c["goal"]} 门{last_c["door"]}')
        run = c if going else None; last_c = c

    # 等放行：到了门口等候点后等先锋或侦察超过 wait 拍；先锋换人：同一段路途中（中间一直有先锋）换过几次
    for who, rs in by.items():
        rs = [r for r in rs if not r['off']]; i = 0
        while i < len(rs):
            if not (rs[i]['hold'] and rs[i].get('state') == '已到'): i += 1; continue
            j = i
            while j + 1 < len(rs) and rs[j + 1]['hold'] and rs[j + 1].get('state') == '已到' and rs[j + 1]['room'] == rs[i]['room']: j += 1
            if rs[j]['t'] - rs[i]['t'] > LIM['wait']:
                vans = {q['who'] for q in tick[rs[i]['t']] if q['van']}
                o.add('等放行', True, rs[i]['t'], rs[j]['t'], f'{who} {rs[i]["room"]} 门{rs[i]["door"]} 等{rs[j]["t"] - rs[i]["t"]}拍 先锋{"/".join(vans) or "无"} 阶段{rs[i]["phase"]}')
            i = j + 1
    vans, last = collections.defaultdict(list), None
    for t in sorted(tick):
        v = next((q for q in tick[t] if q['van']), None)
        if v and last and last['room'] == v['room'] and last['who'] != v['who']: vans[v['room']].append(((last['t'], last['who']), (t, v['who'])))
        last = v
    for room, flips in vans.items():
        if flips: o.add('先锋换人', True, flips[0][1][0], flips[-1][1][0], f'{room} 换{len(flips)}次 ' + ' '.join(f'{b[0]}:{a[1]}→{b[1]}' for a, b in flips[:6]))

    alive_last = {w: rs[-1]['t'] for w, rs in by.items()}
    for d in deaths:
        if d['who'] not in by: continue
        info = d['info']; t = d['t']
        recent = [h for h in hits if h[1] == d['who'] and t - LIM['cause'] <= h[0] <= t]
        prev = [r for r in by[d['who']] if r['t'] <= t][-1:]
        held = re.search(r'叼(\S+)', info) or (prev and prev[0]['grabbed'])
        if '离屏' in info and '巢1' in info: cause = '被叼入巢'
        elif '虫1' in info: cause = '虫草'
        elif '掉1' in info: cause = '摔'
        elif (m := re.search(r'淹([\d.]+)', info)) and float(m[1]) >= 0.99: cause = '淹死'
        elif recent and recent[-1][2]: cause = '被咬'
        elif held: cause = '被叼入巢'
        elif (m := re.search(r'雨([\d.]+)', info)) and float(m[1]) > 0.5: cause = '雨'
        else: cause = '未归类'
        ctx = f'受击{[(h[0], h[2]) for h in recent]} 行为{prev[0]["beh"] if prev else "-"} 计划{prev[0]["plan"][:60] if prev else "-"}'
        o.add('死亡', True, t, t, f'{d["who"]} {cause} {info} {ctx}')
    dead = {d['who'] for d in deaths}
    for w, t in alive_last.items():
        if w not in dead and t < end - 10: o.add('死因', True, t, t, f'{w} 从日志消失、没有死亡事件')

    # 投掷：出手那拍的估算（CatThrow）对照实际投出；判了打中的，看落下时打没打中
    pending = {}
    for t, who, aim, rest in throws:
        m = re.search(r'核 向(\S+)/(\S+) 位差([\d.]+) 速差([\d.]+)', rest)
        if m and (m[1] != m[2] or float(m[3]) > 1 or float(m[4]) > 0.5): o.add('出手不符', True, t, t, f'{who} 向{aim} 估{m[1]} 实{m[2]} 位差{m[3]} 速差{m[4]}')
        if '核 估为不投' in rest: o.add('出手不符', True, t, t, f'{who} 向{aim} 估为不投却投了')
        if rest.startswith('距'): pending[who] = (t, aim, '判 节' in rest)
        elif who in pending:
            t0, aim0, judged = pending.pop(who)
            if judged and aim0 and not rest.startswith(f"命中{aim0} "): o.add('判中未中', True, t0, t, f'{who} 向{aim0} 判了打中，实际{rest.split(" 实 ")[0]}')

    # 没图的房：这些拍猫全交原版 AI
    nograph = collections.Counter(r['room'] for r in cats if not r['off'] and r['room'] and ('本房无图' in r['nav'] or ' 无图' in r['nav']))
    for room, n in nograph.most_common(): o.add('没图的房', True, 0, 0, f'{room} {n}行（每 2 拍一行）猫在这里没有导航图，按原版 AI 走')

    # 该吃没吃（和分配同一判据）：饿着的猫连续 hungry 拍没分到活，而它所在房有没被拿的食物
    present = collections.defaultdict(set)
    for t, item, room, held in food:
        if not held: present[(t // 200, room)].add(item)
    for who, rs in by.items():
        run = None
        for r in rs + [None]:
            idle = r is not None and r.get('hungry') == '1' and not r.get('job') and not r['off'] and present.get((r['t'] // 200, r['room']))
            if idle: run = run or r; last_r = r; continue
            if run and last_r['t'] - run['t'] >= LIM['hungry']:
                o.add('该吃没吃', True, run['t'], last_r['t'], f'{who} {run["room"]} 饿着没分到活 {last_r["t"] - run["t"]}拍 房里有 {" ".join(sorted(present[(run["t"] // 200, run["room"])]))}')
            run = None

    cam = [(int(r['frame']), r['cam']) for r in tick_rows if r.get('cam')]
    if cam:
        ch = changes(cam); n = collections.Counter(); ex = collections.defaultdict(list)
        for (fa, a), (fb, b), (fc, c) in zip(ch, ch[1:], ch[2:]):
            if a == c and fc - fb <= LIM['flash']:
                k = '房内换位' if a.split(':')[0] == b.split(':')[0] else '跨房'; n[k] += 1; ex[k].append(f'{fb}–{fc} {a}→{b}→{a}')
        print(f'== 镜头闪：切换 {len(ch) - 1} 次；闪 {dict(n) or 0}')
        for k, v in ex.items(): print(f'  {k} 帧 ' + '；'.join(v[:5]))
    else: print('== 镜头闪：ticks.csv 没有 cam 列')

    # 睡位：过夜只睡避难所和自建房的床（roomCap = ClanRooms.Capacity，每只 2 格地面）。取同房到了睡位的猫最多的那一拍，查是不是能睡的房、装不装得下
    asleep = collections.defaultdict(list)
    for c in cats:
        if c['sleep'] and not c['off']: asleep[(c['t'], c['room'])].append(c)
    best = {}
    for (t, room), g in asleep.items():
        if len(g) > len(best.get(room, (0, []))[1]): best[room] = (t, g)
    for room, (t, g) in best.items():
        cap = g[0]['cap']
        bad = '不是避难所或床' if not cap else f'装不下（容量{cap}）' if len(g) > cap else ''
        o.add('睡位', bool(bad), t, t, f'{room} {len(g)}只 {"/".join(c["who"] for c in g)} {bad or f"容量{cap}"}')
    o.show()
    print('== 到睡位：谁 房 格 起拍')
    for who, rs in by.items():
        for a, b in zip([None] + rs, rs):
            if b['sleep'] and not (a and a['sleep']): print(f'  {who} {b["room"]} {b["x"]},{b["y"]} {b["t"]}')
    ms = sorted(float(r['ms']) for r in tick_rows)
    if ms: print(f'== 性能：整拍 p99 {ms[int(len(ms) * .99)]:.1f}ms 最大 {ms[-1]:.1f}ms GC拍 {sum(1 for r in tick_rows if r["gc"] not in ("0", ""))}/{len(ms)}')
    parts = [k for k in ('cats', 'plan', 'snap', 'clans', 'lanes', 'life', 'think', 'press', 'drive', 'settle', 'rescue', 'worst') if tick_rows and k in tick_rows[0]]
    # 族群层 clans 在 ms 之外跑，按拍合计
    whole = lambda r: float(r['ms']) + (float(r['clans']) if 'life' in r else 0.0)
    for r in sorted(tick_rows, key=lambda r: -whole(r))[:20]:
        print(f'  拍{r["clock"]}（帧{r["frame"]}） {whole(r):.1f}ms ' + ' '.join(f'{k}{float(r[k]):.1f}' for k in parts) + f' 最慢猫{r.get("worstId", "-")} GC{r["gc"]} {r.get("cam", "")}')

    print('== 概况：进房')
    for who, rs in by.items():
        print(f'  {who} ' + ' '.join(f'{t}{v}' for t, v in changes([(r['t'], r['room']) for r in rs if r['room']])))
    print('== 概况：钻管道（次数，最久的一次 起拍+拍数）')
    for who, rs in by.items():
        ends = {a['t']: next((r['t'] for r in rs if r['t'] > a['t'] and r['room']), end) - a['t'] for a, b in zip(rs, rs[1:]) if a['room'] and not b['room']}
        if ends: t0 = max(ends, key=ends.get); print(f'  {who} {len(ends)} 次，最久 {t0}+{ends[t0]}')
    print('== 概况：领头猫钻管道出房那一刻，族人离他几格（房内管道不算）')
    prev = None
    for i, c in enumerate(heads):
        if prev and prev['room'] and not c['room'] and next((d['room'] for d in heads[i:] if d['room']), None) != prev['room']:
            same = [r for r in cats if r['t'] == prev['t'] and not r.get('head')]
            print(f'  {c["t"]} {prev["room"]} ' + ' | '.join(f'{r["who"]} 距{abs(r["x"] - prev["x"]) + abs(r["y"] - prev["y"])} {r["beh"]}' if r['room'] == prev['room'] and r['x'] is not None else f'{r["who"]} {r["room"] or "管"}' for r in same))
        prev = c
    print('== 概况：离屏（首次 → 末次）')
    for who, rs in by.items():
        off = [r for r in rs if r['off']]
        if off: print(f'  {who} {off[0]["t"]} {off[0]["room"]} 剩{off[0].get("unseen")} → {off[-1]["t"]} {off[-1]["room"]} 剩{off[-1].get("unseen")}')
    hold = collections.defaultdict(list)
    for who, rs in by.items():
        s = None
        for r in rs:
            f = any(h in FOOD for h in (r.get('grasp') or '').split('/')[:2])
            if f and s is None: s = r['t']
            if not f and s is not None: hold[who].append(r['t'] - s); s = None
    print('== 概况：攥着食物的时长', dict(hold))
    print('== 概况：被虫咬（起拍-末拍 在哪 剂量峰值；退避点换了几次）')
    for who, rs in by.items():
        ep, cur, flips, last = [], None, 0, None
        for r in rs:
            m = re.search(r'剂([\d.]+) 跟\d+ 咬(\d+)', r['worm'])
            bit, d = bool(m and int(m[2]) > 0), float(m[1]) if m else 0.0
            if cur and r['t'] - cur[1] > 60: ep.append(cur); cur = last = None
            if bit and cur is None: cur = [r['t'], r['t'], d, f"{r['x']},{r['y']}"]
            if not cur: continue
            cur[2] = max(cur[2], d)
            if bit: cur[1] = r['t']
            tg = re.search(r'目标档退避 目标(\S+)', r['nav'])
            if tg:
                flips += bool(last and tg[1] != last); last = tg[1]
        if cur: ep.append(cur)
        if ep: print(f'  {who} ' + ' '.join(f'[{a}-{b} 在{pos} 峰{pk:.2f}]' for a, b, pk, pos in ep) + f' 退避点换{flips}' + (' 死' if who in dead else ''))
    print('== 概况：事件', [f'{h[0]} {h[1]}←{h[2]}' for h in hits[:12]], [f'{d["t"]} {d["who"]} 死' for d in deaths], [f'{u[0]} 不可达 {u[1]}→{u[2]}' for u in unreach])

main()
