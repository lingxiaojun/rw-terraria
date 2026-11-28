# 全部房间的随机排布：读游戏导出的路径算连通，先放梯子和平台，再往走得到的空位放建筑，输出游戏内容和检查场景。
import glob, json, multiprocessing, os, random, re, sys
import numpy as np
from PIL import Image
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components, dijkstra

LAB = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(LAB))
OUT = os.path.expandvars(r"%TEMP%\rwterraria-autotest")
SCENES = REPO + "/local/CityGen/scenes"
AIR, SOLID, SLOPE, FLOOR = 0, 1, 2, 3
TALL = 60

ROOF = lambda w: 5 + (w * 5 + 19) // 20
# 建筑、变体、宽度范围、高度；flat 要铺在实地上，land 只放在地面上，wall 要贴墙，hang 要吊在头顶的实物上
S = {
    "棚屋·斜顶": dict(kind="hut", v=0, w=(5, 8), h=ROOF),
    "棚屋·平顶": dict(kind="hut", v=2, w=(5, 8), h=lambda w: 7),
    "棚屋·布篷": dict(kind="hut", v=3, w=(5, 7), h=lambda w: 6),
    "棚屋·高脚": dict(kind="hut", v=4, w=(5, 6), h=lambda w: 9 + (w * 5 + 19) // 20, land=True),
    "棚屋·靠墙": dict(kind="hut", v=5, w=(5, 6), h=lambda w: 5, wall=True),
    "棚屋·疏板斜": dict(kind="hut", v=6, w=(5, 8), h=ROOF),
    "棚屋·疏板平": dict(kind="hut", v=7, w=(5, 8), h=lambda w: 7),
    "作坊·炉棚": dict(kind="workshop", v=0, w=(6, 8), h=lambda w: max(ROOF(w), 8)),
    "作坊·露天": dict(kind="workshop", v=1, w=(6, 7), h=lambda w: 8),
    "作坊·靠墙": dict(kind="workshop", v=2, w=(6, 7), h=lambda w: max(ROOF(w), 8), wall=True),
    "作坊·双层": dict(kind="workshop", v=3, w=(6, 8), h=lambda w: 12, land=True),
    "摊位·斜顶": dict(kind="stall", v=0, w=(6, 8), h=ROOF),
    "摊位·平顶": dict(kind="stall", v=2, w=(6, 8), h=lambda w: 6),
    "摊位·布篷": dict(kind="stall", v=3, w=(6, 7), h=lambda w: 6),
    "广场·空地": dict(kind="plaza", v=0, w=(8, 13), h=lambda w: 4, flat=True),
    "广场·火塘": dict(kind="plaza", v=1, w=(8, 13), h=lambda w: 3, flat=True),
    "广场·议事台": dict(kind="plaza", v=2, w=(6, 9), h=lambda w: 6),
    "哨塔·木台": dict(kind="nest", v=0, w=(3, 4), h=lambda w: 6),
    "哨塔·塔楼": dict(kind="nest", v=1, w=(4, 6), h=lambda w: 14, land=True),
    "哨塔·带顶": dict(kind="nest", v=2, w=(4, 6), h=lambda w: 13, land=True),
    "哨塔·门楼": dict(kind="nest", v=4, w=(5, 8), h=lambda w: 9, land=True),
    "哨塔·吊篮": dict(kind="nest", v=5, w=(4, 6), h=lambda w: 10, hang=True),
    "图腾": dict(kind="totem", v=0, w=(2, 2), h=lambda w: 8),
    "料场·大": dict(kind="yard", v=-1, w=(9, 14), h=lambda w: 8, flat=True),
    "料堆": dict(kind="yard", v=-1, w=(5, 7), h=lambda w: 4, flat=True),
    "矛架": dict(kind="rack", v=0, w=(3, 3), h=lambda w: 4),
    "矛架·料": dict(kind="rack", v=1, w=(4, 5), h=lambda w: 4),
    "旗杆": dict(kind="flag", v=0, w=(2, 2), h=lambda w: 8),
    "旗杆·桩": dict(kind="flag", v=1, w=(2, 2), h=lambda w: 9),
    "灯杆": dict(kind="lamp", v=0, w=(2, 2), h=lambda w: 5),
    "灯杆·骨": dict(kind="lamp", v=1, w=(2, 2), h=lambda w: 5),
    "吊绳": dict(kind="rope", v=0),
    "平台": dict(kind="walkway", v=0),
}
ONCE = ("nest", "workshop", "plaza", "totem", "stall", "yard")
SMALL = ["矛架", "矛架·料", "灯杆", "灯杆·骨", "旗杆", "旗杆·桩"]
# 每类房间放什么：first 是必排的场子，pool 是其余建筑，per 是多少格落脚放一件，most 是上限
PROGRAM = {
    "聚落": dict(first=["广场·火塘", "广场·空地", "广场·议事台"], pool=["棚屋·疏板斜", "棚屋·疏板平", "棚屋·平顶", "棚屋·斜顶", "棚屋·布篷", "棚屋·高脚", "棚屋·靠墙", "作坊·炉棚", "作坊·露天", "作坊·靠墙", "作坊·双层", "摊位·布篷", "摊位·平顶", "摊位·斜顶", "哨塔·木台", "哨塔·塔楼", "哨塔·带顶", "哨塔·门楼", "哨塔·吊篮"] + SMALL, per=6, most=30, features=[["哨塔·木台", "哨塔·塔楼", "哨塔·带顶", "哨塔·门楼", "哨塔·吊篮"], ["作坊·炉棚", "作坊·露天", "作坊·靠墙", "作坊·双层"], ["棚屋·靠墙"], ["棚屋·高脚"]]),
    "料场": dict(first=["料场·大"], pool=["棚屋·斜顶", "棚屋·平顶", "棚屋·靠墙", "哨塔·木台", "哨塔·带顶", "哨塔·塔楼", "矛架", "灯杆", "旗杆"], per=10, most=12, features=[["哨塔·木台", "哨塔·带顶", "哨塔·塔楼"], ["棚屋·靠墙"]]),
    "外围": dict(first=["料堆"], pool=SMALL, per=25, most=5, link_exits=True),
}
TIERS = {
    "边远小集": ["LC_longslum", "LC_stripmallNEW"],
    "普通聚落": ["LC_A04", "LC_dome", "LC_junction", "LC_LAB02", "LC_LAB03", "LC_midlab", "LC_streets", "LC_tallSlums", "LC_templeentrance", "LC_tophall", "LC_toplab"],
    "料场": ["LC_fence", "LC_floorpipes"],
    "外围": ["LC_02A", "LC_A02", "LC_A05", "LC_betweenwalls", "LC_C03", "LC_corner", "LC_crash", "LC_deepslumsuh", "LC_downwards", "LC_eastdome", "LC_elevatorentrance", "LC_elevatorupper", "LC_LAB01", "LC_LAB04", "LC_LAB05", "LC_longori", "LC_mallentrance", "LC_S01", "LC_S05", "LC_slumtowers", "LC_templeshaft", "LC_topexit", "LC_topshaft", "LC_westdome"],
}
# 每房写进游戏的布局数；每组进游戏检查的套数；凑不齐无缺项的布局时最多试到第几个种子
LAYOUTS_PER_ROOM, CHECKED, SEED_LIMIT = 30, 3, 90
LADDER_MAX, HOOK_MAX = 60, 14
SPOT_MIN, JOIN_MAX, SQUARE_SKY, SQUARE_WIDE = 3, 16, 10, 9
PLANK_MAX, LEDGE_MIN, STUB, LAND_MIN, SLAB_MIN = 24, 3, 2, 3, 8


def program(n):
    return PROGRAM["料场" if n in TIERS["料场"] else "外围" if n in TIERS["外围"] else "聚落"]


class Room:
    """一间空房的事实：格子、遮挡、游戏导出的拾荒者路径。"""

    def __init__(s, n):
        d = json.load(open(f"{LAB}/facts/{n}.json"))
        z = np.load(f"{LAB}/facts/{n}.npz")
        s.name, s.w, s.h, s.cams = n, d["w"], d["h"], d["cams"]
        t = z["tiles"]
        s.t, s.V, s.open = t & 15, (t & 16) > 0, (t & 128) > 0
        s.near, s.mid = z["near"], z["mid"]
        s.air = s.t == AIR
        s.solid = (s.t == SOLID) | (s.t == SLOPE)
        s.keep = np.zeros_like(s.air)
        for _, x, y, _, _ in d["pipes"]:
            s.keep[max(0, y - 1):y + 2, max(0, x - 1):x + 2] = True
        s.floor = np.zeros_like(s.air)
        # 细管和薄板：格子上站得住，画面上放东西会浮空，画面里的缺口比格子宽，两侧各算一格
        s.thin = np.zeros_like(s.air)
        for y in range(1, s.h):
            below = s.t[y - 1]
            # 格子里有、画面上没画的实心块不算落脚处
            s.floor[y] = s.air[y] & ((below == SOLID) | (below == FLOOR)) & s.open[y] & (s.mid[y - 1] != 0)
            pipe = below == FLOOR
            s.thin[y] = pipe | np.roll(pipe, 1) | np.roll(pipe, -1)
        paths = json.load(open(f"{LAB}/facts/{n}.paths.json"))
        s.exits = [tuple(e) for e in paths["exits"]]
        e = np.array(paths["edges"]).reshape(-1, 4)
        s.edges = (e[:, 1] * s.w + e[:, 0], e[:, 3] * s.w + e[:, 2])

    def node(s, x, y):
        return y * s.w + x

    def clear(s, x0, x1, y0, y1):
        if x0 < 1 or x1 >= s.w - 1 or y0 < 1 or y1 >= s.h - 1:
            return False
        return not s.solid[y0:y1 + 1, x0:x1 + 1].any() and not s.keep[y0:y1 + 1, x0:x1 + 1].any() and (s.near[y0:y1 + 1, x0:x1 + 1] >= 0).all()

    def view(s, x0, x1, y0, y1):
        n = np.clip(s.near[y0:y1 + 1, x0:x1 + 1], 0, 1).mean(axis=1)
        wt = np.array([3, 3] + [1] * (len(n) - 2))[:len(n)]
        return float((n * wt).sum() / wt.sum()), float(np.clip(s.mid[y0:y1 + 1, x0:x1 + 1], 0, 1).mean())


def ladder_foot(t, x, d, reach):
    for k in range(d - 1, max(-1, d - 1 - reach), -1):
        if t[k, x] != AIR:
            return k if t[k, x] in (SOLID, SLOPE, FLOOR) else None
    return None


def link_cells(c):
    cells = [(c["y"] - 1, c["y"] + 3, c["a"], c["b"] + 1)]
    if c["kind"] == "trunk":
        cells.append((c["k"] + 1, c["y"], c["far"], c["far"] + 1))
        if c.get("land"):
            x0, x1, y = c["land"]
            cells.append((y - 1, y + 3, x0, x1 + 1))
    return cells


def link_tiles(c):
    a, b = c["ends"]
    left = a[0] <= (c["a"] + c["b"]) / 2
    row = [(x, c["y"]) for x in (range(c["a"], c["b"] + 1) if left else range(c["b"], c["a"] - 1, -1))]
    if c["kind"] == "bridge":
        return [[a] + row + [b]]
    i = row.index((c["far"], c["y"]))
    return [[a] + row[:i + 1] + [(c["far"], yy) for yy in range(c["y"] - 1, c["k"], -1)] + [b], row[i:]]


def link_items(c):
    probe = [list(c["ends"][0]), list(c["ends"][1])]
    item = lambda x0, x1, y, v, flip, **more: dict(name="平台", x=x0, y=y, w=x1 - x0 + 1, h=1, on="连接", flip=flip, deck=None, near=0.0, mid=0.0, cam=0, v=v, **more)
    if c["kind"] == "bridge":
        return [item(c["a"], c["b"], c["y"], 9, False, probe=probe)]
    out = [item(c["land"][0], c["land"][1], c["land"][2], 9, False)] if c.get("land") else []
    flip = c["side"] < 0
    # 游戏按变体和翻转定竖杆列，必须和这里算的是同一列
    drawn = (c["a"] + STUB if flip else c["b"] - STUB) if c["stub"] else c["a"] if flip else c["b"]
    assert drawn == c["far"], f"竖杆画在 x={drawn}，算的是 x={c['far']}"
    return out + [item(c["a"], c["b"], c["y"], 8 if c["stub"] else 7, flip, probe=probe)]


class Site:
    """一套布局的进行状态：新加的路、走得到的格、占用的格、已放的件。"""

    def __init__(s, r, rng):
        s.r, s.rng, s.placed, s.strings, s.done = r, rng, [], [], set()
        s.t = r.t.copy()
        s.used = np.zeros_like(r.air)
        s.pairs, s.main, s.walk, s.unlinked = [], None, None, []
        s.new = np.zeros_like(r.air)
        s.ladders = np.zeros_like(r.air)
        s.regions()
        entered = s.entered() & r.floor
        size = np.bincount(s.labels[entered], minlength=s.labels.max() + 1)
        tiles = np.argwhere(entered & (s.labels == size.argmax()))
        s.main = tuple(tiles[0][::-1].tolist()) if len(tiles) else r.exits[0]
        s.regions()

    def graph(s):
        r = s.r
        u, v = r.edges
        if s.pairs:
            p = np.array(s.pairs)
            u, v = np.concatenate((u, p[:, 0], p[:, 1])), np.concatenate((v, p[:, 1], p[:, 0]))
        return coo_matrix((np.ones(len(u)), (u, v)), shape=(r.w * r.h, r.w * r.h)).tocsr()

    def regions(s):
        r = s.r
        s.labels = connected_components(s.graph(), directed=True, connection="strong")[1].reshape(r.h, r.w)
        if s.main:
            s.walk = s.labels == s.labels[s.main[1], s.main[0]]

    def entered(s):
        r = s.r
        g, seen = s.graph(), np.zeros(r.w * r.h, dtype=bool)
        stack = [r.node(*e) for e in r.exits]
        while stack:
            n = stack.pop()
            if not seen[n]:
                seen[n] = True
                stack.extend(g.indices[g.indptr[n]:g.indptr[n + 1]].tolist())
        return seen.reshape(r.h, r.w)

    def open_col(s, col, d, y):
        r = s.r
        return 2 <= col < r.w - 2 and r.air[d, col] and r.clear(col, col, d, y + 2) and not s.used[d:y + 3, col].any()

    def options(s):
        r, out = s.r, []
        mine = r.open | s.new
        ys, xs = np.nonzero(mine)
        for x, y in zip(xs.tolist(), ys.tolist()):
            d = y - 1
            if d < 2 or y + 2 >= r.h:
                continue
            # 起点脚下是空的（杆子、柱边），平台要盖住这一格才算真的接上
            cover = s.t[d, x] == AIR and s.open_col(x, d, y)
            for side in (-1, 1):
                for w in range(1, PLANK_MAX + 1):
                    col = x + side * w
                    if not 2 <= col < r.w - 2:
                        break
                    if mine[y, col]:
                        if w > 1:
                            near = x if cover else x + side
                            far = col if s.t[d, col] == AIR and s.open_col(col, d, y) else col - side
                            out.append(dict(kind="bridge", a=min(near, far), b=max(near, far), y=y, ends=((x, y), (col, y)), cost=(w - 1) * 0.8))
                        break
                    if not s.open_col(col, d, y):
                        break
                    near = x if cover else x + side
                    a, b = min(near, col), max(near, col)
                    if b - a < 1 or r.view(a, b, d, y + 2)[0] >= 0.3:
                        continue
                    k = ladder_foot(s.t, col, d, LADDER_MAX)
                    if k is not None and d - k >= 2 and mine[k + 1, col] and not r.V[k + 1:y, col].any() and not s.used[k + 1:y, col].any() and (r.near[k + 1:d, col] < 0).mean() <= 0.5:
                        out.append(dict(kind="trunk", a=a, b=b, y=y, far=col, k=k, side=side, ends=((x, y), (col, k + 1)), cost=y - k - 1 + w))
                    for yy in range(d - 2, 2 if k is None else k + 1, -1):
                        if r.V[yy:y, col].any() or s.used[yy:y, col].any() or not r.air[yy, col]:
                            break
                        for nx in (col - 1, col + 1):
                            if mine[yy, nx] and s.open_col(col, yy - 1, yy):
                                away = col - nx
                                cols = ([nx] if s.t[yy - 1, nx] == AIR and s.open_col(nx, yy - 1, yy) else []) + [col]
                                cols += [col + away * i for i in range(1, LAND_MIN - len(cols) + 1)]
                                if all(s.open_col(q, yy - 1, yy) for q in cols):
                                    out.append(dict(kind="trunk", a=a, b=b, y=y, far=col, k=yy - 1, side=side, land=(min(cols), max(cols), yy), ends=((x, y), (nx, yy)), cost=y - yy + w + 2))
        return out

    def link(s, c):
        r = s.r
        c["stub"] = False
        if c["kind"] == "trunk":
            cols = [c["far"] + c["side"] * i for i in range(1, STUB + 1)]
            if all(s.open_col(q, c["y"] - 1, c["y"]) and not (r.open | s.new)[c["y"], q] for q in cols):
                c["a"], c["b"], c["stub"] = min(c["a"], *cols), max(c["b"], *cols), True
        for row0, row1, col0, col1 in link_cells(c):
            s.used[row0:row1, col0:col1] = True
        if c["kind"] == "trunk":
            s.ladders[c["k"] + 1:c["y"], c["far"]] = True
        for line in link_tiles(c):
            s.pairs += [(r.node(*p), r.node(*q)) for p, q in zip(line, line[1:]) if p != q]
            for x, y in line:
                s.new[y, x] = True
        s.t[c["y"] - 1, c["a"]:c["b"] + 1] = FLOOR
        if c.get("land"):
            s.t[c["land"][2] - 1, c["land"][0]:c["land"][1] + 1] = FLOOR
        s.placed += link_items(c)

    def connect(s, link_exits):
        r = s.r
        goals = [s.main] + (list(r.exits) if link_exits else [])
        for x0, x1, y in runs(r, r.open, LEDGE_MIN):
            spots = x0 + np.flatnonzero(r.floor[y, x0:x1 + 1])
            # 贴在墙上只有 1 格的横杆不算要去的地方
            if len(spots) and not (len(spots) == 1 and (r.t[y, spots[0] - 1] != AIR or r.t[y, spots[0] + 1] != AIR)):
                goals.append((int(spots[0]), y))
        for _ in range(JOIN_MAX):
            wanted = {int(s.labels[y, x]) for x, y in goals}
            if len(wanted) < 2:
                break
            best, price = None, 1e9
            for c in s.options():
                near, far = (int(s.labels[t[1], t[0]]) for t in c["ends"])
                cost = c["cost"] * s.rng.uniform(1, 1.15)
                if near != far and near in wanted and far in wanted and cost < price:
                    best, price = c, cost
            if best is None:
                break
            s.link(best)
            s.regions()
        s.unlinked = [g for g in goals if not s.walk[g[1], g[0]]]
        s.reached = sorted({g for g in goals if s.walk[g[1], g[0]] and g != s.main})
        s.used[:] = False
        for p in s.placed:
            s.used[p["y"] - 1, p["x"]:p["x"] + p["w"]] = True
        for x, y in zip(*np.nonzero(s.ladders)[::-1]):
            s.used[y, x] = True

    def free(s, x, x1, y, h):
        r = s.r
        if not r.clear(x, x1, y, y + h - 1) or s.used[y:y + h, x:x1 + 1].any():
            return False
        near, mid = r.view(x, x1, y, y + h - 1)
        return near < 0.3 and mid < 0.6

    def add(s, name, x, y, w, h, on, flip=None):
        p = dict(name=name, x=x, y=y, w=w, h=h, on=on, flip=s.rng.random() < 0.5 if flip is None else flip, deck=None, near=0.0, mid=0.0, cam=0)
        s.placed.append(p)
        s.used[y:y + h, x:x + w] = True
        if S[name]["kind"] in ONCE:
            s.done.add(S[name]["kind"])
        return p

    def spots(s):
        r = s.r
        decks = s.new & np.roll(s.t == FLOOR, 1, axis=0) & r.air
        ground = runs(r, r.floor & s.walk & ~s.used, SPOT_MIN)
        return [(x0, x1, y, "地面") for x0, x1, y in ground] + [(x0, x1, y, "平台面") for x0, x1, y in runs(r, decks & s.walk & ~r.floor & ~s.used, SPOT_MIN)]

    def wall_side(s, x, end, y):
        r = s.r
        sides = [(True, x - 1), (False, end + 1)]
        return next((flip for flip, c in s.rng.sample(sides, 2) if 0 <= c < r.w and r.solid[y:y + 4, c].sum() >= 3), None)

    def fits(s, name, x, end, y, on):
        st, r = S[name], s.r
        if st.get("land") and on != "地面":
            return False
        if st.get("wall") and s.wall_side(x, end, y) is None:
            return False
        if st.get("hang") and not all((r.solid[y + 10:y + 19, c] | r.V[y + 10:y + 19, c]).any() for c in (x, end)):
            return False
        return s.free(x, end, y, st["h"](end - x + 1)) and (on != "地面" or (r.floor[y, x:end + 1].all() and s.walk[y, x:end + 1].all() and footing(r, st, x, end, y)))

    def row(s, y, x0, x1, pool, on, most):
        out, x, seen = [], x0, set()
        while x <= x1 - 1 and len(out) < most:
            for name in sorted(s.rng.sample(pool, len(pool)), key=lambda c: S[c]["kind"] in ("rack", "flag", "lamp")):
                st = S[name]
                if st["kind"] in s.done and not (st["kind"] == "stall" and s.r.name in TIERS["边远小集"]) or st["kind"] in ("rack", "flag", "lamp") and st["kind"] in seen:
                    continue
                w = next((c for c in s.rng.sample(range(st["w"][0], st["w"][1] + 1), st["w"][1] - st["w"][0] + 1) if x + c - 1 <= x1 and s.fits(name, x, x + c - 1, y, on)), None)
                if w is None:
                    continue
                end = x + w - 1
                out.append(s.add(name, x, y, w, st["h"](w), on, flip=s.wall_side(x, end, y) if st.get("wall") else None))
                seen.add(st["kind"])
                x = end + s.rng.randint(1, 3)
                break
            else:
                x += 1
        return out

    def feature(s, names):
        for name in s.rng.sample(names, len(names)):
            st = S[name]
            found = [(x, w, y, on) for x0, x1, y, on in s.spots() for w in range(st["w"][0], st["w"][1] + 1) for x in range(x0, x1 - w + 2) if s.fits(name, x, x + w - 1, y, on)]
            if found:
                x, w, y, on = s.rng.choice(found)
                return s.add(name, x, y, w, st["h"](w), on, flip=s.wall_side(x, x + w - 1, y) if st.get("wall") else None)
        return None

    def square(s, names):
        shapes = [(n, w) for n in names for w in range(S[n]["w"][0], S[n]["w"][1] + 1)]
        spots = s.spots()
        for name, w in sorted(shapes, key=lambda c: (c[1] < SQUARE_WIDE, s.rng.random())):
            for x0, x1, y, on in sorted(spots, key=lambda b: b[1] - b[0] + s.rng.randint(0, 12), reverse=True):
                spare = x1 - x0 + 1 - w
                for x in sorted(range(x0, x0 + spare + 1), key=lambda c: abs(c - x0 - spare / 2) + s.rng.random() * 3):
                    if s.fits(name, x, x + w - 1, y, on):
                        s.add(name, x, y, w, S[name]["h"](w), on)
                        s.used[y:y + SQUARE_SKY, x:x + w] = True
                        return True
        return False


def wide_slab(r, c, y):
    x0, x1 = c, c
    while x0 > 0 and r.solid[y, x0 - 1]:
        x0 -= 1
    while x1 < r.w - 1 and r.solid[y, x1 + 1]:
        x1 += 1
    return r.solid[y, c] and x1 - x0 + 1 >= SLAB_MIN


def footing(r, st, x, x1, y):
    feet = (x, x + 1, x1 - 1, x1) if x1 - x >= 3 else (x, x1)
    if any(r.thin[y, c] or not (y < 2 or r.solid[y - 2:y, c].all() or wide_slab(r, c, y - 1)) for c in feet):
        return False
    return not st.get("flat") or not r.thin[y, (x + x1) // 2]


def runs(r, mask, n):
    out = []
    for y in range(1, r.h - 2):
        x = 1
        while x < r.w - 1:
            if mask[y, x]:
                x1 = x
                while x1 + 1 < r.w - 1 and mask[y, x1 + 1]:
                    x1 += 1
                if x1 - x + 1 >= n:
                    out.append((x, x1, y))
                x = x1 + 1
            else:
                x += 1
    return out


def ropes(r, rng, placed):
    found = []
    for y in range(6, r.h - 6):
        x = 2
        while x < r.w - 2:
            if not r.air[y, x] or not (r.solid[y, x - 1] and r.solid[y, x - 2]):
                x += 1
                continue
            x1 = x
            while x1 + 1 < r.w and r.air[y, x1 + 1]:
                x1 += 1
            w = x1 - x + 1
            if 8 <= w <= 40 and x1 + 2 < r.w and r.solid[y, x1 + 1] and r.solid[y, x1 + 2] and (r.near[y, x:x1 + 1] >= 0).all():
                k = ladder_foot(r.t, (x + x1) // 2, y, HOOK_MAX)
                low = k is not None and y - k < w // 5 + 8
                if not low and r.near[y, x:x1 + 1].clip(0, 1).mean() < 0.3 and not r.keep[y, x:x1 + 1].any():
                    found.append(dict(name="吊绳", x=x, y=y, w=w, h=1, on="井壁", flip=False, deck=None, near=0.0, mid=0.0, cam=0))
            x = x1 + 1
    hit = lambda a, b: not (a["x"] + a["w"] + 1 < b["x"] or b["x"] + b["w"] + 1 < a["x"] or a["y"] + a["h"] <= b["y"] - 1 or b["y"] + b["h"] <= a["y"] - 1)
    out = []
    for _ in range(1 if r.h <= 110 else 2):
        pool = [c for c in found if not any(hit(c, p) for p in placed) and all(abs(c["y"] - o["y"]) >= 20 for o in out)]
        if pool:
            out.append(rng.choice(pool))
    return out


def solve(r, seed):
    rng = random.Random(f"{r.name}/{seed}")
    prog = program(r.name)
    s = Site(r, rng)
    s.connect(prog.get("link_exits", False))
    found = s.square(prog["first"])
    spots = s.spots()
    most = min(prog["most"], sum(b[1] - b[0] + 1 for b in spots) // prog["per"] + 1)
    rng.shuffle(spots)
    made = [p for p in (s.feature(g) for g in prog.get("features", ())) if p]
    spots = s.spots()
    rng.shuffle(spots)
    for x0, x1, y, on in spots:
        room = most - len(made)
        if room > 0:
            made += s.row(y, x0, x1, prog["pool"], on, min(3, room))
    if prog is PROGRAM["聚落"] and "totem" not in s.done:
        for x0, x1, y, on in s.spots():
            if s.row(y, x0, x1, ["图腾"], on, 1):
                break
    placed = s.placed + s.strings
    for p in placed:
        if S[p["name"]]["kind"] not in ("walkway", "rope") and not s.walk[p["y"], p["x"]:p["x"] + p["w"]].all():
            raise AssertionError(f"{r.name} 种子{seed}：{p['name']} 落在走不到的地方")
    return dict(cams=list(range(len(r.cams))), placed=placed + (ropes(r, rng, placed) if r.h > TALL else []), miss=[] if found else [prog["first"][0].split("·")[0]], unlinked=[list(g) for g in s.unlinked], main=list(s.main), reached=[list(g) for g in s.reached])


def build_steps(lay):
    return [dict(type="building", kind=S[p["name"]]["kind"], tile=[p["x"], p["y"]], w=p["w"], variant=p.get("v", S[p["name"]]["v"]), flip=bool(p["flip"])) for p in lay["placed"]]


def shots(n):
    s = [{"type": "hideHud"}]
    for cam in range(len(json.load(open(f"{LAB}/facts/{n}.json"))["cams"])):
        s += [{"type": "camera", "index": cam}, {"type": "screenshot", "label": f"{n}-cam{cam}"}]
    return s


def probes(lay):
    pairs = [q for p in lay["placed"] if "probe" in p for q in (p["probe"], p["probe"][::-1])]
    pairs += [q for g in lay["reached"] for q in ([lay["main"], g], [g, lay["main"]])]
    return [{"type": "stairProbe", "from": a, "to": b} for a, b in pairs]


def scenario(name, room, steps):
    head = [{"type": "wake"}, {"type": "invulnerable"}, {"type": "scavLike", "value": 0.9}, {"type": "mapStyle", "value": 0}]
    json.dump({"name": name, "room": room, "vanilla": False, "expectMsc": True, "timeoutSec": 1500, "steps": head + steps}, open(f"{SCENES}/{name}.json", "w", encoding="utf8"), ensure_ascii=False, indent=1)


def move_room(n, first):
    return [] if first else [{"type": "developer", "travel": n}, {"type": "wait", "ticks": 40}]


def room_layouts(n):
    r = Room(n)
    good, poor, seen = [], [], set()
    for seed in range(1, SEED_LIMIT + 1):
        lay = solve(r, seed)
        key = json.dumps(lay["placed"], sort_keys=True)
        if key not in seen:
            seen.add(key)
            (poor if lay["miss"] else good).append(lay)
        if len(good) >= LAYOUTS_PER_ROOM:
            break
    return n, (good + poor)[:LAYOUTS_PER_ROOM]


def content_of(lay):
    return [dict(kind=S[p["name"]]["kind"], x=p["x"], y=p["y"], w=p["w"], variant=p.get("v", S[p["name"]]["v"]), flip=bool(p["flip"])) for p in lay["placed"]]


def write_content(n, lays):
    layouts = ",\n".join('  {"buildings": [\n' + ",\n".join("    " + json.dumps(b, ensure_ascii=False) for b in content_of(lay)) + "\n  ]}" for lay in lays)
    with open(f"{REPO}/content/city/{n.upper()}.json", "w", encoding="utf8", newline="\n") as f:
        f.write('{ "layouts": [\n' + layouts + "\n] }\n")


def write_scene(tier, all_lays):
    steps, first = [], None
    for n in TIERS[tier]:
        for i, lay in enumerate(all_lays[n][:CHECKED]):
            steps += move_room(n, first is None) + [{"type": "decorStage", "stage": 3, "clear": True}] + build_steps(lay)
            steps += [{"type": "residents", "fill": True, "clear": True, "ticks": 60}] + probes(lay) + (shots(n) if i == 0 else [])
            first = first or n
    if tier == "边远小集":
        steps += [{"type": "developer", "travel": "LC_FINAL"}, {"type": "wait", "ticks": 40}, {"type": "decorStage", "stage": 3}, {"type": "residents", "fill": True, "clear": True, "ticks": 60}] + shots("LC_FINAL")
    scenario(f"scav-gen-{tier}", first, steps)


def read_facts():
    src = OUT + "/city-facts"
    for p in glob.glob(src + "/*.paths.json"):
        n = os.path.basename(p)[:-11]
        os.replace(p, f"{LAB}/facts/{n}.paths.json")
    for p in glob.glob(src + "/LC_*.json"):
        d = json.load(open(p))
        n, w, h = d["room"], d["w"], d["h"]
        near, mid = np.full((h, w), -1.0), np.full((h, w), -1.0)
        for i in range(len(d["cams"])):
            a = np.fromfile(f"{src}/{n}_{i}.bin", dtype=np.uint8).reshape(h * 20, w * 20)
            shown, depth = a != 255, a & 63
            full = shown.reshape(h, 20, w, 20).all(axis=(1, 3))
            near = np.where(full, np.maximum(near, ((depth < 5) & shown).reshape(h, 20, w, 20).mean(axis=(1, 3))), near)
            mid = np.where(full, np.maximum(mid, ((depth < 10) & shown).reshape(h, 20, w, 20).mean(axis=(1, 3))), mid)
        np.savez_compressed(f"{LAB}/facts/{n}.npz", tiles=np.array(d["tiles"], dtype=np.int32).reshape(h, w), near=near.astype(np.float32), mid=mid.astype(np.float32))
        json.dump({k: d[k] for k in ("room", "w", "h", "gravity", "cams", "pipes")}, open(f"{LAB}/facts/{n}.json", "w"))


def stitch():
    os.makedirs(f"{REPO}/local/CityGen/shots", exist_ok=True)
    for tier in TIERS:
        by = {}
        for p in glob.glob(f"{OUT}/scav-gen-{tier}/*.png"):
            m = re.search(r"_(LC_\w+)-cam(\d+)\.png$", p)
            if m:
                by.setdefault(m[1], {})[int(m[2])] = p
        for n, cams in by.items():
            d = json.load(open(f"{LAB}/facts/{n}.json"))
            H = d["h"] * 20
            im = Image.new("RGB", (d["w"] * 20, H), (10, 10, 14))
            for cam, p in sorted(cams.items()):
                cx, cy = d["cams"][cam]
                im.paste(Image.open(p).convert("RGB"), (round(cx) + 17, round(H - 768 - cy) - 18))
            im.save(f"{REPO}/local/CityGen/shots/{n}.png")


if __name__ == "__main__":
    if sys.argv[1:] == ["facts"]:
        read_facts()
    elif sys.argv[1:] == ["shots"]:
        stitch()
    else:
        os.makedirs(SCENES, exist_ok=True)
        tiers = sys.argv[1:] or list(TIERS)
        with multiprocessing.Pool(12) as pool:
            made = dict(pool.map(room_layouts, [n for t in tiers for n in TIERS[t]]))
        for n, lays in made.items():
            if lays[0]["placed"]:
                write_content(n, lays)
            print(n, len(lays), "套", "有缺项" if lays[-1]["miss"] else "")
        for t in tiers:
            write_scene(t, made)
