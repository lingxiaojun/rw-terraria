using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.Progression;
using RwTerraria.Saves;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;

namespace RwTerraria.AutoTest
{
    // 存档兼容审计：存档会引用的 id（自定义物品、怪、NPC、Boss）必须仍然存在，或在迁移表里写明去向。
    internal static class SaveAudit
    {
        private static readonly string[] Kinds = { "item", "monster", "npc", "boss" };

        private static List<string> Ids(string kind)
        {
            var r = new List<string>();
            switch (kind)
            {
                case "item":
                    foreach (ItemDef d in ItemDef.Each()) if (d.Type >= RwItems.FirstId) r.Add(d.Type.ToString());
                    break;
                case "monster": r.AddRange(ContentDb.Layers.MonsterIds()); break;
                case "npc": foreach (NpcDef d in NpcDefs.All) r.Add(d.Id); break;
                case "boss": foreach (BossDef d in BossDirector.Defs) r.Add(d.Id); break;
            }
            return r;
        }

        private static bool Exists(string kind, string id) =>
            kind == "item" ? int.TryParse(id, out int t) && ItemDef.Get(t) != null : Ids(kind).Contains(id);

        /// <summary>迁移表本身：格式合格；删掉或改走的 id 不得再出现（永不复用），改名的去向必须存在；自定义物品退钱要写 value。</summary>
        internal static void CheckTable(List<string> problems)
        {
            List<Migrations.Step> steps = Migrations.After("0");
            foreach (string e in Migrations.Errors) problems.Add("迁移表格式错误 " + e);
            foreach (Migrations.Step s in steps)
            {
                string at = $"迁移表 {s.Version} #{s.Index + 1}：{s.Kind} {s.Id}";
                switch (s.Kind)
                {
                    case "tile":
                        ItemDef.EnsureLoaded();
                        if (!s.Delete && !TileProps.All.ContainsKey(s.ToInt)) problems.Add($"{at} 的去向 tile {s.ToInt} 不存在");
                        continue;
                }
                if (System.Array.IndexOf(Kinds, s.Kind) < 0) continue;
                bool custom = s.Kind != "item" || s.IdInt >= RwItems.FirstId;
                if (custom && Exists(s.Kind, s.Id)) problems.Add($"{at} 已删除或改名，却又出现了（id 永不复用）");
                if (s.Coins && s.Value < 0 && ItemDef.Get(s.IdInt) == null) problems.Add($"{at} 退钱须写 value（物品已不存在，查不到售价）");
                string to = Migrations.Follow(s.Kind, s.Id, "0");
                if (to != null && !Exists(s.Kind, to)) problems.Add($"{at} 的去向 {to} 不存在");
            }
        }

        internal static void CheckSave(RainWorldGame game, List<string> problems)
        {
            void Item(int type, string where)
            {
                if (ItemDef.Get(type) == null) problems.Add($"{where}有未知物品 {type}");
            }
            string code = CharacterStore.Current.Inventory;
            if (code != null)
            {
                PlayerInventory inv = InventorySave.Decode(code);
                foreach (ItemStack[] a in new[] { inv.Slots, inv.Armor, inv.Accessories, inv.Misc })
                    foreach (ItemStack s in a) if (s != null) Item(s.Type, "背包");
                foreach (ItemStack s in new[] { inv.Mouse, inv.Trash }) if (s != null) Item(s.Type, "背包");
            }
            foreach (RoomRecord r in RoomStore.For(game).Records)
            {
                foreach (RoomRecord.Drop d in r.Drops) Item(d.Type, $"房间 {r.Name} 的掉落物");
                foreach (RoomRecord.Furniture f in r.Furnitures) Item(f.Item, $"房间 {r.Name} 的家具");
            }
            foreach (Resident r in NpcWorld.For(game).Residents)
                if (NpcDefs.Get(r.Id) == null) problems.Add($"未知住户 {r.Id}");
            foreach (string key in SaveKeys.Unregistered(SaveFlags.Keys(game))) problems.Add($"存档键 {key} 没有在 SaveKeys 登记");
            foreach (string key in SaveFlags.Keys(game))
            {
                string[] refs = { "story:kills:", "monster", "boss:", "boss", "bossCycle:", "boss" };
                for (int i = 0; i < refs.Length; i += 2)
                    if (key.StartsWith(refs[i]) && !Exists(refs[i + 1], key.Substring(refs[i].Length))) problems.Add($"存档键 {key} 指向未知 {refs[i + 1]}");
            }
        }
    }
}
