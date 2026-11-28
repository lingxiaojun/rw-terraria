#!/bin/bash
# run.sh 名字 [变量=值 ...] -- 模拟器参数...：在 runs/名字/ 里低优先级跑一局，输出 runs/名字.txt，clan 场景另写 runs/名字.trace.csv（同 ClanRec 的格式）
# B=构建名 用 sync.sh 编译的那份（缺省 mod/、bin/）；MODBIN 可换模组程序集目录；PRIO=belownormal 等换优先级（缺省 low）；AFF=十六进制掩码换 CPU 亲和（缺省 FFFF，16 个逻辑核全用）
D=$(cd "$(dirname "$0")/../../.."; pwd)/local/Clan/sim; O=$D${B:+/b/$B}
name=$1; shift; envs=()
while [ "$1" != "--" ]; do envs+=("$1"); shift; done; shift
d=$D/runs/$name
for j in $d/simmod/content $d/simmod/navcache $d/patched; do [ -e $j ] && cmd //c rmdir "$(cygpath -w $j)"; done
G=${GCROOT:-$D/gcache}   # 场景用 scen.sh 设的 scache：虫草摆法跟游戏不同，不能写进发布用的 gcache
rm -rf $d $D/runs/$name.trace.csv; mkdir -p $d $G
cp $O/bin/CatNav.exe $O/bin/CatNav.exe.config $O/bin/CatNav.pdb $d/
cmd //c mklink //J "$(cygpath -w $d/patched)" "$(cygpath -w $D/bin/patched)" > /dev/null
# CatRoute 现场建的图存在 simmod/navcache，联到 gcache 下按导航键分的目录，各局共用
nc=$G/nav_$(head -1 $O/navkey 2>/dev/null || echo x); mkdir -p $nc $d/simmod
cmd //c mklink //J "$(cygpath -w $d/simmod/navcache)" "$(cygpath -w $nc)" > /dev/null
[ -d $O/mod/content ] && envs+=("SIMCONTENT=$(cygpath -w $O/mod/content)")
[ -f $O/navkey ] && envs+=("NAVKEY=$(head -1 $O/navkey)")
cd $d
env "${envs[@]}" SIMMOD="${MODBIN:-$(cygpath -w $O/mod/src/RwTerraria/bin/Release/net48)}" GCACHE="$(cygpath -w $G)" TRACE="$(cygpath -w $D/runs/$name.trace.csv)" \
  cmd //c start '""' //b //${PRIO:-low} //affinity ${AFF:-FFFF} //wait "$(cygpath -w $D/hostbin/host.exe)" CatNav.exe "$@" > $D/runs/$name.txt 2>&1
cd $D; for j in $d/simmod/content $d/simmod/navcache $d/patched; do [ -e $j ] && cmd //c rmdir "$(cygpath -w $j)"; done; rm -rf $d
