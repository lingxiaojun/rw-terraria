using System.Collections.Generic;
using RWCustom;
using UnityEngine;

namespace RwTerraria.City
{
    // 宝库收纳：全城到第二级起，宝库已有物件固定进矛捆、炸弹筐、吊架。
    internal static class Treasury
    {
        private const int Settle = 40, StartTier = 2, BombPitch = 12;

        private sealed class Progress { internal int Ticks; internal bool Done; }

        private static readonly GameTable<AbstractRoom, List<AbstractPhysicalObject>> Goods = new GameTable<AbstractRoom, List<AbstractPhysicalObject>>();
        private static readonly GameTable<ScavengerTreasury, Progress> Treasuries = new GameTable<ScavengerTreasury, Progress>();

        internal static void Enable()
        {
            On.ScavengerTreasury.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Room room = self.room;
                if (room?.game == null || !Online.OnlineModule.OwnsRoom(room) || self.tiles.Count == 0 || CityDecor.ShowStage < StartTier && Settlement.CityTier(room.game) < StartTier) return;
                Progress p = Treasuries.GetOrCreateValue(self);
                if (!p.Done && ++p.Ticks >= Settle) { p.Done = true; Arrange(room, self); }
            };
        }

        internal static void Reset(Room room, CityDecor.RoomDecor d)
        {
            foreach (DecorItem i in d.Items.FindAll(x => x.Temp)) { CityDecor.Free(d, i); d.Items.Remove(i); }
            foreach (UpdatableAndDeletable u in room.updateList)
                if (u is ScavengerTreasury t && Treasuries.TryGetValue(t, out Progress p)) p.Done = false;
        }

        private static void Arrange(Room room, ScavengerTreasury t)
        {
            CityDecor.Sync(room);
            CityDecor.RoomDecor d = CityDecor.For(room);
            // 宝库物件只在头一次加载时登记（拿走算偷），这里记下供再进房时照样摆放
            List<AbstractPhysicalObject> goods = Goods.GetOrCreateValue(room.abstractRoom);
            foreach (AbstractPhysicalObject a in t.property) if (!goods.Contains(a)) goods.Add(a);
            var spears = new List<PhysicalObject>();
            var bombs = new List<PhysicalObject>();
            var hung = new List<PhysicalObject>();
            foreach (AbstractPhysicalObject a in goods)
            {
                if (a.Room != room.abstractRoom || !(a.realizedObject is PhysicalObject o) || o.grabbedBy.Count > 0 || !Custom.DistLess(o.firstChunk.pos, t.placedObj.pos, t.Rad + 40f)) continue;
                (o is Spear ? spears : o is ScavengerBomb ? bombs : hung).Add(o);
            }
            int row = Row(room, t), cx = room.GetTilePosition(t.placedObj.pos).x;
            List<int> free = Floor(room, t, row);
            free.Sort((a, b) => Mathf.Abs(a - cx).CompareTo(Mathf.Abs(b - cx)));

            int crate = Mathf.Min(bombs.Count, 6);
            if (crate > 0 && Take(free, Mathf.CeilToInt(crate * BombPitch / 20f) + 1, out int at))
            {
                int px = at * 20 + 4;
                Structures.Crate(room, px, px + crate * BombPitch + 6, row, 14);
                for (int i = 0; i < crate; i++) Store(d, bombs[i], px + 8f + i * BombPitch, row * 20 + 16f + i % 2 * 3f, 0f);
            }
            int hooks = Mathf.Min(hung.Count, 4);
            if (hooks > 0 && Take(free, 3, out int rack))
            {
                float rx = rack * 20 + 30f;
                d.Items.Add(new DecorItem { Kind = "rack", X = rx, Y = row * 20, W = 44, Stage = 0, Temp = true });
                for (int i = 0; i < hooks; i++) Store(d, hung[i], rx + (i - (hooks - 1) * 0.5f) * 10f, row * 20 + 20f + i % 2 * 6f, 0f);
            }
            for (int i = 0; i < spears.Count; i += 4)
            {
                if (!Take(free, 2, out int tile)) break;
                Structures.Rail(room, tile, tile + 1, row);
                for (int k = 0; k < 4 && i + k < spears.Count; k++)
                    Store(d, spears[i + k], (tile + 1) * 20 + (k - 1.5f) * 7f, row * 20 + 28f, (k - 1.5f) * 5f);
            }
            d.Dirty = true;
        }

        private static void Store(CityDecor.RoomDecor d, PhysicalObject o, float x, float y, float tilt)
        {
            var i = new DecorItem { Kind = "stored", X = x, Y = y + 8f, Tilt = tilt, Stage = 0, Temp = true };
            d.Items.Add(i);
            d.Hung[i] = o;
        }

        private static int Row(Room room, ScavengerTreasury t)
        {
            var count = new Dictionary<int, int>();
            int best = room.GetTilePosition(t.placedObj.pos).y, most = 0;
            foreach (IntVector2 p in t.tiles)
            {
                if (!OnGround(room, p)) continue;
                count.TryGetValue(p.y, out int n);
                count[p.y] = ++n;
                if (n > most) { most = n; best = p.y; }
            }
            return best;
        }

        private static List<int> Floor(Room room, ScavengerTreasury t, int row)
        {
            var free = new List<int>();
            foreach (IntVector2 p in t.tiles) if (p.y == row && OnGround(room, p)) free.Add(p.x);
            return free;
        }

        private static bool OnGround(Room room, IntVector2 p)
        {
            Room.Tile below = room.GetTile(p.x, p.y - 1);
            return below.Solid || below.Terrain == Room.Tile.TerrainType.Floor;
        }

        private static bool Take(List<int> free, int n, out int at)
        {
            foreach (int x in free)
            {
                bool ok = true;
                for (int k = 0; k < n && ok; k++) ok = free.Contains(x + k);
                if (!ok) continue;
                at = x;
                for (int k = -1; k <= n; k++) free.Remove(x + k);
                return true;
            }
            at = 0;
            return false;
        }
    }
}
