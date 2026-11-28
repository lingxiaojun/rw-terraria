# 把雨世界各区域的分层地图重排成不重叠的单层图，写进 content/map-flat.json：同层且有管道相连的房间成一组、保持原版相对位置，组与组按"离原位近、管道短"逐个落位；区域再按 worldmap.json 的示意位置摆开、互相推到不重叠。
# 游戏里所有地图都照它摆房间；改了区域、房间或原版地图后重跑。用法：python tools/MapGen/map-flat.py
import json, math, os, re
import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
CONTENT = os.path.join(ROOT, "content")
SA = os.path.join(re.search(r"<RainWorldDir>(.*?)</RainWorldDir>", open(os.path.join(ROOT, "LocalPaths.props"), encoding="utf-8").read()).group(1), "RainWorld_Data", "StreamingAssets")
ROOTS = [os.path.join(SA, "mergedmods"), os.path.join(ROOT, "mod"), os.path.join(SA, "mods", "moreslugcats"), SA]
CELL, GAP, EDGE, REGION_GAP = 4, 2, 4, 300


def resolve(*parts):
    for root in ROOTS:
        p = os.path.join(root, "world", *parts)
        if os.path.exists(p):
            return p
    return None


def load_region(code):
    low = code.lower()
    png, txt, world, image = (resolve(low, f) for f in (f"map_{low}.png", f"map_{low}.txt", f"world_{low}.txt", f"map_image_{low}.txt"))
    if not (png and txt and world and image):
        return None
    listed, on = set(), False
    for line in open(world, encoding="utf-8", errors="replace"):
        line = line.strip()
        if line == "ROOMS": on = True
        elif line == "END ROOMS": on = False
        elif on and " : " in line: listed.add(line.split(" : ")[0].strip())
    a = np.asarray(Image.open(png).convert("RGB")).astype(np.int32)
    drawn = ~((a[..., 1] > 128) & (a[..., 0] == 0))
    ih, iw = drawn.shape
    H = ih // 3
    layers, links = {}, []
    for line in open(txt, encoding="utf-8", errors="replace"):
        line = line.strip()
        if line.startswith("Connection: "):
            f = line[12:].split(",")
            if len(f) == 8: links.append((f[0], f[1], int(f[2]), int(f[3]), int(f[4]), int(f[5])))
        elif ": " in line:
            name, rest = line.split(": ", 1)
            f = rest.split("><")
            if name in listed and len(f) >= 5: layers[name] = int(f[4])
    rooms = {}
    for line in open(image, encoding="utf-8", errors="replace"):
        if ": " not in line: continue
        name, rest = line.strip().split(": ", 1)
        if name not in layers: continue
        x0, y3, w, h = [int(v) for v in rest.split(",")]
        layer = layers[name]
        top = ih - (y3 + h)
        sy0, sy1 = max(ih - (layer + 1) * H, top), min(ih - layer * H, top + h)
        if not drawn[sy0:sy1, max(0, x0):min(iw, x0 + w)].any(): continue
        rooms[name] = dict(w=w, h=h, x=x0, y=y3 - layer * H, layer=layer)
    return dict(rooms=rooms, links=[l for l in links if l[0] in rooms and l[1] in rooms])


def islands(region):
    parent = {n: n for n in region["rooms"]}
    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    for a, b, *_ in region["links"]:
        if region["rooms"][a]["layer"] == region["rooms"][b]["layer"]: parent[find(a)] = find(b)
    groups = {}
    for n in region["rooms"]: groups.setdefault(find(n), []).append(n)
    return list(groups.values())


def flatten(region, groups):
    """逐组落位：已落位的房间占住网格，下一组在所有不重叠的位置里取"离原位近、管道短"的。"""
    rooms, links = region["rooms"], region["links"]
    xs = [r["x"] for r in rooms.values()]; ys = [r["y"] for r in rooms.values()]
    xe = [r["x"] + r["w"] for r in rooms.values()]; ye = [r["y"] + r["h"] for r in rooms.values()]
    pad = max(max(xe) - min(xs), max(ye) - min(ys)) // 2
    ox, oy = math.floor((min(xs) - pad) / CELL) * CELL, math.floor((min(ys) - pad) / CELL) * CELL
    W, Hh = (max(xe) + pad - ox) // CELL + 1, (max(ye) + pad - oy) // CELL + 1
    occ = np.zeros((Hh, W), np.float32)
    group_of = {n: i for i, g in enumerate(groups) for n in g}
    area = [sum(rooms[n]["w"] * rooms[n]["h"] for n in g) for g in groups]
    pos, placed = {}, set()

    def cells(r, x, y):
        return (x - ox) // CELL, (y - oy) // CELL, -((-(x + r["w"] - ox)) // CELL), -((-(y + r["h"] - oy)) // CELL)

    while len(placed) < len(groups):
        linked = {group_of[a if group_of[b] in placed else b] for a, b, *_ in links if (group_of[a] in placed) != (group_of[b] in placed)}
        gi = max(linked or (set(range(len(groups))) - placed), key=lambda i: area[i])
        g = groups[gi]
        gx = math.floor(min(rooms[n]["x"] for n in g) / CELL) * CELL
        gy = math.floor(min(rooms[n]["y"] for n in g) / CELL) * CELL
        foot = np.zeros((Hh, W), np.float32)
        fw = fh = 0
        for n in g:
            r = rooms[n]
            a, b, c, d = cells(r, r["x"] - gx + ox, r["y"] - gy + oy)
            foot[b:d, a:c] = 1
            fw, fh = max(fw, c), max(fh, d)
        hit = np.fft.irfft2(np.fft.rfft2(occ) * np.conj(np.fft.rfft2(foot)), s=occ.shape)
        yy, xx = np.mgrid[0:Hh, 0:W]
        dx, dy = xx * CELL + ox - gx, yy * CELL + oy - gy
        cost = np.hypot(dx, dy)
        n_links = 0
        for a, b, ax, ay, bx, by in links:
            if group_of[a] == gi and group_of[b] in placed: m, mx, my, o, px, py = a, ax, ay, b, bx, by
            elif group_of[b] == gi and group_of[a] in placed: m, mx, my, o, px, py = b, bx, by, a, ax, ay
            else: continue
            tx, ty = pos[o][0] + px - rooms[m]["x"] - mx, pos[o][1] + py - rooms[m]["y"] - my
            cost = cost + np.hypot(dx - tx, dy - ty)
            n_links += 1
        cost = cost / (1 + n_links)
        cost[(hit > 0.5) | (xx > W - fw) | (yy > Hh - fh)] = np.inf
        at = np.unravel_index(np.argmin(cost), cost.shape)
        mx, my = int(dx[at]), int(dy[at])
        for n in g:
            r = rooms[n]
            pos[n] = (r["x"] + mx, r["y"] + my)
            a, b, c, d = cells(r, *pos[n])
            occ[max(0, b - GAP):d + GAP, max(0, a - GAP):c + GAP] = 1
        placed.add(gi)
    return pos


def main():
    worldmap = json.load(open(os.path.join(CONTENT, "worldmap.json"), encoding="utf-8"))["regions"]
    codes = sorted(f[:-5] for f in os.listdir(os.path.join(CONTENT, "regions")) if f.endswith(".json"))
    out, boxes = {}, {}
    for code in codes:
        region = load_region(code)
        if not region or not region["rooms"]:
            print(code, "skipped"); continue
        rooms = region["rooms"]
        pos = flatten(region, islands(region))
        x0 = min(pos[n][0] for n in pos); y0 = min(pos[n][1] for n in pos)
        x1 = max(pos[n][0] + rooms[n]["w"] for n in pos); y1 = max(pos[n][1] + rooms[n]["h"] for n in pos)
        shift = (EDGE - x0, EDGE - y0)
        out[code] = {"size": [x1 - x0 + 2 * EDGE, y1 - y0 + 2 * EDGE],
                     "rooms": {n: [pos[n][0] + shift[0] - rooms[n]["x"], pos[n][1] + shift[1] - rooms[n]["y"]] for n in sorted(pos)}}
        boxes[code] = out[code]["size"]
        print(f"{code}: {len(rooms)} rooms, size {boxes[code]}")
    span = 1.2 * math.sqrt(sum((w + REGION_GAP) * (h + REGION_GAP) for w, h in boxes.values()))
    centre = {c: [worldmap.get(c, [.5, .5])[0] * span * 1.5, (1 - worldmap.get(c, [.5, .5])[1]) * span] for c in boxes}
    for _ in range(2000):
        moved = False
        for a in boxes:
            for b in boxes:
                if a >= b: continue
                px = (boxes[a][0] + boxes[b][0]) / 2 + REGION_GAP - abs(centre[a][0] - centre[b][0])
                py = (boxes[a][1] + boxes[b][1]) / 2 + REGION_GAP - abs(centre[a][1] - centre[b][1])
                if px <= 0 or py <= 0: continue
                moved = True
                i, p = (0, px) if px < py else (1, py)
                s = 1 if centre[a][i] >= centre[b][i] else -1
                centre[a][i] += s * p / 2; centre[b][i] -= s * p / 2
        if not moved: break
    for c in out: out[c]["at"] = [round(centre[c][0]), round(centre[c][1])]
    doc = {"_doc": "tools/MapGen/map-flat.py 生成，勿手改。rooms：房间在单层图上相对原版地图位置的位移（地图像素，y 向上）；size：区域单层图尺寸；at：世界图上区域中心（y 向上）。",
           "regions": out}
    path = os.path.join(CONTENT, "map-flat.json")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(doc, f, ensure_ascii=False, separators=(",", ":"))
        f.write("\n")
    print("wrote", path, os.path.getsize(path) // 1024, "KB")


main()
