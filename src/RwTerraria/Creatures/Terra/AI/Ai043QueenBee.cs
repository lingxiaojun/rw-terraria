using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 蜂王：随机换招（冲撞、放蜜蜂、射毒刺、飞回）；本体限制在房间外 Margin 以内，没有目标时减速悬停。
    [NpcAiStyle(43)]
    internal sealed class Ai043QueenBee : NpcAi
    {
        private const float Margin = 96f;
        private const int StingerType = 719;

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            bool expert = WorldOptions.Difficulty != Difficulty.Classic;
            int life = n.Life, max = Mathf.Max(1, n.LifeMax);
            if (expert) CreatureHealth.For(n).Defense = (MonsterDefs.Of(n)?.Stats.Defense ?? 0) + (int)(20f * (1f - (float)life / max));
            if (n.Target == null || n.Target.room != n.room) n.TargetClosest();
            if (n.Target == null)
            {
                n.Velocity *= 0.95f;
                local[0] = 0f;
                return;
            }
            Dictionary<string, object> data = n.AiData;
            float enrage = ContentDb.Float(data, "enrage", 0f);
            ItemUser u = ItemUser.For(n.Target);
            Vector2 tc = u.Center;
            float dist = Vector2.Distance(n.Center, tc);
            if (dist > 3000f) ai[0] = 4f;
            if (ai[0] == -1f)
            {
                float last = ai[1];
                int next;
                do
                {
                    next = Random.Range(0, 3);
                    if (next == 1) next = 2;
                    else if (next == 2) next = 3;
                }
                while (next == last);
                ai[0] = next;
                ai[1] = 0f;
                ai[2] = 0f;
            }
            else if (ai[0] == 0f) Dash(n, expert, enrage, life, max, tc);
            else if (ai[0] == 2f)
            {
                n.TargetClosest();
                n.SpriteDirection = n.Direction;
                Vector2 d = new Vector2(tc.x, tc.y - 200f) - n.Center;
                if (d.magnitude < 200f)
                {
                    ai[0] = 1f;
                    ai[1] = 0f;
                }
                else Steer(n, d, expert ? 0.1f : 0.07f, 1f);
            }
            else if (ai[0] == 1f) Bees(n, expert, enrage, life, max, tc, dist);
            else if (ai[0] == 3f) Stingers(n, expert, enrage, life, max, tc, u.TopLeft.y);
            else if (ai[0] == 4f)
            {
                local[0] = 1f;
                Vector2 to = (tc - n.Center).normalized * 14f;
                n.Velocity = (n.Velocity * 14f + to) / 15f;
                n.Direction = n.Velocity.x < 0f ? -1 : 1;
                n.SpriteDirection = n.Direction;
                if (dist < 2000f)
                {
                    ai[0] = -1f;
                    local[0] = 0f;
                }
            }
            Confine(n);
        }

        private static void Dash(TerraCreature n, bool expert, float enrage, int life, int max, Vector2 tc)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            int dashes = 2;
            if (expert)
            {
                if (life < max / 2) dashes++;
                if (life < max / 3) dashes++;
                if (life < max / 5) dashes++;
            }
            dashes += (int)enrage;
            if (ai[1] > 2 * dashes && ai[1] % 2f == 0f)
            {
                ai[0] = -1f;
                ai[1] = 0f;
                ai[2] = 0f;
                return;
            }
            if (ai[1] % 2f == 0f)
            {
                n.TargetClosest();
                if (Mathf.Abs(n.Center.y - tc.y) < 20f + 20f * enrage)
                {
                    local[0] = 1f;
                    ai[1] += 1f;
                    ai[2] = 0f;
                    float speed = 12f;
                    if (expert)
                    {
                        speed = 16f;
                        if (life < max * 0.75) speed += 2f;
                        if (life < max * 0.5) speed += 2f;
                        if (life < max * 0.25) speed += 2f;
                        if (life < max * 0.1) speed += 2f;
                    }
                    speed += 7f * enrage;
                    n.Velocity = (tc - n.Center).normalized * speed;
                    n.SpriteDirection = n.Direction;
                    n.PlaySound(Audio.TerraSoundID.Zombie, 125);
                    return;
                }
                local[0] = 0f;
                float maxV = 12f, acc = 0.15f;
                if (expert)
                {
                    if (life < max * 0.75) { maxV += 1f; acc += 0.05f; }
                    if (life < max * 0.5) { maxV += 1f; acc += 0.05f; }
                    if (life < max * 0.25) { maxV += 2f; acc += 0.05f; }
                    if (life < max * 0.1) { maxV += 2f; acc += 0.1f; }
                }
                maxV += 3f * enrage;
                acc += 0.5f * enrage;
                n.Velocity.y += n.Center.y < tc.y ? acc : -acc;
                n.Velocity.y = Mathf.Clamp(n.Velocity.y, -maxV, maxV);
                float dx = Mathf.Abs(n.Center.x - tc.x);
                if (dx > 600f) n.Velocity.x += 0.15f * n.Direction;
                else if (dx < 300f) n.Velocity.x -= 0.15f * n.Direction;
                else n.Velocity.x *= 0.8f;
                n.Velocity.x = Mathf.Clamp(n.Velocity.x, -16f, 16f);
                n.SpriteDirection = n.Direction;
                return;
            }
            n.Direction = n.Velocity.x < 0f ? -1 : 1;
            n.SpriteDirection = n.Direction;
            int over = 600;
            if (expert)
            {
                if (life < max * 0.1) over = 300;
                else if (life < max * 0.25) over = 450;
                else if (life < max * 0.5) over = 500;
                else if (life < max * 0.75) over = 550;
            }
            int side = n.Center.x < tc.x ? -1 : 1;
            over -= (int)(100f * enrage);
            bool past = false;
            if (n.Direction == side && (Mathf.Abs(n.Center.x - tc.x) > over || Outside(n, n.Direction))) past = true;
            if (Mathf.Abs(n.Center.y - tc.y) > over * 1.5f) past = true;
            if (past) ai[2] = 1f;
            if (enrage > 0f && past) n.Velocity *= 0.5f;
            if (ai[2] != 1f)
            {
                local[0] = 1f;
                return;
            }
            n.TargetClosest();
            n.SpriteDirection = n.Direction;
            local[0] = 0f;
            n.Velocity *= 0.9f;
            float stop = 0.1f;
            if (expert)
            {
                if (life < max / 2) { n.Velocity *= 0.9f; stop += 0.05f; }
                if (life < max / 3) { n.Velocity *= 0.9f; stop += 0.05f; }
                if (life < max / 5) { n.Velocity *= 0.9f; stop += 0.05f; }
            }
            if (enrage > 0f) n.Velocity *= 0.7f;
            if (Mathf.Abs(n.Velocity.x) + Mathf.Abs(n.Velocity.y) < stop)
            {
                ai[2] = 0f;
                ai[1] += 1f;
            }
        }

        private static void Bees(TerraCreature n, bool expert, float enrage, int life, int max, Vector2 tc, float dist)
        {
            float[] ai = n.AiState;
            n.LocalAi[0] = 0f;
            n.TargetClosest();
            Vector2 mouth = Mouth(n);
            ai[1] += 1f;
            if (expert)
            {
                if (life < max * 0.75) ai[1] += 0.25f;
                if (life < max * 0.5) ai[1] += 0.25f;
                if (life < max * 0.25) ai[1] += 0.25f;
                if (life < max * 0.1) ai[1] += 0.25f;
            }
            bool spawn = false;
            if (ai[1] > (int)(40f - 18f * enrage))
            {
                ai[1] = 0f;
                ai[2] += 1f;
                spawn = true;
            }
            if (spawn && n.CanHitLine(mouth, tc))
            {
                n.PlaySound(Audio.TerraSoundID.NPCHit);
                SpawnBee(n, mouth, tc);
            }
            if (dist > 400f || !n.CanHitLine(mouth + new Vector2(0f, -30f), tc)) Steer(n, tc - mouth, 0.1f, 1f);
            else n.Velocity *= 0.9f;
            n.SpriteDirection = n.Direction;
            if (ai[2] > 5f)
            {
                ai[0] = -1f;
                ai[1] = 1f;
            }
        }

        private static void SpawnBee(TerraCreature n, Vector2 mouth, Vector2 tc)
        {
            string[] ids = ContentDb.Strs(n.AiData, "minions");
            if (ids.Length == 0) return;
            TerraCreature m = n.SpawnNpc(ids[Random.Range(0, ids.Length)], mouth);
            if (m == null) return;
            m.PlaceAt(new Vector2(mouth.x - m.Width / 2, mouth.y - m.Height));
            m.Velocity = (tc - n.Center).normalized * 5f;
        }

        private static void Stingers(TerraCreature n, bool expert, float enrage, int life, int max, Vector2 tc, float targetTop)
        {
            float[] ai = n.AiState;
            float acc = expert ? 0.075f : 0.05f;
            acc += 0.2f * enrage;
            Vector2 mouth = Mouth(n);
            Vector2 d = new Vector2(tc.x, tc.y - 300f) - n.Center;
            ai[1] += 1f;
            int every = 40;
            if (expert) every = life < max * 0.1 ? 15 : life < max / 3 ? 25 : life >= max / 2 ? 35 : 30;
            every -= (int)(5f * enrage);
            if ((int)ai[1] % every == every - 1 && n.Position.y + n.Height < targetTop && n.CanHitLine(mouth, tc))
            {
                n.PlaySound(Audio.TerraSoundID.ItemN(17));
                float speed = 8f;
                if (expert) speed += 2f;
                if (expert && life < max * 0.1) speed += 3f;
                speed += 7f * enrage;
                int sx = Mathf.Max(1, (int)(80f - 39f * enrage)), sy = Mathf.Max(1, (int)(40f - 19f * enrage));
                Vector2 aim = tc - mouth + new Vector2(Random.Range(-sx, sx + 1), Random.Range(-sy, sy + 1));
                Proj p = HostileShots.Fire(n.Target, n, "stinger", StingerType, mouth, aim.normalized * speed, ContentDb.Int(n.AiData, "stinger", 11));
                if (p != null) p.TimeLeft = 300;
            }
            if (!n.CanHitLine(mouth + new Vector2(0f, -30f), tc)) Steer(n, tc - mouth, enrage > 0f ? 0.5f : 0.1f, 1f);
            else if (d.magnitude > 100f)
            {
                n.TargetClosest();
                n.SpriteDirection = n.Direction;
                Steer(n, d, acc, 2f);
            }
            if (ai[1] > every * (20f - 5f * enrage))
            {
                ai[0] = -1f;
                ai[1] = 3f;
            }
        }

        private static Vector2 Mouth(TerraCreature n) =>
            new Vector2(n.Position.x + n.Width / 2 + Random.Range(0, 20) * n.Direction, n.Position.y + n.Height * 0.8f);

        private static void Steer(TerraCreature n, Vector2 d, float acc, float reverse)
        {
            ref Vector2 v = ref n.Velocity;
            if (v.x < d.x) { v.x += acc; if (v.x < 0f && d.x > 0f) v.x += acc * reverse; }
            else if (v.x > d.x) { v.x -= acc; if (v.x > 0f && d.x < 0f) v.x -= acc * reverse; }
            if (v.y < d.y) { v.y += acc; if (v.y < 0f && d.y > 0f) v.y += acc * reverse; }
            else if (v.y > d.y) { v.y -= acc; if (v.y > 0f && d.y < 0f) v.y -= acc * reverse; }
        }

        private static float RoomW(TerraCreature n) => n.Tiles.Grid.Width * 16f;

        private static bool Outside(TerraCreature n, int dir) =>
            dir < 0 ? n.Center.x <= -Margin : n.Center.x >= RoomW(n) + Margin;

        private static void Confine(TerraCreature n)
        {
            float w = RoomW(n), h = n.Tiles.HeightPx;
            Vector2 c = n.Center;
            if (c.x < -Margin) { n.Position.x += -Margin - c.x; n.Velocity.x = Mathf.Max(0f, n.Velocity.x); }
            else if (c.x > w + Margin) { n.Position.x -= c.x - w - Margin; n.Velocity.x = Mathf.Min(0f, n.Velocity.x); }
            if (c.y < -Margin) { n.Position.y += -Margin - c.y; n.Velocity.y = Mathf.Max(0f, n.Velocity.y); }
            else if (c.y > h + Margin) { n.Position.y -= c.y - h - Margin; n.Velocity.y = Mathf.Min(0f, n.Velocity.y); }
        }

        internal override bool FellOut(TerraCreature n) => true;

        internal override void Arrive(TerraCreature n)
        {
            n.TargetClosest(false);
            float x = n.Position.x;
            if (n.Target != null)
            {
                Vector2 tc = PlayerSys.PlayerBody.For(n.Target).Center;
                x = Mathf.Clamp(tc.x + (Random.Range(0, 2) == 0 ? -480f : 480f), 0f, RoomW(n)) - n.Width / 2;
            }
            n.PlaceAt(new Vector2(x, -n.Height));
            float[] ai = n.AiState;
            ai[0] = -1f;
            ai[1] = 0f;
            ai[2] = 0f;
            n.LocalAi[0] = 0f;
        }

        internal override void FindFrame(TerraCreature n)
        {
            n.FrameCounter += 1.0;
            bool dash = n.LocalAi[0] == 1f;
            if (n.FrameCounter > 4.0)
            {
                n.Frame++;
                n.FrameCounter = 0.0;
            }
            if (dash)
            {
                if (n.Frame >= 4) n.Frame = 0;
                return;
            }
            if (n.Frame < 4 || n.Frame >= 12) n.Frame = 4;
        }
    }
}
