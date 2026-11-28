#!/bin/bash
# ab.sh：改动前后对比。两边读同一份图（KEYS="导航键 虫键"，缺省取 sync.sh 主构建的键；改了图的格式或内容时给 KEYS_NEW=own，新版用自己的键，图先用 B=new nav.sh prebuild 建）
#   ab.sh base            动手前：给主仓库源码拍快照，编成 b/base
#   ab.sh new 文件...      以 b/base 的源码为底、换上主仓库里这些文件（相对仓库根；.patch 结尾的按 patch -p1 打上，文件里混有别人的改动时用），编成 b/new
#   ab.sh same [场景...]   两边跑场景（同步、逐拍可复现，种子同 scen.sh）和 CAVE12 局面，抹掉计时后逐行比对
#   ab.sh time            等机器空闲，两边交替各跑两遍，取快的出耗时表
H=$(cd "$(dirname "$0")"; pwd); R=$(cd "$H/../../.."; pwd); D=$R/local/Clan/sim; RUNS=$D/runs
KEYS=${KEYS:-$(echo $(head -2 $D/navkey))}; cmd=$1; shift
cache=$D/scache/nav_${KEYS%% *}
CAVE="OE_CAVE12 SmallCentipede,75,45;SmallCentipede,73,46;Centipede,47,57;Centipede,61,51;SmallCentipede,82,43;SmallCentipede,78,45;SmallCentipede,82,43;Centipede,61,51"
CATS="Gourmand:56,29 White:54,78 White:47,85 Slugpup:50,93 Slugpup:54,102"

keys() {
  local bin=$D/b/$1/mod/src/RwTerraria/bin/Release/net48
  if [ $1 = new ] && [ "$KEYS_NEW" = own ]; then
    dotnet "$(cygpath -w $D/b/new/mod/tools/NavKey/bin/NavKey.dll)" "$(cygpath -w $bin/RwTerraria.dll)" "$(cygpath -w $R/content/game.json)" "$(cygpath -w $bin/RwTerraria.navkey)" > /dev/null
    cp $bin/RwTerraria.navkey $D/b/new/navkey; return
  fi
  for f in $D/b/$1/navkey $bin/RwTerraria.navkey; do printf '%s\n%s\n' ${KEYS} > $f; done
}
prep() { for k in ${KEYS%% *} $(head -1 $D/b/new/navkey); do mkdir -p $D/scache/nav_$k; cp -n $D/gcache/nav_$k/*.nav $D/scache/nav_$k/ 2>/dev/null; done; }
cave() { local b=$1 name=$2 ticks=$3; shift 3; local room=${CAVE%% *}
  env "$@" B=$b GCROOT=$D/scache NOTRACE=${NOTRACE:-1} bash $H/run.sh $name FOOD=2 LIFE=$room -- clan $room $ticks "${CAVE#* }" ${CATS_OVERRIDE:-$CATS} >/dev/null 2>&1; }
foreign() { powershell -NoProfile -Command "(Get-Process host,RainWorld -ErrorAction SilentlyContinue | Measure-Object).Count" | tr -d '\r'; }

case $cmd in
base)
  bash $H/sync.sh "$R" base | grep -E "error|synced" && keys base ;;
new)
  t=$R/local/Clan/ab/new; rm -rf $t; mkdir -p $t
  (cd $D/b/base/mod && tar cf - --exclude=./src/RwTerraria/bin --exclude=./src/RwTerraria/obj --exclude=./tools/NavKey/bin --exclude=./tools/NavKey/obj .) | (cd $t && tar xf -)
  rm -f $t/src/RwTerraria/SimAccess.cs
  for f in "$@"; do case $f in *.patch) (cd $t && patch -p1 -s < "$f") || exit 1 ;; *) mkdir -p "$t/$(dirname "$f")"; cp "$R/$f" "$t/$f" || exit 1 ;; esac; done
  bash $H/sync.sh "$t" new | grep -E "error|synced" && keys new
  diff -rq $D/b/base/mod/src $D/b/new/mod/src -x bin -x obj | sed "s#$D/b/##g" ;;
same)
  prep
  for b in base new; do
    rm -f $RUNS/ab${b}_*
    PROBE=${PROBE:-CatRoute.Graph,CatRoute.Drive,NavPlan.ToGoal,CatHunt.Assign,ClanLife.Tick,Peril.Along} PROBEMS=100000 B=$b J=${J:-4} GCROOT=$D/scache bash $H/scen.sh ab$b "$@" >/dev/null 2>&1 &
    NOTRACE=0 cave $b ab${b}_cave_1 300 &
  done; wait
  grep -a -l "PROBESTUCK" $RUNS/ab*_*.txt 2>/dev/null | while read f; do echo "卡住：$(basename $f .txt) $(grep -a PROBESTUCK $f | tail -2 | head -1)"; done
  PYTHONIOENCODING=utf-8 python - "$RUNS" <<'EOF'
import glob, os, re, sys
D = sys.argv[1]
def norm(l): return re.sub(r'静\d+草\d+程\d+退\d+', '', re.sub(r'\(排队[^)]*\)', '', re.sub(r'\d+(\.\d+)?ms', '', l)))
bad = 0
for fa in sorted(glob.glob(os.path.join(D, 'abbase_*.trace.csv'))):
    k = os.path.basename(fa)[len('abbase_'):]; fb = os.path.join(D, 'abnew_' + k)
    la = open(fa, encoding='utf-8').read().splitlines(); lb = open(fb, encoding='utf-8').read().splitlines() if os.path.exists(fb) else []
    i = next((i for i, (x, y) in enumerate(zip(la, lb)) if norm(x) != norm(y)), None)
    if i is None and len(la) == len(lb): print(f'{k}: 相同 {len(la)} 行'); continue
    bad += 1; i = min(len(la), len(lb)) if i is None else i
    print(f'{k}: 第 {i + 1} 行起不同（{len(la)}/{len(lb)} 行）'); print('  改前 ' + (la[i] if i < len(la) else '-')[:300]); print('  改后 ' + (lb[i] if i < len(lb) else '-')[:300])
print('全部相同' if bad == 0 else f'{bad} 份不同')
EOF
  PYTHONIOENCODING=utf-8 python $H/cmp.py abbase abnew
  ;;
time)
  prep
  for i in $(seq 1 40); do [ "$(foreign)" = 0 ] && break; echo "有别的模拟器或游戏在跑，等 30 秒"; sleep 30; done
  P="Peril.Along,CatHunt.Allot,ClanLife.Choices,CatHunt.Assign,CatHunt.Compute,CatRoute.Costs"
  for r in 1 2; do for b in base new; do
    PROBE=$P PROBEMS=100000 cave $b abt_${b}_sync_$r 150
    PROBE=$P PROBEMS=100000 cave $b abt_${b}_main_$r 120 SYNC=0 NAVTHREADS=1
    CATS_OVERRIDE="White:54,78" cave $b abt_${b}_one_$r 5 SYNC=0
    cave $b abt_${b}_three_$r 5 SYNC=0
  done; done
  PYTHONIOENCODING=utf-8 python - "$RUNS" <<'EOF'
import os, re, sys
D = sys.argv[1]
def txt(n): p = os.path.join(D, n + '.txt'); return open(p, encoding='utf-8', errors='replace').read() if os.path.exists(p) else ''
def prof(t, m):
    x = re.search(rf'PROBESUM {re.escape(m)} 主(\d+)ms/(\d+)次 后台(\d+)ms/(\d+)次', t)
    return (int(x[1]) + int(x[3]), int(x[2]) + int(x[4])) if x else (0, 0)
def load(t):
    # 每张图 读+绑+备，取最慢的那张
    v = [int(a) + int(b) + int(c) for a, b, c in re.findall(r'read from file in (\d+) ms, bound in (\d+) ms, ready in (\d+) ms', t)]
    return max(v) if v else 0
rows = []
def best(b, kind, f): return min(f(txt(f'abt_{b}_{kind}_{r}')) for r in (1, 2))
for name, kind, f in [
    ('搜索合计 ms（同步 150 拍）', 'sync', lambda t: prof(t, 'Peril.Along')[0]),
    ('搜索单次 ms', 'sync', lambda t: prof(t, 'Peril.Along')[0] / max(1, prof(t, 'Peril.Along')[1])),
    ('其中出手方案（含撤退）ms', 'sync', lambda t: prof(t, 'CatHunt.Compute')[0]),
    ('其中猫的行程表 ms', 'sync', lambda t: prof(t, 'CatRoute.Costs')[0]),
    ('去留账 Choices 次数', 'sync', lambda t: prof(t, 'ClanLife.Choices')[1]),
    ('分配 Allot ms', 'sync', lambda t: prof(t, 'CatHunt.Allot')[0]),
    ('主线程分派每轮 ms（后台照常）', 'main', lambda t: prof(t, 'CatHunt.Assign')[0] / max(1, prof(t, 'CatHunt.Assign')[1])),
    ('读一张图到可用 ms', 'one', load),
    ('三张同时读到全可用 ms', 'three', load)]:
    a, b = best('base', kind, f), best('new', kind, f)
    print(f'{name}\t{a:.0f}\t{b:.0f}\t{(b - a) / a * 100 if a else 0:+.0f}%')
EOF
  ;;
*) sed -n '2,6p' "$0" ;;
esac
