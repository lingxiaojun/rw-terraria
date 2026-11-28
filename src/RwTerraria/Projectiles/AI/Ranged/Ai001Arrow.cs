using System.Collections.Generic;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(1)]
    internal sealed partial class Ai001Arrow : ProjAi
    {
        internal override bool Independent => true;

        // 不累加 ai[0]、因而不下落的类型
        private static readonly HashSet<int> NoCounter = new HashSet<int> { 14, 20, 36, 158, 159, 160, 161, 462, 472, 876, 981 };
        private static readonly HashSet<int> FadeIn15 = new HashSet<int> { 14, 20, 36, 158, 159, 160, 161 };

        private static TileFeedback Fx(Proj p) => TileFeedback.For(p.Room);
        private static int R(int n) => Random.Range(0, n);
        private static int R(int a, int b) => Random.Range(a, b);

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            if (p.Type != 876) return;
            Zap(p);
            damage = p.Damage;
            knockBack = p.KnockBack;
        }

        private static void Zap(Proj p)
        {
            bool Solid() => p.TileCollide && p.Host.SolidCollision(p.Position, p.Width, p.Height);
            if (R(0, 20) == 0) { p.TileCollide = false; p.Position.x += R(-256, 257); }
            if (R(0, 20) == 0) { p.TileCollide = false; p.Position.y += R(-256, 257); }
            if (R(0, 2) == 0) p.TileCollide = false;
            if (R(0, 3) != 0)
            {
                Vector2 keep = p.Position;
                p.Position -= p.Velocity * R(0, 40);
                if (Solid())
                {
                    p.Position = keep - p.Velocity * R(0, 40);
                    if (Solid()) p.Position = keep;
                }
            }
            p.Velocity *= 0.6f;
            if (R(0, 7) == 0) p.Velocity.x += R(30, 31) * 0.01f;
            if (R(0, 7) == 0) p.Velocity.y += R(30, 31) * 0.01f;
            p.Damage = (int)(p.Damage * 0.9);
            p.KnockBack *= 0.9f;
            if (R(0, 20) == 0) p.KnockBack *= 10f;
            if (R(0, 50) == 0) p.Damage *= 10;
            if (R(0, 7) == 0)
            {
                Vector2 keep = p.Position;
                p.Position.x += R(-64, 65);
                if (Solid()) p.Position = keep;
            }
            if (R(0, 7) == 0)
            {
                Vector2 keep = p.Position;
                p.Position.y += R(-64, 65);
                if (Solid()) p.Position = keep;
            }
            if (R(0, 14) == 0) p.Velocity.x *= -1f;
            if (R(0, 14) == 0) p.Velocity.y *= -1f;
            if (R(0, 10) == 0) p.Velocity *= R(1, 201) * 0.0005f;
            p.Ai[1] = p.TileCollide ? 0f : 1f;
        }

        internal override void AI(Proj p)
        {
            int t = p.Type;
            if (t == 20 && p.Scale < 3f) GrowSpaceGun(p);
            if (FadeIn15.Contains(t)) p.Alpha = Mathf.Max(0, p.Alpha - 15);
            if (t == 876)
            {
                p.TileCollide = p.Ai[1] == 0f;
                p.Alpha = Mathf.Max(0, p.Alpha - 10);
            }
            FirstFrameSound(p);
            if (!NoCounter.Contains(t)) p.Ai[0] += 1f;
            if (t == 981 && R(6) == 0)
            {
                TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 279, p.Velocity.x, p.Velocity.y, 100, default, 1.2f);
                d.NoLightEmittance = true;
                d.NoGravity = true;
                d.Velocity *= 0.2f;
            }
            Gravity(p);
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 1.57f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        private static void Gravity(Proj p)
        {
            if (p.Ai[0] >= 15f)
            {
                p.Ai[0] = 15f;
                p.Velocity.y += 0.1f;
            }
        }

        private static void GrowSpaceGun(Proj p)
        {
            p.Scale = Mathf.Min(3f, p.Scale + 0.0189f);
            p.KnockBack *= 1.0025f;
            p.LocalAi[0] += 1f;
            if (p.LocalAi[0] < 25f) return;
            p.LocalAi[0] = 0f;
            p.Damage += R(1, 3);
            p.Penetrate++;
        }

        private static void FirstFrameSound(Proj p)
        {
            int t = p.Type;
            if (t == 472 && p.LocalAi[0] == 0f)
            {
                p.LocalAi[0] = 1f;
                ProjSound.Item(p, 17, p.Position);
                return;
            }
            if (t != 462 || p.Ai[1] != 0f) return;
            p.Ai[1] = 1f;
            ProjSound.Play(p, Audio.TerraSoundID.ItemN(R(2) == 0 ? 124 : 125), p.Position);
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Generic(p, 0f, 0f, p.Type == 14 || p.Light > 0f);
    }
}
