# reachmap.py 地图.map 输出.png：画 reach 导出的地形和导航节点；节点按"从哪些门走得到"着色，黑色描边圈是门
import sys
from PIL import Image, ImageDraw

lines = open(sys.argv[1], encoding='utf-8').read().splitlines()
w, h, water = map(int, lines[0].split())
rows = lines[1:1 + h]
S = 8
img = Image.new('RGB', (w * S, h * S), (245, 245, 245))
d = ImageDraw.Draw(img)
fill = {'#': (90, 90, 90), '/': (140, 140, 140), '_': (170, 170, 170), 'O': (200, 160, 60), '|': (200, 200, 230)}
for r, row in enumerate(rows):
    for x, c in enumerate(row):
        y = r
        if c in fill:
            d.rectangle([x * S, y * S, x * S + S - 1, y * S + S - 1], fill=fill[c])
        elif h - 1 - r < water:
            d.rectangle([x * S, y * S, x * S + S - 1, y * S + S - 1], fill=(200, 225, 250))
colors = [(220, 40, 40), (40, 160, 40), (40, 80, 220), (200, 120, 0), (150, 40, 180), (0, 160, 160)]
doors = []
for l in lines[1 + h:]:
    p = l.split()
    if p[0] == 'DOOR':
        doors.append((int(p[1]), int(p[2])))
    elif p[0] == 'N':
        x, y, mask = int(p[2]), int(p[3]), p[4]
        hit = [i for i, m in enumerate(mask) if m == '1']
        col = (0, 0, 0) if not hit else tuple(sum(colors[i % 6][k] for i in hit) // len(hit) for k in range(3))
        cx, cy = x * S + S // 2, (h - 1 - y) * S + S // 2
        d.ellipse([cx - 2, cy - 2, cx + 2, cy + 2], fill=col)
for i, (x, y) in enumerate(doors):
    cx, cy = x * S + S // 2, (h - 1 - y) * S + S // 2
    d.ellipse([cx - 6, cy - 6, cx + 6, cy + 6], outline=(0, 0, 0), width=2)
    d.text((cx + 8, cy - 6), f'D{i}', fill=colors[i % 6])
img.save(sys.argv[2])
