using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiType(RwItems.MirosShears, RwItems.GreaterMirosShears)]
    internal sealed class MirosBeak : ProjAi
    {
        internal static float Size(Proj p) => (p.Type == RwItems.GreaterMirosShears ? 1.2f : 1f) * p.Owner.Stats.ItemScale(p.Item);
        internal static float Progress(Proj p) => Mathf.Clamp01(p.Ai[0] / Mathf.Max(1f, p.Ai[1]));
        internal static float Open(float t) => t < 0.25f ? Mathf.Lerp(0f, 0.42f, t / 0.25f)
            : t < 0.5f ? 0.42f : Mathf.Lerp(0.42f, 0f, Mathf.InverseLerp(0.5f, 0.625f, t));

        internal override void OnSpawn(Proj p)
        {
            p.Ai[1] = Mathf.Max(1, p.Owner.ItemAnimationMax);
            p.Rotation = Geom.Angle(p.Velocity);
            p.Room.AddObject(new MirosBeakView(p));
        }

        internal override bool AutoDirection => false;
        internal override bool Anchored(Proj p) => true;
        internal override bool CanDamage(Proj p) => p.Ai[2] == 1f;

        internal override void AI(Proj p)
        {
            if (p.Host.Player.dead || p.Owner.Stats.CCed || p.Host.Player.room != p.Room)
            {
                p.Kill();
                return;
            }
            if (p.Ai[2] == 1f)
            {
                bool hit = p.LocalAi[2] > 0f;
                p.Room.PlaySound(hit ? SoundID.Miros_Beak_Snap_Hit_Slugcat : SoundID.Miros_Beak_Snap_Miss,
                    p.Host.ToRoom(p.Center), p.Type == RwItems.GreaterMirosShears ? 1f : 0.8f, p.Type == RwItems.GreaterMirosShears ? 0.95f : 1.1f);
                p.Room.InGameNoise(new global::Noise.InGameNoise(p.Host.ToRoom(p.Center), 350f, p.Host.Player, 1f));
                AutoTest.Runner.Trace($"miros snap {p.Type} hits {p.LocalAi[2]:0}");
                p.Ai[2] = 2f;
            }
            float before = Progress(p);
            p.Ai[0]++;
            float t = Progress(p);
            if (t <= 0.5f)
                p.Rotation = Geom.Angle(Proj.SafeNormalize(p.Owner.MouseWorld - p.Owner.Center, Vector2.right * p.Owner.Direction));
            Vector2 dir = MirosBeakArt.Dir(p.Rotation);
            p.Direction = dir.x < 0f ? -1 : 1;
            p.Owner.ChangeDir(p.Direction);
            p.Owner.ItemRotation = Mathf.Atan2(dir.y * p.Direction, dir.x * p.Direction);
            float thrust = t < 0.625f ? Mathf.InverseLerp(0.25f, 0.625f, t) : 1f - Mathf.InverseLerp(0.7f, 1f, t);
            p.Center = p.Owner.Center + dir * ((18f + 10f * thrust) * Size(p));
            if (before < 0.625f && t >= 0.625f) p.Ai[2] = 1f;
            if (t >= 1f) p.Kill();
        }

        internal static bool Touches(Proj p, Creature c, bool tip)
        {
            float size = Size(p), length = MirosBeakArt.Length * size;
            Vector2 dir = MirosBeakArt.Dir(p.Rotation);
            Vector2 start = p.Center + dir * (tip ? length - 24f * size : 3f * size);
            Vector2 end = p.Center + dir * length, line = end - start;
            foreach (BodyChunk chunk in c.bodyChunks)
            {
                Vector2 point = p.Host.ToTerra(chunk.pos);
                float along = Mathf.Clamp01(Vector2.Dot(point - start, line) / line.sqrMagnitude);
                Vector2 nearest = start + line * along;
                float radius = Creatures.MonsterBody.HitRadius(chunk) / TerraScale.Px + 5f * size;
                if ((nearest - point).sqrMagnitude <= radius * radius && p.Host.CanHitLine(p.Owner.Center, nearest)
                    && p.Host.CanHitLine(nearest, point)) return true;
            }
            return false;
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box) => Touches(p, c, false);
        internal override Rect DamageHitbox(Proj p) => Geom.Centered(p.Center + MirosBeakArt.Dir(p.Rotation) * (MirosBeakArt.Length * Size(p) * 0.5f),
            Vector2.one * ((MirosBeakArt.Length + 16f) * Size(p)));

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            if (Touches(p, c, true)) damage = Mathf.RoundToInt(damage * 1.4f);
            hitDirection = p.Direction;
        }

        internal override void OnHit(Proj p, Creature c)
        {
            p.LocalAi[2]++;
            Vector2 point = p.Host.ToRoom(p.Center + MirosBeakArt.Dir(p.Rotation) * MirosBeakArt.Length * Size(p));
            for (int i = 0; i < 3; i++)
                p.Room.AddObject(new Spark(point, Random.insideUnitCircle * 3f, new Color(0.8f, 0.8f, 0.7f), null, 3, 7));
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }

    internal sealed class MirosBeakView : CosmeticSprite
    {
        private readonly Proj _p;
        private Vector2 _lastRoot;
        private float _lastRotation, _lastOpen;
        private const int PerJaw = 1 + MirosBeakArt.Teeth;

        internal MirosBeakView(Proj p)
        {
            _p = p;
            _lastRoot = p.Center;
            _lastRotation = p.Rotation;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (!_p.Active || room != _p.Host.Player.room) { Destroy(); return; }
            _lastRoot = _p.Center;
            _lastRotation = _p.Rotation;
            _lastOpen = MirosBeak.Open(MirosBeak.Progress(_p));
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[PerJaw * 2 + 2];
            for (int jaw = 0; jaw < 2; jaw++)
            {
                var triangles = new TriangleMesh.Triangle[11];
                for (int i = 0; i < triangles.Length; i++) triangles[i] = new TriangleMesh.Triangle(i, i + 1, i + 2);
                sLeaser.sprites[jaw * PerJaw] = new TriangleMesh("Futile_White", triangles, false);
                for (int i = 0; i < MirosBeakArt.Teeth; i++)
                    sLeaser.sprites[jaw * PerJaw + 1 + i] = new FSprite("LizardScaleA6") { anchorY = 0.8f };
            }
            sLeaser.sprites[PerJaw * 2] = new FSprite("pixel") { anchorY = 0f };
            sLeaser.sprites[PerJaw * 2 + 1] = new FSprite("Circle20");
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer container)
            => base.AddToContainer(sLeaser, rCam, container ?? rCam.ReturnFContainer("Midground"));

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || !_p.Active || room != rCam.room)
            {
                sLeaser.CleanSpritesAndRemove();
                return;
            }
            Vector2 root = Vector2.Lerp(_lastRoot, _p.Center, timeStacker);
            float angle = Mathf.LerpAngle(_lastRotation * Mathf.Rad2Deg, _p.Rotation * Mathf.Rad2Deg, timeStacker) * Mathf.Deg2Rad;
            float open = Mathf.Lerp(_lastOpen, MirosBeak.Open(MirosBeak.Progress(_p)), timeStacker), size = MirosBeak.Size(_p);
            Vector2 Rotate(Vector2 v) => new Vector2(v.x * Mathf.Cos(angle) - v.y * Mathf.Sin(angle), v.x * Mathf.Sin(angle) + v.y * Mathf.Cos(angle));
            Vector2 Point(Vector2 v) => _p.Host.ToRoom(root + Rotate(v) * size) - camPos;
            for (int jaw = 0; jaw < 2; jaw++)
            {
                var mesh = (TriangleMesh)sLeaser.sprites[jaw * PerJaw];
                for (int i = 0; i < 13; i++) mesh.MoveVertice(i, Point(MirosBeakArt.Vertex(jaw, i, open)));
                for (int i = 0; i < MirosBeakArt.Teeth; i++)
                {
                    MirosBeakArt.Tooth(jaw, i, open, out Vector2 at, out Vector2 dir, out float length);
                    FSprite tooth = sLeaser.sprites[jaw * PerJaw + 1 + i];
                    tooth.SetPosition(Point(at));
                    Vector2 facing = Rotate(dir);
                    tooth.rotation = Mathf.Atan2(facing.x, -facing.y) * Mathf.Rad2Deg;
                    tooth.scaleX = 0.35f * size * TerraScale.Px;
                    tooth.scaleY = length * size * TerraScale.Px / 10f;
                }
            }
            FSprite grip = sLeaser.sprites[PerJaw * 2], collar = sLeaser.sprites[PerJaw * 2 + 1];
            grip.SetPosition(Point(new Vector2(-12f, 0f)));
            grip.rotation = angle * Mathf.Rad2Deg + 90f;
            grip.scaleX = 4f * size * TerraScale.Px;
            grip.scaleY = 16f * size * TerraScale.Px;
            collar.SetPosition(Point(Vector2.zero));
            collar.scaleX = (_p.Type == RwItems.GreaterMirosShears ? 0.9f : 0.6f) * size * TerraScale.Px;
            collar.scaleY = 0.75f * size * TerraScale.Px;
            collar.rotation = angle * Mathf.Rad2Deg;
            foreach (FSprite sprite in sLeaser.sprites) sprite.color = rCam.currentPalette.blackColor;
        }
    }
}
