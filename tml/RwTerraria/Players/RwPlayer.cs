using System.Collections.Generic;
using Microsoft.Xna.Framework;
using RwTerraria.Common;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 雨世界饰品与蜥鳞套的效果。
    public class RwPlayer : ModPlayer
    {
        public bool SkullShield, Membrane, AirSac, Cape, Antennae, Whiskers, Gills, LizardSet;
        public Item Gland;

        public bool CapeGlide;
        public int Hunters;
        /// <summary>远近 1 为贴身、0 为 1600 外。</summary>
        public Vector2 HunterA, HunterB;
        public float HunterHeat;
        public int WhiskerTwitch;

        private const float HeatRange = 1000f / 0.625f, CapeMaxFall = 3f;
        private float _capeFall;
        private int _still, _glandTimer;
        private bool _faded;
        private readonly Dictionary<int, int> _nextPulse = new();

        public override void ResetEffects()
        {
            SkullShield = Membrane = AirSac = Cape = Antennae = Whiskers = Gills = LizardSet = false;
            Gland = null;
        }

        public override void PostUpdateEquips()
        {
            if (Gills) Player.breathEffectiveness *= LizardSet ? 8f : 4f;
            if (SkullShield && LizardSet && Player.shieldRaised) Player.statDefense += 5;
        }

        public override void PostUpdateRunSpeeds()
        {
            CapeGlide = Cape && !Player.wet && !Player.controlDown && Player.velocity.Y > 0f && !Player.mount.Active && !Player.GetModPlayer<WeaponMoves>().Slamming;
            if (!CapeGlide) return;
            Player.slowFall = true;
            Player.maxFallSpeed = CapeMaxFall * 3f;
            Player.fallStart = (int)(Player.position.Y / 16f);
            _capeFall = Player.velocity.Y;
        }

        public override void PreUpdateMovement()
        {
            if (CapeGlide && Player.gravDir > 0f && Player.TryingToHoverUp && Player.velocity.Y > 0f) Player.velocity.Y = System.Math.Min(_capeFall + Player.gravity, CapeMaxFall);
        }

        private int Wait => LizardSet ? 30 : 60;
        private uint _ambushUntil;
        private bool _parryReady;

        private bool StandingStill => Membrane && !Player.dead && Player.velocity.Y == 0f && Player.velocity.LengthSquared() < 0.01f && Player.itemAnimation == 0
            && !Player.mount.Active && Player.grapCount == 0 && !Player.controlLeft && !Player.controlRight && !Player.controlJump;

        public bool Hidden => _still >= Wait;

        public override void PostUpdateMiscEffects()
        {
            _still = StandingStill ? System.Math.Min(Wait, _still + 1) : 0;
            if (Hidden && Player.aggro > -750) Player.aggro = -750;
            if (Hidden && LizardSet) _ambushUntil = Main.GameUpdateCount + 60;
            _parryReady = Player.parryDamageBuff;
            if (_glandTimer > 0) _glandTimer--;
            if (WhiskerTwitch > 0) WhiskerTwitch--;
            if (Main.GameUpdateCount % 7 == 0) Hunt();
            if (Antennae) AntennaLight();
            if (Whiskers && Player.whoAmI == Main.myPlayer) Listen();
        }

        public override void OnHurt(Player.HurtInfo info)
        {
            _still = 0;
            _ambushUntil = 0;
        }

        public override void ModifyHitNPCWithItem(Item item, NPC target, ref NPC.HitModifiers modifiers) => Ambush(ref modifiers, item.CountsAsClass(DamageClass.Melee));

        public override void ModifyHitNPCWithProj(Projectile proj, NPC target, ref NPC.HitModifiers modifiers)
        {
            if (!proj.minion && !proj.sentry && !ProjectileID.Sets.MinionShot[proj.type] && !ProjectileID.Sets.SentryShot[proj.type]) Ambush(ref modifiers, proj.CountsAsClass(DamageClass.Melee));
        }

        private void Ambush(ref NPC.HitModifiers modifiers, bool melee)
        {
            if (Main.GameUpdateCount > _ambushUntil || melee && _parryReady) return;
            _ambushUntil = 0;
            modifiers.SourceDamage *= 3f;
        }

        public override void FrameEffects()
        {
            if (!Membrane && !_faded) return;
            const int fade = 18;
            Player.opacityForAnimation = MathHelper.Lerp(1f, 0.08f, Utils.GetLerpValue(Wait - System.Math.Min(fade, Wait / 2), Wait, _still, true));
            _faded = Player.opacityForAnimation < 1f;
        }

        public override void PostItemCheck()
        {
            if (Gland == null || _glandTimer > 0 || Player.itemAnimation <= 0 || Player.HeldItem.damage <= 0 || Player.whoAmI != Main.myPlayer) return;
            _glandTimer = 60;
            Vector2 dir = (Main.MouseWorld - Player.Center).SafeNormalize(Vector2.Zero) * 10f;
            Projectile.NewProjectile(Player.GetSource_Accessory(Gland), Player.Center, dir, ModContent.ProjectileType<Projectiles.SpiderWeb>(), 25, 2f, Player.whoAmI);
        }

        private void Hunt()
        {
            Hunters = 0;
            HunterA = HunterB = Vector2.Zero;
            HunterHeat = 0f;
            if (!Antennae || !LizardSet) return;
            var found = new List<(float d, Vector2 dir)>();
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.friendly || n.CountsAsACritter || n.lifeMax <= 5 || n.target != Player.whoAmI || !n.HasValidTarget) continue;
                float d = n.Distance(Player.Center);
                if (d > HeatRange * 2f) continue;
                Hunters++;
                found.Add((d, Player.DirectionTo(n.Center)));
            }
            if (found.Count == 0) return;
            found.Sort((a, b) => a.d.CompareTo(b.d));
            HunterA = found[0].dir;
            HunterB = found.Count > 1 ? found[1].dir : Vector2.Zero;
            HunterHeat = MathHelper.Clamp(1f - found[0].d / HeatRange, 0f, 1f);
        }

        private void AntennaLight()
        {
            Vector2 head = Player.Top + new Vector2(0f, -4f);
            if (!LizardSet)
            {
                Lighting.AddLight(head, 0.55f, 0.46f, 0.22f);
                return;
            }
            Lighting.AddLight(head, 0.92f, 0.77f, 0.37f);
            if (HunterA != Vector2.Zero) Lighting.AddLight(head + HunterA * 64f, new Vector3(0.6f, 0.5f, 0.25f) * HunterHeat);
        }

        private void Listen()
        {
            int now = (int)Main.GameUpdateCount;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.friendly || n.CountsAsACritter || n.Distance(Player.Center) > 1600f) continue;
                Point at = n.Center.ToTileCoordinates();
                if (Lighting.Brightness(at.X, at.Y) > 0.5f) continue;
                if (!_nextPulse.TryGetValue(n.whoAmI, out int next)) _nextPulse[n.whoAmI] = next = now + Main.rand.Next(90);
                if (now < next) continue;
                float speed = n.velocity.Length() * 0.625f * 1.5f, loud = MathHelper.Clamp(speed / 8f, 0f, 1f);
                _nextPulse[n.whoAmI] = now + (LizardSet ? 2 : 1) * (int)(1.5f * (speed < 0.3f ? Main.rand.Next(300, 500) : MathHelper.Lerp(90f, 20f, loud)));
                Ripples.Add(n.Center, MathHelper.Lerp(10f, 26f, loud) / 0.625f, LizardSet ? 0.35f : 0.6f);
                WhiskerTwitch = 12;
            }
            if (now % 600 == 0) _nextPulse.Clear();
        }
    }
}
