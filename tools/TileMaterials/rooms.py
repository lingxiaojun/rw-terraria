"""Installed Rain World rooms and the region material packs the game reads."""
import json
import os
import re
import struct
import tempfile
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TILE_SIZE = 20
PNG_NAME = re.compile(r"(.+)_(\d+)\.png", re.IGNORECASE)
PACK_MAGIC = b"RWMP"


def streaming_assets():
    props = (ROOT / "LocalPaths.props").read_text(encoding="utf-8")
    return Path(re.search(r"<RainWorldDir>(.*?)</RainWorldDir>", props).group(1), "RainWorld_Data", "StreamingAssets")


# 房间文件的格子和机位都从左上角开始，Y 向下。
def read_geometry(txt):
    with open(txt, encoding="utf-8", errors="ignore") as file:
        lines = file.read().splitlines()
    w, h = (int(v) for v in lines[1].split("|")[0].split("*"))
    cams = [tuple(float(v) for v in c.split(",")) for c in lines[3].split("|")]
    cells = [tuple(map(int, cell.split(","))) for cell in lines[11].rstrip("|").split("|")]
    walls = np.array([6 in cell[1:] for cell in cells]).reshape(w, h)
    return np.array([cell[0] for cell in cells]).reshape(w, h), cams, walls


def in_scope(region, name, regions):
    if region != "GATES":
        return region in regions
    # Gates is a shared asset folder, not a playable region. Keep boundary gates
    # even when their far side is closed; their room is still entered from here.
    parts = name.upper().split("_")
    return len(parts) < 3 or parts[0] != "GATE" or bool(set(parts[1:3]) & regions)


def index_rooms(assets, all_regions=False):
    """(region, ROOM) -> geometry txt; default scope is game.json's regions."""
    regions = None if all_regions else set(json.loads((ROOT / "content/game.json").read_text(encoding="utf-8"))["regions"])
    roots = [assets / "mods" / mod for mod in ("moreslugcats", "watcher")] + [assets, assets / "mergedmods"]
    rooms = {}
    for root in roots:
        for folder in sorted((root / "world").glob("*")):
            if not folder.is_dir() or not (folder.name.endswith("-rooms") or folder.name == "gates"):
                continue
            region = folder.name.removesuffix("-rooms").upper()
            if regions is not None and region != "GATES" and region not in regions:
                continue
            names = {m[1] for png in folder.glob("*.png") if (m := PNG_NAME.fullmatch(png.name))}
            for name in names:
                geometry = folder / (name + ".txt")
                if geometry.is_file() and (regions is None or in_scope(region, name, regions)):
                    rooms[(region, name.upper())] = geometry
    return rooms


# Pack: "RWMP", uint32 count, count x (uint8 key length, ASCII key, uint32 offset, uint32 size), then the RWM1 blobs.
# Key is the room name, optionally ".<geometry hash>"; one pack per room-name prefix, as the game resolves room folders.
def pack_name(room):
    return room.split("_")[0].upper() + ".rwmpack"


def read_pack(path):
    if not path.is_file():
        return {}
    b = path.read_bytes()
    if b[:4] != PACK_MAGIC:
        raise ValueError(f"{path}: not a material pack")
    entries, pos = {}, 8
    for _ in range(struct.unpack_from("<I", b, 4)[0]):
        n = b[pos]
        offset, size = struct.unpack_from("<II", b, pos + 1 + n)
        entries[b[pos + 1:pos + 1 + n].decode("ascii")] = b[offset:offset + size]
        pos += 9 + n
    return entries


def write_pack(path, entries):
    keys = sorted(entries)
    offset = 8 + sum(9 + len(k) for k in keys)
    index, data = bytearray(), bytearray()
    for k in keys:
        index += bytes([len(k)]) + k.encode("ascii") + struct.pack("<II", offset + len(data), len(entries[k]))
        data += entries[k]
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as file:
        file.write(PACK_MAGIC + struct.pack("<I", len(keys)) + index + data)
    os.replace(file.name, path)
