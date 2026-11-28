#!/bin/bash
# 部族猫导航图：建图、检查、打包。用法见 README.md
H=$(cd "$(dirname "$0")"; pwd); R=$(cd "$H/../.."; pwd); S=$R/local/Clan/sim; work=$R/local/Clan/navcache; packs=$R/mod/navcache; test=$R/local/Clan/navtest
O=$S${B:+/b/$B}; [ -f $O/navkey ] || { echo "先编译 sim：bash tools/Clan/sim/sync.sh"; exit 1; }
nc=$S/gcache/nav_$(head -1 $O/navkey)
cmd=$1; shift

# 名单（每行"房名 房间文件字节数"）按大小分批，J 个进程用 mkdir 抢批，每批一条 save；SAVE、FAIL 行打到标准输出
save() {
  q=$(mktemp -d)
  PYTHONIOENCODING=utf-8 python - "$1" "$q" "$2" "${@:4}" <<'EOF'
import sys
rooms, q, n, want = sys.argv[1], sys.argv[2], int(sys.argv[3]), {r.upper() for r in sys.argv[4:]}
order = sorted((l.split() for l in open(rooms)), key=lambda r: -int(r[1]))
names = [r for r, _ in order if not want or r.split('_')[0] in want or r in want]
batches = sorted(((i, c, names[i:i + n]) for c in ('White', 'Gourmand', 'Slugpup') for i in range(0, len(names), n)), key=lambda b: b[0])
for k, (_, c, b) in enumerate(batches): open(f'{q}/{k:05d}', 'w').write(','.join(b) + ' ' + c + '\n')
print(len(names), '间', len(batches), '批', file=sys.stderr)
EOF
  work() {
    for b in $(ls $q | grep -v "\."); do
      mkdir $q/$b.got 2>/dev/null || continue
      read rs c < $q/$b; name=nav_$$_$b
      $H/sim/run.sh $name $envs -- save $rs $c
      grep -aE "^(SAVE|FAIL|   )" $S/runs/$name.txt; rm -f $S/runs/$name.txt
    done
  }
  for w in $(seq 1 $3); do work & done; wait; rm -rf $q
}

case $cmd in
build)
  log=$work/build.log; mkdir -p $work $packs
  $H/sim/run.sh nav_rooms_$$ -- rooms "$(cygpath -w $work/rooms.txt)"
  grep -a "^ROOMS" $S/runs/nav_rooms_$$.txt >> $log || { echo "导房间名单失败，见 $S/runs/nav_rooms_$$.txt"; exit 1; }
  rm -f $S/runs/nav_rooms_$$.txt
  echo "$(date +%T) 开始 $*" >> $log
  envs=NAVTHREADS=${T:-1} save $work/rooms.txt ${N:-12} ${J:-16} "$@" >> $log
  # 名单上已建好的图按区域（房名第一个 _ 之前）打成 区域.navpack，格式须同 NavStore.Unpack
  PYTHONIOENCODING=utf-8 python - "$work" "$nc" "$packs" >> $log <<'EOF'
import collections, os, re, struct, sys, time, zlib
work, nc, out = sys.argv[1:4]; regions = collections.defaultdict(list)
listed = {l.split()[0] for l in open(os.path.join(work, 'rooms.txt'))}
def columns(b):
    at, cols = 20, []
    while at < len(b):
        raw, z = struct.unpack_from('<ii', b, at); d = zlib.decompressobj(-15).decompress(b[at + 8:at + 8 + z])
        assert len(d) == raw; cols.append(d); at += 8 + z
    return cols
for f in sorted(os.listdir(nc)):
    if not f.endswith('.nav') or re.sub(r'_(White|Gourmand|Slugpup_pup)\.nav$', '', f) not in listed: continue
    b = open(os.path.join(nc, f), 'rb').read()
    regions[f.split('_')[0]].append((f[:-4].encode(), b[:4], b[4:20], columns(b)))
def name(k):
    n, s = len(k), b''
    while n >= 0x80: s += bytes([n & 0x7f | 0x80]); n >>= 7
    return s + bytes([n]) + k
for reg, items in regions.items():
    fmt, ncol = items[0][1], len(items[0][3]); assert all(f == fmt and len(c) == ncol for _, f, _, c in items)
    def blob(c): z = zlib.compressobj(9, zlib.DEFLATED, -15); return z.compress(b''.join(c)) + z.flush()
    blobs = [blob(c) for _, _, _, c in items]
    w = fmt + struct.pack('<i', len(items)) + b''.join(name(k) + h + struct.pack(f'<{ncol}ii', *map(len, c), len(d)) for (k, _, h, c), d in zip(items, blobs)) + b''.join(blobs)
    tmp = os.path.join(out, reg + '.navpack.tmp'); open(tmp, 'wb').write(w)
    os.replace(tmp, os.path.join(out, reg + '.navpack'))
    print(time.strftime('%T'), '打包', reg, len(items), '份', len(w), 'B')
for f in os.listdir(out):
    if f.endswith('.navpack') and f[:-8] not in regions: os.remove(os.path.join(out, f)); print('删掉名单外的', f)
open(os.path.join(out, 'navkey'), 'w').write(os.path.basename(nc.rstrip('/\\'))[4:] + '\n')   # 包都出自这个导航键，发版时核对
EOF
  echo "$(date +%T) 完" >> $log ;;
prebuild)
  l=$(mktemp); printf '%s 0\n' "$@" > $l; save $l 1 ${J:-2}; rm -f $l ;;
reach)
  mkdir -p $test; $H/sim/run.sh nav_reach_$$ REACHMAP="$(cygpath -w $test)" -- reach "$@"
  cat $S/runs/nav_reach_$$.txt; rm -f $S/runs/nav_reach_$$.txt
  m=$test/${1^^}_$2; [ -f $m.map ] && python $H/reachmap.py $m.map $m.png && echo "图：$m.png" ;;
upd|stress|quick)
  mkdir -p $test; w=$(cygpath -w $test)
  case $cmd in upd) set -- "$w" "$@" ;; stress) set -- "$@" "$w" ;; esac
  $H/sim/run.sh nav_${cmd}_$$ -- $cmd "$@"; cat $S/runs/nav_${cmd}_$$.txt; rm -f $S/runs/nav_${cmd}_$$.txt ;;
*) echo "命令：build [区域或房...] | prebuild 房... | reach 房 职业 | upd 房 职业 改动... | stress 房 秒数 每秒次数 | quick 房 改动..." ;;
esac
