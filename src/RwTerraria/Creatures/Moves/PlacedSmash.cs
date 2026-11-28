using System;
using System.Collections.Generic;
using UnityEngine;
using RwTerraria.PlayerSys;

namespace RwTerraria.Creatures.Moves
{
    internal enum SmashPower { Spear, Blast, All }

    // 玩家放置物的破坏规则，玩家和生物共用一套。
    internal static class PlacedSmash
    {
        // 爆炸炸不开狱石（65）及更硬的方块
        private const int BlastproofPick = 65;
        private const int WoodDust = 7;

        private static readonly GameTable<WorldSys.FineGrid, Dictionary<int, int>> SpearHits = new GameTable<WorldSys.FineGrid, Dictionary<int, int>>();
        private static int _spearHits;
        private static float _blast, _singularity;

        private static void Load()
        {
            if (_spearHits > 0) return;
            Dictionary<string, object> d = Core.ContentDb.Obj(Core.ContentDb.Game, "placedBreak");
            _spearHits = Mathf.Max(1, Core.ContentDb.Int(d, "spearHits", 3));
            _blast = Core.ContentDb.Float(d, "blast", 0.5f);
            _singularity = Core.ContentDb.Float(d, "singularity", 240f);
        }

        internal static void Enable()
        {
            On.Explosion.Update += (orig, self, eu) =>
            {
                if (self.frame == 0) Blast(self);
                orig(self, eu);
            };
            On.Weapon.HitWall += (orig, self) =>
            {
                HitBySpear(self);
                orig(self);
            };
            On.Spear.ChangeMode += (orig, self, mode) =>
            {
                bool stuck = mode == Weapon.Mode.StuckInWall && self.mode == Weapon.Mode.Thrown;
                orig(self, mode);
                if (stuck && HitBySpear(self)) self.ChangeMode(Weapon.Mode.Free);
            };
        }

        // 爆炸和实物矛各端都会算一遍，只由房间控制者打碎，改动和掉落走 TerraWorldSync 同步
        private static void Blast(Explosion e)
        {
            if (e.sourceObject == null || e.sourceObject is Oracle || e.damage < 1f || !Online.OnlineModule.OwnsRoom(e.room)) return;
            Load();
            bool hole = e.sourceObject is MoreSlugcats.SingularityBomb;
            float rad = hole ? _singularity : e.rad * _blast;
            Smash(e.room, new Rect(e.pos.x - rad, e.pos.y - rad, rad * 2f, rad * 2f), hole ? SmashPower.All : SmashPower.Blast, true);
        }

        private static bool HitBySpear(Weapon w)
        {
            if (!(w is Spear) || w is ExplosiveSpear || !Online.OnlineModule.OwnsRoom(w.room)) return false;
            RWCustom.IntVector2 t = w.room.GetTilePosition(w.firstChunk.pos) + w.throwDir;
            return SpearHit(w.room, t.x, t.y);
        }

        internal static bool SpearHit(Room room, int tx, int ty)
        {
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            if (!Can(g, tx, ty, SmashPower.Spear)) return false;
            Load();
            Dictionary<int, int> hits = SpearHits.GetOrCreateValue(g);
            int i = g.Index(tx, ty);
            hits.TryGetValue(i, out int n);
            Items.TileFeedback.For(room).SpawnDust(tx * 2, ty * 2, WoodDust, 3);
            if (++n < _spearHits) { hits[i] = n; return false; }
            hits.Remove(i);
            return Smash(room, new Rect(tx * 20f, ty * 20f, 19.9f, 19.9f), SmashPower.Spear) > 0;
        }

        internal static bool Can(WorldSys.FineGrid g, int tx, int ty, SmashPower power)
        {
            if (!g.InTiles(tx, ty) || g.IsProtected(tx * 2, ty * 2) || City.Structures.Holds(g, tx, ty)) return false;
            for (int k = 0; k < 4; k++)
            {
                int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1);
                if (g.Solid(sx, sy) && !g.OrigSolid(sx, sy) && CanTile(TileAt(g, sx, sy), power)) return true;
            }
            return false;
        }

        private static int TileAt(WorldSys.FineGrid g, int sx, int sy) => g.Placed.TryGetValue(g.SubIndex(sx, sy), out int t) ? t : 0;

        private static bool CanTile(int tile, SmashPower power) =>
            power == SmashPower.All || (power == SmashPower.Spear ? City.PlacedLook.IsWood(tile) : Items.ItemUser.MinPick(tile) < BlastproofPick);

        internal static int Smash(Room room, Rect r, SmashPower power = SmashPower.All, bool round = false)
        {
            if (room == null) return 0;
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            int n = 0;
            for (int sx = Mathf.FloorToInt(r.xMin / 10f); sx <= Mathf.FloorToInt(r.xMax / 10f); sx++)
                for (int sy = Mathf.FloorToInt(r.yMin / 10f); sy <= Mathf.FloorToInt(r.yMax / 10f); sy++)
                {
                    if (sx < 0 || sy < 0 || sx >= g.Width || sy >= g.Height) continue;
                    if (g.IsProtected(sx, sy)) continue;
                    if (round && (new Vector2(sx * 10f + 5f, sy * 10f + 5f) - r.center).magnitude > r.width / 2f) continue;
                    int j = g.Height - 1 - sy;
                    Items.PlacedObject o = power == SmashPower.Spear ? null : Items.Stations.At(room, sx, j);
                    if (o != null) { Items.Stations.Break(room, o); n++; continue; }
                    if (!g.Solid(sx, sy) || g.OrigSolid(sx, sy) || City.Structures.Holds(g, sx >> 1, sy >> 1)) continue;
                    int tile = TileAt(g, sx, sy);
                    if (!CanTile(tile, power) || g.Dig(sx, sy) != WorldSys.EditResult.Changed) continue;
                    int item = VanillaDataSys.ItemDef.ItemForTile(tile);
                    if (item > 0) Items.WorldItem.Spawn(room, new Vector2(sx * TerraTiles.Tile + 8f, j * TerraTiles.Tile + 8f), item, 1);
                    n++;
                }
            if (n > 0)
            {
                room.PlaySound(SoundID.Rock_Hit_Wall, r.center, 1f, 0.7f);
            }
            return n;
        }
    }
}
