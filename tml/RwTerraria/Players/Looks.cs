using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 雨世界装备的穿戴外观；坐标都按朝右、重力向下的 40×56 身体帧记，画时镜像。
    public class LookPlayer : ModPlayer
    {
        public int Counter;
        public readonly float[] AntennaRot = { -0.55f, -0.25f }, AntennaBend = { 0.22f, 0.22f };
        public float AntennaGlow;
        public bool AntennaeShown;
        public int Cheek;
        public float MirosFlap;
        public VultureMask Mask;
        private const float AntennaReach = 1.3f;
        /// <summary>像素/帧换成像素/刻。</summary>
        private const float RwVel = 0.625f * 1.5f;
        private readonly float[] _antennaVel = new float[2], _antennaJitter = new float[2];

        public override void PostUpdate()
        {
            Counter++;
            if (AntennaeShown) Antennae(Player.GetModPlayer<RwPlayer>());
        }

        private void Antennae(RwPlayer s)
        {
            bool point = s.HunterA != Vector2.Zero;
            int dir = Player.direction;
            for (int i = 0; i < 2; i++)
            {
                float target, bend = 0.22f;
                if (point)
                {
                    Vector2 aim = i == 1 && s.HunterB != Vector2.Zero ? s.HunterB : s.HunterA;
                    if (Counter % 12 == i * 6) _antennaJitter[i] = Main.rand.NextFloat(-1f, 1f) * (0.015f + 0.05f * s.HunterHeat);
                    float want = dir * MathHelper.WrapAngle((float)System.Math.Atan2(aim.X, -aim.Y * Player.gravDir) - Player.fullRotation);
                    float root = MathHelper.Clamp(want * 0.6f, -AntennaReach, AntennaReach);
                    target = root + _antennaJitter[i];
                    bend = (root - want) / 2.5f;
                }
                else target = (i == 0 ? -0.5f : -0.25f) + MathHelper.Clamp(-Player.velocity.X * RwVel * dir * 0.04f, -0.3f, 0.3f)
                    + MathHelper.Clamp(-Player.velocity.Y * RwVel * Player.gravDir * 0.025f, -0.15f, 0.15f) + 0.03f * (float)System.Math.Sin(Counter * 0.04f + i * 2f);
                float pull = point ? 0.06f : 0.05f;
                _antennaVel[i] = _antennaVel[i] * 0.8f + MathHelper.WrapAngle(target - AntennaRot[i]) * pull;
                AntennaRot[i] = MathHelper.Clamp(MathHelper.WrapAngle(AntennaRot[i] + _antennaVel[i]), -AntennaReach, AntennaReach);
                AntennaBend[i] += System.Math.Clamp(bend - AntennaBend[i], -0.015f, 0.015f);
            }
            AntennaGlow = point ? 0.55f + 0.45f * (float)System.Math.Sin(Counter * (0.08f + 0.25f * s.HunterHeat)) : 0.3f;
        }

        public override void FrameEffects()
        {
            AntennaeShown = false;
            Cheek = 0;
            for (int i = 3; i < 20; i++)
            {
                if (i == 10 || i < 10 && (Player.hideVisibleAccessory[i] || !Player.IsItemSlotUnlockedAndUsable(i))) continue;
                if (i > 12 && !Player.IsItemSlotUnlockedAndUsable(i - 10)) continue;
                int t = Player.armor[i].type;
                if (t == ModContent.ItemType<LizardAntennae>()) AntennaeShown = true;
                if (t == ModContent.ItemType<LizardWhiskers>() || t == ModContent.ItemType<LizardGills>()) Cheek = t;
            }
            Item head = Player.armor[10].IsAir ? Player.armor[0] : Player.armor[10];
            Mask = head.ModItem as VultureMask;
            if (Mask != null) Player.head = Mask.WornSlot;
        }

        public override void HideDrawLayers(PlayerDrawSet drawInfo)
        {
            if (WingLooks.Sheet(Player.wings) != null) PlayerDrawLayers.Wings.Hide();
            if (Player.GetModPlayer<RwPlayer>().CapeGlide && Player.back == VultureFeatherCape.BackSlot) PlayerDrawLayers.BackAcc.Hide();
        }

        internal static Vector2 FrameOrigin(ref PlayerDrawSet d) =>
            new Vector2((int)(d.Position.X - Main.screenPosition.X - d.drawPlayer.bodyFrame.Width / 2 + d.drawPlayer.width / 2),
                (int)(d.Position.Y - Main.screenPosition.Y + d.drawPlayer.height - d.drawPlayer.bodyFrame.Height + 4)) + d.drawPlayer.bodyPosition;

        internal static void Dot(ref PlayerDrawSet d, Vector2 at, Color c, bool glow = false)
        {
            float x = Snap(at.X), y = Snap(at.Y);
            if (d.drawPlayer.direction < 0) x = 40f - x - 2f;
            if (d.drawPlayer.gravDir < 0) y = 56f - y - 2f;
            if (glow) c.A = 0;
            d.DrawDataCache.Add(new DrawData(TextureAssets.MagicPixel.Value, FrameOrigin(ref d) + new Vector2(x, y), new Rectangle(0, 0, 1, 1), c, 0f, Vector2.Zero, 2f, SpriteEffects.None));
        }

        private static float Snap(float v) => (float)System.Math.Floor(v / 2f) * 2f;

        internal static Texture2D Tex(string path) => ModContent.Request<Texture2D>(path, AssetRequestMode.ImmediateLoad).Value;
    }

    public class LizardPartsLayer : PlayerDrawLayer
    {
        private static readonly Color AntennaColor = new(246, 148, 10), AntennaOut = new(110, 46, 0), AntennaGlow = new(255, 246, 196), AntennaHalo = new(255, 214, 110),
            WhiskerLight = new(170, 166, 156), WhiskerDark = new(128, 124, 116),
            GillStem = new(186, 92, 120), GillOut = new(96, 36, 56), GillFringe = new(255, 178, 198), GillTip = new(255, 222, 232);

        public override Position GetDefaultPosition() => new AfterParent(PlayerDrawLayers.FaceAcc);

        public override bool GetDefaultVisibility(PlayerDrawSet drawInfo)
        {
            LookPlayer l = drawInfo.drawPlayer.GetModPlayer<LookPlayer>();
            return drawInfo.shadow == 0f && (l.AntennaeShown || l.Cheek != 0);
        }

        protected override void Draw(ref PlayerDrawSet d)
        {
            Player p = d.drawPlayer;
            LookPlayer f = p.GetModPlayer<LookPlayer>();
            Color light = d.colorArmorHead;
            float bob = Main.OffsetsPlayerHeadgear[p.bodyFrame.Y / 56].Y - 2f;
            if (f.Cheek == ModContent.ItemType<Items.LizardGills>())
                for (int i = 0; i < 3; i++)
                {
                    float wave = p.wet ? 0.3f * (float)System.Math.Sin(f.Counter * 0.15f + i * 1.3f) : 0.35f;
                    float y = 12f + 4f * i + bob;
                    var from = new Vector2(8f, y);
                    float rot = -0.75f - 0.6f * i + wave;
                    Vector2 end = Strand(ref d, from, rot, 0f, 10f, GillStem, light, GillOut);
                    Dot(ref d, from + Dir(rot) * 4f - new Vector2((float)System.Math.Cos(rot), (float)System.Math.Sin(rot)) * 2f, GillFringe, light);
                    Dot(ref d, end, GillTip, light);
                }
            if (f.Cheek == ModContent.ItemType<Items.LizardWhiskers>())
            {
                float twitch = p.GetModPlayer<RwPlayer>().WhiskerTwitch > 0 ? 0.2f : 0f;
                for (int i = 0; i < 4; i++)
                    Strand(ref d, new Vector2(10f, 15f + 2f * i + bob), -1.25f - 0.18f * i + (i % 2 == 0 ? -twitch : twitch), 0.06f, 13f - 2f * i, i % 2 == 0 ? WhiskerLight : WhiskerDark, light, null);
            }
            if (!f.AntennaeShown) return;
            for (int i = 1; i >= 0; i--)
            {
                var root = new Vector2(i == 0 ? 18f : 22f, 6f + bob);
                float rot = f.AntennaRot[i];
                Vector2 tip = Strand(ref d, root, rot, f.AntennaBend[i] / 6f, 22f, AntennaColor, light, AntennaOut);
                Vector2 side = new Vector2(-(float)System.Math.Cos(rot), -(float)System.Math.Sin(rot)) * 2f;
                for (float t = 0f; t < 8f; t += 1.5f) Dot(ref d, root + Dir(rot) * t + side, AntennaColor, light);
                LookPlayer.Dot(ref d, tip, AntennaGlow * f.AntennaGlow, true);
                foreach (Vector2 o in new[] { new Vector2(2f, 0f), new Vector2(-2f, 0f), new Vector2(0f, 2f), new Vector2(0f, -2f) })
                    LookPlayer.Dot(ref d, tip + o, AntennaHalo * (f.AntennaGlow * 0.6f), true);
            }
        }

        private static Vector2 Dir(float rot) => new((float)System.Math.Sin(rot), -(float)System.Math.Cos(rot));

        private static void Dot(ref PlayerDrawSet d, Vector2 at, Color c, Color light) => LookPlayer.Dot(ref d, at, c.MultiplyRGBA(light));

        /// <summary>rot 顺时针、0 朝上；返回末端。</summary>
        private static Vector2 Strand(ref PlayerDrawSet d, Vector2 from, float rot, float bend, float len, Color c, Color light, Color? edge)
        {
            Vector2 at = from;
            for (int pass = edge.HasValue ? 0 : 1; pass < 2; pass++)
            {
                at = from;
                float r = rot;
                for (float t = 0f; t < len; t += 1.5f)
                {
                    Vector2 side = pass == 0 ? new Vector2((float)System.Math.Cos(r), (float)System.Math.Sin(r)) * 2f : Vector2.Zero;
                    Dot(ref d, at + side, pass == 0 ? edge.Value : c, light);
                    at += Dir(r) * 1.5f;
                    r -= bend;
                }
            }
            return at;
        }
    }

    public class WingLooks : PlayerDrawLayer
    {
        internal static Texture2D Sheet(int wings) =>
            wings > 0 && wings == CentiwingWings.Slot ? LookPlayer.Tex("RwTerraria/Assets/centiwing_wings_worn")
            : wings > 0 && wings == MirosWings.Slot ? LookPlayer.Tex("RwTerraria/Assets/miros_wings_worn") : null;

        internal static int Frames(int wings) => wings == CentiwingWings.Slot ? 6 : 8;

        // 原版翅膀层被藏起时挂在它下面的层也不画，所以夹在它与下一层之间
        public override Position GetDefaultPosition() => new Between(PlayerDrawLayers.Wings, PlayerDrawLayers.HairBack);

        public override bool GetDefaultVisibility(PlayerDrawSet drawInfo) => Sheet(drawInfo.drawPlayer.wings) != null && !drawInfo.drawPlayer.dead;

        protected override void Draw(ref PlayerDrawSet d)
        {
            Player p = d.drawPlayer;
            Texture2D t = Sheet(p.wings);
            int h = t.Height / Frames(p.wings);
            Vector2 at = d.Position - Main.screenPosition + p.Size / 2f + new Vector2(-9f, 2f) * p.Directions;
            d.DrawDataCache.Add(new DrawData(t, at.Floor(), new Rectangle(0, h * p.wingFrame, t.Width, h), d.colorArmorBody, p.bodyRotation, new Vector2(t.Width / 2, h / 2), 1f, d.playerEffect) { shader = d.cWings });
        }
    }

    public class CapeGlideLayer : PlayerDrawLayer
    {
        public override Position GetDefaultPosition() => new Between(PlayerDrawLayers.BackAcc, PlayerDrawLayers.HeadBack);

        public override bool GetDefaultVisibility(PlayerDrawSet d) => d.drawPlayer.GetModPlayer<RwPlayer>().CapeGlide && d.drawPlayer.back == VultureFeatherCape.BackSlot;

        protected override void Draw(ref PlayerDrawSet d)
        {
            Texture2D t = LookPlayer.Tex("RwTerraria/Assets/vulture_feather_cape_worn");
            int frame = 20 + d.drawPlayer.GetModPlayer<LookPlayer>().Counter / 6 % 4;
            Vector2 at = LookPlayer.FrameOrigin(ref d) + new Vector2(20f, 28f);
            d.DrawDataCache.Add(new DrawData(t, at, new Rectangle(0, frame * 56, 40, 56), d.colorArmorBody, d.drawPlayer.bodyRotation, new Vector2(20f, 28f), 1f, d.playerEffect) { shader = d.cBack });
        }
    }

    public class GasFlameLayer : PlayerDrawLayer
    {
        private static readonly Color Core = new(230, 255, 255, 255), Mid = new(90, 230, 240, 230), Tail = new(20, 120, 150, 160);

        public override Position GetDefaultPosition() => new AfterParent(PlayerDrawLayers.Shoes);

        public override bool GetDefaultVisibility(PlayerDrawSet d) => d.shadow == 0f && d.drawPlayer.GetModPlayer<GasPlayer>().Flame > 0;

        protected override void Draw(ref PlayerDrawSet d)
        {
            GasPlayer g = d.drawPlayer.GetModPlayer<GasPlayer>();
            int len = 2 + g.Flame * 2 / 3 / 3;
            Vector2 dir = g.Exhaust.LengthSquared() > 0f ? g.Exhaust : Vector2.UnitY;
            var side = new Vector2(-dir.Y, dir.X);
            Vector2 mid = new Vector2(21f, 54f) + dir * (10f * System.Math.Abs(dir.X));
            float spread = 8f * System.Math.Abs(dir.Y) + System.Math.Abs(dir.X);
            foreach (float o in new[] { -spread, spread })
                for (int i = 0; i < len; i++)
                    for (int k = 0; k < (i < len - 1 ? 2 : 1); k++)
                        LookPlayer.Dot(ref d, mid + new Vector2(o, 0f) + dir * (2f * i) + side * (2f * k - 1f), i == 0 ? Core : i == len - 1 ? Tail : Mid, true);
        }
    }

    public class MaskTintLayer : PlayerDrawLayer
    {
        public override Position GetDefaultPosition() => new AfterParent(PlayerDrawLayers.Head);

        public override bool GetDefaultVisibility(PlayerDrawSet d) => d.drawPlayer.GetModPlayer<LookPlayer>().Mask is { Variant: not VultureMask.Chief };

        protected override void Draw(ref PlayerDrawSet d)
        {
            VultureMask mask = d.drawPlayer.GetModPlayer<LookPlayer>().Mask;
            Texture2D helmet = TextureAssets.ArmorHead[d.drawPlayer.head].Value;
            for (int i = 0; i < d.DrawDataCache.Count; i++)
            {
                DrawData shell = d.DrawDataCache[i];
                if (shell.texture != helmet) continue;
                DrawData mark = shell;
                shell.color = shell.color.MultiplyRGBA(mask.Shell);
                d.DrawDataCache[i] = shell;
                if (mask.Variant != VultureMask.King) continue;
                mark.texture = LookPlayer.Tex("RwTerraria/Assets/vulture_mask_king_mark_worn");
                mark.color = mark.color.MultiplyRGBA(mask.Mark);
                d.DrawDataCache.Insert(++i, mark);
            }
        }
    }
}
