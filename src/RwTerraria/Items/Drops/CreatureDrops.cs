using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 玩家击杀生物时的掉落（Boss 的随从不掉）：表内规则（带随机前缀；专家以上有袋时改掉宝藏袋，标了直接掉的照掉）、公共掉落、区域额外掉落、钱币（迈达斯 +10~50%）、Boss 药水与红心、红心与星星。
    internal static class CreatureDrops
    {
        internal const int Heart = 58, Star = 184, Copper = 71, Silver = 72, Gold = 73, Platinum = 74;

        internal static void OnKilled(Creature c)
        {
            Room room = c.room ?? c.abstractCreature.Room?.realizedRoom;
            if (room == null || c is Player || Bosses.BossDirector.IsMinion(c.abstractCreature) || Progression.Aftermath.Closed(room.game)) return;
            Vector2 center = ToTerra(room, c.mainBodyChunk.pos);
            CreatureHealth health = CreatureHealth.For(c);
            _floating = health.Boss && !GroundBelow(room, c.mainBodyChunk.pos);
            DropEntry e = health.Drops;
            Progression.Difficulty diff = Progression.WorldOptions.Of(room.game).Difficulty;
            bool expert = diff != Progression.Difficulty.Classic, master = diff == Progression.Difficulty.Master;
            bool bag = expert && e.Bag > 0;
            if (bag) Spawn(room, center, e.Bag, 1);
            foreach (DropRule r in e.Rules)
                if (bag ? r.Loose : !r.BagOnly) Roll(room, center, r, expert, master);
            if (e.Common && !health.Boss && !CreatureHealth.IsCritter(c) && !(c is Creatures.TerraCreature))
                foreach (DropRule r in DropTable.Common) Roll(room, center, r, expert, master);
            if (!health.Boss && !CreatureHealth.IsCritter(c))
                foreach (DropRule r in DropTable.RegionDrops(room.world?.region?.name).Rules) Roll(room, center, r, expert, master);
            float value = e.Value * Progression.WorldOptions.Scale("money", 1f, room.game);
            if (health.Buffs.Gold || health.HasBuff(CreatureBuffs.Midas)) value *= 1f + Random.Range(10, 51) * 0.01f;
            foreach (KeyValuePair<int, int> coin in CoinDrops(Mathf.RoundToInt(value)))
                Spawn(room, center, coin.Key, coin.Value);
            if (e.Potion > 0) BossPotions(room, center, e.Potion);
            Player p = TerraPlayers.Nearest(room, center);
            // lifeMax 为 1 的弹体怪（耀斑、水球等）不掉心与星
            if (p != null && health.LifeMax > 1) DropHeals(room, center, p);
            _floating = false;
        }

        // Boss 死在虚空上方时这次的掉落都悬浮，免得掉出房间
        private static bool _floating;

        private static bool GroundBelow(Room room, Vector2 pos)
        {
            for (IntVector2 t = room.GetTilePosition(pos); t.y >= 0; t.y--)
                if (room.GetTile(t).Solid || room.GetTile(t).Terrain == Room.Tile.TerrainType.Floor) return true;
            return false;
        }

        private static void BossPotions(Room room, Vector2 center, int potion)
        {
            Spawn(room, center, potion, Random.Range(5, 16));
            int hearts = Random.Range(0, 5) + 5;
            for (int i = 0; i < hearts; i++) Spawn(room, center, Heart, 1);
        }

        internal static List<ItemStack> BagContents(DropEntry e, PlayerInventory owner = null)
        {
            var got = new List<ItemStack>();
            var items = new List<int>();
            bool master = Progression.WorldOptions.Difficulty == Progression.Difficulty.Master;
            foreach (DropRule r in e.Rules)
            {
                if (r.Loose || r.Master && !master || r.BagUnlessOwned && owner != null && owner.HasInMain(r.Item)) continue;
                items.Clear();
                DropTable.Roll(r, true, items, null);
                foreach (int item in items) got.Add(ItemStack.Rolled(item, Random.Range(r.ExpertMin, r.ExpertMax + 1)));
            }
            return got;
        }

        private static void Roll(Room room, Vector2 center, DropRule r, bool expert, bool master)
        {
            if (r.Master && !master) return;
            var items = new List<int>();
            DropTable.Roll(r, expert, items, room.world?.region?.name);
            foreach (int item in items)
                Spawn(room, center, ItemStack.Rolled(item, expert ? Random.Range(r.ExpertMin, r.ExpertMax + 1) : Random.Range(r.Min, r.Max + 1)));
        }

        private static void DropHeals(Room room, Vector2 center, Player p)
        {
            PlayerHealth h = PlayerHealth.For(p);
            PlayerMana m = PlayerMana.For(p);
            if (Random.Range(0, 6) == 0)
            {
                if (Random.Range(0, 2) == 0 && m.Mana < m.ManaMax2) Spawn(room, center, Star, 1);
                else if (Random.Range(0, 2) == 0 && h.Life < h.LifeMax2) Spawn(room, center, Heart, 1);
            }
            if (Random.Range(0, 2) == 0 && m.Mana < m.ManaMax2) Spawn(room, center, Star, 1);
        }

        internal static void Spawn(Room room, Vector2 centerT, int type, int stack) => Spawn(room, centerT, new ItemStack(type, stack));

        internal static void Spawn(Room room, Vector2 centerT, ItemStack item)
        {
            if (item.Stack <= 0) return;
            WorldItem w = WorldItem.Spawn(room, centerT, item);
            if (w != null) w.Floats = _floating;
            AutoTest.Runner.Trace($"drop {item.Type} x{item.Stack}{(item.Prefix > 0 ? " prefix " + item.Prefix : "")}");
        }

        internal static float RollValue(float value)
        {
            value *= 1f + Random.Range(-20, 76) * 0.01f;
            if (Random.Range(0, 2) == 0) value *= 1f + Random.Range(5, 11) * 0.01f;
            if (Random.Range(0, 4) == 0) value *= 1f + Random.Range(10, 21) * 0.01f;
            if (Random.Range(0, 8) == 0) value *= 1f + Random.Range(15, 31) * 0.01f;
            if (Random.Range(0, 16) == 0) value *= 1f + Random.Range(20, 41) * 0.01f;
            if (Random.Range(0, 32) == 0) value *= 1f + Random.Range(25, 51) * 0.01f;
            if (Random.Range(0, 64) == 0) value *= 1f + Random.Range(50, 101) * 0.01f;
            return value;
        }

        internal static List<KeyValuePair<int, int>> CoinDrops(int baseValue)
        {
            var list = new List<KeyValuePair<int, int>>();
            float v = RollValue(baseValue);
            while ((int)v > 0)
            {
                int type, unit;
                if (v > 1000000f) { type = Platinum; unit = 1000000; }
                else if (v > 10000f) { type = Gold; unit = 10000; }
                else if (v > 100f) { type = Silver; unit = 100; }
                else { type = Copper; unit = 1; }
                int n = (int)(v / unit);
                if (n > 50 && Random.Range(0, 5) == 0) n /= Random.Range(0, 3) + 1;
                if (Random.Range(0, 5) == 0) n /= Random.Range(0, type == Copper ? 4 : 3) + 1;
                if (type == Copper && n < 1) n = 1;
                if (n < 1) continue;
                v -= unit * n;
                list.Add(new KeyValuePair<int, int>(type, n));
            }
            return list;
        }

        private static Vector2 ToTerra(Room room, Vector2 roomPos)
        {
            return TerraScale.ToTerra(roomPos, FineGrid.For(room).Height * 10f);
        }
    }
}
