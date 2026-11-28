#!/bin/bash
# sync.sh [源码树 [构建名]]：把源码树（缺省主仓库；要有 src/RwTerraria、content、Directory.Build.props、LocalPaths.props）同步过来编译（Deploy=false，不碰游戏目录），再编译模拟器和宿主；第一次顺带生成 patched
# 产物在 local/Clan/sim：不给构建名放 mod/、bin/；给了放 b/名/，run.sh 用 B=名 选它。SIMSRC=目录 换模拟器源码（缺省 src/）
H=$(cd "$(dirname "$0")"; pwd); R0=$(cd "$H/../../.."; pwd); D=$R0/local/Clan/sim; R=${1:-$R0}; O=$D${2:+/b/$2}; S=${SIMSRC:-$H/src}
M=$O/mod/src/RwTerraria; mkdir -p $M
find $M -mindepth 1 -maxdepth 1 ! -name bin ! -name obj -exec rm -rf {} +; rm -rf $O/mod/content $O/mod/tools/NavKey/*.cs
(cd $R && tar cf - --exclude=./src/RwTerraria/bin --exclude=./src/RwTerraria/obj --exclude=./tools/NavKey/bin --exclude=./tools/NavKey/obj ./src/RwTerraria ./tools/NavKey ./content ./mod/modinfo.json ./Directory.Build.props ./LocalPaths.props) | (cd $O/mod && tar xf -)
echo '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CatNav")]' > $M/SimAccess.cs   # 模拟器要用导航的内部类型
(cd $M && dotnet build -c Release -p:Deploy=false -v q -nologo 2>&1 | grep -E " error |个错误")
dll=$M/bin/Release/net48/RwTerraria.dll; [ -n "$(find $M -name "*.cs" -newer $dll 2>/dev/null | head -1)" ] && { echo "模组没重新编译：$dll 比源码旧"; exit 1; }
cp $M/bin/Release/net48/RwTerraria.navkey $O/navkey   # 导航键，run.sh 按它找 gcache 里建好的图
MW="$(cygpath -w $M/bin/Release/net48)"
(cd $S && dotnet build CatNav.csproj -c Release --no-incremental -p:UseSharedCompilation=false -p:ModDll="$MW\RwTerraria.dll" -o $O/bin -v q -nologo 2>&1 | grep -E " error ")
[ -f $D/hostbin/host.exe ] || (cd $H/host && dotnet build -c Release -o "$(cygpath -w $D/hostbin)" -v q -nologo 2>&1 | grep -E " error ")
[ -d $D/bin/patched ] || (cd $D/bin && SIMMOD="$MW" ./CatNav.exe patch)
echo "synced ${2:-主仓库} $(date +%T)"
