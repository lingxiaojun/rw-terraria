using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    public class KelpWhipProj : ModProjectile
    {
        public override string Texture => "RwTerraria/Assets/kelp_whip_proj";

        public override void SetStaticDefaults() => ProjectileID.Sets.IsAWhip[Type] = true;

        public override void SetDefaults()
        {
            Projectile.DefaultToWhip();
            Projectile.WhipSettings.Segments = 36;
            Projectile.WhipSettings.RangeMultiplier = 1f;
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            Main.player[Projectile.owner].MinionAttackTargetNPC = target.whoAmI;
            Projectile.damage = (int)(Projectile.damage * 0.7f);
            if (target.lifeMax > 5) target.AddBuff(ModContent.BuffType<KelpWhipTag>(), 240);
            target.AddBuff(BuffID.Slow, 120);
        }

        private static readonly Color[] Tendril = { new(90, 10, 42), new(168, 20, 60), new(232, 40, 60), new(255, 106, 106) };

        private static float Rad(float f) => 1f + 7f * System.Math.Max(1f - f, (float)System.Math.Sin(MathHelper.Pi * MathHelper.Clamp((f - 0.7f) / 0.3f, 0f, 1f)));

        private static float Hash(int i, int k) => ((i * 73856093L) ^ (k * 19349663L)) % 1000 / 1000f;

        private static Vector2 Outward(List<Vector2> l, int i, float side)
        {
            Vector2 d = Vector2.Normalize(l[i + 1] - l[i]);
            return new Vector2(-d.Y, d.X) * side;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            var pts = new List<Vector2>();
            Projectile.FillWhipControlPoints(Projectile, pts);
            Texture2D tex = TextureAssets.Projectile[Type].Value;
            int last = pts.Count - 1;
            for (int i = 0; i < last; i++)
            {
                Vector2 d = pts[i + 1] - pts[i];
                float w = Rad((float)i / last);
                int frame = i == 0 ? 0 : i == last - 1 ? 5 : w >= 6.8f ? 1 : w >= 5f ? 2 : w >= 3.2f ? 3 : 4;
                Main.EntitySpriteDraw(tex, pts[i] - Main.screenPosition, new Rectangle(0, 16 * frame, 16, 16), Lighting.GetColor(pts[i].ToTileCoordinates()),
                    d.ToRotation() - MathHelper.PiOver2, new Vector2(8f, 0f), new Vector2(1f, (d.Length() + 1.5f) / 16f), SpriteEffects.None);
            }

            float ai = Projectile.ai[0];
            Projectile.ai[0] = System.Math.Max(0f, ai - 1f);
            var prev = new List<Vector2>();
            Projectile.FillWhipControlPoints(Projectile, prev);
            Projectile.ai[0] = ai;
            for (int k = 0; k < 30; k++)
            {
                float f = 0.2f + 0.8f * (float)System.Math.Pow(Hash(k, 11), 0.6);
                int i = System.Math.Min(last - 1, System.Math.Max(2, (int)(f * last)));
                float side = Hash(k, 13) < 0.5f ? 1f : -1f;
                int n = k < 12 ? (int)(6 + 8 * Hash(k, 5)) : (int)(3 + 3 * Hash(k, 5));
                Vector2 outward = Outward(pts, i, side);
                Vector2 at = pts[i] - outward * (Rad(f) * 0.5f);
                Vector2 move = at - (prev[i] - Outward(prev, i, side) * (Rad(f) * 0.5f));
                Vector2 trail = move.LengthSquared() > 1e-6f ? -Vector2.Normalize(move) * System.Math.Min(1f, move.Length() / 6f) * 1.4f : Vector2.Zero;
                Vector2 end = Vector2.Normalize(trail + new Vector2(0f, 0.7f));
                float wobble = (Hash(k, 17) - 0.5f) * 0.5f, tint = 0.5f + 0.5f * f;
                Color light = Lighting.GetColor(at.ToTileCoordinates());
                for (int j = 1; j < n; j++)
                {
                    Vector2 step = Vector2.Normalize(Vector2.Lerp(outward, end, System.Math.Min(1f, j / 3f)).RotatedBy(wobble * j / n)) * 2.6f;
                    float t = (j - 1f) / System.Math.Max(1, n - 2);
                    Color c = Tendril[t < 0.25f ? 0 : t < 0.55f ? 1 : t < 0.85f ? 2 : 3].MultiplyRGB(light);
                    c = new Color((int)(c.R * tint), (int)(c.G * tint), (int)(c.B * tint));
                    for (int s = 0; s < 3; s++)
                    {
                        Vector2 b = at + step * (s / 3f);
                        Main.EntitySpriteDraw(TextureAssets.MagicPixel.Value, new Vector2(System.MathF.Floor(b.X / 2f) * 2f, System.MathF.Floor(b.Y / 2f) * 2f) - Main.screenPosition,
                            new Rectangle(0, 0, 1, 1), c, 0f, Vector2.Zero, 2f, SpriteEffects.None);
                    }
                    at += step;
                }
            }
            return false;
        }
    }

    public class KelpWhipTag : ModBuff
    {
        public override string Texture => "Terraria/Images/Buff_307";

        public override void SetStaticDefaults() => BuffID.Sets.IsATagBuff[Type] = true;
    }

    public class WhipTagSwitch : GlobalProjectile
    {
        private static readonly int[] LastWhip = new int[Main.maxPlayers];

        public override void ModifyHitNPC(Projectile projectile, NPC target, ref NPC.HitModifiers modifiers)
        {
            if (!ProjectileID.Sets.IsAWhip[projectile.type] || LastWhip[projectile.owner] == projectile.type) return;
            LastWhip[projectile.owner] = projectile.type;
            foreach (NPC n in Main.ActiveNPCs)
                for (int i = n.buffType.Length - 1; i >= 0; i--)
                    if (n.buffTime[i] > 0 && BuffID.Sets.IsATagBuff[n.buffType[i]]) n.DelBuff(i);
        }
    }

    public class KelpWhipTagNPC : GlobalNPC
    {
        public override void ModifyHitByProjectile(NPC npc, Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            if (!npc.HasBuff<KelpWhipTag>() || projectile.npcProj || projectile.trap) return;
            if (projectile.minion || projectile.sentry || ProjectileID.Sets.MinionShot[projectile.type] || ProjectileID.Sets.SentryShot[projectile.type])
                modifiers.FlatBonusDamage += 6 * ProjectileID.Sets.SummonTagDamageMultiplier[projectile.type];
        }
    }
}
