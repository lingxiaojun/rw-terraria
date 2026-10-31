using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>炸弹、手榴弹：引信、弹跳与爆炸结算。</summary>
    [AiStyle(16)]
    internal sealed class Ai016Bomb : ProjAi
    {
        private static bool In(int t, params int[] set) => System.Array.IndexOf(set, t) >= 0;

        private static readonly HashSet<int> Sticky = new HashSet<int> { 37, 397, 470, 519, 1087 };
        private static readonly HashSet<int> WithFuse = new HashSet<int> { 28, 37, 519, 1086, 1087, 470, 29 };
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Proj, Audio.ActiveSound[]> Fuses = new System.Runtime.CompilerServices.ConditionalWeakTable<Proj, Audio.ActiveSound[]>();

        private static bool KeepsDamage(int t) => t == 30 || t == 397;

        internal static void PrepareBombToBlow(Proj p)
        {
            p.TileCollide = false;
            p.Ai[1] = 0f;
            p.Alpha = 255;
            int t = p.Type;
            if (In(t, 28, 37, 519)) { p.Resize(128, 128); p.Damage = 100; p.KnockBack = 8f; }
            else if (In(t, 29, 470)) { p.Resize(250, 250); p.Damage = 250; p.KnockBack = 10f; }
            else if (In(t, 1086, 1087)) { p.Resize(280, 280); p.Damage = 200; p.KnockBack = 9f; }
            else if (In(t, 30, 397)) { p.Resize(128, 128); p.KnockBack = 8f; }
        }

        internal override void OnSpawn(Proj p)
        {
            int t = p.Type;
            if (In(t, 28, 519, 30, 37, 397)) p.TimeLeft = 180;
            else if (In(t, 1086, 1087, 29, 470)) p.TimeLeft = 300;
        }

        internal override void CollisionSize(Proj p, out int w, out int h)
        {
            w = p.Width;
            h = p.Height;
            if (p.Type == 28) { w -= 8; h -= 8; }
        }

        internal override void AI(Proj p)
        {
            int t = p.Type;
            FuseSound(p);
            if (Sticky.Contains(t) && StuckToTile(p))
            {
                p.Velocity = new Vector2(0f, -0.2f);
            }
            if (t == 519)
            {
                p.LocalAi[1] += 1f;
                float n = Mathf.Max(0f, 180f - p.LocalAi[1]);
                p.FrameCounter++;
                if (n < 15f) p.FrameCounter++;
                if (p.FrameCounter >= (n / 10f + 6f) / 2f)
                {
                    p.Frame++;
                    p.FrameCounter = 0;
                    if (p.Frame >= p.Def.Frames) p.Frame = 0;
                }
            }
            if (p.TimeLeft <= 3) PrepareBombToBlow(p);
            else
            {
                if (!KeepsDamage(t)) p.Damage = 0;
                Fuse(p);
            }
            p.Ai[0] += 1f;
            Motion(p);
        }

        private static void FuseSound(Proj p)
        {
            if (!WithFuse.Contains(p.Type)) return;
            Audio.ActiveSound[] slot = Fuses.GetValue(p, _ => new Audio.ActiveSound[1]);
            if ((slot[0] == null || slot[0].Sound.State == Audio.SoundState.Stopped) && p.TimeLeft > 1)
                slot[0] = Audio.TerraSound.PlayTrackedLooped(Audio.TerraSoundID.BombFuse, p.Room, p.Host.ToRoom(p.Center), () => p.Active);
        }

        private static bool StuckToTile(Proj p)
        {
            var tiles = new TerraTiles(FineGrid.For(p.Room));
            int x0 = (int)(p.Position.x / 16f) - 1, x1 = (int)((p.Position.x + p.Width) / 16f) + 2;
            int y0 = (int)(p.Position.y / 16f) - 1, y1 = (int)((p.Position.y + p.Height) / 16f) + 2;
            bool stuck = false;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    if (!tiles.Solid(i, j)) continue;
                    float tx = i * 16f, ty = j * 16f;
                    if (p.Position.x + p.Width - 4f > tx && p.Position.x + 4f < tx + 16f && p.Position.y + p.Height - 4f > ty && p.Position.y + 4f < ty + 16f) stuck = true;
                }
            return stuck;
        }

        private static void Fuse(Proj p)
        {
            int t = p.Type;
            TileFeedback fx = TileFeedback.For(p.Room);
            if (!In(t, 30, 397, 519) && Random.Range(0, 2) == 0)
            {
                Vector2 tip = p.Center + Geom.Rotate(new Vector2(0f, -p.Height / 2), p.Rotation) * 1.1f;
                TerraDust s = fx.NewDustDirect(p.Position, p.Width, p.Height, 31, 0f, 0f, 100);
                s.Scale = 0.1f + Random.Range(0, 5) * 0.1f;
                s.FadeIn = 1.5f + Random.Range(0, 5) * 0.1f;
                s.NoGravity = true;
                s.Position = tip;
                TerraDust f = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100);
                f.Scale = 1f + Random.Range(0, 5) * 0.1f;
                f.NoGravity = true;
                f.Position = p.Center + Geom.Rotate(new Vector2(0f, -p.Height / 2 - 6), p.Rotation) * 1.1f;
            }
        }

        private static void Motion(Proj p)
        {
            int t = p.Type;
            bool late = In(t, 30, 397);
            if ((late && p.Ai[0] > 10f) || (!late && p.Ai[0] > 5f))
            {
                p.Ai[0] = 10f;
                if (p.Velocity.y == 0f && p.Velocity.x != 0f)
                {
                    p.Velocity.x *= 0.97f;
                    if (In(t, 29, 470)) p.Velocity.x *= 0.99f;
                    if (p.Velocity.x > -0.01f && p.Velocity.x < 0.01f) p.Velocity.x = 0f;
                }
                p.Velocity.y += 0.2f;
            }
            if (t == 519) p.Rotation += p.Velocity.x * 0.06f;
            else p.Rotation += p.Velocity.x * 0.1f;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            int t = p.Type;
            if (p.Velocity.x != last.x)
            {
                p.Velocity.x = last.x * -0.4f;
                if (t == 29) p.Velocity.x *= 0.8f;
            }
            if (p.Velocity.y != last.y && last.y > 0.7f)
            {
                p.Velocity.y = last.y * -0.4f;
                if (t == 29) p.Velocity.y *= 0.8f;
            }
            return false;
        }

        internal override void OnKill(Proj p)
        {
            if (Fuses.TryGetValue(p, out Audio.ActiveSound[] fuse)) fuse[0]?.Stop();
            PrepareBombToBlow(p);
            if (p.Friendly) Explosions.HurtOwner(p);
            Blast(p);
            AutoTest.Runner.Trace($"proj {p.Type} exploded at ({p.Center.x:0},{p.Center.y:0})");
        }

        private static void Blast(Proj p)
        {
            int t = p.Type;
            if (In(t, 29, 470, 1086, 1087))
            {
                if (t == 29) p.Resize(200, 200);
                if (t == 1086 || t == 1087) p.Resize(240, 240);
                Explosions.Burst(p, 50, 2f, 1.4f, 80, 6, 3f, 5f, 2f, 3f);
                p.Resize(t == 1086 || t == 1087 ? 22 : 10, t == 1086 || t == 1087 ? 22 : 10);
            }
            else
            {
                p.Resize(22, 22);
                Explosions.Burst(p, 20, 1.5f, 1.4f, 10, 6, 2.5f, 5f, 1.5f, 3f);
            }
        }
    }
}
