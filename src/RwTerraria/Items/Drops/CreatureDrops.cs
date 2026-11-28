using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 玩家击杀生物时的掉落。
    internal static class CreatureDrops
    {
        internal const int Heart = 58, Star = 184, Copper = 71, Silver = 72, Gold = 73, Platinum = 74;

        internal static void OnKilled(Creature c)
        {
            Room room = c.room ?? c.abstractCreature.Room?.realizedRoom;
            if (room == null || c is Player || Bosses.BossDirector.IsMinion(c.abstractCreature) || EchoPowers.NoDrops(c.abstractCreature)
                || !(c is Scavenger) && Projectiles.Targeting.IsFriendly(c) || Bosses.BossDirector.IsBody(c) && !Bosses.BossDirector.Fighting(c)) return;
            Vector2 center = ToTerra(room, c.mainBodyChunk.pos);
            CreatureHealth health = CreatureHealth.For(c);
            _floating = health.Boss && !GroundBelow(room, c.mainBodyChunk.pos);
            DropEntry e = health.Drops;
            Progression.Difficulty difficulty = Progression.WorldOptions.Of(room.game);
            bool expert = difficulty != Progression.Difficulty.Classic;
            bool bag = expert && e.Bag > 0;
            if (bag) Spawn(room, center, e.Bag, 1);
            if (difficulty == Progression.Difficulty.Master && e.Relic > 0) Spawn(room, center, e.Relic, 1);
            // 面具是从秃鹫脸上掉下来的，不进宝藏袋
            foreach (DropRule r in e.Rules)
                if (!bag || r.Item == RwItems.VultureMask) Roll(room, center, r, c, expert);
            float value = e.Value * Progression.WorldOptions.Scale("money", 1f, room.game);
            foreach (KeyValuePair<int, int> coin in CoinDrops(Mathf.RoundToInt(value)))
                Spawn(room, center, coin.Key, coin.Value);
            Player p = TerraPlayers.Nearest(room, center);
            if (p != null && health.LifeMax > 1) DropHeals(room, center, p);
            _floating = false;
        }

        // Boss 死在虚空上方时掉落悬浮，免得掉出房间
        private static bool _floating;

        private static bool GroundBelow(Room room, Vector2 pos)
        {
            for (IntVector2 t = room.GetTilePosition(pos); t.y >= 0; t.y--)
                if (room.GetTile(t).Solid || room.GetTile(t).Terrain == Room.Tile.TerrainType.Floor) return true;
            return false;
        }

        private static void Roll(Room room, Vector2 center, DropRule r, Creature c, bool expert)
        {
            var items = new List<int>();
            DropTable.Roll(r, expert, items);
            foreach (int item in items)
            {
                if (item == RwItems.VultureMask && c is Vulture v) { DropMask(v); continue; }
                // 墨囊和死前喷墨二选一：掉了墨囊就标成已喷，之后 Die 不再喷
                if (item == CritterItems.InkSac && c is Hazer h)
                {
                    if (h.hasSprayed) continue;
                    h.hasSprayed = true;
                }
                var stack = ItemStack.Rolled(item, expert ? Random.Range(r.ExpertMin, r.ExpertMax + 1) : Random.Range(r.Min, r.Max + 1));
                if (c is Centipede centi && item == CentiItems.Cord) stack.Data = centi.bodyChunks.Length.ToString();
                else if (c is Centipede && (item == CentiItems.Shell || item == CentiItems.RedShell))
                    stack.Stack = Mathf.Max(1, Mathf.RoundToInt(c.bodyChunks.Length / 3f)) + Random.Range(0, 2);
                Spawn(room, center, stack);
            }
        }

        internal static List<ItemStack> BagContents(DropEntry e)
        {
            var got = new List<ItemStack>();
            var items = new List<int>();
            foreach (DropRule r in e.Rules)
            {
                if (r.Item == RwItems.VultureMask) continue;
                items.Clear();
                DropTable.Roll(r, true, items);
                foreach (int item in items) got.Add(ItemStack.Rolled(item, Random.Range(r.ExpertMin, r.ExpertMax + 1)));
            }
            return got;
        }

        private static void DropMask(Vulture v)
        {
            if (v.IsMiros || !(v.State is Vulture.VultureState s) || !s.mask) return;
            v.DropMask(Vector2.up);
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
