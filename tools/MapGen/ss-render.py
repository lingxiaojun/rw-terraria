# 重新渲染 SS 腐化房间清干净后的关卡图写进 mod/world/ss-rooms/<房间>_rwclean_<机位>.png：取官方关卡工程（tools/TileMaterials/fetch.py 下载），
# DaddyCorruption 特效强度清零（团块与蓝点都由它画出）、Dirt 地块换成同层邻格最多的材质，再用 Drizzle 渲染；地形与原版不一致的房间不出图。
# 范围是 ss-clean.py 生成了干净设置的房间；官方包里 SS 缺的房间（A13）取 wssr_ 版本并按游戏房间改地形。Drizzle：git clone --recursive https://github.com/PJB3005/Drizzle local/drizzle，
# Directory.Build.props 改 net8.0、LangVersion 12，dotnet run --project Drizzle.Transpiler -c Release，再 dotnet build Drizzle.ConsoleApp -c Release。
# 用法：python tools/MapGen/ss-render.py
import json, os, re, shutil, subprocess, sys
from collections import Counter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
GAME = os.path.join(re.search(r"<RainWorldDir>(.*?)</RainWorldDir>", open(os.path.join(ROOT, "LocalPaths.props"), encoding="utf-8").read()).group(1), "RainWorld_Data", "StreamingAssets")
PROJECTS = os.path.join(ROOT, "local", "TileMaterials", "editor-official")
DRIZZLE = os.path.join(ROOT, "local", "drizzle")
EXE = os.path.join(DRIZZLE, "Drizzle.ConsoleApp", "bin", "Release", "net8.0", "Drizzle.ConsoleApp.exe")
WORK = os.path.join(ROOT, "local", "ss-render")
OUT = os.path.join(ROOT, "mod", "world", "ss-rooms")
SUFFIX = "_rwclean"
ARCHIVE = "1wXg54y1X6gYFaRW1577GoW4qd68pNGfu"
# 改地形的房间里原工程没有、要照游戏图补的材质：依次铺 (材质, [矩形（游戏格，含端点）])，后铺的盖前铺的
FILL = {"SS_A13": [("Random Machines", [(13, 9, 23, 18), (36, 9, 47, 18)]), ("SuperStructure", [(15, 11, 21, 16), (38, 11, 47, 16)])]}


def clean_project(raw):
    sep = "\r\n" if "\r\n" in raw else "\r" if "\r" in raw else "\n"
    lines = raw.split(sep)
    fx = lines[2]
    m = re.search(r'#nm: "DaddyCorruption", #tp: "[^"]*", #crossScreen: \d+, #mtrx: ', fx)
    if m:
        depth, i = 0, m.end()
        while True:
            depth += fx[i] == "["
            depth -= fx[i] == "]"
            i += 1
            if depth == 0:
                break
        lines[2] = fx[:m.end()] + re.sub(r"-?\d+(\.\d+)?", "0", fx[m.end():i]) + fx[i:]
    tl = lines[1]
    w, h = map(int, re.search(r"#size: point\((\d+), (\d+)\)", lines[5]).groups())
    cells = list(re.finditer(r'\[#tp: "(\w+)", #data: ("(?:[^"]*)"|\[point\(\d+, \d+\)(?:, "[^"]*"|, \d+)\]|\d+)\]', tl))
    assert len(cells) == w * h * 3, (len(cells), w * h * 3)
    out, last = [], 0
    for idx, c in enumerate(cells):
        if c.group(1) != "material" or c.group(2) != '"Dirt"':
            continue
        x, y, l = idx // 3 // h, idx // 3 % h, idx % 3
        votes = Counter()
        for r in range(1, 6):
            for dx in range(-r, r + 1):
                for dy in range(-r, r + 1):
                    if 0 <= x + dx < w and 0 <= y + dy < h:
                        n = cells[((x + dx) * h + y + dy) * 3 + l]
                        if n.group(1) == "material" and n.group(2) != '"Dirt"':
                            votes[n.group(2)] += 1
            if votes:
                break
        out += [tl[last:c.start(2)], votes.most_common(1)[0][0] if votes else '"Random Machines"']
        last = c.end(2)
    lines[1] = "".join(out) + tl[last:]
    return sep.join(lines), bool(m)


def geometry(path):
    lines = open(path, encoding="utf-8", errors="ignore").read().splitlines()
    return lines[1].split("|")[0], lines[3], lines[11].rstrip("|")


def game_cells(room):
    g = open(os.path.join(GAME, "world", "ss-rooms", room.lower() + ".txt"), encoding="utf-8", errors="ignore").read().splitlines()
    w, h = map(int, g[1].split("|")[0].split("*"))
    return w, h, g[11].rstrip("|").split("|")


def split_lines(raw):
    sep = "\r\n" if "\r\n" in raw else "\r" if "\r" in raw else "\n"
    return raw.split(sep), sep


def offset(lines):
    return tuple(map(int, re.search(r"#extraTiles: \[(\d+), (\d+)", lines[5]).groups()))


def geo_table():
    """游戏房间文件一格（如 "0,6"）对应的工程几何（三层 [类型, [特征]]），从官方 SS 工程与游戏房间文件对照学来。"""
    table = {}
    for f in os.listdir(PROJECTS):
        room = f[3:-4]
        if not f.startswith("SS_SS_") or not os.path.exists(os.path.join(GAME, "world", "ss-rooms", room.lower() + ".txt")):
            continue
        lines, _ = split_lines(open(os.path.join(PROJECTS, f), encoding="latin-1", newline="").read())
        geo, (l, t) = json.loads(lines[0]), offset(lines)
        w, h, cells = game_cells(room)
        if len(geo) < w + l or len(geo[0]) < h + t:
            continue
        for x in range(w):
            for y in range(h):
                table.setdefault(cells[x * h + y], Counter())[json.dumps(geo[x + l][y + t])] += 1
    return table


def regeo(raw, room, table, force=()):
    """别的版本的工程（wssr_）改成游戏房间的地形：对不上的格换成对照表里该地形最常见的工程几何。"""
    lines, sep = split_lines(raw)
    geo, (l, t) = json.loads(lines[0]), offset(lines)
    w, h, cells = game_cells(room)
    for x in range(w):
        for y in range(h):
            want = table[cells[x * h + y]]
            if json.dumps(geo[x + l][y + t]) not in want or (x, y) in force:
                geo[x + l][y + t] = json.loads(want.most_common(1)[0][0])
    lines[0] = json.dumps(geo, separators=(", ", ": "))
    if room in FILL:
        for material, rects in FILL[room]:
            lines[1] = fill(lines[1], len(geo[0]), l, t, material, rects)
    return sep.join(lines)


def fill(tl, hh, l, t, material, rects):
    """第一层在这些矩形（游戏格，含端点）里铺成指定材质；压在矩形上的多格装饰连同它在别处的格一起清掉。"""
    cells = list(re.finditer(r'\[#tp: "(\w+)", #data: ("(?:[^"]*)"|\[point\((\d+), (\d+)\)(?:, "[^"]*"|, (\d+))\]|\d+)\]', tl))
    inside = {(x + l, y + t) for x0, y0, x1, y1 in rects for x in range(x0, x1 + 1) for y in range(y0, y1 + 1)}
    heads = set()
    for x, y in inside:
        c = cells[(x * hh + y) * 3]
        if c.group(1) == "tileHead":
            heads.add((x + 1, y + 1))
        elif c.group(1) == "tileBody" and c.group(5) == "1":
            heads.add((int(c.group(3)), int(c.group(4))))
    swap = {}
    for i, c in enumerate(cells):
        x, y, layer = i // 3 // hh, i // 3 % hh, i % 3
        if layer == 0 and (x, y) in inside:
            swap[i] = f'[#tp: "material", #data: "{material}"]'
        elif (layer == 0 and c.group(1) == "tileHead" and (x + 1, y + 1) in heads) or \
                (c.group(1) == "tileBody" and c.group(5) == "1" and (int(c.group(3)), int(c.group(4))) in heads):
            swap[i] = '[#tp: "default", #data: 0]'
    out, last = [], 0
    for i in sorted(swap):
        out += [tl[last:cells[i].start()], swap[i]]
        last = cells[i].end()
    return "".join(out) + tl[last:]


def wssr_project(room):
    """官方压缩包里 SS 没有的房间，用 World/wSS/wssr_<房间> 的版本（地形不同，需 regeo）。"""
    sys.path.insert(0, os.path.join(ROOT, "tools", "TileMaterials"))
    import zipfile, fetch
    remote = fetch.RemoteZip(f"https://drive.usercontent.google.com/download?id={ARCHIVE}&export=download&confirm=t", __import__("pathlib").Path(PROJECTS, "archive-cache"))
    with zipfile.ZipFile(remote) as z:
        name = f"LevelEditorProjects/World/wSS/wssr_{room[3:]}.txt"
        return z.read(name).decode("latin-1") if name in z.namelist() else None


def render(rooms):
    subprocess.run([EXE, "render"] + [os.path.join(WORK, r + SUFFIX + ".txt") for r in rooms], cwd=os.path.dirname(EXE), check=True, stdout=subprocess.DEVNULL)


os.makedirs(WORK, exist_ok=True)
for f in os.listdir(OUT):
    if re.search(SUFFIX + r"_\d+\.png$", f):
        os.remove(os.path.join(OUT, f))
rooms = sorted(f[: -len("_settings-rwclean.txt")].upper() for f in os.listdir(OUT) if f.endswith("_settings-rwclean.txt"))
jobs, rebuilt, table = [], {}, None
for room in rooms:
    project = os.path.join(PROJECTS, "SS_" + room + ".TXT")
    raw = open(project, encoding="latin-1", newline="").read() if os.path.exists(project) else wssr_project(room)
    if raw is None:
        print(room, "no project")
        continue
    if not os.path.exists(project):
        table = table or geo_table()
        rebuilt[room] = raw
        raw = regeo(raw, room, table)
    text, had = clean_project(raw)
    if not had:
        print(room, "no DaddyCorruption, original render kept")
        continue
    open(os.path.join(WORK, room + SUFFIX + ".txt"), "w", encoding="latin-1", newline="").write(text)
    jobs.append(room)
render(jobs)
levels = os.path.join(DRIZZLE, "Data", "Levels")
# regeo 后个别格的特征受邻格影响（如通道标记），对不上的格强制换成最常见几何再渲染一次
retry = []
for room in rebuilt:
    w, h, want = game_cells(room)
    got = open(os.path.join(levels, room + SUFFIX + ".txt"), encoding="utf-8", errors="ignore").read().splitlines()[11].rstrip("|").split("|")
    bad = {(i // h, i % h) for i, (a, b) in enumerate(zip(want, got)) if a != b}
    if bad:
        text, _ = clean_project(regeo(rebuilt[room], room, table, bad))
        open(os.path.join(WORK, room + SUFFIX + ".txt"), "w", encoding="latin-1", newline="").write(text)
        retry.append(room)
if retry:
    render(retry)
for room in jobs:
    if geometry(os.path.join(levels, room + SUFFIX + ".txt")) != geometry(os.path.join(GAME, "world", "ss-rooms", room.lower() + ".txt")):
        print(room, "geometry differs from the game room, skipped")
        continue
    cams = sorted(f for f in os.listdir(levels) if re.fullmatch(re.escape(room + SUFFIX) + r"_\d+\.png", f))
    for f in cams:
        shutil.copyfile(os.path.join(levels, f), os.path.join(OUT, f.lower()))
    print(room, len(cams), "cameras")
