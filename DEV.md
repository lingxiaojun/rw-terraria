# 开发

## 构建
需要 .NET SDK，并在创意工坊订阅 Rain Meadow（编译联机模式要用）。雨世界路径自动从 Steam 查找，找不到时复制 `LocalPaths.props.example` 为 `LocalPaths.props` 设置。

- `scripts/dev.bat`：启动游戏或内容百科。游戏设置里开启 “开发者功能” 后按 F8 打开面板。
- `scripts/run-autotest.ps1 <场景.json>`：用独立临时存档跑自动测试场景。

## 架构
运行的是雨世界，泰拉是从主菜单开 “泰拉” 存档时才叠上去的一层。雨世界负责房间、雨、管道、生物与寻路，模组只挂钩接管；泰拉负责角色、物品、弹幕与 Boss，按泰拉重做，数据与贴图运行时从本机泰拉读取。

- **玩家**：泰拉角色接管蛞蝓猫，内部用泰拉的坐标、血量与物品，每帧同步回雨世界的身体；雨世界的伤害都换算成泰拉受击。
- **怪物**：雨世界生物挂上泰拉的数值与行为；泰拉式的怪也注册成雨世界生物。
- **地形**：泰拉细网格与雨世界格子同帧同步，挖和放同时写两边并更新寻路。
- **存档**：只有冬眠成功才写盘，死亡或中途退出退回上次冬眠。一个角色配一个世界。
- **进程**：业力上限当阶段用，打赢主线 Boss 升一阶、解锁新区域。

内容数据在 `content/`，格式见 `schema/`。

## 存档迁移
已发布的内容改动（删除或改名物品、物块、墙、NPC、怪物、Boss、房间、存档键）必须在 `content/base/migrations.json` 的 `next` 末尾追加迁移条目，只追加不改；发布脚本会把 `next` 定名为版本号。删掉的 id 不再复用。

## 替换贴图
图片放在 `content/`，透明 PNG，路径从此目录写起。全局替换写在 `base/textures.json`，单只怪写在它 `monster.json` 的 `textures`（优先于全局）：

```json
"textures": { "Images/Projectile_38": "base/monsters/hi_vulture/sprites/shot.png" }
```

键是原图：`Images/...` 对应泰拉 `Content/Images/` 的同名 XNB，`atlas:...` 对应雨世界图集元素名。替换图保持原尺寸、留白与帧布局。
