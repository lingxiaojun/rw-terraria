using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 暗黑法师：定点施法生成弹体怪，定时瞬移到目标附近。
    [NpcAiStyle(8)]
    internal sealed class Ai008Caster : NpcAi
    {
        private const int CastAt = 25, TeleportAt = 650, Range = 20, Telefrag = 5;

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            var data = n.AiData;
            int dust = ContentDb.Int(data, "dust", -1);
            n.TargetClosest();
            n.Velocity.x *= 0.93f;
            if (n.Velocity.x > -0.1f && n.Velocity.x < 0.1f) n.Velocity.x = 0f;
            if (ai[0] == 0f) ai[0] = 500f;
            if (ai[2] != 0f && ai[3] != 0f)
            {
                n.PlaySound(Audio.TerraSoundID.Item, 8);
                Burst(n, dust);
                n.Position = new Vector2(ai[2] * 16f - n.Width / 2 + 8f, ai[3] * 16f - n.Height);
                n.Velocity = Vector2.zero;
                ai[2] = ai[3] = 0f;
                n.PlaySound(Audio.TerraSoundID.Item, 8);
                Burst(n, dust);
            }
            ai[0] += 1f;
            if (ai[0] == 100f || ai[0] == 200f || ai[0] == 300f) ai[1] = 30f;
            if (ai[0] >= TeleportAt)
            {
                ai[0] = 1f;
                if (n.Target != null && FindSpot(n, out Vector2 to))
                {
                    ai[1] = 20f;
                    ai[2] = to.x;
                    ai[3] = to.y;
                }
            }
            if (ai[1] > 0f)
            {
                ai[1] -= 1f;
                string shot = ContentDb.Str(data, "shot");
                if (ai[1] == CastAt && shot != null)
                {
                    n.PlaySound(Audio.TerraSoundID.Item, 8);
                    MonsterDef def = MonsterDefs.Get(shot, n.room.world.region?.name);
                    TerraSpec t = def?.Body?.Terra;
                    int w = t?.Width ?? 16, h = t?.Height ?? 16;
                    n.SpawnNpc(shot, new Vector2(n.Position.x + n.Width / 2 - w / 2, n.Position.y - 8f - h));
                }
            }
            if (dust >= 0) Ambient(n, dust);
        }

        private static void Ambient(TerraCreature n, int dust)
        {
            TileFeedback fx = TileFeedback.For(n.room);
            Vector2 at = new Vector2(n.Position.x, n.Position.y + 2f);
            if (Random.Range(0, 3) == 0) return;
            TerraDust c = fx.NewDustDirect(at, n.Width, n.Height, dust, n.Velocity.x * 0.2f, n.Velocity.y * 0.2f, 100, default, 0.9f);
            c.NoGravity = true;
            c.Velocity.x *= 0.3f;
            c.Velocity.y = c.Velocity.y * 0.2f - 1f;
        }

        private static void Burst(TerraCreature n, int dust)
        {
            if (dust < 0) return;
            TileFeedback fx = TileFeedback.For(n.room);
            for (int i = 0; i < 50; i++)
            {
                TerraDust d = fx.NewDustDirect(n.Position, n.Width, n.Height, dust, 0f, 0f, 100, default, 1.5f);
                d.Velocity *= 3f;
                d.NoGravity = true;
            }
        }

        private static bool FindSpot(TerraCreature n, out Vector2 spot)
        {
            spot = default;
            var t = n.Tiles;
            int gw = t.Grid.Width, gh = t.Grid.Height;
            Vector2 tc = PlayerSys.PlayerBody.For(n.Target).Center;
            int tx = (int)tc.x / 16, ty = (int)tc.y / 16, mx = (int)n.Center.x / 16, my = (int)n.Center.y / 16;
            if (Mathf.Abs(mx * 16 - tx * 16) + Mathf.Abs(my * 16 - ty * 16) > 2000) return false;
            for (int tries = 0; tries < 100; tries++)
            {
                int x = Random.Range(tx - Range, tx + Range + 1);
                for (int y = Random.Range(ty - Range, ty + Range + 1); y < ty + Range; y++)
                {
                    if (y >= my - 1 && y <= my + 1 && x >= mx - 1 && x <= mx + 1) continue;
                    if (x < 1 || x >= gw - 1 || y < 4 || y >= gh || !t.Solid(x, y)) continue;
                    if (AnySolid(t, x - 1, x + 1, y - 4, y - 1)) continue;
                    var r = new Rect((x - Telefrag) * 16f, (y - Telefrag) * 16f, (1 + 2 * Telefrag) * 16f, (1 + 2 * Telefrag) * 16f);
                    if (NearPlayer(n, r)) break;
                    spot = new Vector2(x, y);
                    return true;
                }
            }
            return false;
        }

        private static bool AnySolid(PlayerSys.TerraTiles t, int x0, int x1, int y0, int y1)
        {
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    if (t.Solid(x, y)) return true;
            return false;
        }

        private static bool NearPlayer(TerraCreature n, Rect r)
        {
            foreach (AbstractCreature pa in n.room.game.Players)
            {
                if (!(pa.realizedCreature is Player p) || p.room != n.room || p.dead) continue;
                ItemUser u = ItemUser.For(p);
                Rect box = u.Hitbox;
                Vector2 vel = p.mainBodyChunk.vel;
                Vector2 move = new Vector2(vel.x, -vel.y) / (TerraScale.Px * TerraScale.FramesPerTick) * 20f;
                Rect moved = new Rect(box.x + move.x, box.y + move.y, box.width, box.height);
                Rect union = Rect.MinMaxRect(Mathf.Min(box.xMin, moved.xMin), Mathf.Min(box.yMin, moved.yMin), Mathf.Max(box.xMax, moved.xMax), Mathf.Max(box.yMax, moved.yMax));
                if (union.Overlaps(r)) return true;
            }
            return false;
        }

        internal override void FindFrame(TerraCreature n)
        {
            if (n.Velocity.y == 0f) n.SpriteDirection = n.Direction;
            n.Frame = n.Velocity.y != 0f ? 2 : n.AiState[1] > 0f ? 1 : 0;
        }
    }
}
