using System.Collections.Generic;
using Microsoft.Xna.Framework;
using RwTerraria.Buffs;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 蜈蚣节甲的效果：穿满一套才通电，胸铠定电量上限，护腿定怎么蓄电，头盔定怎么花电；赤甲另带会被打掉的甲片。
    public class CentiPlayer : ModPlayer
    {
        public const int HeadPlate = 1, FrontPlate = 2, BackPlate = 4, LegPlate = 8;
        private const int Conduct = 0, Corona = 1, Startle = 2, Repel = 3;
        private const int Friction = 0, Piezo = 1, Rest = 2, Muscle = 3;
        private const float CapPerSegment = 5f, ShedDamage = 150f;
        private const float FrictionPerPx = 0.03f, RestPerSecond = 8f, RestDelay = 30f, MusclePerSecond = 7.5f;
        private const float ConductCost = 4f, ArcCost = 3f, ArcRange = 96f, CoronaRange = 48f, CoronaCost = 4f, StartleMin = 30f, StartleRadius = 96f, RepelScale = 50f;
        private const int ConductInterval = 20, CoronaInterval = 30, ConductDelay = 9, BlockImmune = 20;
        private const int ConductDamage = 5, ArcDamage = 4, CoronaDamage = 4, ConductStun = 6, CoronaStun = 10;
        public static readonly Color Blue = new(0.72f, 0.82f, 1f);

        public int Plates = HeadPlate | FrontPlate | BackPlate | LegPlate;
        private int _helm = -1, _legs = -1, _red;
        private float _charge, _cap, _still;
        private bool _startle;
        /// <summary>每只敌怪下次可被电的时刻。</summary>
        private readonly Dictionary<int, uint> _next = new();
        private readonly List<(int target, int arc, uint at)> _followUps = new();

        public float Charge => _charge;
        private float Ratio => _cap > 0f ? _charge / _cap : 0f;

        public override void ResetEffects()
        {
            _helm = _legs = -1;
            _cap = 0f;
        }

        internal void Wear(int helm, int legs, int segments)
        {
            _helm = helm;
            _legs = legs;
            _cap = segments * CapPerSegment;
        }

        private void Gain(float x) => _charge = System.Math.Min(_cap, _charge + x);

        private bool Spend(float cost)
        {
            if (_charge < cost) return false;
            _charge -= cost;
            return true;
        }

        public override void OnEnterWorld() => Plates = 15;

        public override void OnRespawn() => Plates = 15;

        public override void PostUpdateMiscEffects()
        {
            _red = 0;
            for (int i = 0; i < 3; i++) _red |= (Player.armor[i].ModItem as CentiArmor)?.PlateBits ?? 0;
            if (Player.sleeping.FullyFallenAsleep) Plates = 15;
            _charge = System.Math.Min(_charge, _cap);
            if (_cap <= 0f || Player.dead) return;
            Player.AddBuff(ModContent.BuffType<CentiCharge>(), 2);
            if (_legs == Friction && Player.velocity.Y == 0f) Gain(System.Math.Abs(Player.velocity.X) * FrictionPerPx);
            if (_legs == Rest)
            {
                _still = Player.velocity.LengthSquared() < 0.01f && Player.velocity.Y == 0f ? _still + 1f : 0f;
                if (_still >= RestDelay) Gain(RestPerSecond / 60f);
            }
            if (_legs == Muscle && Player.ItemAnimationJustStarted && Player.HeldItem.damage > 0) Gain(MusclePerSecond * Player.HeldItem.useAnimation / 60f);
            if (Player.whoAmI != Main.myPlayer) return;
            if (_helm == Corona) CoronaZap();
            if (_startle) DoStartle();
            FollowUps();
        }

        public override void PostUpdate()
        {
            if (_cap <= 0f || Player.dead) return;
            float ratio = Ratio, k = Utils.GetLerpValue(0.5f, 1f, ratio, true);
            if (k > 0f) Lighting.AddLight(Player.Center, Blue.ToVector3() * 0.45f * k * (0.85f + 0.15f * (float)System.Math.Sin(Main.GameUpdateCount * 0.2f)));
            Vector2 Around() => new(Player.position.X + Main.rand.NextFloat(-3f, Player.width + 3f), Player.position.Y + Main.rand.NextFloat(-2f, Player.height));
            if (Main.rand.NextFloat() < 0.4f / 1.5f * (float)System.Math.Pow(ratio, 1.3))
            {
                Vector2 a = Around();
                Bolt(a, a + Main.rand.NextVector2Unit() * Main.rand.NextFloat(6f, 14f) / 0.625f, 0.06f, 0.1f, Main.rand.NextFloat() < 0.3f);
            }
            if (Main.rand.NextFloat() < 0.25f / 1.5f * ratio)
                RwFx.Spark(Around(), new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(0.3f, 1.4f)), Blue, 6, 14);
        }

        public override void OnHitNPCWithItem(Item item, NPC target, NPC.HitInfo hit, int damageDone) => OnStrike(target, item.DamageType);

        public override void OnHitNPCWithProj(Projectile proj, NPC target, NPC.HitInfo hit, int damageDone) => OnStrike(target, proj.DamageType);

        private void OnStrike(NPC n, DamageClass type)
        {
            if (_helm != Conduct || !(type.CountsAsClass(DamageClass.Melee) || type.CountsAsClass(DamageClass.Ranged))) return;
            uint now = Main.GameUpdateCount;
            if (_next.TryGetValue(n.whoAmI, out uint at) && now < at || !Spend(ConductCost)) return;
            _next[n.whoAmI] = now + ConductInterval;
            NPC arc = _charge >= _cap * 0.5f ? Nearest(n, ArcRange) : null;
            if (arc != null && !Spend(ArcCost)) arc = null;
            _followUps.Add((n.whoAmI, arc?.whoAmI ?? -1, now + ConductDelay));
        }

        private void FollowUps()
        {
            for (int i = _followUps.Count - 1; i >= 0; i--)
            {
                var (target, arc, at) = _followUps[i];
                NPC n = Main.npc[target];
                if (!n.active) { _followUps.RemoveAt(i); continue; }
                if (Main.GameUpdateCount < at)
                {
                    if (Main.GameUpdateCount % 3 == 0) Crawl(n);
                    continue;
                }
                _followUps.RemoveAt(i);
                Zap(n, ConductDamage, ConductStun);
                if (arc < 0 || !Main.npc[arc].active) continue;
                Bolt(n.Center, Main.npc[arc].Hitbox.ClosestPointInRect(n.Center), 0.06f, 0.18f, true);
                Zap(Main.npc[arc], ArcDamage, ConductStun);
            }
        }

        private void CoronaZap()
        {
            uint now = Main.GameUpdateCount;
            foreach (NPC n in Enemies(CoronaRange))
            {
                if (_next.TryGetValue(n.whoAmI, out uint at) && now < at) continue;
                if (!Spend(CoronaCost)) break;
                _next[n.whoAmI] = now + CoronaInterval;
                Vector2 near = n.Hitbox.ClosestPointInRect(Player.Center);
                Bolt(Edge(near), near, 0.06f, 0.15f, true);
                Zap(n, CoronaDamage, CoronaStun);
            }
        }

        private NPC _grabber;

        private void DoStartle()
        {
            _startle = false;
            float spent = _charge;
            _charge = 0f;
            int stun = System.Math.Min(150, 30 + (int)System.Math.Round(spent * 0.6f)), damage = System.Math.Max(1, (int)System.Math.Round(spent * 0.15f));
            Vector2 center = Player.Center;
            foreach (NPC n in Enemies(StartleRadius))
            {
                Vector2 at = n.Hitbox.ClosestPointInRect(center);
                Bolt(Edge(at), at, 0.12f, 0.3f, true);
                Bolt(center, at + Main.rand.NextVector2Unit() * 8f / 0.625f, 0.05f, 0.2f, false);
                Zap(n, n == _grabber ? damage : 0, stun);
            }
            for (int i = 0; i < 6; i++) Bolt(center, center + Main.rand.NextVector2Unit() * Main.rand.NextFloat(20f, 45f) / 0.625f, 0.05f, 0.2f, false);
            RwFx.ExplosionLight(center, StartleRadius * 0.625f, 0.9f, 9, Blue);
            for (int i = 0; i < 12; i++)
            {
                Vector2 d = (i * MathHelper.Pi / 6f).ToRotationVector2();
                RwFx.Spark(center + d * 5f / 0.625f, d * 5f, Blue, 8, 14);
            }
            RwSound.Play("Centipede_Shock", Player.Center, 0.6f, 1.2f);
            _grabber = null;
        }

        public override bool CanBeHitByProjectile(Projectile proj)
        {
            if (_helm != Repel || !proj.hostile) return true;
            float cost = System.Math.Max(1f, BaseDamage(proj.damage * 2) * proj.velocity.Length() / RepelScale);
            if (!Spend(cost)) return true;
            proj.velocity = -proj.velocity;
            proj.hostile = false;
            proj.netUpdate = true;
            Vector2 at = proj.Hitbox.ClosestPointInRect(Player.Center);
            Vector2 edge = Edge(at);
            Bolt(edge, at, 0.07f, 0.18f, true);
            Bolt(edge, at + Main.rand.NextVector2Unit() * 6f / 0.625f, 0.04f, 0.12f, false);
            RwFx.ExplosionLight(at, 40f, 0.8f, 5, Blue);
            for (int i = 0; i < 7; i++) RwFx.Spark(at, Main.rand.NextVector2Unit() * Main.rand.NextFloat(4f, 10f), Blue, 5, 11);
            RwSound.Play("Death_Lightning_Spark_Spontaneous", at, 0.45f, Main.rand.NextFloat(1.3f, 1.6f));
            return false;
        }

        public override bool FreeDodge(Player.HurtInfo info)
        {
            if (_legs == Piezo) Gain(info.SourceDamage);
            NPC by = info.DamageSource.SourceNPCIndex >= 0 ? Main.npc[info.DamageSource.SourceNPCIndex] : null;
            if (by != null && _helm == Startle && _charge >= StartleMin)
            {
                _startle = true;
                _grabber = by;
            }
            Projectile shot = info.DamageSource.SourceProjectileLocalIndex >= 0 ? Main.projectile[info.DamageSource.SourceProjectileLocalIndex] : null;
            if (shot != null && (shot.aiStyle == ProjAIStyleID.Explosive || ProjectileID.Sets.Explosive[shot.type])) return false;
            int spot = Spot(info, by, out Vector2 at);
            if ((_red & Plates & spot) == 0) return false;
            for (int i = 0; i < 10; i++) RwFx.Spark(at + Main.rand.NextVector2Unit() * Main.rand.NextFloat(0f, 5f) / 0.625f, Main.rand.NextVector2Unit() * Main.rand.NextFloat(3f, 8f), Color.White, 10, 170);
            RwFx.FlashingOrb(at);
            RwSound.Play("Lizard_Head_Shield_Deflect", at);
            if (Main.rand.NextFloat() < BaseDamage(info.SourceDamage) / ShedDamage)
            {
                Plates &= ~spot;
                RwSound.Play("Red_Centipede_Shield_Falloff", at);
                for (int i = 0; i < 3; i++) RwFx.CentipedeShell(at, Main.rand.NextVector2Unit() * Main.rand.NextFloat(3f, 8f) + new Vector2(0f, 3f), Main.rand.NextFloat(-0.02f, 0.01f), 0.95f, 0.9f, 0.85f);
            }
            Player.SetImmuneTimeForAllTypes(BlockImmune);
            return true;
        }

        private static float BaseDamage(int damage) => damage / Main.GameModeInfo.EnemyDamageMultiplier;

        private int Spot(Player.HurtInfo info, NPC by, out Vector2 at)
        {
            Rectangle r = Player.Hitbox;
            Vector2 from = by != null ? by.Hitbox.ClosestPointInRect(Player.Center)
                : info.DamageSource.SourceProjectileLocalIndex >= 0 ? Main.projectile[info.DamageSource.SourceProjectileLocalIndex].Center
                : Player.Center - new Vector2(info.HitDirection * r.Width, 0f);
            float t = (from.Y - r.Top) / r.Height;
            if (Player.gravDir < 0) t = 1f - t;
            int spot = t < 0.3f ? HeadPlate : t > 0.7f ? LegPlate : System.Math.Sign(from.X - r.Center.X) == Player.direction || from.X == r.Center.X ? FrontPlate : BackPlate;
            at = new Vector2(MathHelper.Clamp(from.X, r.Left, r.Right), MathHelper.Clamp(from.Y, r.Top, r.Bottom));
            return spot;
        }

        public override void FrameEffects()
        {
            Player.head = CentiArmor.Shown(EquipType.Head, Player.head, Plates);
            Player.body = CentiArmor.Shown(EquipType.Body, Player.body, Plates);
            Player.legs = CentiArmor.Shown(EquipType.Legs, Player.legs, Plates);
        }

        /// <summary>damage 为 0 只电麻。</summary>
        private void Zap(NPC n, int damage, int stunTicks)
        {
            if (!n.active || n.life <= 0) return;
            RwFx.ExplosionLight(n.Center, 34f, 0.7f, 4, Blue);
            for (int i = 0; i < 3; i++) Crawl(n);
            for (int i = 0; i < 5; i++) RwFx.Spark(n.Center + Main.rand.NextVector2Unit() * (System.Math.Min(n.width, n.height) * 0.5f), Main.rand.NextVector2Unit() * Main.rand.NextFloat(2f, 6f), Blue, 5, 10);
            RwSound.Play("Death_Lightning_Spark_Spontaneous", n.Center, 0.35f, Main.rand.NextFloat(1.3f, 1.7f));
            if (damage > 0) Player.ApplyDamageToNPC(n, damage + (int)System.Math.Ceiling(n.defense * 0.5f), 0f, n.Center.X < Player.Center.X ? -1 : 1, false);
            NPC root = n.realLife >= 0 ? Main.npc[n.realLife] : n;
            if (!root.boss && !n.buffImmune[BuffID.Frozen]) n.AddBuff(ModContent.BuffType<Paralyzed>(), (int)(stunTicks * 1.5f));
        }

        private List<NPC> Enemies(float radius)
        {
            var list = new List<NPC>();
            foreach (NPC n in Main.ActiveNPCs)
                if (!n.friendly && !n.dontTakeDamage && !n.CountsAsACritter && Vector2.Distance(n.Hitbox.ClosestPointInRect(Player.Center), Player.Center) <= radius
                    && Collision.CanHit(Player.Center, 1, 1, n.position, n.width, n.height))
                    list.Add(n);
            return list;
        }

        private static NPC Nearest(NPC from, float range)
        {
            NPC best = null;
            float bestD = range;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n == from || n.friendly || n.dontTakeDamage || n.CountsAsACritter) continue;
                float d = n.Distance(from.Center);
                if (d < bestD) { bestD = d; best = n; }
            }
            return best;
        }

        private Vector2 Edge(Vector2 toward)
        {
            Vector2 c = Player.Center, d = toward - c;
            float k = System.Math.Min(System.Math.Min(d.X != 0f ? Player.width * 0.5f / System.Math.Abs(d.X) : float.MaxValue, d.Y != 0f ? Player.height * 0.5f / System.Math.Abs(d.Y) : float.MaxValue), 1f);
            return c + d * k;
        }

        private static void Bolt(Vector2 from, Vector2 to, float width, float life, bool light) => RwFx.LightningBolt(from, to, 0, width, life, 0.64f, 0.64f, light);

        private static void Crawl(NPC n)
        {
            Vector2 a = n.position + new Vector2(Main.rand.NextFloat(n.width), Main.rand.NextFloat(n.height));
            Bolt(a, a + Main.rand.NextVector2Unit() * Main.rand.NextFloat(6f, 14f) / 0.625f, 0.06f, 0.12f, false);
        }

        public string ChargeLine() => _cap > 0f
            ? Language.GetTextValue("Mods.RwTerraria.item.centiMail.charge").Replace("{now}", ((int)_charge).ToString()).Replace("{max}", ((int)System.Math.Round(_cap)).ToString())
            : null;
    }

    public class CentiCharge() : RwBuff(100131, 0)
    {
        public override string Texture => "RwTerraria/Assets/buff_100131";

        public override void SetStaticDefaults() => Main.buffNoTimeDisplay[Type] = true;

        public override void ModifyBuffText(ref string buffName, ref string tip, ref int rare) => tip = Main.LocalPlayer.GetModPlayer<CentiPlayer>().ChargeLine() ?? "";

        protected override string IconText(Player player) => ((int)player.GetModPlayer<CentiPlayer>().Charge).ToString();
    }
}
