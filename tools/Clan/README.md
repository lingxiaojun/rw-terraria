# 部族工具

命令都在仓库根目录用 Git Bash 跑。编译产物和运行输出在 `local/Clan/`，删了能重建。各脚本的参数写在脚本开头。

## 模拟器 sim
无头跑部族猫，用游戏自带的 Mono（`sim/host`）和同一份模组程序集。

- 编译：`sim/sync.sh`，不部署，游戏开着也能编。
- 跑场景：`sim/scen.sh 标签 [场景...]`（场景定义在 `scen.sh` 开头），两组结果用 `sim/cmp.py` 对比。输出在 `local/Clan/sim/runs/`，用完删掉。
- 导航成对测试：`sim/run.sh 名字 -- nav 职业 房[,房...] 对数 [种子]`，逐房跑游戏内的 `navCover`、`navNav`，几组房分几个进程并行。
- 按方法计时：环境变量 `PROBE`，见 `sim/src/Probe.cs` 开头。

## 导航
- 导航图在游戏里现场建（后台），不预建、不存盘。跳跃模板在 `mod/navtmpl/职业.txt`，全是模拟器实录的轨迹和走、爬速度，读入后只按原版重力往下外推；猫的移动物理变了才重录：`sim/run.sh 名字 -- rec 职业 OE_CAVE02 OE_TOWER02 OE_JUNGLE03 输出目录`（跑道房、水房、藤房；三种体型可并行，约 20 秒）。
- 改了 `mod/modify/world` 或装卸了加房的模组，先开一次游戏刷新 mergedmods。

## 实机录像 `rec/`
- `rec/rec.sh rec/cycle.json [标签]`：编译部署，录一整个雨周期，到每只猫都到了睡位、死了或卡住为止。录像时不能部署。
- `rec/rec.sh rec/handoff.json`：录玩家进出猫的房间（交接）。
- 报告：`rec/report.py 某局.trace.csv`，按项列"异常"和"已解释"，每段带拍和帧号（帧号 ÷ 80 = 视频秒数），阈值见 `LIM`。trace 各列在 `ClanRec.Rows` 里拼，导航串在 `NavWalker.Dbg`。
