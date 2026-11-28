# 生成裂隙空间房间 SB_RIFT（月亮领主的战场）写进 mod/world/sb-rooms/：从原版各区域房间里挖出悬空的实心块（连同地形与关卡图），拼成地面与三层浮台。
# 横向按 boss.json 的 arena.loop [余量, 周期] 回环：先拼一段周期宽的地形（越界的块绕回段首），再整段重复铺满房间。
# 用法：python tools/MapGen/rift-room.py
import json, os, re
from PIL import Image
import numpy as np

ROOT = os.path.join(os.path.dirname(__file__), "..", "..")
GAME = os.path.join(re.search(r"<RainWorldDir>(.*?)</RainWorldDir>", open(os.path.join(ROOT, "LocalPaths.props"), encoding="utf-8").read()).group(1), "RainWorld_Data", "StreamingAssets")
MARGIN, P = json.load(open(os.path.join(ROOT, "content", "monsters", "moon_lord", "boss.json"), encoding="utf-8"))["arena"]["loop"]
W, H = 2 * MARGIN + P, 160
CAMS = [(x, y) for y in range(H * 20 - 800, -1, -800) for x in range(0, W * 20 - 1399, 1400)]
OUT = os.path.join(ROOT, "mod", "world", "sb-rooms")

# (来源房间, 来源块所在外框 [x0, y0, x1, y1]（格，y 向上）, 放到段内的左端 x, 顶面 y)
FLOOR_TOP = 7
PIECES = [
    ("LF_E03", [190, 2, 223, 9], 0, FLOOR_TOP), ("LF_E04", [70, 2, 101, 11], 33, FLOOR_TOP), ("SH_B01", [39, 7, 65, 20], 64, FLOOR_TOP),
    ("LF_E03", [106, 2, 131, 11], 90, FLOOR_TOP), ("LF_E01", [201, 2, 219, 8], 115, FLOOR_TOP), ("CC_C10", [41, 9, 72, 15], 133, FLOOR_TOP),
    ("LF_E04", [70, 2, 101, 11], 164, FLOOR_TOP), ("LF_E01", [201, 2, 219, 8], 195, FLOOR_TOP),
    ("SI_A14", [2, 27, 20, 31], 16, 21), ("CC_A01", [8, 5, 26, 9], 68, 21), ("SH_D01", [168, 20, 184, 24], 121, 21), ("SH_A06", [16, 7, 31, 10], 171, 21),
    ("SI_D06", [33, 10, 60, 13], 29, 34), ("CC_B02", [23, 5, 37, 8], 96, 34), ("GW_E01", [156, 8, 178, 12], 147, 34),
    ("SI_A04", [17, 2, 30, 6], 10, 48), ("HI_B02", [13, 54, 25, 57], 66, 48), ("UW_TEST2", [3, 17, 16, 19], 127, 48), ("HI_C04", [12, 108, 27, 110], 178, 48),
]
SKY = (255, 255, 255)


def load(name):
    d = os.path.join(GAME, "world", name.split("_")[0].lower() + "-rooms")
    L = open(os.path.join(d, name.lower() + ".txt"), encoding="utf-8", errors="replace").read().split("\n")
    w, h = map(int, L[1].split("|")[0].split("*"))
    cells = L[11].split("|")[:-1]
    t = np.zeros((w, h), dtype=int)
    beams = np.zeros((w, h), dtype=int)  # 竖杆 1、横杆 2，按位存
    i = 0
    for x in range(w):
        for y in range(h - 1, -1, -1):
            f = cells[i].split(",")
            t[x, y] = int(f[0])
            beams[x, y] = ("1" in f[1:]) | ("2" in f[1:]) * 2
            i += 1
    level = Image.new("RGB", (w * 20, h * 20), SKY)
    for k, c in enumerate(L[3].split("|")):
        cx, cy = map(float, c.split(","))
        p = os.path.join(d, f"{name.lower()}_{k + 1}.png")
        if os.path.exists(p):
            level.paste(Image.open(p).convert("RGB"), (int(round(cx)), int(round(cy))))
    return t, beams, np.asarray(level).copy()


def component(t, box):
    """外框里最大的一块实心（含斜坡）连通区（不出框）。"""
    x0, y0, x1, y1 = box
    solid = (t == 1) | (t == 2)
    best, seen = [], set()
    for sx in range(x0, x1 + 1):
        for sy in range(y0, y1 + 1):
            if not solid[sx, sy] or (sx, sy) in seen:
                continue
            st, cells = [(sx, sy)], []
            seen.add((sx, sy))
            while st:
                a, b = st.pop()
                cells.append((a, b))
                for na, nb in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
                    if x0 <= na <= x1 and y0 <= nb <= y1 and solid[na, nb] and (na, nb) not in seen:
                        seen.add((na, nb))
                        st.append((na, nb))
            if len(cells) > len(best):
                best = cells
    return set(best)


def depth(px):
    r = px[..., 0].astype(int)
    return (np.where(r > 90, r - 90, r) - 1) % 30


band = np.zeros((P, H), dtype=int)
bbeam = np.zeros((P, H), dtype=int)
bimg = np.full((H * 20, P * 20, 3), 255, dtype=np.uint8)
cache = {}
for name, box, left, top in PIECES:
    if name not in cache:
        cache[name] = load(name)
    t, beams, lv = cache[name]
    sh = t.shape[1]
    comp = component(t, box)
    dx, dy = left - box[0], top - max(y for _, y in comp)
    # 块本身连同第一、二层画面；周围两格只留第一层（草、根、链子等挂件）
    ring = {(x + a, y + b) for x, y in comp for a in range(-2, 3) for b in range(-2, 3)}
    for sx, sy in ring:
        X, Y = (sx + dx) % P, sy + dy
        if not (0 <= sx < t.shape[0] and 0 <= sy < sh and 0 <= Y < H):
            continue
        inside = (sx, sy) in comp
        if not inside and t[sx, sy] in (1, 2):
            continue
        if inside:
            band[X, Y] = 1 if t[sx, sy] == 4 else t[sx, sy]
        if t[sx, sy] not in (1, 2, 4):
            bbeam[X, Y] |= beams[sx, sy]
        src = lv[(sh - 1 - sy) * 20:(sh - sy) * 20, sx * 20:(sx + 1) * 20]
        keep = ~np.all(src == 255, axis=-1) & (src[..., 0] > 0) & (depth(src) < (20 if inside else 10))
        px = src.copy()
        fx = (px[..., 1] == 1) | (px[..., 1] == 2)
        px[fx, 1] = px[fx, 2] = 0  # 原房间的特效色（彩色植物等）去掉，碎片保持黑色剪影
        bimg[(H - 1 - Y) * 20:(H - Y) * 20, X * 20:(X + 1) * 20][keep] = px[keep]

# 地面拉平：顶面低于 FLOOR_TOP 的连续几列（拼接缝、块里的凹坑）整段换成离它最近的一段同宽平整地面，连同其上两格的挂件画面
def floor_top(x):
    return max((y for y in range(FLOOR_TOP + 1) if band[x, y] in (1, 2)), default=-1)


flat = {x for x in range(P) if floor_top(x) == FLOOR_TOP}
holes = [x for x in range(P) if floor_top(x) != FLOOR_TOP]
runs = []
for x in holes:
    if runs and x == runs[-1][-1] + 1:
        runs[-1].append(x)
    else:
        runs.append([x])
rows = slice((H - FLOOR_TOP - 3) * 20, H * 20)
for run in runs:
    w = len(run)
    src = min((f for f in range(P) if all((f + i) % P in flat for i in range(w))), key=lambda f: min(abs(f - run[0]), P - abs(f - run[0])))
    for i, x in enumerate(run):
        sx = (src + i) % P
        band[x, :FLOOR_TOP + 1] = band[sx, :FLOOR_TOP + 1]
        bbeam[x, :FLOOR_TOP + 4] = bbeam[sx, :FLOOR_TOP + 4]
        bimg[rows, x * 20:(x + 1) * 20] = bimg[rows, sx * 20:(sx + 1) * 20]

cols = (np.arange(W) - MARGIN) % P
tiles = band[cols]
tbeam = bbeam[cols]
img = bimg[:, (cols[:, None] * 20 + np.arange(20)).ravel()]

os.makedirs(OUT, exist_ok=True)
cells = [str(tiles[x, y]) + (",1" if tbeam[x, y] & 1 else "") + (",2" if tbeam[x, y] & 2 else "") for x in range(W) for y in range(H - 1, -1, -1)]
cams = "|".join(f"{x},{H * 20 - 800 - y}" for x, y in CAMS)
lines = ["SB_RIFT", f"{W}*{H}|-1|0", "0.0*1.0|0|0", cams, "Border: Solid", "", "", "", "", "0", "", "|".join(cells) + "|", ""]
with open(os.path.join(OUT, "sb_rift.txt"), "w", newline="\n") as f:
    f.write("\n".join(lines))
with open(os.path.join(OUT, "sb_rift_settings.txt"), "w", newline="\n") as f:
    f.write("Template: NONE\nDangerType: None\nBkgDroneVolume: 0\nPalette: 31\nEffectColorA: 13\nEffects: \n")
full = Image.fromarray(img)
for i, (x, y) in enumerate(CAMS):
    full.crop((x, H * 20 - (y + 800), x + 1400, H * 20 - y)).save(os.path.join(OUT, f"sb_rift_{i + 1}.png"))
print("wrote", OUT)
