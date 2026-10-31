using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>蜈蚣甲片：带甲片的节先由甲片吃伤害，扣完碎落。</summary>
    internal static class CentipedePlates
    {
        private static readonly ConditionalWeakTable<Creature, float[]> Lives = new ConditionalWeakTable<Creature, float[]>();

        /// <summary>各节甲片的剩余血量；不带甲片的怪为 null。</summary>
        internal static float[] Life(Creature c)
        {
            if (!(c is Centipede cp)) return null;
            if (Lives.TryGetValue(c, out float[] l)) return l;
            float life = ContentDb.Float(ContentDb.Obj(MonsterDefs.Of(c)?.Raw, "plates"), "life", 0f);
            if (life <= 0f) return null;
            l = new float[c.bodyChunks.Length];
            for (int i = 0; i < l.Length; i++) l[i] = cp.CentiState.shells[i] ? life : 0f;
            Lives.Add(c, l);
            return l;
        }

        internal static void Slice(Creature to, float[] from, int offset, int n)
        {
            Lives.Remove(to);
            if (from == null) return;
            var l = new float[n];
            System.Array.Copy(from, offset, l, 0, n);
            Lives.Add(to, l);
        }

        internal static bool AbsorbPoint(Creature c, Vector2 point, int damage)
        {
            float[] l = Life(c);
            if (l == null || c.room == null) return false;
            float h = FineGrid.For(c.room).Height * 10f;
            Vector2 at = TerraScale.ToRoom(point, h);
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < c.bodyChunks.Length; i++)
            {
                float d = Vector2.Distance(c.bodyChunks[i].pos, at) - Creatures.MonsterBody.HitRadius(c.bodyChunks[i]);
                if (d < bd) { bd = d; best = i; }
            }
            return l[best] > 0f && Hit((Centipede)c, l, best, damage);
        }

        internal static bool AbsorbSwing(Creature c, Rect box, Vector2 from, int damage)
        {
            float[] l = Life(c);
            if (l == null || c.room == null) return false;
            float h = FineGrid.For(c.room).Height * 10f;
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < c.bodyChunks.Length; i++)
            {
                Vector2 t = TerraScale.ToTerra(c.bodyChunks[i].pos, h);
                float r = Creatures.MonsterBody.HitRadius(c.bodyChunks[i]) / TerraScale.Px;
                float nx = Mathf.Clamp(t.x, box.xMin, box.xMax), ny = Mathf.Clamp(t.y, box.yMin, box.yMax);
                if ((t.x - nx) * (t.x - nx) + (t.y - ny) * (t.y - ny) > r * r) continue;
                if (l[i] <= 0f) return false;
                float d = (t - from).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best >= 0 && Hit((Centipede)c, l, best, damage);
        }

        private static bool Hit(Centipede c, float[] l, int i, int damage)
        {
            l[i] -= Mathf.Max(1, damage - CreatureHealth.For(c).Defense / 2);
            BodyChunk ch = c.bodyChunks[i];
            Room room = c.room;
            AutoTest.Runner.Trace($"centipede plate {i}: {Mathf.Max(0f, l[i]):0} left");
            if (l[i] > 0f)
            {
                room.PlaySound(SoundID.Spear_Bounce_Off_Creauture_Shell, ch);
                for (int s = 0; s < 3; s++) room.AddObject(new Spark(ch.pos, Custom.RNV() * Random.Range(2f, 5f), Color.white, null, 6, 12));
                return true;
            }
            l[i] = 0f;
            c.CentiState.shells[i] = false;
            room.PlaySound(SoundID.Red_Centipede_Shield_Falloff, ch);
            if (c.graphicsModule is CentipedeGraphics g)
                for (int s = 0; s < 2; s++)
                    room.AddObject(new CentipedeShell(ch.pos, Custom.RNV() * Random.Range(3f, 7f), g.hue, g.saturation, ch.rad * 1.8f / 14f * 1.2f, ch.rad * 1.3f / 11f * 1.2f));
            return true;
        }
    }
}
