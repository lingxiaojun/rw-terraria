# 开发

## 构建
需要 .NET SDK，并在创意工坊订阅 Rain Meadow 和 SBCameraScroll：csproj 编译期按创意工坊路径引用它们的 dll（`MeadowDll`、`SbcsDll`），装在别处时在 `LocalPaths.props` 里覆盖。雨世界路径自动从 Steam 查找，找不到时复制 `LocalPaths.props.example` 为 `LocalPaths.props` 设置。

- `tools/dev.bat`：构建部署并启动游戏。游戏设置里开启 “开发者功能” 后按 F8 打开面板。
- `tools/run-autotest.ps1 <场景.json>`：用独立临时存档跑自动测试场景。
- `tools/tml.ps1`：构建 tModLoader 模组 `tml/RwTerraria`——玩家打完月亮领主、裂隙关闭结档时，角色由 `Saves/TmlExport.cs` 导出给它接着玩。构建产物 `.tmod` 与雨世界素材清单放进 `mod/tml/` 随本模组发布，导出时装进 tModLoader；tml 用的雨世界音效、图集精灵、物品图标不进仓库，照清单从本机雨世界导出，所以元素名、音效名要在代码里整个写出。自制道具的编号、图标和数值只写在 `content/items/items.json`，两边共用；道具行为两边各写，改了雨世界的行为要同步改 tml。

`tools/` 根目录是入口脚本，子目录各是一个工具，用法写在脚本开头或子目录的 README。工具的中间文件和缓存放 `local/<工具名>/`，删了能重建；`src/RwTerraria/AutoTest/Tools/` 是这些工具在游戏里跑的步骤。

| 工具 | 产物 | 何时重跑 |
|---|---|---|
| ContentCheck | 无，构建和发版前自动检查内容 | — |
| NavKey | 导航键，编译时自动算 | — |
| TerraDump | 随模组部署，首次运行导出本机泰拉数据 | — |
| ContentWiki | 内容百科网页（`tools/wiki.ps1`） | 看百科时 |
| CityGen | `content/city/`：每房 30 套聚落布局 | 改了聚落规则或房间地形 |
| TileMaterials | `content/materials/`：挖出砖石还是金属 | 改了区域或房间 |
| BuildingArt | `content/items/sprites/building_*` | 改了建筑外观 |
| MapGen | `content/map-flat.json`（不重叠的单层地图）、`mod/world/sb-rooms/`（裂隙房间）、`mod/world/ss-rooms/`（SS 清完腐化后的房间设置与重新渲染的关卡图，后者要 `local/drizzle`） | 改了区域、房间、月总战场或腐化清理规则 |
| Clan | `mod/navcache/`：部族猫导航图（不入库，随模组发布）；另有模拟器与实机录像 | 改了建图代码或房间 |

## 架构
运行的是雨世界，泰拉是从主菜单开 “泰拉” 存档时才叠上去的一层。雨世界负责房间、雨、管道、生物与寻路，模组只挂钩接管；泰拉负责角色、物品、弹幕与 Boss，按泰拉重做，数据与贴图运行时从本机泰拉读取。

- **玩家**：泰拉角色接管蛞蝓猫，内部用泰拉的坐标、血量与物品，每帧同步回雨世界的身体；雨世界的伤害都换算成泰拉受击。
- **怪物**：雨世界生物挂上泰拉的数值与行为；泰拉式的怪也注册成雨世界生物。
- **地形**：泰拉细网格与雨世界格子同帧同步，挖和放同时写两边并更新寻路。
- **存档**：只有冬眠成功才写盘，死亡或中途退出退回上次冬眠。一个角色配一个世界。

`mod/` 按部署后的样子放雨世界直接读的文件（modinfo、封面、房间）；`content/` 是数据与美术，格式见 `schema/`

## 存档迁移
已发布的内容改了号、删除或改名时，要在 `content/migrations.json` 追加迁移条目，规则见该文件的 `_doc`。

## 替换贴图
图片放在 `content/`，透明 PNG，路径从此目录写起。替换写在 `textures.json`：

```json
{ "Images/Projectile_38": "monsters/hi_vulture/sprites/shot.png" }
```

键是原图：`Images/...` 对应泰拉 `Content/Images/` 的同名 XNB。替换图保持原尺寸、留白与帧布局。
