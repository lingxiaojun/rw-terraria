using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>鞭子：挥出、结算沿鞭身的命中。</summary>
    [AiStyle(165)]
    internal sealed class Ai165Whip : ProjAi
    {
        internal override bool AutoDirection => false;

        internal static void Settings(Proj p, out float timeToFlyOut, out int segments, out float range)
        {
            timeToFlyOut = p.Host.Owner.ItemAnimationMax * p.MaxUpdates;
            segments = 20;
            range = 1f;
            switch (p.Type)
            {
                case 1104: segments = 36; range = 0.75f; break;
                case 1028: segments = 12; range = 0.75f; break;
                case 841: range = 0.75f; break;
                case 1029: range = 0.95f; break;
                case 1031: range = 1.1f; break;
                case 952: range = 0.95f; break;
                case 913: range = 1.4f; break;
                case 847: range = 1.75f; break;
                case 848: segments = 40; range = 1.6f; break;
            }
        }

        internal override void AI(Proj p)
        {
            var owner = p.Host.Owner;
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + Mathf.PI / 2f;
            p.Ai[0] += 1f;
            Settings(p, out float fly, out _, out _);
            p.Center = owner.ArmPosition + p.Velocity * (p.Ai[0] - 1f);
            p.SpriteDirection = Vector2.Dot(p.Velocity, Vector2.right) < 0f ? -1 : 1;
            if (p.Ai[0] >= fly) { p.Kill(); return; }
            owner.MatchItemTimeToItemAnimation();
            if (p.Ai[0] == (int)(fly / 2f))
            {
                List<Vector2> pts = Points(p, false);
                Vector2 tip = pts[pts.Count - 1];
                if (p.Type == 1029) ProjSound.Play(p, Audio.TerraSoundID.NPCDeathN(1), tip, 0f, 0.6f);
                else ProjSound.Item(p, 153, tip);
            }
            WhipDust.Emit(p, fly);
        }

        internal override bool Anchored(Proj p) => true;

        internal static List<Vector2> Points(Proj p, bool collision)
        {
            var list = new List<Vector2>();
            Settings(p, out float fly, out int segments, out float rangeMul);
            var owner = p.Host.Owner;
            float t = p.Ai[0] / fly;
            if (p.Type == 1028) t = Mathf.Lerp(0.3f, 0.95f, t);
            const float back = 0.5f, total = 1f + back;
            float bend = Mathf.PI * 10f * (1f - t * total) * -p.SpriteDirection / segments;
            float stretch = t * total, curl = 0f;
            if (stretch > 1f)
            {
                curl = (stretch - 1f) / back;
                stretch = Mathf.Lerp(1f, 0f, curl);
            }
            int useAnimation = p.Item?.Unprefixed?.UseAnimation ?? p.Item?.UseAnimation ?? owner.ItemAnimationMax;
            float reach = useAnimation * 2 * t * owner.Stats.Num("whipRangeMultiplier");
            float seg = p.Velocity.magnitude * reach * stretch * rangeMul / segments;
            Vector2 arm = owner.ArmPosition, a = arm, b = arm, c = arm;
            float ra = -Mathf.PI / 2f, rb = Mathf.PI / 2f + Mathf.PI / 2f * p.SpriteDirection, rc = Mathf.PI / 2f;
            list.Add(arm);
            float swing = collision ? 1f : p.Ai[1];
            for (int i = 0; i < segments; i++)
            {
                float f = (float)i / segments;
                float turn = bend * f * swing;
                Vector2 na = a + Dir(ra) * seg;
                Vector2 nc = c + Dir(rc) * (seg * 2f);
                Vector2 nb = b + Dir(rb) * (seg * 2f);
                float k = 1f - stretch, k2 = 1f - k * k;
                Vector2 mid = Vector2.Lerp(nc, na, k2 * 0.9f + 0.1f);
                Vector2 pt = Vector2.Lerp(nb, mid, k2 * 0.7f + 0.3f);
                Vector2 spin = arm + Vector2.Scale(pt - arm, new Vector2(1f, total));
                list.Add(RotateAround(spin, arm, p.Rotation + 4.712389f * curl * curl * p.SpriteDirection));
                ra += turn;
                rc += turn;
                rb += turn;
                a = na;
                c = nc;
                b = nb;
            }
            return list;
        }

        private static Vector2 Dir(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

        internal static Vector2 RotateAround(Vector2 v, Vector2 o, float a)
        {
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            Vector2 d = v - o;
            return o + new Vector2(d.x * cs - d.y * sn, d.x * sn + d.y * cs);
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            foreach (Vector2 pt in Points(p, true))
                if (p.Host.Overlaps(c, PointBox(p, pt))) return true;
            return false;
        }

        private static Rect PointBox(Proj p, Vector2 pt) => new Rect(Mathf.Floor(pt.x) - p.Width / 2, Mathf.Floor(pt.y) - p.Height / 2, p.Width, p.Height);

        internal override void OnHit(Proj p, Creature c)
        {
            p.Host.MinionTarget = c;
            if (p.Type == 1104) SlimeWhipTip(p, c);
            OnHitEffects(p, c);
            AutoTest.Runner.Trace($"whip {p.Type} hit {c.Template.type}, next hit damage {p.Damage}");
        }

        private static void SlimeWhipTip(Proj p, Creature c)
        {
            Settings(p, out float fly, out _, out _);
            int tip = (int)(fly / 3f) * 2;
            if (p.Ai[0] < tip - 1 || p.Ai[0] > tip + 1) return;
            List<Vector2> pts = Points(p, true);
            Vector2 end = pts[pts.Count - 1];
            if (p.Host.Overlaps(c, new Rect(end.x - 25f, end.y - 25f, 50f, 50f))) CreatureHealth.For(c).AddBuff(24, 60 * Random.Range(3, 6), p.Host.Player);
        }

        private static void OnHitEffects(Proj p, Creature c)
        {
            if (CreatureHealth.For(c).LifeMax <= 5) return;
            WhipTags tags = WhipTags.For(p.Host.Player);
            PlayerSys.PlayerStats st = p.Owner.Stats;
            PlayerBuffs buffs = PlayerBuffs.For(p.Host.Player);
            int tagType = WhipTags.TagTypeOf(p);
            switch (p.Type)
            {
                case 913: case 1031:
                    if (p.LocalAi[0] == 0f)
                    {
                        p.LocalAi[0] = 1f;
                        tags.TryEnableProc(tagType, c);
                    }
                    break;
                case 1028:
                    if (!st.Flag("cobWhipBuff"))
                    {
                        p.Host.Spawn(1036, Minions.Center(p.Host, c), Vector2.zero, 2, 0f, 0, p.Item);
                        st.SetFlag("cobWhipBuff", true);
                    }
                    buffs.Add(365, 180);
                    break;
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => WhipDraw.Draw(p, g, Points(p, false));
    }
}
