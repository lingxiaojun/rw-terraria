# 拾荒者城市排布生成器

`gen.py` 生成每房 30 套布局，写进 `content/city/`，游戏用世界种子选一套。需要 Python 和 numpy、scipy、Pillow。

- 换布局：`python gen.py [边远小集 普通聚落 料场 外围]`，同时生成检查场景到 `local/CityGen/scenes/`。
- 查布局和出图：先在场景旁边写 `run-note.md`，用 `tools/run-autotest.ps1 <场景绝对路径> -Keep` 跑 `scav-gen-<组名>.json`，再 `python gen.py shots`，图在 `local/CityGen/shots/`。
- 房间地形变了：跑 `scav-city-facts.json`，再 `python gen.py facts`，更新 `facts/`。
