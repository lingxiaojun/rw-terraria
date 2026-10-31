using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiType(RwItems.MirosEye)]
    internal sealed class MirosEye : ProjAi
    {
        internal const float Range = 1600f, Radius = 80f, SplashScale = 0.5f, Muzzle = 30f, BeamWidth = 8f;

        internal sealed class Shot
        {
            internal Vector2 From, End;
            internal Creature Target;
        }

        private static readonly ConditionalWeakTable<Proj, Shot> Shots = new ConditionalWeakTable<Proj, Shot>();

        internal static Shot Of(Proj p) => Shots.GetValue(p, _ => new Shot());

        internal static bool Charged(Proj p) => p.Ai[0] >= p.Ai[1];

        internal override bool AutoDirection => false;
        internal override bool Anchored(Proj p) => true;
        internal override bool CanDamage(Proj p) => p.Ai[2] == 1f;

        internal override void OnSpawn(Proj p)
        {
            p.Ai[1] = Mathf.Max(1, p.Owner.ItemAnimationMax);
            p.Room.AddObject(new MirosEyeView(p));
        }

        internal override void AI(Proj p)
        {
            if (p.Ai[2] == 1f) { p.Kill(); return; }
            ItemUser u = p.Owner;
            Player player = p.Host.Player;
            bool canUse = u.Stats.CanUseItems && !player.dead && player.room == p.Room;
            Vector2 dir = Proj.SafeNormalize(u.MouseWorld - u.Center, Vector2.right * u.Direction);
            p.Velocity = dir;
            p.Center = u.Center;
            Trace(p, dir);
            if (!u.Channel || !canUse)
            {
                if (!canUse || !Charged(p)) { p.Kill(); return; }
                Fire(p);
            }
            else if (!Charged(p)) p.Ai[0]++;
            p.TimeLeft = 2;
            p.Direction = dir.x < 0f ? -1 : 1;
            u.ChangeDir(p.Direction);
            u.SetDummyItemTime(2);
            u.ItemRotation = Mathf.Atan2(dir.y * p.Direction, dir.x * p.Direction);
        }

        private static void Trace(Proj p, Vector2 dir)
        {
            Shot s = Of(p);
            s.From = p.Owner.Center + dir * Muzzle;
            float best = HeldMath.LaserScan(p, s.From, dir, Range);
            s.Target = null;
            foreach (Creature c in ItemUser.Targets(p.Room))
            {
                if (!p.Host.Chaseable(c)) continue;
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    Vector2 t = p.Host.ToTerra(ch.pos) - s.From;
                    float along = Vector2.Dot(t, dir), r = Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px + BeamWidth * 0.5f;
                    float side = (t - dir * along).magnitude;
                    if (along < -Muzzle || side > r) continue;
                    float at = Mathf.Max(-Muzzle, along - Mathf.Sqrt(r * r - side * side));
                    if (at >= best) continue;
                    best = at;
                    s.Target = c;
                }
            }
            s.End = s.From + dir * best;
        }

        private static void Fire(Proj p)
        {
            p.Ai[2] = 1f;
            Shot s = Of(p);
            Room room = p.Room;
            Vector2 at = p.Host.ToRoom(s.End);
            var color = new Color(1f, 0.4f, 0.3f);
            room.AddObject(new Explosion.ExplosionLight(at, Radius * TerraScale.Px * 1.1f, 1f, 7, color));
            room.AddObject(new Explosion.ExplosionLight(at, Radius * TerraScale.Px * 0.9f, 1f, 3, Color.white));
            room.AddObject(new ShockWave(at, Radius * TerraScale.Px * 1.3f, 0.045f, 5));
            for (int i = 0; i < 10; i++)
                room.AddObject(new Spark(at + Custom.RNV() * 10f, Custom.RNV() * Mathf.Lerp(5f, 20f, Random.value), Color.Lerp(color, Color.white, Random.value), null, 8, 20));
            room.PlaySound(SoundID.Bomb_Explode, at, 0.8f, 1.1f);
            room.ScreenMovement(at, default, 0.3f);
            AutoTest.Runner.Trace($"miros eye fire: from {s.From} mouse {p.Owner.MouseWorld} end {s.End} target {(s.Target != null ? s.Target.Template.type.ToString() : "-")}");
        }

        internal override Rect DamageHitbox(Proj p)
        {
            Shot s = Of(p);
            Vector2 min = Vector2.Min(s.From, s.End) - Vector2.one * Radius, max = Vector2.Max(s.From, s.End) + Vector2.one * Radius;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            Shot s = Of(p);
            if (c == s.Target) return true;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 t = p.Host.ToTerra(ch.pos);
                if (Vector2.Distance(t, s.End) <= Radius + Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px && p.Host.CanHitLine(s.End, t)) return true;
            }
            return false;
        }

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            Shot s = Of(p);
            if (c != s.Target) damage = Mathf.RoundToInt(damage * SplashScale);
            hitDirection = p.Host.CreatureCenter(c).x >= s.End.x ? 1 : -1;
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }

    internal sealed class MirosEyeView : CosmeticSprite
    {
        private readonly Proj _p;
        private Vector2 _from, _end, _lastFrom, _lastEnd;
        private int _fade = -1, _tick;
        private bool _charged;
        private const int FadeTicks = 8;

        internal MirosEyeView(Proj p) => _p = p;

        public override void Update(bool eu)
        {
            base.Update(eu);
            _tick++;
            _lastFrom = _from;
            _lastEnd = _end;
            if (_fade >= 0)
            {
                if (++_fade > FadeTicks) Destroy();
                return;
            }
            if (!_p.Active && _p.Ai[2] != 1f || room != _p.Host.Player.room) { Destroy(); return; }
            MirosEye.Shot s = MirosEye.Of(_p);
            _from = _p.Host.ToRoom(s.From);
            _end = _p.Host.ToRoom(s.End);
            _charged = MirosEye.Charged(_p);
            if (_p.Ai[2] == 1f) _fade = 0;
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new[] { new FSprite("pixel") { anchorY = 0f } };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer container)
            => base.AddToContainer(sLeaser, rCam, container ?? rCam.ReturnFContainer("Foreground"));

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 a = Vector2.Lerp(_lastFrom, _from, timeStacker), b = Vector2.Lerp(_lastEnd, _end, timeStacker);
            FSprite line = sLeaser.sprites[0];
            line.isVisible = _tick > 1;
            line.SetPosition(a - camPos);
            line.rotation = Custom.AimFromOneVectorToAnother(a, b);
            line.scaleY = Vector2.Distance(a, b);
            if (_fade >= 0)
            {
                float k = 1f - _fade / (float)FadeTicks;
                line.scaleX = Mathf.Lerp(1f, 8f, k);
                line.color = Color.Lerp(new Color(1f, 0.3f, 0.2f), Color.white, k);
                line.alpha = k;
            }
            else
            {
                bool white = _charged && _tick / 3 % 2 == 0;
                line.scaleX = _charged ? 2f : 1f;
                line.color = white ? Color.white : new Color(1f, 0.1f, 0.1f);
                line.alpha = _charged ? 1f : 0.55f;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
