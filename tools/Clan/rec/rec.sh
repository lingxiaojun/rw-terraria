#!/bin/bash
# rec.sh 场景.json [标签]：从主仓库编译部署、实机录一局、合成视频、出报告。结果都在 runs/场景名-标签/（标签缺省为月日-时分）：
# video.mp4（2 倍速无字）、report.txt、trace.csv、ticks.csv、log.txt、bepinex.log、run.log
H=$(cd "$(dirname "$0")"; pwd); M=$(cd "$H/../../.."; pwd); T=$M/local/Clan; S=$(cygpath -w "$(realpath "$1")")
read name sec < <(python -c "import json,sys;j=json.load(open(sys.argv[1],encoding='utf-8'));print(j['name'],int(j.get('timeoutSec',600)))" "$S"); sec=${sec//[^0-9]/}
O="$TEMP/rwterraria-autotest/$name"; D=$T/runs/$name-${2:-$(date +%m%d-%H%M)}; rm -rf $D "$O"; mkdir -p $D
(cd $M && powershell -NoProfile -File tools/run-autotest.ps1 "$S" -TimeoutSec $((sec + 300)) -Keep > $D/run.log 2>&1); ok=$?
cp "$O/trace.csv" "$O/log.txt" "$O/bepinex.log" "$O/frames/ticks.csv" $D/ 2>/dev/null
[ -f $D/bepinex.log ] || cp "/e/steam/steamapps/common/Rain World/BepInEx/LogOutput.log" $D/bepinex.log   # 超时被杀时 Runner 来不及截取
[ -f $D/ticks.csv ] && PYTHONIOENCODING=utf-8 python $H/compose.py "$(cygpath -w "$O/frames")" "$(cygpath -w $D/video.mp4)" && rm -rf "$O"
[ -f $D/trace.csv ] && PYTHONIOENCODING=utf-8 python $H/report.py $D > $D/report.txt 2>&1 && grep '^== .*异常' $D/report.txt
[ $ok = 0 ] && echo "PASS $D" || { echo "FAIL $D（看 run.log、log.txt）"; exit 1; }
