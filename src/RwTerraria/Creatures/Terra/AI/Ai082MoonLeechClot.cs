using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Projectiles;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 月蛭凝块：从头的吸血舌飞入头的嘴里，回复头、心脏、左右手的血量。
    [NpcAiStyle(82)]
    internal sealed class Ai082MoonLeechClot : NpcAi
    {
        private const float Travel = 90f, Heal = 1000f;
        private static readonly Vector2 Mouth = new Vector2(0f, 216f);

        private sealed class Link
        {
            internal TerraCreature Head;
            internal Proj Tongue;
            internal Vector2 From;
        }

        private static readonly ConditionalWeakTable<TerraCreature, Link> Links = new ConditionalWeakTable<TerraCreature, Link>();

        internal static void Bind(TerraCreature clot, TerraCreature head, Proj tongue) =>
            Links.Add(clot, new Link { Head = head, Tongue = tongue, From = tongue.Center });

        internal override void OnSpawn(TerraCreature n) => n.Hidden = true;

        internal override void AI(TerraCreature n)
        {
            if (!Links.TryGetValue(n, out Link l) || !MoonLordParts.Alive(l.Head)) { n.Die(); return; }
            if (l.Tongue != null && l.Tongue.Active) l.From = l.Tongue.Center;
            float[] ai = n.AiState;
            ai[2]++;
            if (ai[2] >= Travel)
            {
                Absorb(l.Head);
                n.Die();
                return;
            }
            n.Velocity = Vector2.zero;
            Vector2 c = Vector2.Lerp(l.From, l.Head.Center + Mouth, ai[2] / Travel);
            n.Position = c - new Vector2(n.Width, n.Height) * 0.5f;
            TileFeedback fx = TileFeedback.For(n.room);
            Vector2 ring = Vector2.up * -n.Height / 2f;
            for (int i = 0; i < 6; i++)
            {
                TerraDust d = fx.NewDustDirect(c - Vector2.one * 4f + Geom.Rotate(ring, i * Mathf.PI * 2f / 6f), 0, 0, 229);
                d.Velocity = -Vector2.up;
                d.NoGravity = true;
                d.Scale = 0.7f;
            }
            ring = Vector2.up * -n.Height / 6f;
            for (int i = 0; i < 3; i++)
            {
                TerraDust d = fx.NewDustDirect(c - Vector2.one * 4f + Geom.Rotate(ring, i * Mathf.PI * 2f / 6f), 0, 0, 229, 0f, -2f);
                d.NoGravity = true;
                d.Scale = 1.5f;
            }
        }

        private static void Absorb(TerraCreature head)
        {
            TerraCreature core = MoonLordParts.CoreOf(head);
            float left = Heal;
            foreach (TerraCreature t in new[] { head, core, core != null ? MoonLordParts.HandOf(core, 0) : null, core != null ? MoonLordParts.HandOf(core, 1) : null })
            {
                if (t == null || left <= 0f) continue;
                CreatureHealth h = CreatureHealth.For(t);
                int add = (int)Mathf.Min(left, h.LifeMax - h.Life);
                if (add <= 0) continue;
                left -= add;
                h.Life += add;
                MoonLordParts.HealText(t, add);
            }
            AutoTest.Runner.Trace($"moon lord: leech clot healed {Heal - left}");
        }

        internal override bool FellOut(TerraCreature n) => true;
    }
}
