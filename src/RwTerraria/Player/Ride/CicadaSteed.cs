using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 蝉乌贼坐骑：玩家吊在它身下，体力按被抓时算，消耗减半
    internal static class CicadaSteed
    {
        private const float ChargeReach = 100f, ChargeChance = 1f / 40f, Weight = 0.1f, DownWeight = 0.3f, Ceiling = 40f, Tired = 1f / 3f, Rest = 2f;

        internal sealed class Steed : Riding.Kind
        {
            internal override bool Is(Creature c) => c is Cicada;
            internal override bool Hangs => true;

            internal override float Like(Creature c, Player p)
            {
                CicadaAI ai = ((Cicada)c).AI;
                Tracker.CreatureRepresentation rep = ai?.tracker.RepresentationForCreature(p.abstractCreature, false);
                return rep == null ? Riding.CommunityLike(c.abstractCreature, p) : ai.LikeOfPlayer(rep);
            }

            internal override void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing)
            {
                BodyChunk body = c.bodyChunks[0];
                up = Vector2.up;
                feet = body.pos - new Vector2(0f, body.rad + TerraScale.HitboxH);
                facing = c.bodyChunks[0].pos.x < c.bodyChunks[1].pos.x ? -1 : 1;
            }

            internal override bool Fits(Room room, IntVector2 tile) => !Blocks(room, tile.x, tile.y - 1) && !Blocks(room, tile.x, tile.y - 2);

            internal override string Lost(Riding.Ride r) => r.Stamina < Tired && r.Supported ? "tired" : null;
        }

        private static bool Blocks(Room room, int x, int y)
        {
            Room.Tile.TerrainType t = room.GetTile(x, y).Terrain;
            return t == Room.Tile.TerrainType.Solid || t == Room.Tile.TerrainType.Slope;
        }

        internal static void Enable()
        {
            On.CicadaAI.Update += (orig, self) =>
            {
                orig(self);
                if (!Riding.Drive(self, out Player p, out Riding.Ride r, out Vector2 dir))
                {
                    if (self.behavior != CicadaAI.Behavior.Flee && Followers.Steer(self, out bool close, Followers.Coming(self.cicada) ? 2 : (int?)null))
                    {
                        self.behavior = close ? CicadaAI.Behavior.Idle : CicadaAI.Behavior.FollowFriend;
                        // 露天房间往上没有顶，飞出顶边就找不回路，所以压回去
                        Cicada fc = self.cicada;
                        if (fc.mainBodyChunk.pos.y > fc.room.PixelHeight - Ceiling)
                            foreach (BodyChunk ch in fc.bodyChunks) ch.vel.y -= DownWeight;
                    }
                    return;
                }
                // Idle 会趴到墙上
                self.behavior = CicadaAI.Behavior.FollowFriend;
                Cicada c = self.cicada;
                bool supported = Brace(c);
                Tire(c, r, supported, dir);
                bool ceiling = c.mainBodyChunk.pos.y > c.room.PixelHeight - Ceiling;
                float weight = ceiling || dir.y < 0f ? DownWeight : dir.y > 0f ? 0f : Weight;
                foreach (BodyChunk ch in c.bodyChunks) ch.vel.y -= weight;
                BodyChunk near = Riding.Near(c, c.mainBodyChunk.pos, Riding.Target(p), out float d);
                if (near != null && d < ChargeReach && c.chargeCounter == 0 && Random.value < ChargeChance) c.Charge(near.pos);
            };
        }

        // 雨世界不把吊着的玩家当抓着、照样回体力，所以体力另记在这次骑乘上
        private static void Tire(Cicada c, Riding.Ride r, bool supported, Vector2 dir)
        {
            r.Supported = supported;
            float s = r.Stamina ?? c.stamina;
            if (!supported) s -= 1f / (c.gender ? 380f : 240f);
            else if (s < Tired) s += 1f / (dir == Vector2.zero ? 600f : 900f);
            else if (s < 2f / 3f) s += 0.004f;
            else s += 1f / 30f;
            c.stamina = Mathf.Clamp01(s);
            r.Stamina = c.stamina;
        }

        private static bool Brace(Cicada c)
        {
            Riding.Seat(c, out Vector2 feet, out _, out _);
            WorldSys.FineGrid g = WorldSys.FineGrid.For(c.room);
            float w = TerraScale.HitboxW, h = TerraScale.HitboxH, x0 = feet.x - w / 2f, x1 = feet.x + w / 2f;
            bool Solid(float x, float y) => g.Solid(Mathf.FloorToInt(x / 10f), Mathf.FloorToInt(y / 10f));
            float lift = 0f;
            for (float x = x0; x <= x1; x += w / 3f)
                for (float y = feet.y; y < feet.y + h / 2f; y += 2f)
                    if (Solid(x, y)) lift = Mathf.Max(lift, (Mathf.Floor(y / 10f) + 1f) * 10f - feet.y);
            float shift = 0f;
            for (float y = feet.y + lift + 2f; y < feet.y + h; y += 4f)
            {
                if (Solid(x0, y)) shift = Mathf.Max(shift, (Mathf.Floor(x0 / 10f) + 1f) * 10f - x0);
                if (Solid(x1, y)) shift = Mathf.Min(shift, Mathf.Floor(x1 / 10f) * 10f - x1);
            }
            var push = new Vector2(shift, lift);
            if (push != Vector2.zero)
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    ch.pos += push;
                    if (lift > 0f) ch.vel.y = Mathf.Max(ch.vel.y, 0f);
                    if (shift != 0f && Mathf.Sign(ch.vel.x) != Mathf.Sign(shift)) ch.vel.x = 0f;
                }
            return lift > 0f || Solid(feet.x, feet.y - Rest);
        }
    }
}
