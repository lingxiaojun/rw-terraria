using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Buffs;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 蜥掌重锤下砸与蛛牙匕首扑刺：动作中吞掉移动操控，速度要在泰拉跑动、重力之前定下。
    public class WeaponMoves : ModPlayer
    {
        private enum SlamPhase { None, Rise, Hang, Fall, Plant }

        private const int SlamMinTiles = 8, SlamMaxFrames = 120, SlamStuckFrames = 5, SlamHang = 4, SlamPlant = 12, SlamHopCooldown = 90, SlamStun = 32, SetSlamStun = 48;
        private const float SlamSpeed = 14f, SlamHop = 5.5f, SlamRange = 96f, SetSlamRange = 144f, SlamReach = 48f, SlamShockMult = 2f, SlamShockKb = 1.2f;
        private static readonly Color SlamColor = new(1f, 0.35f, 0.8f);
        private SlamPhase _slam;
        private int _slamFrames, _slamStuck, _slamDamage, _slamCrit, _slamDir, _slamCd;
        private float _slamKb;
        private Vector2 _slamLast;
        private readonly List<NPC> _slamHit = new();

        private const int LungeWind = 30, LungeDash = 18, LungeCooldown = 60, LungeFreeze = 5, LungeKickImmune = 24, PinTicks = 12;
        private const float LungeSpeed = 12f, LungeExit = 0.35f, LungeBack = 0.5f;
        private static readonly Vector2 LungeKick = new(5f, -4.5f);
        private int _lungeWind, _lungeDash, _lungeFreeze, _lungeCd, _lungeDamage, _lungeCrit;
        private float _lungeKb;
        private Vector2 _lungeDir, _lungeFrom;

        public bool Slamming => _slam != SlamPhase.None;
        public bool Lunging => _lungeWind > 0 || _lungeDash > 0 || _lungeFreeze > 0;
        private float LungeWindup => _lungeWind > 0 ? 1f - (float)_lungeWind / LungeWind : 1f;

        private bool Supported() => Player.velocity.Y == 0f && Collision.SolidCollision(Player.BottomLeft, Player.width, 1, true);

        private bool Hooked
        {
            get
            {
                foreach (Projectile h in Main.ActiveProjectiles)
                    if (h.owner == Player.whoAmI && h.aiStyle == ProjAIStyleID.Hook && h.ai[0] == 2f) return true;
                return false;
            }
        }

        private bool Busy => Player.mount.Active || Player.sitting.isSitting || Player.pulley || Player.dead || Player.CCed;

        public bool Slam(int damage, float knockBack, int crit, int dir, bool alt)
        {
            bool hop = Supported();
            if (Slamming || Lunging || Player.wet || Player.gravDir < 0f || Busy || Hooked || alt && _slamCd > 0 || !alt && (hop || GroundWithin(SlamMinTiles))) return false;
            _slam = hop ? SlamPhase.Rise : SlamPhase.Hang;
            _slamFrames = hop ? SlamMaxFrames : SlamHang;
            if (alt) _slamCd = SlamHopCooldown;
            if (hop) Player.velocity.Y = -SlamHop;
            _slamStuck = 0;
            _slamLast = Player.position;
            _slamDamage = damage;
            _slamKb = knockBack;
            _slamCrit = crit;
            _slamDir = dir;
            _slamHit.Clear();
            Player.jump = 0;
            return true;
        }

        /// <summary>damage 已是三倍并计入近战加成。</summary>
        public bool Lunge(Vector2 dir, int damage, float knockBack, int crit)
        {
            if (_lungeCd > 0 || Lunging || Slamming || Busy || Hooked || dir == Vector2.Zero) return false;
            _lungeDir = Vector2.Normalize(dir);
            _lungeWind = LungeWind;
            _lungeCd = LungeWind + LungeDash + LungeCooldown;
            _lungeDamage = damage;
            _lungeKb = knockBack;
            _lungeCrit = crit;
            return true;
        }

        public override void SetControls()
        {
            if (!Slamming && !Lunging) return;
            if (Slamming && _slam != SlamPhase.Plant && Player.controlJump && Player.releaseJump)
            {
                _slam = SlamPhase.None;
                return;
            }
            Player.controlLeft = Player.controlRight = Player.controlUp = Player.controlDown = Player.controlJump = false;
        }

        public override bool CanUseItem(Item item) => !Slamming;

        public override void PostUpdateRunSpeeds()
        {
            LungeFrame();
            SlamFrame();
        }

        private void LungeFrame()
        {
            if (_lungeCd > 0) _lungeCd--;
            if (Lunging && Hooked) _lungeWind = _lungeDash = _lungeFreeze = 0;
            if (_lungeWind > 0)
            {
                Player.velocity.X = -System.Math.Sign(_lungeDir.X) * LungeBack;
                if (--_lungeWind == 0) _lungeDash = LungeDash;
                return;
            }
            if (_lungeFreeze > 0)
            {
                Player.velocity = Vector2.Zero;
                if (--_lungeFreeze == 0)
                {
                    Player.velocity = new Vector2(-System.Math.Sign(_lungeDir.X) * LungeKick.X, LungeKick.Y);
                    Immune(LungeKickImmune);
                }
                return;
            }
            if (_lungeDash <= 0) return;
            if (_lungeDash < LungeDash && Vector2.Dot(Player.position - _lungeFrom, _lungeDir) < LungeSpeed * 0.5f)
            {
                _lungeDash = 0;
                Player.velocity = _lungeDir * (LungeSpeed * LungeExit);
                return;
            }
            _lungeFrom = Player.position;
            Player.velocity = _lungeDir * LungeSpeed;
            Immune(2);
            if (LungeHit()) return;
            if (--_lungeDash == 0) Player.velocity *= LungeExit;
        }

        private void Immune(int frames)
        {
            Player.immune = Player.immuneNoBlink = true;
            Player.immuneTime = System.Math.Max(Player.immuneTime, frames);
        }

        private bool LungeHit()
        {
            Vector2 v = Player.velocity * 0.5f;
            var box = new Rectangle((int)(Player.position.X + v.X - 4f), (int)(Player.position.Y + v.Y - 4f), Player.width + 8, Player.height + 8);
            foreach (NPC n in Targets())
            {
                if (!n.Hitbox.Intersects(box)) continue;
                Strike(n, _lungeDamage, _lungeKb, _lungeDir.X < 0f ? -1 : 1, _lungeCrit);
                if (!Boss(n)) Stunned.Apply(n, PinTicks);
                _lungeDash = 0;
                _lungeFreeze = LungeFreeze;
                _lungeCd = 0;
                Player.velocity = Vector2.Zero;
                Immune(LungeFreeze + 2);
                return true;
            }
            return false;
        }

        private void SlamFrame()
        {
            if (_slamCd > 0) _slamCd--;
            if (_slam == SlamPhase.None) return;
            if (Player.dead || Player.wet || Player.mount.Active || Player.grapCount > 0 || Player.HeldItem.type != ModContent.ItemType<QuakeHammer>())
            {
                _slam = SlamPhase.None;
                return;
            }
            Player.ChangeDir(_slamDir);
            switch (_slam)
            {
                case SlamPhase.Rise:
                    Player.velocity.X *= 0.9f;
                    if (Player.velocity.Y >= 0f) Next(SlamPhase.Hang, SlamHang);
                    else if (--_slamFrames == 0) _slam = SlamPhase.None;
                    return;
                case SlamPhase.Hang:
                    Player.velocity = Vector2.Zero;
                    if (--_slamFrames == 0) Next(SlamPhase.Fall, SlamMaxFrames);
                    return;
                case SlamPhase.Plant:
                    Player.velocity = Vector2.Zero;
                    if (--_slamFrames == 0) _slam = SlamPhase.None;
                    return;
            }
            if (--_slamFrames == 0)
            {
                _slam = SlamPhase.None;
                return;
            }
            if (Supported())
            {
                SlamLand();
                return;
            }
            _slamStuck = Player.position == _slamLast ? _slamStuck + 1 : 0;
            _slamLast = Player.position;
            if (_slamStuck >= SlamStuckFrames)
            {
                _slam = SlamPhase.None;
                return;
            }
            Player.velocity.X *= 0.9f;
            Player.velocity.Y = Player.maxFallSpeed = SlamSpeed;
            SlamWind();
            foreach (Rectangle box in SlamHammer()) SlamStrike(box, _slamDamage, false, _slamHit, Player.Center.X);
        }

        private void Next(SlamPhase phase, int frames)
        {
            _slam = phase;
            _slamFrames = frames;
            _slamLast = Player.position;
            _slamStuck = 0;
        }

        private bool GroundWithin(int tiles)
        {
            int j0 = (int)(Player.Bottom.Y / 16f);
            for (int j = j0; j <= j0 + tiles; j++)
                for (int i = (int)(Player.position.X / 16f); i <= (int)((Player.position.X + Player.width - 0.01f) / 16f); i++)
                    if (WorldGen.InWorld(i, j) && Main.tile[i, j].HasUnactuatedTile && (Main.tileSolid[Main.tile[i, j].TileType] || Main.tileSolidTop[Main.tile[i, j].TileType])) return true;
            return false;
        }

        /// <summary>handle 相对人左上角。</summary>
        private void SlamPose(out Vector2 handle, out float rot)
        {
            bool raised = _slam == SlamPhase.Rise || _slam == SlamPhase.Hang;
            handle = new Vector2(Player.width * 0.5f + (raised ? -2f : 2f) * _slamDir, raised ? 10f : 4f);
            rot = (raised ? -1.4f : 1.35f) * _slamDir;
        }

        private Vector2 SlamHead()
        {
            SlamPose(out Vector2 handle, out float rot);
            Vector2 size = TextureAssets.Item[ModContent.ItemType<QuakeHammer>()].Size() * Player.GetAdjustedItemScale(Player.HeldItem);
            return Player.position + handle + new Vector2(size.X * 0.75f * _slamDir, -size.Y * 0.7f).RotatedBy(rot);
        }

        private Rectangle[] SlamHammer()
        {
            SlamPose(out Vector2 handle, out float rot);
            Vector2 size = TextureAssets.Item[ModContent.ItemType<QuakeHammer>()].Size() * Player.GetAdjustedItemScale(Player.HeldItem);
            Vector2 At(float fx, float fy) => Player.position + handle + new Vector2(size.X * fx * _slamDir, -size.Y * fy).RotatedBy(rot);
            Vector2 head = At(0.66f, 0.59f), a = At(0.1f, 0.15f), b = At(0.33f, 0.5f);
            int r = (int)(size.X * 0.28f + 4f);
            return new[]
            {
                new Rectangle((int)head.X - r, (int)head.Y - r, 2 * r, 2 * r + (int)SlamSpeed),
                new Rectangle((int)System.Math.Min(a.X, b.X) - 3, (int)System.Math.Min(a.Y, b.Y) - 3, (int)System.Math.Abs(a.X - b.X) + 6, (int)(System.Math.Abs(a.Y - b.Y) + 6 + SlamSpeed)),
            };
        }

        private void SlamWind()
        {
            Vector2 head = SlamHead();
            for (int i = 0; i < 2; i++)
                RwFx.Spark(head + new Vector2(Main.rand.NextFloat(-10f, 10f), Main.rand.NextFloat(-4f, 4f)), new Vector2(0f, Main.rand.NextFloat(6f, 10f)), Color.White * 0.6f, 4, 7);
            Dust.NewDustPerfect(head, DustID.Smoke, new Vector2(0f, -1f), 150, default, 1.1f).noGravity = true;
        }

        private void SlamLand()
        {
            Vector2 head = SlamHead(), at = new(head.X, Player.Bottom.Y);
            Next(SlamPhase.Plant, SlamPlant);
            float range = Player.GetModPlayer<RwPlayer>().LizardSet ? SetSlamRange : SlamRange;
            RwSound.Play("Lizard_Heavy_Terrain_Impact", at, 1.2f, 0.9f);
            RwFx.ScreenMovement(at, 0.3f);
            RwFx.ShockWave(at, range * 0.625f * 1.6f, 0.05f, 8);
            for (int i = 0; i < 12; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                RwFx.Spark(at + new Vector2(side * Main.rand.NextFloat(4f, 14f) / 0.625f, -3f / 0.625f), new Vector2(side * Main.rand.NextFloat(5f, 12f), Main.rand.NextFloat(1f, 4f)), SlamColor, 8, 16);
            }
            SlamStrike(new Rectangle((int)(head.X - range), (int)(at.Y - SlamReach), (int)(range * 2f), (int)(SlamReach + 8f)),
                (int)System.Math.Round(_slamDamage * SlamShockMult), true, new List<NPC>(), head.X);
        }

        private void SlamStrike(Rectangle box, int damage, bool shock, List<NPC> hit, float fromX)
        {
            foreach (NPC n in Targets())
            {
                if (hit.Contains(n) || !n.Hitbox.Intersects(box)) continue;
                hit.Add(n);
                bool boss = Boss(n);
                if (shock && !boss) Stunned.Apply(n, Player.GetModPlayer<RwPlayer>().LizardSet ? SetSlamStun : SlamStun);
                Strike(n, damage, shock && !boss ? _slamKb * SlamShockKb : _slamKb, n.Center.X < fromX ? -1 : 1, _slamCrit);
            }
        }

        private static IEnumerable<NPC> Targets()
        {
            foreach (NPC n in Main.npc)
                if (n.active && !n.friendly && !n.dontTakeDamage && n.life > 0) yield return n;
        }

        private static bool Boss(NPC n) => n.boss || n.realLife >= 0 && Main.npc[n.realLife].boss;

        private void Strike(NPC n, int damage, float kb, int dir, int crit)
        {
            RwHit.Item(Player, Player.HeldItem, n, damage, kb, dir, Main.rand.Next(100) < crit);
        }

        public override void PostItemCheck()
        {
            if (Slamming)
            {
                SlamPose(out _, out float rot);
                Player.SetCompositeArmFront(true, Player.CompositeArmStretchAmount.Full, rot - MathHelper.PiOver2 * _slamDir);
            }
            else if (Lunging)
            {
                int dir = _lungeDir.X < 0f ? -1 : 1;
                Player.ChangeDir(dir);
                Player.SetCompositeArmFront(true, LungeWindup < 1f ? Player.CompositeArmStretchAmount.Quarter : Player.CompositeArmStretchAmount.Full,
                    (float)System.Math.Atan2(_lungeDir.Y * dir, _lungeDir.X * dir) - MathHelper.PiOver2 * dir);
            }
        }

        internal void DrawHeld(ref PlayerDrawSet info)
        {
            Color light = Lighting.GetColor(Player.Center.ToTileCoordinates());
            if (Slamming)
            {
                SlamPose(out Vector2 handle, out float rot);
                Texture2D t = TextureAssets.Item[ModContent.ItemType<QuakeHammer>()].Value;
                info.DrawDataCache.Add(new DrawData(t, (info.Position + handle - Main.screenPosition).Floor(), null, light, rot,
                    new Vector2(_slamDir > 0 ? 0f : t.Width, t.Height), Player.GetAdjustedItemScale(Player.HeldItem), _slamDir > 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally));
            }
            else if (Lunging)
            {
                int dir = _lungeDir.X < 0f ? -1 : 1;
                float wind = LungeWindup;
                Texture2D t = TextureAssets.Item[ModContent.ItemType<SpiderFangDagger>()].Value;
                Vector2 at = info.Position + Player.Size / 2f + _lungeDir * (wind < 1f ? MathHelper.Lerp(10f, 2f, wind) : 16f);
                info.DrawDataCache.Add(new DrawData(t, (at - Main.screenPosition).Floor(), null, light,
                    _lungeDir.ToRotation() + MathHelper.PiOver2 - MathHelper.PiOver4 * dir, t.Size() / 2f, 1f, dir > 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally));
            }
        }
    }

    public class WeaponMovesLayer : PlayerDrawLayer
    {
        public override Position GetDefaultPosition() => new AfterParent(PlayerDrawLayers.HeldItem);

        public override bool GetDefaultVisibility(PlayerDrawSet info) => info.drawPlayer.GetModPlayer<WeaponMoves>() is { } m && (m.Slamming || m.Lunging);

        protected override void Draw(ref PlayerDrawSet info) => info.drawPlayer.GetModPlayer<WeaponMoves>().DrawHeld(ref info);
    }
}

namespace RwTerraria.Buffs
{
    // 生物僵直：不行动、不撞人，重力照常。
    public class Stunned : ModBuff
    {
        public override string Texture => "Terraria/Images/Buff_" + BuffID.Dazed;

        public override Terraria.Localization.LocalizedText DisplayName => Terraria.Localization.Language.GetText("BuffName.Dazed");
        public override Terraria.Localization.LocalizedText Description => Terraria.Localization.LocalizedText.Empty;

        public override void SetStaticDefaults() => Main.debuff[Type] = true;

        /// <summary>ticks 为雨世界刻。</summary>
        public static void Apply(NPC n, int ticks)
        {
            int frames = (int)(ticks * 1.5f), i = n.FindBuffIndex(ModContent.BuffType<Stunned>());
            if (i < 0 || n.buffTime[i] < frames) n.velocity = Vector2.Zero;
            n.AddBuff(ModContent.BuffType<Stunned>(), frames);
        }
    }

    public class StunnedNPC : GlobalNPC
    {
        private static bool On(NPC n) => n.HasBuff<Stunned>();

        public override bool PreAI(NPC npc)
        {
            if (!On(npc)) return true;
            if (!npc.noGravity) npc.velocity.Y = System.Math.Min(npc.velocity.Y + 0.3f, 10f);
            if (npc.velocity.Y == 0f) npc.velocity.X *= 0.8f;
            return false;
        }

        public override bool CanHitPlayer(NPC npc, Player target, ref int cooldownSlot) => !On(npc);

        private static Vector2 Jitter(NPC n) => new Vector2((float)System.Math.Sin(Main.GameUpdateCount / 1.5f * 2.4f + n.whoAmI), (float)System.Math.Cos(Main.GameUpdateCount / 1.5f * 3.1f)) * 2f;

        public override bool PreDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (On(npc)) npc.position += Jitter(npc);
            return true;
        }

        public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (On(npc)) npc.position -= Jitter(npc);
        }
    }
}
