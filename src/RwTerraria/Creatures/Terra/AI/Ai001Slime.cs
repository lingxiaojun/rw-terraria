using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 史莱姆：着地计时起跳，空中朝目标微调，卡住掉头；可配置死时分裂。
    [NpcAiStyle(1)]
    internal sealed class Ai001Slime : NpcAi
    {
        private const float Cycle = -1000f;
        private static readonly Vector2 SmallJump = new Vector2(2f, -6f), BigJump = new Vector2(3f, -8f);

        private static Vector2 Jump(System.Collections.Generic.Dictionary<string, object> data, string key, Vector2 def)
        {
            float[] v = ContentDb.Floats(data, key);
            return v.Length >= 2 ? new Vector2(v[0], v[1]) : def;
        }

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            var data = n.AiData;
            bool angry = Phenomena.Night(n.room) || n.Life != n.LifeMax || ContentDb.Bool(data, "angry");
            float boost = ContentDb.Float(data, "timerBoost", 0f);
            int dust = ContentDb.Int(data, "dust", -1);
            if (dust >= 0)
                TileFeedback.For(n.room).NewDustDirect(n.Position, n.Width, n.Height, dust, n.Velocity.x * 0.2f, n.Velocity.y * 0.2f, 100, default, 1.7f).NoGravity = true;
            if (ai[2] > 1f) ai[2] -= 1f;
            if (n.Wet)
            {
                if (n.CollideY) n.Velocity.y = -2f;
                if (n.Velocity.y < 0f && ai[3] == n.Position.x)
                {
                    n.Direction *= -1;
                    ai[2] = 200f;
                }
                if (n.Velocity.y > 0f) ai[3] = n.Position.x;
                if (n.Velocity.y > 2f) n.Velocity.y *= 0.9f;
                n.Velocity.y -= 0.5f;
                if (n.Velocity.y < -4f) n.Velocity.y = -4f;
                if (ai[2] == 1f && angry) n.TargetClosest();
            }
            n.AiAction = 0;
            if (ai[2] == 0f)
            {
                ai[0] = -100f;
                ai[2] = 1f;
                n.TargetClosest();
            }
            if (n.Velocity.y == 0f)
            {
                if (n.CollideY && n.OldVelocity.y != 0f && PlayerSys.TerraCollision.SolidCollision(n.Tiles, n.Position, n.Width, n.Height))
                    n.Position.x -= n.Velocity.x + n.Direction;
                if (ai[3] == n.Position.x)
                {
                    n.Direction *= -1;
                    ai[2] = 200f;
                }
                ai[3] = 0f;
                n.Velocity.x *= 0.8f;
                if (n.Velocity.x > -0.1f && n.Velocity.x < 0.1f) n.Velocity.x = 0f;
                if (angry) ai[0] += 1f;
                ai[0] += 1f + boost;
                int jump = 0;
                if (ai[0] >= 0f) jump = 1;
                if (ai[0] >= Cycle && ai[0] <= Cycle * 0.5f) jump = 2;
                if (ai[0] >= Cycle * 2f && ai[0] <= Cycle * 1.5f) jump = 3;
                if (jump > 0)
                {
                    if (angry && ai[2] == 1f) n.TargetClosest();
                    if (jump == 3)
                    {
                        Vector2 big = Jump(data, "bigJump", BigJump);
                        n.Velocity.y = big.y;
                        n.Velocity.x += big.x * n.Direction;
                        ai[0] = -200f;
                        ai[3] = n.Position.x;
                    }
                    else
                    {
                        Vector2 small = Jump(data, "smallJump", SmallJump);
                        n.Velocity.y = small.y;
                        n.Velocity.x += small.x * n.Direction;
                        ai[0] = -120f + (jump == 1 ? Cycle : Cycle * 2f);
                    }
                }
                else if (ai[0] >= -30f) n.AiAction = 1;
            }
            else if (n.Target != null && ((n.Direction == 1 && n.Velocity.x < 3f) || (n.Direction == -1 && n.Velocity.x > -3f)))
            {
                if (n.CollideX && Mathf.Abs(n.Velocity.x) == 0.2f) n.Position.x -= 1.4f * n.Direction;
                if (n.CollideY && n.OldVelocity.y != 0f && PlayerSys.TerraCollision.SolidCollision(n.Tiles, n.Position, n.Width, n.Height))
                    n.Position.x -= n.Velocity.x + n.Direction;
                if ((n.Direction == -1 && n.Velocity.x < 0.01f) || (n.Direction == 1 && n.Velocity.x > -0.01f)) n.Velocity.x += 0.2f * n.Direction;
                else n.Velocity.x *= 0.93f;
            }
        }

        internal override void OnDeath(TerraCreature n)
        {
            var split = ContentDb.Obj(n.AiData, "split");
            string id = ContentDb.Str(split, "monster");
            if (id == null) return;
            int k = Random.Range(ContentDb.Int(split, "min", 2), ContentDb.Int(split, "max", 3) + 1);
            for (int i = 0; i < k; i++)
            {
                MonsterDef def = MonsterDefs.Get(id, n.room.world.region?.name);
                TerraSpec t = def?.Body?.Terra;
                int w = t?.Width ?? 16, h = t?.Height ?? 16;
                TerraCreature b = n.SpawnNpc(id, new Vector2(n.Position.x + n.Width / 2 - w / 2, n.Position.y + n.Height - h));
                if (b == null) continue;
                b.Velocity = new Vector2(n.Velocity.x * 2f + Random.Range(-20, 20) * 0.1f + i * n.Direction * 0.3f, n.Velocity.y - Random.Range(0, 10) * 0.1f - i);
                b.AiState[0] = -1000 * Random.Range(0, 3);
            }
        }

        internal override void FindFrame(TerraCreature n)
        {
            int act = n.AiAction == 1 ? 4 : n.Velocity.y < 0f ? 2 : n.Velocity.y > 0f ? 3 : n.Velocity.x != 0f ? 1 : 0;
            n.FrameCounter += 1.0;
            if (act > 0) n.FrameCounter += 1.0;
            if (act == 4) n.FrameCounter += 1.0;
            if (n.FrameCounter >= 8.0)
            {
                n.Frame++;
                n.FrameCounter = 0.0;
            }
            if (n.Frame >= n.Spec.Frames) n.Frame = 0;
        }
    }
}
