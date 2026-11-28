using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Buffs;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 扔出的雨世界实物：普通的撞墙、打中或超时掉回物品；会发作的停在原地发作 Burst 帧。
    public abstract class Thrown<TItem>(bool javelin) : ModProjectile where TItem : RwItem
    {
        // 雨世界像素换泰拉像素
        protected const float Px = 0.625f;

        protected static readonly Color Fire = new(1f, 0.4f, 0.3f);

        public override string Texture => ModContent.GetInstance<TItem>().WorldTexture;

        protected virtual int Burst => 0;

        protected virtual void Bursting(int t) { }

        protected bool GoneOff => Projectile.ai[1] > 0f;

        private bool _wet;
        private int _frames, _ticks;

        protected Vector2 Rebound;

        protected float TimeStacker => _frames / 1.5f - _ticks;

        protected virtual void Tick() { }

        protected Vector2 RwRotation => new((float)System.Math.Sin(Projectile.rotation), (float)System.Math.Cos(Projectile.rotation));

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 10;
            Projectile.friendly = true;
            Projectile.DamageType = DamageClass.Ranged;
            Projectile.penetrate = javelin && Burst == 0 ? 3 : 1;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = -1;
            Projectile.timeLeft = 1200;
        }

        public override void AI()
        {
            for (_frames++; _ticks < (int)(_frames / 1.5f); _ticks++) Tick();
            if (GoneOff)
            {
                Bursting((int)Projectile.ai[1]++ - 1);
                return;
            }
            Vector2 v = Projectile.velocity;
            if (javelin)
            {
                if (++Projectile.ai[0] > 60f) { v.X *= 0.98f; v.Y += 0.3f; }
                Projectile.rotation = v.ToRotation() + MathHelper.PiOver2;
            }
            else
            {
                Projectile.rotation += (System.Math.Abs(v.X) + System.Math.Abs(v.Y)) * 0.03f * (v.X < 0f ? -1f : 1f);
                if (++Projectile.ai[0] >= 20f) { v.Y += 0.4f; v.X *= 0.97f; }
            }
            v.Y = System.Math.Min(v.Y, 16f);
            Projectile.velocity = v;
            if (Projectile.wet && !_wet) Common.RwSound.Play("Small_Object_Into_Water_Fast", Projectile.Center, 0.8f);
            _wet = Projectile.wet;
            Flying();
        }

        protected virtual void Flying() { }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            Common.RwSound.Play("Rock_Hit_Wall", Projectile.Center, 0.8f);
            if (Burst == 0) return true;
            Rebound = new Vector2(-oldVelocity.X * 0.2f, -System.Math.Abs(oldVelocity.Y) * 0.2f);
            GoOff();
            return false;
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            if (Burst == 0) return;
            Rebound = Projectile.velocity * -0.2f;
            GoOff();
        }

        private void GoOff()
        {
            if (GoneOff) return;
            Projectile.ai[1] = 1f;
            Projectile.velocity = Vector2.Zero;
            Projectile.tileCollide = Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = Burst + 1;
            Projectile.netUpdate = true;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (GoneOff && !ShownWhileBursting) return false;
            RwItem item = ModContent.GetInstance<TItem>();
            foreach ((Texture2D t, Color tint) in item.WorldLayers())
                Main.EntitySpriteDraw(t, Projectile.Center - Main.screenPosition, null, lightColor.MultiplyRGBA(tint), Projectile.rotation, t.Size() / 2f, item.WorldScale, SpriteEffects.None);
            return false;
        }

        protected virtual bool ShownWhileBursting => false;

        public override void OnKill(int timeLeft)
        {
            if (Burst == 0 && Projectile.owner == Main.myPlayer)
                Item.NewItem(Projectile.GetSource_DropAsItem(), Projectile.Hitbox, ModContent.ItemType<TItem>());
        }

        /// <summary>雨世界伤害每 1 点折 100 泰拉伤害；hit 收到每只被炸到的怪与份额。</summary>
        protected void Blast(float rwRad, float rwDamage, float rwForce, System.Action<NPC, float> hit = null)
        {
            float rad = rwRad / Px;
            Common.RwFx.SmokeExplosion(Projectile.Center, rwRad, rwForce);
            if (Projectile.owner != Main.myPlayer) return;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.friendly || n.dontTakeDamage) continue;
                float share = Utils.GetLerpValue(rad, rad * 0.25f, Vector2.Distance(n.Hitbox.ClosestPointInRect(Projectile.Center), Projectile.Center), true);
                if (!Collision.CanHitLine(Projectile.Center, 1, 1, n.position, n.width, n.height)) share -= 0.5f;
                if (share <= 0f) continue;
                if (rwDamage > 0f) Common.RwHit.Proj(Projectile, n, System.Math.Max(1, (int)System.Math.Round(100f * rwDamage * share)), rwForce * share, n.Center.X < Projectile.Center.X ? -1 : 1);
                hit?.Invoke(n, share);
            }
        }

        protected static bool Wet(Vector2 rw)
        {
            Point p = RwSim.Tile(rw);
            return WorldGen.InWorld(p.X, p.Y) && Main.tile[p.X, p.Y].LiquidAmount > 0;
        }

        /// <summary>只由扔的人调用（减益会同步）。</summary>
        protected void Afflict(float rad, int buff, int near, int far)
        {
            if (Projectile.owner != Main.myPlayer || Projectile.ai[1] % 10f != 2f) return;
            foreach (NPC n in Main.ActiveNPCs)
            {
                float d = n.Distance(Projectile.Center);
                if (n.friendly || d > rad || !Collision.CanHitLine(Projectile.Center, 1, 1, n.position, n.width, n.height)) continue;
                n.AddBuff(buff, (int)MathHelper.Lerp(near, far, d / rad));
            }
        }
    }

    public class RockThrown() : Thrown<Rock>(false);

    public class SpearThrown() : Thrown<Spear>(true);

    public class WaterNutThrown() : Thrown<WaterNut>(false);

    public class ElectricSpearThrown() : Thrown<ElectricSpear>(true)
    {
        private static readonly Color Cyan = new(0.7f, 1f, 1f);

        protected override void Flying()
        {
            if (Main.dedServ || !Main.rand.NextBool(60)) return;
            ElectricSpear.Sparks(Projectile.Center + (Projectile.rotation - MathHelper.PiOver2).ToRotationVector2() * (TextureAssets.Projectile[Type].Height() * 0.4f * ModContent.GetInstance<ElectricSpear>().WorldScale));
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            NPC root = target.realLife >= 0 ? Main.npc[target.realLife] : target;
            if (!root.boss && !target.buffImmune[BuffID.Frozen]) target.AddBuff(ModContent.BuffType<Paralyzed>(), 120);
            Vector2 c = Projectile.Center;
            Common.RwSound.Play("Jelly_Fish_Tentacle_Stun", c);
            Common.RwFx.ExplosionLight(c, 200f, 1f, 4, Cyan);
            for (int i = 0; i < 15; i++)
            {
                Vector2 v = Main.rand.NextVector2Unit();
                Common.RwFx.MouseSpark(c + v * 9f / Px, v * (36f * Main.rand.NextFloat()), 20f, Cyan);
            }
        }
    }

    public class ExplosiveSpearThrown() : Thrown<ExplosiveSpear>(true)
    {
        private const float ConRad = 7f;
        private static readonly Color Red = Color.Lerp(new Color(1f, 0.05f, 0.04f), RwSim.Black, 0.1f);
        protected override int Burst => 1;

        private Vector2[,] _rag;
        private Vector2 _at, _lastAt, _rot, _lastRot;

        private Vector2 RagAttach(float t) => Vector2.Lerp(_lastAt, _at, t) + RwSim.Slerp(_lastRot, _rot, t) * 15f;

        protected override void Tick()
        {
            _lastAt = _at;
            _lastRot = _rot;
            _at = RwSim.ToRw(Projectile.Center);
            _rot = RwRotation;
            if (_rag == null)
            {
                int k = Main.rand.Next(4, 10);
                _rag = new Vector2[k == 4 ? 4 : Main.rand.Next(4, k), 6];
                _lastAt = _at;
                _lastRot = _rot;
                for (int i = 0; i < _rag.GetLength(0); i++) _rag[i, 0] = _rag[i, 1] = RagAttach(1f);
            }
            int n = _rag.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                _rag[i, 1] = _rag[i, 0];
                _rag[i, 0] += _rag[i, 2];
                _rag[i, 2] -= _rot * (RwSim.InvLerp(1f, 0f, i) * 0.8f);
                _rag[i, 4] = _rag[i, 3];
                float moved = Vector2.Distance(_rag[i, 0], _rag[i, 1]);
                _rag[i, 3] = RwSim.Norm(_rag[i, 3] + _rag[i, 5] * RwSim.LerpMap(moved, 1f, 18f, 0.05f, 0.3f));
                _rag[i, 5] = RwSim.Norm(_rag[i, 5] + RwSim.RNV() * (Main.rand.NextFloat() * (float)System.Math.Pow(RwSim.InvLerp(1f, 18f, moved), 0.3)));
                if (Wet(_rag[i, 0]))
                {
                    _rag[i, 2] *= RwSim.LerpMap(_rag[i, 2].Length(), 1f, 10f, 1f, 0.5f, MathHelper.Lerp(1.4f, 0.4f, t));
                    _rag[i, 2].Y += 0.05f;
                    _rag[i, 2] += RwSim.RNV() * 0.1f;
                    continue;
                }
                _rag[i, 2] *= RwSim.LerpMap(moved, 1f, 6f, 0.999f, 0.7f, MathHelper.Lerp(1.5f, 0.5f, t));
                _rag[i, 2].Y -= RwSim.LerpMap(moved, 1f, 6f, 0.6f, 0f);
                if (i % 3 != 2 && i != n - 1 || !RwSim.Solid(_rag[i, 0])) continue;
                if (RwSim.Solid(new Vector2(_rag[i, 0].X, _rag[i, 1].Y)))
                {
                    _rag[i, 0].X = _rag[i, 1].X;
                    _rag[i, 2].X = 0f;
                    _rag[i, 2].Y *= 0.6f;
                }
                if (RwSim.Solid(new Vector2(_rag[i, 1].X, _rag[i, 0].Y)))
                {
                    _rag[i, 0].Y = _rag[i, 1].Y;
                    _rag[i, 2].Y = 0f;
                    _rag[i, 2].X *= 0.6f;
                }
            }
            for (int j = 0; j < n; j++)
            {
                if (j == 0)
                {
                    _rag[0, 0] = RagAttach(1f);
                    _rag[0, 2] = Vector2.Zero;
                    continue;
                }
                float d = Vector2.Distance(_rag[j, 0], _rag[j - 1, 0]);
                Vector2 v = RwSim.Norm(_rag[j, 0] - _rag[j - 1, 0]) * ((ConRad - d) * (d > ConRad ? 0.5f : 0.25f));
                _rag[j, 0] += v;
                _rag[j, 2] += v;
                _rag[j - 1, 0] -= v;
                _rag[j - 1, 2] -= v;
                if (j > 1)
                {
                    Vector2 w = RwSim.Norm(_rag[j, 0] - _rag[j - 2, 0]) * 0.2f;
                    _rag[j, 2] += w;
                    _rag[j - 2, 2] -= w;
                }
                if (j < n - 1)
                {
                    _rag[j, 3] = RwSim.Slerp(_rag[j, 3], (_rag[j - 1, 3] * 2f + _rag[j + 1, 3]) / 3f, 0.1f);
                    _rag[j, 5] = RwSim.Slerp(_rag[j, 5], (_rag[j - 1, 5] * 2f + _rag[j + 1, 5]) / 3f, RwSim.LerpMap(Vector2.Distance(_rag[j, 1], _rag[j, 0]), 1f, 8f, 0.05f, 0.5f));
                }
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            base.PreDraw(ref lightColor);
            if (GoneOff || _rag == null) return false;
            int n = _rag.GetLength(0);
            float ts = TimeStacker, lastW = 0f;
            Vector2 prev = RagAttach(ts);
            var pts = new Vector2[n * 4];
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)(n - 1);
                Vector2 at = Vector2.Lerp(_rag[i, 1], _rag[i, 0], ts);
                float w = (2f + 2f * (float)System.Math.Sin(f * f * MathHelper.Pi)) * RwSim.Slerp(_rag[i, 4], _rag[i, 3], ts).X;
                Vector2 dir = RwSim.Norm(prev - at), side = RwSim.Perp(dir);
                float stretch = Vector2.Distance(prev, at) / 5f;
                pts[i * 4] = prev - dir * stretch - side * ((w + lastW) * 0.5f);
                pts[i * 4 + 1] = prev - dir * stretch + side * ((w + lastW) * 0.5f);
                pts[i * 4 + 2] = at + dir * stretch - side * w;
                pts[i * 4 + 3] = at + dir * stretch + side * w;
                prev = at;
                lastW = w;
            }
            Color c = Red.MultiplyRGBA(lightColor);
            var verts = new VertexPositionColorTexture[(pts.Length - 2) * 3];
            int k = 0;
            for (int i = 0; i + 2 < pts.Length; i++)
                for (int j = 0; j < 3; j++) verts[k++] = RwMesh.V(RwSim.ToTerra(pts[i + j]), c);
            RwMesh.Draw(verts, k);
            return false;
        }

        protected override void Bursting(int t)
        {
            Vector2 rw = RwSim.ToRw(Projectile.Center), rot = RwRotation, c = RwSim.ToTerra(rw + rot * 10f);
            Common.RwFx.ExplosionLight(c, 160f, 1f, 3, Fire);
            Common.RwFx.ExplosionSpikes(c, 9, 4f, 5f, 5f, 90f, Fire);
            Common.RwFx.ShockWave(c, 60f, 0.045f, 4);
            for (int i = 0; i < 20; i++)
            {
                Vector2 v = Main.rand.NextVector2Unit();
                Common.RwFx.Spark(c + v * (Main.rand.NextFloat() * 40f / Px), v * MathHelper.Lerp(4f, 30f, Main.rand.NextFloat()), Fire, 4, 18);
            }
            Common.RwFx.ScreenMovement(c, 0.7f);
            Common.RwSound.Play("Fire_Spear_Explode", c);
            Blast(110f, 1.1f, 5f);
        }
    }

    public class ScavengerBombThrown() : Thrown<ScavengerBomb>(false)
    {
        protected override int Burst => 1;

        protected override void Bursting(int t)
        {
            Vector2 c = Projectile.Center;
            Common.RwFx.ExplosionLight(c, 280f, 1f, 7, Fire);
            Common.RwFx.ExplosionLight(c, 230f, 1f, 3, Color.White);
            Common.RwFx.ExplosionSpikes(c, 14, 30f, 9f, 7f, 170f, Fire);
            Common.RwFx.ShockWave(c, 330f, 0.045f, 5);
            for (int i = 0; i < 25; i++)
            {
                Vector2 v = Main.rand.NextVector2Unit();
                if (Collision.SolidCollision(c + v * 20f / Px, 1, 1)) v = Collision.SolidCollision(c - v * 20f / Px, 1, 1) ? Main.rand.NextVector2Unit() : -v;
                Vector2 rv = new(v.X, -v.Y);
                for (int j = 0; j < 3; j++)
                    Common.RwFx.Spark(c + v * MathHelper.Lerp(30f, 60f, Main.rand.NextFloat()) / Px, rv * MathHelper.Lerp(7f, 38f, Main.rand.NextFloat()) + Main.rand.NextVector2Unit() * (20f * Main.rand.NextFloat()),
                        Color.Lerp(Fire, Color.White, Main.rand.NextFloat()), 11, 28);
            }
            for (int k = 0; k < 6; k++)
                Common.RwFx.BombFragment(c, ((k + Main.rand.NextFloat()) / 6f * MathHelper.TwoPi).ToRotationVector2() * MathHelper.Lerp(18f, 38f, Main.rand.NextFloat()));
            Common.RwFx.ScreenMovement(c, 1.3f);
            Common.RwSound.Play("Bomb_Explode", c);
            Blast(250f, 2f, 6.2f);
        }
    }

    public class FlareBombThrown() : Thrown<FlareBomb>(false)
    {
        protected override int Burst => 90;
        protected override bool ShownWhileBursting => true;

        protected override void Bursting(int t)
        {
            if (t == 0)
            {
                Common.RwSound.Play("Flare_Bomb_Burn", Projectile.Center);
                Common.RwFx.FlareBurn(Projectile.Center, new Color(0.2f, 0f, 1f));
            }
            float light = (float)System.Math.Pow(System.Math.Sin(t / 90f * MathHelper.Pi), 0.4);
            Afflict(600f / Px * light, BuffID.Confused, 600, 30);
        }
    }

    public abstract class Cloud<TItem>(int frames, int buff) : Thrown<TItem>(false) where TItem : RwItem
    {
        private const float Rad = 100f / Px;
        protected override int Burst => frames;

        protected override void Bursting(int t) => Afflict(Rad, buff, 180, 180);
    }

    public class PuffBallThrown() : Cloud<PuffBall>(360, BuffID.Poisoned)
    {
        private static readonly Color Skin = new(0.9f, 1f, 0.8f), Spore = Color.Lerp(Skin, new Color(0.02f, 0.1f, 0.08f), 0.85f);

        protected override void Bursting(int t)
        {
            if (t == 0)
            {
                for (int i = 0; i < 70; i++) Common.RwFx.SporeCloud(Projectile.Center, Main.rand.NextVector2Unit() * (Main.rand.NextFloat() * 10f), Spore, 1f);
                for (int i = 0; i < 7; i++) Common.RwFx.PuffBallSkin(Projectile.Center, Main.rand.NextVector2Unit() * (Main.rand.NextFloat() * 16f), Skin, Color.Lerp(Skin, Spore, 0.5f));
                Common.RwSound.Play("Puffball_Eplode", Projectile.Center);
            }
            base.Bursting(t);
        }
    }

    public class InkSacThrown() : Cloud<InkSac>(330, BuffID.Confused)
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.friendly = false;
        }

        protected override void Bursting(int t)
        {
            if (t == 0) Common.RwFx.InkSpray(Projectile.Center);
            base.Bursting(t);
        }
    }

    public class SporePlantThrown() : Thrown<SporePlant>(false)
    {
        private const int Frames = 60;
        protected override int Burst => Frames;

        private static int Released(int t) => 10 + (t < Frames / 2 ? t * 4 / 3 : 40 + (t - Frames / 2) * 2 / 3);

        protected override void Bursting(int t)
        {
            if (t == 0) Common.RwSound.Play("Spore_Bees_Emerge", Projectile.Center);
            if (Projectile.owner != Main.myPlayer) return;
            for (int n = t == 0 ? Released(0) : Released(t) - Released(t - 1); n > 0; n--)
                Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, Main.rand.NextVector2Circular(3f, 3f), ModContent.ProjectileType<SporeBee>(), 0, 0f, Projectile.owner);
        }
    }

    public class SporeBee : ModProjectile
    {
        private const float Seek = 400f;
        public override string Texture => "Terraria/Images/MagicPixel";

        private int Target { get => (int)Projectile.ai[0] - 1; set => Projectile.ai[0] = value + 1; }

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 4;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = (int)(Main.rand.NextFloat(300f, 600f) * 1.5f);
        }

        public override void AI()
        {
            if (Target >= 0)
            {
                NPC n = Main.npc[Target];
                if (!n.active || n.life <= 0) { Projectile.Kill(); return; }
                if (!n.boss) n.velocity *= 0.97f;
                Projectile.Center = n.Center + new Vector2(Projectile.ai[1], Projectile.ai[2]);
                Projectile.velocity = Vector2.Zero;
                return;
            }
            NPC best = null;
            float bestD = Seek;
            foreach (NPC n in Main.ActiveNPCs)
            {
                float d = n.Distance(Projectile.Center);
                if (n.CanBeChasedBy() && d < bestD) { bestD = d; best = n; }
            }
            Vector2 want = best != null ? Projectile.DirectionTo(best.Center) * 6f : Projectile.velocity;
            Projectile.velocity = Vector2.Lerp(Projectile.velocity, want, 0.08f) + Main.rand.NextVector2Circular(0.8f, 0.8f);
            if (best == null || !Projectile.Hitbox.Intersects(best.Hitbox)) return;
            Target = best.whoAmI;
            Vector2 off = Projectile.Center - best.Center;
            Projectile.ai[1] = MathHelper.Clamp(off.X, -best.width / 2f, best.width / 2f);
            Projectile.ai[2] = MathHelper.Clamp(off.Y, -best.height / 2f, best.height / 2f);
            Projectile.netUpdate = true;
            if (Main.rand.NextBool())
            {
                Common.RwSound.Play("Spore_Bee_Spark", Projectile.Center);
                if (Projectile.owner == Main.myPlayer) Main.player[Projectile.owner].ApplyDamageToNPC(best, 1, 0f, 0, false);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Color c = Main.rand.NextBool(6) ? Color.White : new Color(20, 20, 24);
            Main.EntitySpriteDraw(Terraria.GameContent.TextureAssets.MagicPixel.Value, Projectile.position - Main.screenPosition, new Rectangle(0, 0, 1, 1), c, 0f, Vector2.Zero, 2f, SpriteEffects.None);
            return false;
        }
    }

    public class SingularityBombThrown() : Thrown<SingularityBomb>(false)
    {
        private const int Rise = 60, Suck = 150;
        private static readonly Color Blue = new(0.2f, 0.2f, 1f);
        protected override int Burst => Rise + Suck + 1;
        protected override bool ShownWhileBursting => Projectile.ai[1] <= Rise + Suck;

        private float _moveUp, _strike;
        private SingularityLook _look;

        protected override void Tick()
        {
            Vector2 at = RwSim.ToRw(Projectile.Center);
            _look ??= new SingularityLook(at);
            _look.Update(at, RwRotation);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (_look != null && (!GoneOff || ShownWhileBursting)) _look.Draw(TimeStacker);
            return false;
        }

        protected override void Bursting(int t)
        {
            if (t < Rise + Suck)
            {
                float k = (t - Rise) / (float)Suck;
                if (t >= Rise)
                    foreach (NPC n in Main.ActiveNPCs)
                    {
                        if (n.friendly || n.knockBackResist <= 0f || n.Distance(Projectile.Center) > 350f / Px) continue;
                        n.velocity += (Projectile.Center - n.Center) * 0.0025f * (t - Rise) * n.knockBackResist;
                        if (n.velocity.Length() > 20f) n.velocity = Vector2.Normalize(n.velocity) * 20f;
                    }
                Lighting.AddLight(Projectile.Center, new Vector3(0.3f, 0.45f, 1f) * (t < Rise ? 1f : 1f + 3f * k));
            }
            if (t < Rise) Projectile.position.Y -= _moveUp / Px / 1.5f;
            int tick = (int)(t / 1.5f);
            if (t > 0 && tick == (int)((t - 1) / 1.5f)) return;
            if (tick == 0)
            {
                Common.RwSound.Play("Singularity", Projectile.Center, 1.5f, Main.rand.NextFloat(0.55f, 0.75f));
                _moveUp = 8f;
            }
            if (tick < 40)
            {
                _moveUp = MathHelper.Lerp(_moveUp, 0f, 0.1f);
                return;
            }
            Vector2 c = Projectile.Center;
            int counter = tick - 39;
            if (counter <= 100) SuckTick(c, counter);
            else Explode(c);
        }

        private void SuckTick(Vector2 c, float counter)
        {
            float d1 = MathHelper.ToRadians(counter * counter / 10f), d2 = MathHelper.ToRadians(counter * counter / 15f);
            Vector2 rot1 = new Vector2((float)System.Math.Sin(d1), (float)System.Math.Cos(d2)) * (70f - counter / 100f * 70f);
            Vector2 rot2 = -new Vector2((float)System.Math.Sin(d1), (float)System.Math.Cos(d2)) * (120f - counter / 100f * 120f);
            Common.RwFx.ExplosionLight(c, counter * 5f, 1f, 1, Blue);
            float s1 = (float)System.Math.Sin(System.Math.Atan2(rot1.Y, rot1.X)), s2 = (float)System.Math.Sin(System.Math.Atan2(rot2.Y, rot2.X));
            // 雨世界 y 朝上
            Common.RwFx.Spark(c + new Vector2(rot1.X, -rot1.Y) * 2f / Px, -new Vector2(s1, s1) * 6f, Blue, 11, 28);
            Common.RwFx.Spark(c + new Vector2(rot2.X, -rot2.Y) * 2f / Px, new Vector2(s2, s2) * 6f, Blue, 11, 28);
            // 不发每刻的冲击波：泰拉每帧都画会叠成一团厚重扭曲
            if (counter >= 100) return;
            float chance = MathHelper.Lerp(0f, 0.7f, MathHelper.Clamp(counter / 50f, 0.2f, 1f));
            _strike += chance * chance;
            if (_strike <= 1f) return;
            _strike = 0f;
            Vector2 dir = Main.rand.NextVector2Unit();
            Vector2 end = c + dir * 1000f / Px;
            for (float s = 8f; s < 1000f / Px; s += 8f)
                if (Collision.SolidCollision(c + dir * s, 1, 1)) { end = c + dir * (s - 7f / Px); break; }
            Common.RwSound.Play("Death_Lightning_Spark_Spontaneous", end, 0.4f, 1.4f - Main.rand.NextFloat() * 0.4f);
            Common.RwFx.LightningBolt(c, end, 0, 0.3f, 1f, 0f, 0.65f, false);
            Common.RwFx.LightningImpact(end, 0.3f, Main.hslToRgb(0.65f, 1f, 0.6f), false);
            Common.RwFx.LightningImpact(c, 0.3f, Main.hslToRgb(0.65f, 1f, 0.6f), false);
        }

        private void Explode(Vector2 c)
        {
            Common.RwSound.Play("Bomb_Explode", c);
            Common.RwFx.SparkFlash(c, 300f, new Color(0f, 0f, 1f));
            Common.RwFx.ExplosionLight(c, 280f, 1f, 7, Blue);
            Common.RwFx.ExplosionLight(c, 230f, 1f, 3, Color.White);
            Common.RwFx.ExplosionLight(c, 2000f, 2f, 60, Blue);
            Common.RwFx.ShockWave(c, 350f, 0.485f, 300, true);
            Common.RwFx.ShockWave(c, 2000f, 0.185f, 180);
            for (int i = 0; i < 25; i++)
            {
                Vector2 v = Main.rand.NextVector2Unit();
                if (Collision.SolidCollision(c + v * 20f / Px, 1, 1)) v = Collision.SolidCollision(c - v * 20f / Px, 1, 1) ? Main.rand.NextVector2Unit() : -v;
                // 雨世界 y 朝上
                Vector2 rv = new(v.X, -v.Y);
                for (int j = 0; j < 3; j++)
                    Common.RwFx.Spark(c + v * MathHelper.Lerp(30f, 60f, Main.rand.NextFloat()) / Px, rv * MathHelper.Lerp(7f, 38f, Main.rand.NextFloat()) + Main.rand.NextVector2Unit() * (20f * Main.rand.NextFloat()),
                        Color.Lerp(Blue, Color.White, Main.rand.NextFloat()), 11, 28);
            }
            for (int k = 0; k < 6; k++)
                Common.RwFx.BombFragment(c, ((k + Main.rand.NextFloat()) / 6f * MathHelper.TwoPi).ToRotationVector2() * MathHelper.Lerp(18f, 38f, Main.rand.NextFloat()));
            Common.RwFx.ScreenMovement(c, 0.9f);
            Blast(450f, 10f, 6.2f, (n, share) =>
            {
                if (!n.boss && !n.buffImmune[BuffID.Frozen]) n.AddBuff(ModContent.BuffType<Paralyzed>(), (int)(MathHelper.Lerp(160f, 280f, share) * 1.5f));
            });
        }
    }
}
