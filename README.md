# 泰拉 Rain 亚（RW Terraria）

[English](#english)

把泰拉瑞亚的角色、机制、部分物品/Boss/NPC 搬进雨世界，并添加一些属于雨世界的剧情、boss、物品装备。

同人模组，不含任何原版资源，贴图与数据运行时从你电脑上的泰拉读取，需要正版雨世界与泰拉瑞亚。

## 需要
- 雨世界（Steam 版，有 Remix 模组菜单）。
- 同一台电脑上装好的泰拉瑞亚 1.4.5 或更新（PC 版，Steam 或 GOG）。
- 创意工坊模组 SBCameraScroll（平滑镜头，必需）。
- 通关后想带角色继续玩，需另装 tModLoader（可选，通关后再装也行；配套模组由本模组自动放进去）。
- 联机另需 Rain Meadow（可选）。其他兼容插件包括MSC、The Watcher。

## 安装
- **创意工坊**：订阅后启动雨世界，主菜单 → Remix → 模组，勾选 “RW Terraria” 并应用。
- **手动**：从 [Releases](../../releases) 下载 `rwterraria-<版本>.zip`，把里面的 `rwterraria` 文件夹解压到雨世界目录的 `RainWorld_Data\StreamingAssets\mods\`，再同上勾选。

主菜单出现 “TERRARIA” 即装好。第一次点它会先读取泰拉数据（约半分钟）。

## 游玩
- 主菜单点 “TERRARIA” → 选角色 → 选世界。
- 键位与界面同原版泰拉，进入后可在设置里改。
- 在泰拉存档里，本模组接管玩家与 HUD，同类模组在其中不生效。

## 存档与更新
- 存档在 `%USERPROFILE%\AppData\LocalLow\Videocult\Rain World\rwterraria\`。
- 0.0.1 的存档不能在之后的版本里继续使用。
- 之后的更新会自动升级角色与世界，升级前先备份；删掉的物品按价值退成钱币，进游戏时提示。
- 用新版玩过的存档不能再用旧版打开。

## 常见问题
- **点 “TERRARIA” 弹出提示**：照提示处理。泰拉装了却找不到时，把环境变量 `RWTERRARIA_DIR` 设为 `Terraria.exe` 所在文件夹，再重启雨世界。

## 许可
代码与数据以 [MIT](LICENSE) 发布；不含、也不授权任何雨世界或泰拉瑞亚的原版内容。

---

## English

Brings Terraria's characters, mechanics and a selection of its items, bosses and NPCs into Rain World, along with new Rain World story, bosses, items and gear.

A fan mod with no game assets: textures and data are read at runtime from the Terraria installed on your PC. You need legitimate copies of both games.

### Requirements
- Rain World (Steam, with the Remix mod menu).
- Terraria 1.4.5 or newer (PC, Steam or GOG) installed on the same computer.
- The Workshop mod SBCameraScroll (smooth camera, required).
- tModLoader to keep playing your character after the ending (optional, can be installed later; this mod sets up its companion mod for you).
- Rain Meadow for online play (optional). Also compatible with More Slugcats (Downpour) and The Watcher.

### Install
- **Workshop**: subscribe, start Rain World, then Main menu → Remix → Mods, tick "RW Terraria" and apply.
- **Manual**: download `rwterraria-<version>.zip` from [Releases](../../releases), extract its `rwterraria` folder into `RainWorld_Data\StreamingAssets\mods\` in your Rain World folder, then enable it as above.

A "TERRARIA" button on the main menu means it's installed. The first time you click it, it reads Terraria's data (about half a minute).

### Play
- Main menu → "TERRARIA" → pick a character → pick a world.
- Controls and UI match vanilla Terraria and can be changed in the settings once in game.
- In a Terraria save, this mod takes over the player and HUD; mods that change those have no effect there.

### Saves and updates
- Saves are in `%USERPROFILE%\AppData\LocalLow\Videocult\Rain World\rwterraria\`.
- Saves from 0.0.1 can't be used with later versions.
- From then on, updates upgrade characters and worlds automatically, with a backup made first; removed items are refunded as coins, and you are told when you enter the game.
- A save played on a newer version can't be opened by an older one.

### FAQ
- **A message pops up when clicking "TERRARIA"**: follow it. If Terraria is installed but not found, set the environment variable `RWTERRARIA_DIR` to the folder containing `Terraria.exe` and restart Rain World.

### License
Code and data are released under [MIT](LICENSE); no Rain World or Terraria content is included or licensed.
