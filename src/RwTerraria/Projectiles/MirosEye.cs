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
            internal float Charge;
            internal bool Fired;
        }

        private static readonly GameTable<Proj, Shot> Shots = new GameTable<Proj, Shot>();

        internal static Shot Of(Proj p) => Shots.GetValue(p, _ => new Shot());

        internal static bool Charged(Proj p) => p.Ai[0] >= p.Ai[1];

        internal override bool? AutoDirection => false;
        internal override bool Anchored(Proj p) => true;
        internal override bool CanDamage(Proj p) => p.Ai[2] == 1f;

        internal override void OnSpawn(Proj p)
        {
            p.Ai[1] = Mathf.Max(1, p.Owner.ItemAnimationMax);
            Shot s = Of(p);
            s.Charge = 0f;
            s.Fired = false;
            p.Room.AddObject(new MirosEyeView(p, s));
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
            Of(p).Charge = Mathf.Clamp01(p.Ai[0] / p.Ai[1]);
            p.TimeLeft = 2;
            p.Direction = dir.x < 0f ? -1 : 1;
            u.ChangeDir(p.Direction);
            u.SetDummyItemTime(Of(p).Fired ? MirosEyeView.FadeTicks + 2 : 2);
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
            s.Fired = true;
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

    /// <summary>喙炮的蓄力与光束。</summary>
    internal sealed class MirosEyeView : CosmeticSprite
    {
        private static readonly Color Laser = new Color(1f, 0.72f, 0.12f);
        internal const int FadeTicks = 10;
        private readonly Proj _p;
        private readonly MirosEye.Shot _shot;
        private Vector2 _from, _end, _lastFrom, _lastEnd;
        private int _fade = -1, _tick;
        private float _charge, _lastCharge;
        private LightSource _light;

        internal MirosEyeView(Proj p, MirosEye.Shot shot)
        {
            _p = p;
            _shot = shot;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            _tick++;
            _lastFrom = _from;
            _lastEnd = _end;
            _lastCharge = _charge;
            if (_fade >= 0)
            {
                if (++_fade > FadeTicks) { _light?.Destroy(); Destroy(); return; }
            }
            else
            {
                if (!_p.Active && !_shot.Fired || room != _p.Host.Player.room) { _light?.Destroy(); Destroy(); return; }
                _from = _p.Host.ToRoom(_shot.From);
                _end = _p.Host.ToRoom(_shot.End);
                _charge = _shot.Charge;
                if (_shot.Fired) _fade = 0;
            }
            if (_light == null)
            {
                _light = new LightSource(_from, false, Laser, this) { requireUpKeep = true };
                room.AddObject(_light);
            }
            float k = _fade >= 0 ? 1f - _fade / (float)FadeTicks : _charge;
            _light.stayAlive = true;
            _light.setPos = _from;
            _light.setRad = Mathf.Lerp(20f, _fade >= 0 ? 220f : 90f, k);
            _light.setAlpha = _fade >= 0 ? k : 0.3f + 0.6f * k;
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[]
            {
                new CustomFSprite("Futile_White"),
                new CustomFSprite("Futile_White"),
                new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["FlatLight"] },
            };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer container)
            => base.AddToContainer(sLeaser, rCam, container ?? rCam.ReturnFContainer("Foreground"));

        private static void Beam(FSprite sp, Vector2 a, Vector2 b, float width, Color c, float alphaFrom, float alphaTo)
        {
            var q = (CustomFSprite)sp;
            Vector2 n = Custom.PerpendicularVector((b - a).normalized) * (width * 0.5f);
            q.MoveVertice(0, a - n);
            q.MoveVertice(1, a + n);
            q.MoveVertice(2, b + n);
            q.MoveVertice(3, b - n);
            q.verticeColors[0] = q.verticeColors[1] = new Color(c.r, c.g, c.b, alphaFrom);
            q.verticeColors[2] = q.verticeColors[3] = new Color(c.r, c.g, c.b, alphaTo);
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 a = Vector2.Lerp(_lastFrom, _from, timeStacker) - camPos, b = Vector2.Lerp(_lastEnd, _end, timeStacker) - camPos;
            float px = TerraScale.Px;
            bool show = _tick > 1;
            FSprite glow = sLeaser.sprites[2];
            if (_fade >= 0)
            {
                float k = 1f - (_fade + timeStacker) / FadeTicks;
                Beam(sLeaser.sprites[0], a, b, Mathf.Lerp(0f, 14f, k) * px, Laser, k, k * 0.8f);
                Beam(sLeaser.sprites[1], a, b, Mathf.Lerp(0f, 5f, k) * px, Color.white, k, k);
                glow.scale = Mathf.Lerp(1f, 5f, k) * px;
                glow.alpha = k;
            }
            else
            {
                float k = Mathf.Lerp(_lastCharge, _charge, timeStacker);
                bool full = k >= 1f;
                Color c = full ? Color.Lerp(Laser, Color.white, Random.value) : Laser;
                float start = Mathf.Lerp(0.15f, 0.9f, k);
                Beam(sLeaser.sprites[0], a, b, (full ? 2f : 1f) * px, c, start, full ? start : start * start);
                Beam(sLeaser.sprites[1], a, b, 0f, c, 0f, 0f);
                glow.scale = Mathf.Lerp(0.4f, 2.2f, k) * px;
                glow.alpha = Mathf.Lerp(0.2f, 0.9f, k);
            }
            glow.SetPosition(a + (b - a).normalized * (6f * px));
            glow.color = Laser;
            foreach (FSprite sp in sLeaser.sprites) sp.isVisible = show;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
