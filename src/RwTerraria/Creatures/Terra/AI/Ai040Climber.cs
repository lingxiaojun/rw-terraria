using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 爬墙蜘蛛：无重力趋近目标，离开背景墙（细网格的 WallBehind）后变回 body 形态。
    [NpcAiStyle(40)]
    internal sealed class Ai040Climber : NpcAi
    {
        private const float Speed = 2f, Accel = 0.08f;
        private const int WebSpit = 472;

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            if (n.Target == null || n.Target.room != n.room || n.Target.dead) n.TargetClosest();
            Player tp = n.Target;
            Vector2 c = Snap(n.Center), d;
            bool sees = false;
            if (tp == null) d = new Vector2(n.Direction * Speed / 2f, -Speed / 2f);
            else
            {
                Vector2 tc = PlayerSys.PlayerBody.For(tp).Center;
                d = Snap(tc) - c;
                float len = d.magnitude;
                d = len == 0f ? n.Velocity : d * (Speed / len);
                sees = n.CanHitLine(n.Center, tc);
            }
            n.SpriteDirection = -1;
            ref Vector2 v = ref n.Velocity;
            if (!sees)
            {
                ai[0] += 1f;
                v.y += ai[0] > 0f ? 0.023f : -0.023f;
                v.x += ai[0] < -100f || ai[0] > 100f ? 0.023f : -0.023f;
                if (ai[0] > 200f) ai[0] = -200f;
                v += d * 0.007f;
                n.Rotation = Mathf.Atan2(v.y, v.x);
                if (v.x > 1.5f || v.x < -1.5f) v.x *= 0.9f;
                if (v.y > 1.5f || v.y < -1.5f) v.y *= 0.9f;
                v.x = Mathf.Clamp(v.x, -3f, 3f);
                v.y = Mathf.Clamp(v.y, -3f, 3f);
            }
            else
            {
                v.x = Approach(v.x, d.x);
                v.y = Approach(v.y, d.y);
                n.Rotation = Mathf.Atan2(d.y, d.x);
            }
            if (n.CollideX)
            {
                v.x = n.OldVelocity.x * -0.5f;
                if (n.Direction == -1 && v.x > 0f && v.x < 2f) v.x = 2f;
                if (n.Direction == 1 && v.x < 0f && v.x > -2f) v.x = -2f;
            }
            if (n.CollideY)
            {
                v.y = n.OldVelocity.y * -0.5f;
                if (v.y > 0f && v.y < 1.5f) v.y = 2f;
                if (v.y < 0f && v.y > -1.5f) v.y = -2f;
            }
            Spit(n);
            TerraSpec ground = MonsterDefs.Of(n)?.Body?.Terra;
            if (ground != null && ground != n.Spec && ground.AiStyle != 40 && !CanStickToWalls(n)) n.Transform(ground, "hit");
        }

        private static Vector2 Snap(Vector2 p) => new Vector2((int)(p.x / 8f) * 8, (int)(p.y / 8f) * 8);

        private static float Approach(float v, float to)
        {
            if (v < to)
            {
                v += Accel;
                if (v < 0f && to > 0f) v += Accel;
            }
            else if (v > to)
            {
                v -= Accel;
                if (v > 0f && to < 0f) v -= Accel;
            }
            return v;
        }

        internal static bool CanStickToWalls(TerraCreature n)
        {
            WorldSys.FineGrid g = n.Tiles.Grid;
            int cx = (int)n.Center.x / 16, cy = (int)n.Center.y / 16, k = 0;
            for (int i = cx - 1; i <= cx + 1; i++)
                for (int j = cy - 1; j <= cy + 1; j++)
                    if (j >= 0 && j < g.Height && !n.Tiles.Solid(i, j) && g.WallBehind(i, g.Height - 1 - j) && ++k > 4) return true;
            return false;
        }

        private static readonly ConditionalWeakTable<Dictionary<string, object>, TerraSpec> Forms = new ConditionalWeakTable<Dictionary<string, object>, TerraSpec>();

        /// <summary>怪数据 ai.wall 写的爬墙形态（字段同 body）；没有为 null。</summary>
        internal static TerraSpec WallForm(TerraCreature n)
        {
            Dictionary<string, object> d = ContentDb.Obj(n.AiData, "wall");
            return d == null ? null : Forms.GetValue(d, x => TerraSpec.Parse(x, n.Spec.Scale));
        }

        internal static void Spit(TerraCreature n)
        {
            int damage = ContentDb.Int(n.AiData, "spit", 0);
            Player tp = n.Target;
            if (damage <= 0 || WorldOptions.Difficulty < Difficulty.Expert || tp == null || tp.dead) return;
            Vector2 tc = PlayerSys.PlayerBody.For(tp).Center;
            if (!n.CanHitLine(n.Center, tc)) return;
            n.LocalAi[0] += 1f;
            if (n.LocalAi[0] <= Random.Range(180, 900)) return;
            n.LocalAi[0] = 0f;
            HostileShots.Fire(tp, n, "web", WebSpit, n.Center, (tc - n.Center).normalized * 8f, damage);
        }

        internal override bool FallThroughPlatforms(TerraCreature n) => true;

        internal override void FindFrame(TerraCreature n)
        {
            n.FrameCounter += (Mathf.Abs(n.Velocity.x) + Mathf.Abs(n.Velocity.y)) * 0.5f;
            if (n.FrameCounter >= 24.0) n.FrameCounter = 0.0;
            else n.Frame = (int)(n.FrameCounter / 6.0);
        }
    }
}
