# compose.py 帧目录 输出.mp4 [倍速，默认 2]：f0000.png 起的逐拍截图按倍速合成 40 帧/秒视频；缺号的帧（渲染跟不上）沿用上一张；顺带打出每拍耗时概况
import sys, os, subprocess, csv, statistics
src, out = sys.argv[1], sys.argv[2]; speed = float(sys.argv[3]) if len(sys.argv) > 3 else 2.0
ticks = list(csv.DictReader(open(os.path.join(src, 'ticks.csv'))))
have = {int(f[1:-4]) for f in os.listdir(src) if f.startswith('f') and f.endswith('.png')}
lst = os.path.join(src, 'list.txt'); last = None
with open(lst, 'w') as f:
    for t in ticks:
        n = int(t['frame']); last = n if n in have else last
        if last is not None: f.write(f"file 'f{last:04d}.png'\nduration {0.025 / speed}\n")
subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0', '-i', lst, '-vf', 'fps=40,scale=trunc(iw/2)*2:trunc(ih/2)*2', '-pix_fmt', 'yuv420p', out], check=True)
ms = [float(t['ms']) for t in ticks]
print(f"{out}：{len(ticks)} 拍，每拍中位 {statistics.median(ms):.1f} ms，最慢 {max(ms):.0f} ms，超过 100 ms {sum(m > 100 for m in ms)} 拍（其中带 GC {sum(float(t['ms']) > 100 and t['gc'] != '0' for t in ticks)}）")
