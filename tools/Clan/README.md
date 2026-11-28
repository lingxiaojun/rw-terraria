# 部族工具

命令都在仓库根目录用 Git Bash 跑。编译产物、图缓存和运行输出在 `local/Clan/`，删了能重建；发布用的导航图包在 `mod/navcache/`（不入库，重建要几小时）。各脚本的参数写在脚本开头。

## 模拟器 sim
无头跑部族猫，用游戏自带的 Mono（`sim/host`）和同一份模组程序集。

- 编译：`sim/sync.sh`，不部署，游戏开着也能编。
- 跑场景：`sim/scen.sh 标签 [场景...]`（场景定义在 `scen.sh` 开头），两组结果用 `sim/cmp.py` 对比。输出在 `local/Clan/sim/runs/`，用完删掉。
- 改动前后对比：`sim/ab.sh`（快照、换上改动、逐行比对、计时）。
- 按方法计时：环境变量 `PROBE`，见 `sim/src/Probe.cs` 开头。
- 量开销：`sim/run.sh 名 -- bench 房 [职业]`。

## 导航图 `nav.sh`
- 建发布用的图：`nav.sh build [区域或房...]`，缺省全区。每间房 × 白猫、美食家、幼崽各一份，按区域打成 `mod/navcache/区域.navpack`。进度在 `local/Clan/navcache/build.log`，中断后重跑接着建。
- 预建场景要进的房：`nav.sh prebuild 房...`。
- 查出口连通：`nav.sh reach 房 职业`。
- 局部更新：`nav.sh upd`、`stress`、`quick`。
- 图按导航键存在 `local/Clan/sim/gcache/nav_键/`。键由 `tools/NavKey` 对建图、存读图用到的代码和配置哈希得出；代码改了但图不变时，在 `tools/NavKey/same.txt` 加一行映射。
- 改了 `mod/modify/world` 或装卸了加房的模组，先开一次游戏刷新 mergedmods。
- `build` 每个进程要 1～2 GB 内存。先关掉别的 sim 和游戏，按空闲内存定并行数 `J`。

## 实机录像 `rec/`
- `rec/rec.sh rec/cycle.json [标签]`：编译部署，录一整个雨周期，到每只猫都到了睡位、死了或卡住为止。录之前先预建要走的房。录像时不能部署。
- `rec/rec.sh rec/handoff.json`：录玩家进出猫的房间（交接）。
- 报告：`rec/report.py 某局.trace.csv`，按项列"异常"和"已解释"，每段带拍和帧号（帧号 ÷ 80 = 视频秒数），阈值见 `LIM`。trace 各列在 `ClanRec.Rows` 里拼，导航串在 `NavWalker.Dbg`。
