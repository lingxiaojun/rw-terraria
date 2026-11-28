"""Read official level-editor projects and classify each diggable tile as masonry, metal or mixed."""
import re
from collections import Counter

import numpy as np

from rooms import TILE_SIZE


TOKEN = re.compile(r'"[^"]*"|#\w+|[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[Ee][+-]?\d+)?|[a-zA-Z_]\w*|[^\s]')
BLOCKS = {1, 2, 3, 4, 5}
RUNTIME_BLOCKS = (1, 2, 3)


class Lingo:
    def __init__(self, text):
        self.tokens = iter(TOKEN.findall(text))
        self.advance()

    def advance(self):
        token = getattr(self, "next", None)
        self.next = next(self.tokens, None)
        return token

    def expect(self, expected):
        if self.next != expected:
            raise ValueError(f"expected {expected!r}, got {self.next!r}")
        self.advance()

    def sequence(self, end):
        values = []
        while self.next != end:
            values.append(self.value())
            if self.next == end:
                break
            self.expect(",")
        self.advance()
        return values

    def value(self):
        token = self.advance()
        if token == "[":
            if self.next and self.next.startswith("#"):
                values = {}
                while self.next != "]":
                    key = self.advance()[1:].casefold()
                    self.expect(":")
                    values[key] = self.value()
                    if self.next == "]":
                        break
                    self.expect(",")
                self.advance()
                return values
            if self.next == ":":
                self.advance()
                self.expect("]")
                return {}
            return self.sequence("]")
        if token and token.startswith('"'):
            return token[1:-1]
        if token and token.startswith("#"):
            return token[1:]
        if token and self.next == "(":
            self.advance()
            return tuple(self.sequence(")"))
        if token and token[0] in "+-.0123456789":
            return float(token) if any(c in token for c in ".Ee") else int(token)
        if token and token[0].isalpha():
            return token
        raise ValueError(f"unexpected token {token!r}")


def parse_line(text):
    parser = Lingo(text)
    value = parser.value()
    if parser.next is not None:
        raise ValueError(f"extra token {parser.next!r}")
    return value


def tile_catalog(path):
    result = {}
    category = None
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        header = re.match(r'^\s*-\s*\[\s*"([^"]+)"', line)
        if header:
            category = header[1]
        else:
            name = re.search(r'#nm:\s*"([^"]+)"', line, re.IGNORECASE)
            if name:
                tags = re.search(r'#tags:\s*(\[[^\]]*\])', line, re.IGNORECASE)
                repeats = re.search(r'#repeatl:\s*(\[[^\]]*\])', line, re.IGNORECASE)
                result[name[1]] = dict(category=category,
                                       tags=parse_line(tags[1]) if tags else [],
                                       renderDepth=sum(parse_line(repeats[1])) if repeats else None)
    return result


def layer_descriptor(matrix, x, y, layer, default, catalog):
    cell = matrix[x][y][layer]
    kind, value = cell["tp"], cell.get("data")
    anchor = None
    if kind == "tileBody":
        if value is None:
            return dict(kind="unresolved")
        point, source_layer = value
        source_x, source_y = (int(v) - 1 for v in point)
        source_layer = int(source_layer) - 1
        if not (0 <= source_x < len(matrix) and 0 <= source_y < len(matrix[source_x])
                and 0 <= source_layer < len(matrix[source_x][source_y])):
            return dict(kind="unresolved")
        head = matrix[source_x][source_y][source_layer]
        if head["tp"] != "tileHead":
            return dict(kind="unresolved")
        anchor = (source_x, source_y, source_layer)
        kind, value = head["tp"], head.get("data")
    if kind == "tileHead" and value is not None:
        name = value[1]
        definition = catalog.get(name, {})
        return dict(kind="tile", name=name, category=definition.get("category"),
                    tags=definition.get("tags", []), renderDepth=definition.get("renderDepth"),
                    definition=value[0],
                    anchor=anchor or (x, y, layer))
    if kind == "default" or kind == "material" and value is not None:
        return dict(kind="material", name=value if kind == "material" else default)
    return dict(kind="unresolved")


def read_project(path, runtime, runtime_cameras, catalog, runtime_walls):
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    geometry = parse_line(lines[0])
    settings = parse_line(lines[1])
    matrix = settings["tlmatrix"]
    layout = parse_line(lines[5])
    source_cameras = parse_line(lines[6])["cameras"]
    left, top, right, bottom = layout["extratiles"]
    width, height = runtime.shape

    def camera_delta(x, y):
        if len(source_cameras) != len(runtime_cameras) or not source_cameras:
            return None
        return max(abs(before - after - offset * TILE_SIZE)
                   for author, current in zip(source_cameras, runtime_cameras)
                   for before, after, offset in zip(author, current, (x, y)))

    # Exports can trim a different border than the editor's display margin.
    # All cameras must agree on the same whole-tile translation.
    delta = camera_delta(left, top)
    if delta is not None and delta > 1:
        x, y = (round((before-after) / TILE_SIZE)
                for before, after in zip(source_cameras[0], runtime_cameras[0]))
        aligned = camera_delta(x, y)
        if aligned is not None and aligned <= 1:
            left, top = x, y
            right, bottom = len(geometry) - left - width, len(geometry[0]) - top - height
            delta = aligned
    if min(left, top, right, bottom) < 0 or (
            len(geometry) - left - right, len(geometry[0]) - top - bottom) != (width, height):
        raise ValueError("editor playable bounds do not match the installed room")
    if delta is None or delta > 1:
        raise ValueError("editor and installed camera coordinates do not align")
    source_kind = np.array([[column[y][0][0] for y in range(top, top + height)]
                            for column in geometry[left:left+width]])
    source_solid = np.isin(source_kind, list(BLOCKS))
    live_solid = np.isin(runtime, (1, 2))
    agreement = source_solid == live_solid
    # Source geometry 6 is a platform. Some exports also turn solid source art
    # into Floor; keep its real foreground provenance instead of reading the rear.
    agreement[runtime == 3] = np.isin(source_kind[runtime == 3], list(BLOCKS | {6}))
    entries = []
    for x, y in np.argwhere(np.isin(runtime, RUNTIME_BLOCKS)):
        x, y = int(x), int(y)
        sx, sy = x + left, y + top
        layers = [layer_descriptor(matrix, sx, sy, z, settings["defaultmaterial"], catalog) for z in range(3)]
        for z, tile in enumerate(layers):
            tile["terrain"] = geometry[sx][sy][z][0]
            tile["authoredType"] = matrix[sx][sy][z]["tp"]
            if "anchor" in tile:
                ax, ay, az = tile["anchor"]
                tile["anchor"] = [ax - left, ay - top, az]
        entries.append(dict(x=x, y=y, terrainType=int(runtime[x,y]), sourceSolid=bool(agreement[x, y]), layers=layers))
    # 中景墙：雨世界 wallbehind 格与实心格（挖开后背后也算墙）取编辑器第二层
    walls = [dict(x=int(x), y=int(y), layer=layer_descriptor(matrix, int(x) + left, int(y) + top, 1, settings["defaultmaterial"], catalog))
             for x, y in np.argwhere(runtime_walls | np.isin(runtime, (1, 2)))]
    return dict(width=width, height=height, crop=[left, top, right, bottom],
                sourceCameras=[[x - left*TILE_SIZE, y - top*TILE_SIZE] for x, y in source_cameras],
                maxCameraDelta=round(delta, 3) if delta is not None else None,
                solidMatches=int((live_solid & source_solid).sum()), runtimeSolid=int(live_solid.sum()),
                solidityDifferences=int((~agreement).sum()), entries=entries, walls=walls)


MATERIALS = {
    **dict.fromkeys(("Chaotic Stone", "Concrete", "Dirt", "Bricks", "3DBricks", "Ridge", "Temple Stone"), "masonry"),
}
TILE_GROUPS = {
    **dict.fromkeys(("Stone", "Temple Stone", "SU patterns"), "masonry"),
    **dict.fromkeys(("Metal", "Metal construction", "Special Pipes", "Pipes", "Ventilation",
                    "Small machine", "Machinery", "Machinery2", "Trains", "Plate"), "metal"),
}
MIXED_MATERIALS = {
    "Small Pipes": "程序生成的密集细管表面按管线和实体基体一起回收。",
    "Random Machines": "杂密的机械纹理按机件和基底各占一半的回收配方预览。",
    "BigMetal": "程序生成的面材。C04 中它经常落在以砖石为主的地形上，按带金属面层的基体预览。",
    "SuperStructure": "超结构面材可能覆盖面板和填充体，按混合料预览。",
}
EMPTY_TILES = {"empty", "emptyStl", "emptySbr"}
MIXED_TILES = {
    "Fat Beam": "横跨构件交界的粗梁按梁和周围基体一起回收。",
    "Tank Holder": "支座可能和墙体连在一起，按混合料预览。",
    **dict.fromkeys(("Skinny Beam", "Skinny Beam 2"), "源库标记为 nonSolid，可挖处按细梁和下方实体基体一起回收。"),
    "Big Metal Marked": "C04 的金属箱形面和周围砖石相连，按混合料预览。",
    **dict.fromkeys(("Water Chamber", "Water Chamber Top", "Water Chamber Bottom",
                    "Water Chamber Open R", "Water Chamber Open L",
                    "Inside Huge Pipe"), "管道或水腔内部按内衬和基体一起回收。"),
    "SuperStructure Leg": "大尺寸模板横跨斜撑和大片面板，按混合料预览。",
    **dict.fromkeys(("Thick Floor L", "Thick Floor R"), "厚地台包含面层和下方框架，按砖石为主、金属为辅预览。"),
}
NAMED_METAL = {
    "CircleSignBox", "Small Asian Sign", "Big Sign", "Mud Grates", "Big Wheel",
    "Tank Segment", "Tank Bottom Segment", "Tank Top Segment", "Tank Left Segment",
    "Tank Segment Horizontal", "five tile cylinder", "Harvester A", "Harvester B",
    "Harvester Arm B", "Harvester Arm Connector", "HAC End Piece", "Hose Relay B",
    "Light Post Upside down", "Zap Coil Hub", "Zap Coil Vert A", "Zap Coil Vert B",
}
FULL_TILE_UNITS = 4
NEIGHBORS = ((-1, 0), (1, 0), (0, -1), (0, 1))


def part_family(source):
    if source.get("category") == "Trains" and source.get("name") != "Train Rail":
        return "train-body"
    return source.get("name")


def exposed_metal_parts(room):
    """Measure connected parts, joining repeated templates and related vehicle pieces."""
    entries = {(e["x"], e["y"]): e for e in room["entries"]}
    pending = {point for point, e in entries.items()
               if e["sourceSolid"] and e["layers"][0]["kind"] == "tile"}
    result = {}
    while pending:
        start = pending.pop()
        family = part_family(entries[start]["layers"][0])
        component, queue = {start}, [start]
        for x, y in queue:
            for dx, dy in NEIGHBORS:
                point = x + dx, y + dy
                if point in pending and part_family(entries[point]["layers"][0]) == family:
                    pending.remove(point)
                    component.add(point)
                    queue.append(point)
        boundary = exposed = 0
        for x, y in component:
            for dx, dy in NEIGHBORS:
                point = x + dx, y + dy
                if point in component:
                    continue
                boundary += 1
                px, py = point
                if 0 <= px < room["width"] and 0 <= py < room["height"] and point not in entries:
                    exposed += 1
        for point in component:
            result[point] = (exposed, boundary)
    return result


def classify_metal(source, exposure):
    tags = source.get("tags", [])
    if (source.get("renderDepth") or 0) >= 20 and "nonSolid" not in tags:
        return "metal", "源构件的绘制深度跨前两层，按连续金属构件回收。"
    exposed, boundary = exposure
    if exposed * 2 > boundary:
        return "metal", f"连通构件组的外缘有 {exposed}/{boundary} 边朝向空位，按独立金属件回收。"
    evidence = "源库带 nonSolid 标签，且" if "nonSolid" in tags else ""
    return "mixed", (f"{evidence}连通构件组的外缘仅 {exposed}/{boundary} 边朝向空位，"
                     "整格按金属构件和连接的实体基体一起回收。")


def classify(entry, solids, width, height, pipe_bodies, exposure):
    if not entry["sourceSolid"]:
        return "unresolved", "编辑器与运行版在这一格的实心几何不同。"
    source = entry["layers"][0]
    kind, name, category = source["kind"], source.get("name"), source.get("category")
    if kind == "unresolved":
        return "unresolved", "前层图块没有可追溯的源构件记录。"
    if kind == "material":
        if name in ("Trash", "LargeTrash"):
            return "masonry", "松散废料填充。预览按可回收碎料归砖石，独立金属件另算。"
        if name in MIXED_MATERIALS:
            return "mixed", MIXED_MATERIALS[name]
        if name in MATERIALS:
            return MATERIALS[name], "按编辑器前层材质名判定。"
    if kind == "tile":
        if name in EMPTY_TILES:
            return "unresolved", "编辑器空图块覆盖了可挖几何，前层来源不足。"
        if name == "Tank Holder" and (entry["x"], entry["y"] + 1) in pipe_bodies:
            return "metal", "正下方接大圆筒管身，作为同一金属构件的顶件回收。"
        if name in MIXED_TILES:
            return "mixed", MIXED_TILES[name]
        if name in NAMED_METAL:
            return classify_metal(source, exposure)
        if category == "Thin Pipes":
            x, y = entry["x"], entry["y"]
            if name in ("Horizontal Pipe", "Horizontal Plain Pipe"):
                sides = ((x, y-1), (x, y+1))
            elif name in ("Vertical Pipe", "Vertical Plain Pipe"):
                sides = ((x-1, y), (x+1, y))
            else:
                sides = ()
            if sides and all(0 <= sx < width and 0 <= sy < height and (sx, sy) not in solids
                             for sx, sy in sides):
                return "metal", "细管横截面两侧都是空位，作为独立管段结算。"
            return "mixed", "相邻可挖实体或管段连接处按管线和基体一起回收。"
        if category in TILE_GROUPS:
            material = TILE_GROUPS[category]
            if material == "metal":
                return classify_metal(source, exposure)
            return material, "按编辑器中的明确构件类别判定。"
    if name:
        return "mixed", "有编辑器图块名，主材不明确，按混合料预览。"
    return "unresolved", "缺少可用于判定材料的前层来源。"


def classify_floor(entry):
    """Only recover the foreground platform; back-layer beams are not ingredients."""
    s=entry['layers'][0];kind,name,category=s['kind'],s.get('name'),s.get('category')
    if not entry['sourceSolid'] or kind=='unresolved' or name in EMPTY_TILES:
        return 'unresolved','地台前层来源不匹配或缺失，回退砖石；不把后层结构计入回收。'
    if kind=='material':
        if name in MATERIALS:return 'masonry','地台前层明确砖石铺材。'
        if name in ('BigMetal','Scaffolding'):return 'metal','地台前层金属面材／脚手架，回收该面而非实体填充。'
        return 'mixed','地台前层杂料／管线／机械铺材，按混合回收，不包含后层。'
    if kind=='tile':
        if TILE_GROUPS.get(category)=='masonry':return 'masonry','地台前层明确砖石构件。'
        metal_groups={'Metal','Metal construction','Plate','Pipes','Special Pipes','Thin Pipes','Ventilation','Machinery','Machinery2','Small machine','Trains','Crawl Holes','Crawl Spaces','Fences and grates','Wall wires','Pipish'}
        if category in metal_groups or name in NAMED_METAL:return 'metal','地台前层明确金属构件；不按其后方的实体或背景稀释。'
    return 'mixed','地台前层构件主材不完全明确，按混合回收。'


def classify_wall(source):
    """中景墙只定主材，不做构件连通分析；没有来源的格返回 None，沿用前层材质。"""
    kind, name, category = source["kind"], source.get("name"), source.get("category")
    if kind == "material":
        if name in MIXED_MATERIALS:
            return "machinery" if name == "Random Machines" else "mixed"
        return "masonry"
    if kind != "tile" or name in EMPTY_TILES:
        return None
    if name in MIXED_TILES:
        return "mixed"
    if name in NAMED_METAL or category == "Thin Pipes" or TILE_GROUPS.get(category) == "metal":
        return "metal"
    return "masonry" if TILE_GROUPS.get(category) == "masonry" else "mixed"


def full_tile_yield(material, name, units=FULL_TILE_UNITS):
    if material in ("masonry", "metal"):
        return {material: units}
    if material == "mixed":
        metal = 1 if units==2 else 2 if name == "Random Machines" else 1
        return {"masonry": units - metal, "metal": metal}
    return None


def classify_room(room):
    width, height = room["width"], room["height"]
    source_ids = {}
    sources, cells = [], []
    solid_entries=[e for e in room['entries'] if e.get('terrainType')!=3]
    solids = {(e["x"], e["y"]) for e in solid_entries}
    pipe_bodies = {(e["x"], e["y"]) for e in solid_entries
                   if e["sourceSolid"] and e["layers"][0].get("name") == "Big Pipe Vertical"}
    exposures = exposed_metal_parts({**room,'entries':solid_entries})
    instances = Counter()
    totals = Counter()
    for entry in room["entries"]:
        floor=entry.get('terrainType')==3
        material, reason = classify_floor(entry) if floor else classify(entry, solids, width, height, pipe_bodies,
                                    exposures.get((entry["x"], entry["y"]), (0, 0)))
        top = entry["layers"][0]
        key = (top["kind"], top.get("name"), top.get("category"), material, reason)
        if key not in source_ids:
            source_ids[key] = len(sources)
            sources.append(dict(zip(("kind", "name", "category", "material", "reason"), key),
                                yieldPerFullTile=full_tile_yield(material, top.get("name"),2 if floor else 4),
                                terrainType=3 if floor else 1,
                                tags=top.get("tags", []), renderDepth=top.get("renderDepth")))
        anchor = top.get("anchor")
        if anchor is not None:
            instances[tuple(anchor)] += 1
        cells.append([entry["x"], entry["y"], source_ids[key], anchor])
        totals[material] += 1
    return dict(width=width, height=height, sources=sources,
                totals=dict(totals), cells=cells,
                instances={",".join(map(str, anchor)): count for anchor, count in instances.items()})
