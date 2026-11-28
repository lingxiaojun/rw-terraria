# 生成 SS 腐化清干净后的房间设置写进 mod/world/ss-rooms/<房间>_settings-rwclean.txt。范围是原版（White）里有菌球、垂管、压暗、
# 长腿死体或孢子的房间；以原版设置为底（不用 DLC 数据），结算过滤器后去掉腐化物件与孢子，重力特效沿用原版（稳定由 SS_D05 清完触发）。
# 同时写 <房间>_rotspecks.txt：房间贴图里带效果色 B（腐化蓝点）像素的格号（x + y × 格宽，y 向上），喷枪喷过的格去色变灰。
# 用法：python tools/MapGen/ss-clean.py
import math, os, re
import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(__file__), "..", "..")
GAME = os.path.join(re.search(r"<RainWorldDir>(.*?)</RainWorldDir>", open(os.path.join(ROOT, "LocalPaths.props"), encoding="utf-8").read()).group(1), "RainWorld_Data", "StreamingAssets")
VANILLA = os.path.join(GAME, "world", "ss-rooms")
OUT = os.path.join(ROOT, "mod", "world", "ss-rooms")
ROT_OBJECTS = {"Corruption", "PassiveCorruption", "CorruptionTube", "CorruptionDarkness", "StuckDaddy"}
GRAVITY = {"ZeroG", "BrokenZeroG"}
# LAB 房间的调色板与光效照未感染的同模板房间：圆洞类照 LAB9，网格类照 LAB13
TWINS = {"ss_lab3": "ss_lab9", "ss_lab5": "ss_lab9", "ss_lab11": "ss_lab9",
         "ss_lab2": "ss_lab13", "ss_lab4": "ss_lab13", "ss_lab10": "ss_lab13", "ss_lab12": "ss_lab13"}
LOOK = ("Palette: ", "FadePalette: ")


def entries(line):
    return [e for e in line.split(": ", 1)[1].split(", ") if e.strip()]


def effect_name(e):
    return e.split("-", 1)[0]


def inline_template(lines):
    """腐化模板带孢子和溺水氛围音：把模板里房间没写的设置与特效抄进房间，再断开继承。"""
    name = next((l.split(": ", 1)[1] for l in lines if l.startswith("Template: ")), "NONE")
    if name == "NONE":
        return lines
    template = open(os.path.join(GAME, "world", "ss", name.lower() + ".txt"), encoding="utf-8").read().splitlines()
    keys = {l.split(": ", 1)[0] for l in lines if ": " in l}
    lines = ["Template: NONE" if l.startswith("Template: ") else l for l in lines]
    lines += [l for l in template if ": " in l and l.split(": ", 1)[0] not in keys | {"Effects", "AmbientSounds"}]
    fx_line = next((l for l in lines if l.startswith("Effects: ")), None)
    fx = entries(fx_line) if fx_line else []
    fx += [e for e in next((entries(l) for l in template if l.startswith("Effects: ")), []) if effect_name(e) not in {effect_name(x) for x in fx}]
    return [l for l in lines if not l.startswith("Effects: ")] + ["Effects: " + "".join(e + ", " for e in fx)]


def active_objects(lines, timeline):
    """PlacedObjects 按时间线结算过滤器（过滤器圈内、不对该时间线开放的物件不生成）。"""
    line = next((l for l in lines if l.startswith("PlacedObjects: ")), None)
    objs = [e.split("><") for e in entries(line)] if line else []
    filters = []
    for o in objs:
        if o[0] != "Filter":
            continue
        d = o[3].split("~")
        if d[4].isdigit():
            raise SystemExit(f"old-style filter: {o}")
        if timeline in d[4].split("|"):
            filters.append((float(o[1]), float(o[2]), math.hypot(float(d[0]), float(d[1]))))
    return [o for o in objs if o[0] != "Filter" and not any(math.hypot(float(o[1]) - x, float(o[2]) - y) < r for x, y, r in filters)]


def rotten(vanilla_lines):
    lines = inline_template(vanilla_lines)
    fx = next((entries(l) for l in lines if l.startswith("Effects: ")), [])
    return any(o[0] in ROT_OBJECTS for o in active_objects(lines, "White")) or any(effect_name(e) == "CorruptionSpores" for e in fx)


def clean(vanilla_lines, twin_lines=None):
    lines = inline_template(vanilla_lines)
    vanilla_fx = next((entries(l) for l in lines if l.startswith("Effects: ")), [])
    if twin_lines:
        lines = [l for l in lines if not l.startswith(LOOK + ("Effects: ",))] + [l for l in twin_lines if l.startswith(LOOK + ("Effects: ",))]
    out = []
    for line in lines:
        if line.startswith("Effects: "):
            fx = [e for e in entries(line) if effect_name(e) not in GRAVITY and effect_name(e) != "CorruptionSpores"]
            fx += [e for e in vanilla_fx if effect_name(e) in GRAVITY]
            line = "Effects: " + "".join(e + ", " for e in fx)
        elif line.startswith("PlacedObjects: "):
            kept = [o for o in active_objects([line], "White") if o[0] not in ROT_OBJECTS]
            line = "PlacedObjects: " + "".join("><".join(o) + ", " for o in kept)
        out.append(line)
    return out


def specks(room):
    """关卡图像素 G 低两位为 2、B 非零（效果色 B）的格。机位与格的 y 都按雨世界向上换算。"""
    lines = open(os.path.join(VANILLA, room + ".txt"), encoding="utf-8").read().splitlines()
    w, h = (int(v) for v in lines[1].split("|")[0].split("*"))
    cells = set()
    for k, c in enumerate(lines[3].split("|")):
        png = os.path.join(VANILLA, f"{room}_{k + 1}.png")
        if not os.path.exists(png):
            continue
        a = np.array(Image.open(png).convert("RGB")).astype(int)
        cx, cy = float(c.split(",")[0]), h * 20 - 800 - float(c.split(",")[1])
        py, px = np.nonzero((a[:, :, 1] % 4 == 2) & (a[:, :, 2] > 0) & (a[:, :, 2] < 255))
        tx, ty = ((cx + px) // 20).astype(int), ((cy + a.shape[0] - 1 - py) // 20).astype(int)
        ok = (tx >= 0) & (ty >= 0) & (tx < w) & (ty < h)
        cells.update((tx[ok] + ty[ok] * w).tolist())
    return sorted(cells)


os.makedirs(OUT, exist_ok=True)
for f in os.listdir(OUT):
    if f.endswith("_settings-rwclean.txt") or f.endswith("_rotspecks.txt"):
        os.remove(os.path.join(OUT, f))
rooms = re.findall(r"^(SS_\w+)\s*:", open(os.path.join(GAME, "world", "ss", "world_ss.txt"), encoding="utf-8").read(), re.M)
for room in sorted({r.lower() for r in rooms}):
    path = os.path.join(VANILLA, room + "_settings.txt")
    if not os.path.exists(path):
        continue
    vanilla = open(path, encoding="utf-8").read().splitlines()
    if not rotten(vanilla):
        continue
    with open(os.path.join(OUT, room + "_settings-rwclean.txt"), "w", encoding="utf-8", newline="\n") as w:
        twin = open(os.path.join(VANILLA, TWINS[room] + "_settings.txt"), encoding="utf-8").read().splitlines() if room in TWINS else None
        w.write("\n".join(clean(vanilla, twin)) + "\n")
    cells = specks(room)
    if cells:
        with open(os.path.join(OUT, room + "_rotspecks.txt"), "w", encoding="utf-8", newline="\n") as w:
            w.write(".".join(map(str, cells)) + "\n")
    print(room, len(cells), "speck tiles")
