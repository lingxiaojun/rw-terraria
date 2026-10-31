using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 穿墙多节蠕虫：头生成并拖动各节（房间倒序更新，所以由头在自己移动之后依次拖），各节共用头的血量，一节消失相邻各节随之消失。
    [NpcAiStyle(6)]
    internal sealed class Ai006Worm : NpcAi
    {
        private sealed class Link
        {
            internal TerraCreature Ahead, Behind;
            internal bool Tail;
        }

        private static readonly ConditionalWeakTable<TerraCreature, Link> Links = new ConditionalWeakTable<TerraCreature, Link>();

        private static bool IsHead(TerraCreature n) => ContentDb.Strs(n.AiData, "segments").Length > 0;

        private static bool Alive(TerraCreature t, TerraCreature n) => t != null && !t.dead && !t.slatedForDeletetion && t.room == n.room;

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            if (!Links.TryGetValue(n, out Link l))
            {
                if (!IsHead(n) || ai[0] != 0f) { Perish(n); return; }
                l = Spawn(n);
            }
            if (l.Ahead != null && !Alive(l.Ahead, n) || !l.Tail && !Alive(l.Behind, n)) { Perish(n); return; }
            if (l.Ahead != null) return;
            ref Vector2 v = ref n.Velocity;
            if (v.x < 0f) n.SpriteDirection = 1;
            else if (v.x > 0f) n.SpriteDirection = -1;
            Fly(n);
        }

        internal override void FindFrame(TerraCreature n)
        {
            if (!Links.TryGetValue(n, out Link l) || l.Ahead != null) return;
            float spacing = ContentDb.Float(n.AiData, "spacing", n.Width);
            for (TerraCreature s = l.Behind; Alive(s, n) && Links.TryGetValue(s, out Link sl); s = sl.Behind)
            {
                Follow(s, sl.Ahead, spacing);
                s.Dragged();
            }
        }

        internal override void OnDeath(TerraCreature n)
        {
            if (!Links.TryGetValue(n, out Link l)) return;
            if (Alive(l.Ahead, n)) Perish(l.Ahead);
            if (Alive(l.Behind, n)) Perish(l.Behind);
        }

        private static Link Spawn(TerraCreature n)
        {
            var head = new Link();
            Links.Add(n, head);
            n.AiState[0] = 1f;
            Link prev = head;
            TerraCreature prevBody = n;
            string[] ids = ContentDb.Strs(n.AiData, "segments");
            CreatureHealth life = CreatureHealth.For(n);
            for (int i = 0; i < ids.Length; i++)
            {
                TerraSpec t = MonsterDefs.Get(ids[i], n.room.world.region?.name)?.Body?.Terra;
                int w = t?.Width ?? n.Width, h = t?.Height ?? n.Height;
                TerraCreature s = n.SpawnNpc(ids[i], new Vector2(n.Position.x + n.Width / 2 - w / 2, n.Position.y + n.Height - h));
                if (s == null) break;
                CreatureHealth.For(s).RealLife = life;
                var link = new Link { Ahead = prevBody };
                Links.Add(s, link);
                s.AiState[0] = 1f;
                prev.Behind = s;
                prev = link;
                prevBody = s;
            }
            prev.Tail = true;
            AutoTest.Runner.Trace($"terra {Monsters.Of(n)}: spawned {ids.Length} segments at {n.Position}");
            return head;
        }

        private static void Follow(TerraCreature n, TerraCreature ahead, float spacing)
        {
            Vector2 c = n.Center, a = ahead.Center;
            float dx = a.x - c.x, dy = a.y - c.y;
            n.Rotation = Mathf.Atan2(dy, dx) + 1.57f;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            float k = dist > 0f ? (dist - spacing) / dist : 0f;
            dx *= k;
            dy *= k;
            n.Velocity = Vector2.zero;
            n.Position += new Vector2(dx, dy);
            if (dx < 0f) n.SpriteDirection = 1;
            else if (dx > 0f) n.SpriteDirection = -1;
        }

        private static void Fly(TerraCreature n)
        {
            var data = n.AiData;
            float speed = ContentDb.Float(data, "speed", 8f), accel = ContentDb.Float(data, "accel", 0.07f);
            if (n.Target == null || n.Target.dead || n.Target.room != n.room) n.TargetClosest();
            ref Vector2 v = ref n.Velocity;
            Player p = n.Target;
            if (p == null)
            {
                Climb(n, speed, accel);
                n.Rotation = Mathf.Atan2(v.y, v.x) + Mathf.PI / 2f;
                return;
            }
            Vector2 tc = PlayerSys.PlayerBody.For(p).Center, c = n.Center;
            float tx = (int)(tc.x / 16f) * 16, ty = (int)(tc.y / 16f) * 16;
            float dx = tx - (int)(c.x / 16f) * 16, dy = ty - (int)(c.y / 16f) * 16;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            float adx = Mathf.Abs(dx), ady = Mathf.Abs(dy);
            if (dist > 0f)
            {
                dx *= speed / dist;
                dy *= speed / dist;
            }
            bool turn = false;
            float sum = Mathf.Abs(v.x) + Mathf.Abs(v.y);
            if ((v.x > 0f && dx < 0f || v.x < 0f && dx > 0f || v.y > 0f && dy < 0f || v.y < 0f && dy > 0f) && sum > accel / 2f && dist < 300f)
            {
                turn = true;
                if (sum < speed) v *= 1.1f;
            }
            if (c.y > tc.y)
            {
                turn = true;
                Climb(n, speed, accel);
            }
            if (!turn) Steer(ref v, dx, dy, adx, ady, speed, accel);
            n.Rotation = Mathf.Atan2(v.y, v.x) + Mathf.PI / 2f;
        }

        private static void Climb(TerraCreature n, float speed, float accel)
        {
            ref Vector2 v = ref n.Velocity;
            if (Mathf.Abs(v.x) < speed / 2f)
            {
                if (v.x == 0f) v.x -= n.Direction;
                v.x *= 1.1f;
            }
            else if (v.y > -speed) v.y -= accel;
        }

        private static void Steer(ref Vector2 v, float dx, float dy, float adx, float ady, float speed, float accel)
        {
            if (v.x > 0f && dx > 0f || v.x < 0f && dx < 0f || v.y > 0f && dy > 0f || v.y < 0f && dy < 0f)
            {
                if (v.x < dx) v.x += accel;
                else if (v.x > dx) v.x -= accel;
                if (v.y < dy) v.y += accel;
                else if (v.y > dy) v.y -= accel;
                if (Mathf.Abs(dy) < speed * 0.2f && (v.x > 0f && dx < 0f || v.x < 0f && dx > 0f))
                    v.y += v.y > 0f ? accel * 2f : -accel * 2f;
                if (Mathf.Abs(dx) < speed * 0.2f && (v.y > 0f && dy < 0f || v.y < 0f && dy > 0f))
                    v.x += v.x > 0f ? accel * 2f : -accel * 2f;
            }
            else if (adx > ady)
            {
                if (v.x < dx) v.x += accel * 1.1f;
                else if (v.x > dx) v.x -= accel * 1.1f;
                if (Mathf.Abs(v.x) + Mathf.Abs(v.y) < speed * 0.5f) v.y += v.y > 0f ? accel : -accel;
            }
            else
            {
                if (v.y < dy) v.y += accel * 1.1f;
                else if (v.y > dy) v.y -= accel * 1.1f;
                if (Mathf.Abs(v.x) + Mathf.Abs(v.y) < speed * 0.5f) v.x += v.x > 0f ? accel : -accel;
            }
        }

        private static void Perish(TerraCreature n)
        {
            int blood = CreatureHealth.For(n).BloodDust;
            if (blood >= 0)
                for (int i = 0; i < 10; i++)
                {
                    TerraDust d = TileFeedback.For(n.room).NewDustDirect(n.Position, n.Width, n.Height, blood, 0f, 0f, 0, default, 1.5f);
                    d.Velocity *= 2f;
                    d.NoGravity = true;
                }
            n.Die();
        }

        internal override bool FellOut(TerraCreature n) => true;

        internal override bool DrawBehind(TerraCreature n) => !IsHead(n);
    }
}
