using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    // 渊口：从光标附近的地形表面召出巨口咬合，血量不超过这一口伤害的普通怪被吞掉，其余吃真伤。
    [AiType(RwItems.LeviathanMaw)]
    internal sealed class LeviathanMaw : ProjAi
    {
        internal const float Reach = 320f;
        private const float MaxTilt = 60f;

        internal override bool CanDamage(Proj p) => false;
        internal override void Draw(Proj p, ProjDraw g) { }

        internal override void OnSpawn(Proj p)
        {
            Room room = p.Room;
            Vector2 mouse = p.Host.ToRoom(p.Owner.MouseWorld);
            if (Spot(room, mouse, out Vector2 surface, out Vector2 normal))
            {
                Vector2 dir = mouse - surface;
                dir = dir.magnitude < 10f ? normal : (Vector2)Vector3.RotateTowards(normal, dir.normalized, MaxTilt * Mathf.Deg2Rad, 0f);
                room.AddObject(new Maw(p.Host, p.Damage, surface, dir, Mathf.Max(30f, Vector2.Dot(mouse - surface, dir) - 70f)));
            }
            p.Kill();
        }

        internal static bool Spot(Room room, Vector2 mouse, out Vector2 surface, out Vector2 normal)
        {
            surface = normal = default;
            if (room == null || room.GetTile(mouse).Solid || room.PointSubmerged(mouse)) return false;
            IntVector2 m = room.GetTilePosition(mouse);
            int r = Mathf.CeilToInt(Reach / 20f);
            float best = Reach * Reach;
            for (int x = m.x - r; x <= m.x + r; x++)
                for (int y = m.y - r; y <= m.y + r; y++)
                {
                    if (!room.GetTile(x, y).Solid) continue;
                    foreach (IntVector2 d in Custom.fourDirections)
                    {
                        Vector2 open = room.MiddleOfTile(x + d.x, y + d.y);
                        if (room.GetTile(x + d.x, y + d.y).Solid || room.PointSubmerged(open)) continue;
                        Vector2 face = room.MiddleOfTile(x, y) + d.ToVector2() * 10f;
                        float dist = (face - mouse).sqrMagnitude;
                        if (dist >= best || !room.VisualContact(face + d.ToVector2() * 2f, mouse)) continue;
                        best = dist;
                        surface = face;
                        normal = d.ToVector2();
                    }
                }
            return best < Reach * Reach;
        }

        private sealed class Maw : CosmeticSprite
        {
            private const int Emerge = 10, Snap = 22, Hold = 32, Gone = 50;
            private const int Segs = 10, Eyes = 40;
            private const int Hole = 20 + Segs + 1 + Eyes * 2;

            private readonly ProjectileHost _host;
            private readonly int _damage;
            private readonly Vector2 _base, _dir;
            private readonly float _out;
            private readonly List<Creature> _prey = new List<Creature>();
            private readonly Vector2[] _eyes = new Vector2[Eyes];
            private readonly float[,] _eyeScales = new float[Eyes, 3];
            private readonly HSLColor _colorA, _colorB;
            private readonly float _pattern;
            private int _t;
            private float _charge, _lastCharge, _ext, _lastExt;

            internal Maw(ProjectileHost host, int damage, Vector2 surface, Vector2 dir, float reach)
            {
                _host = host;
                _damage = damage;
                _base = surface;
                _dir = dir;
                _out = reach;
                pos = lastPos = surface;
                float hue = Custom.WrappedRandomVariation(0.65f, 0.2f, 0.8f);
                _colorA = new HSLColor(hue, Mathf.Lerp(0.5f, 0.95f, Random.value), Mathf.Lerp(0.12f, 0.18f, Random.value));
                _colorB = new HSLColor(hue + (Random.value < 0.5f ? -0.15f : 0.15f), 1f, 0.2f);
                _pattern = Random.value;
                for (int n = 0; n < Eyes; n++)
                {
                    _eyes[n] = Custom.RNV() * Mathf.Pow(Random.value, 0.6f);
                    if (_eyes[n].y > 0.7f) _eyes[n].y = Mathf.Lerp(_eyes[n].y, 0.7f, 0.3f);
                    _eyeScales[n, 0] = Mathf.Lerp(0.5f, 1.5f, Mathf.Pow(Random.value, Custom.LerpMap(_eyes[n].y, -1f, 0.7f, 1.5f, 0.2f)));
                    _eyeScales[n, 1] = Mathf.Lerp(0.1f, _eyeScales[n, 0] * 0.9f, Mathf.Pow(Random.value, Custom.LerpMap(_eyes[n].y, -1f, 0.7f, 2f, 0.1f)));
                    _eyeScales[n, 2] = Mathf.Pow(Random.value, Custom.LerpMap(_eyes[n].y, -1f, 0.7f, 2f, 0.1f));
                }
            }

            private Vector2 Head(float ext) => _base + _dir * (_out * ext);

            public override void Update(bool eu)
            {
                base.Update(eu);
                _t++;
                _lastCharge = _charge;
                _lastExt = _ext;
                _ext = _t <= Emerge ? Custom.SCurve(_t / (float)Emerge, 0.6f) : _t <= Hold ? 1f : 1f - Custom.SCurve(Mathf.InverseLerp(Hold, Gone, _t), 0.6f);
                _charge = _t < Snap ? Mathf.Lerp(0f, 0.35f, _t / (float)Snap) : Mathf.Lerp(0.36f, 1f, Mathf.InverseLerp(Snap, Gone, _t));
                if (_t == 1)
                {
                    room.PlaySound(SoundID.Leviathan_Deploy_Jaws, _base);
                    room.PlaySound(SoundID.Leviathan_Heavy_Terrain_Impact, _base, 0.7f, 1f);
                    Burst(18);
                    room.AddObject(new ShockWave(_base, 260f, 0.05f, 14));
                }
                if (_t == Emerge) room.PlaySound(SoundID.Leviathan_Jaws_Armed, Head(1f));
                if (_t == Snap) Bite();
                if (_t == Hold) Burst(10);
                Vector2 head = Head(_ext) + _dir * 30f;
                foreach (Creature c in _prey)
                    foreach (BodyChunk ch in c.bodyChunks)
                    {
                        ch.pos = Vector2.Lerp(ch.pos, head, 0.5f);
                        ch.vel = Vector2.zero;
                    }
                if (_t < Gone) return;
                foreach (Creature c in _prey) c.Destroy();
                Destroy();
            }

            private void Burst(int n)
            {
                TileFeedback fx = TileFeedback.For(room);
                Vector2 at = _host.ToTerra(_base);
                for (int i = 0; i < n; i++)
                {
                    Vector2 v = Custom.RotateAroundOrigo(new Vector2(_dir.x, -_dir.y), Random.Range(-70f, 70f)) * Random.Range(2f, 7f);
                    fx.NewDustPerfect(at, 1, v, 0, default, Random.Range(1f, 1.6f));
                }
            }

            private void Bite()
            {
                Vector2 head = Head(1f);
                room.PlaySound(SoundID.Leviathan_Bite, head);
                room.ScreenMovement(head, default, 1.3f);
                Player p = _host.Player;
                foreach (Creature c in new List<Creature>(Projectiles.Targeting.Hittable(room)))
                {
                    if (!InMouth(c, head)) continue;
                    CreatureHealth h = CreatureHealth.For(c);
                    if (!h.Boss && !Bosses.BossDirector.IsBody(c) && !Projectiles.Targeting.Protected(c) && !h.DontTakeDamage && h.Life <= _damage)
                    {
                        h.LastAttacker = p.abstractCreature;
                        c.SetKillTag(p.abstractCreature);
                        h.Kill();
                        _prey.Add(c);
                        room.PlaySound(SoundID.Leviathan_Crush_NPC, head);
                        continue;
                    }
                    // Strike 按 伤害 − 防御/2 结算：补回防御的一半即真伤
                    PlayerHits.Direct(p, c, _damage + (h.Defense + 1) / 2, 0f, _host.CreatureCenter(c).x >= _host.ToTerra(head).x ? 1 : -1, false, "leviathan maw", at: head);
                }
            }

            private bool InMouth(Creature c, Vector2 head)
            {
                Vector2 side = Custom.PerpendicularVector(_dir);
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    Vector2 d = ch.pos - head;
                    float along = Vector2.Dot(d, _dir);
                    if (along > -40f - ch.rad && along < 150f + ch.rad && Mathf.Abs(Vector2.Dot(d, side)) < 70f + ch.rad) return true;
                }
                return false;
            }

            private static float ChunkRad(int i)
            {
                float f = i / 19f;
                return Mathf.Lerp(10f, 60f, (1f - f) * 0.5f + Mathf.Sin(Mathf.Pow(f, 0.5f) * Mathf.PI) * 0.5f);
            }

            private static float MeshRad(int j) => (ChunkRad(j - 2 < 0 ? 0 : j - 2) + ChunkRad(j) + ChunkRad(j + 2)) / 3f + Custom.LerpMap(Mathf.Abs(j - 16), 1f, 6f, 20f, 5f) * Mathf.InverseLerp(20f, 2f, j);

            private Vector2 Seg(int j, Vector2 head)
            {
                float back = 0f;
                for (int i = 0; i < j; i++) back += Mathf.Max(ChunkRad(i), ChunkRad(i + 1));
                float along = Vector2.Dot(head - _base, _dir) - back;
                return along > 0f ? head - _dir * back : _base + Custom.PerpendicularVector(_dir) * Vector2.Dot(head - _base, Custom.PerpendicularVector(_dir));
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new FSprite[Hole + 1];
                for (int k = 0; k < 2; k++)
                {
                    sLeaser.sprites[k] = new FSprite("EelJaw" + (2 - k) + "A") { anchorX = k == 1 ? 0.25f : 0.75f };
                    sLeaser.sprites[2 + k] = new FSprite("EelJaw" + (2 - k) + "B") { anchorX = k == 1 ? 0.25f : 0.75f };
                    for (int n = 0; n < 4; n++)
                        for (int arm = 0; arm < 2; arm++)
                            sLeaser.sprites[ArmSprite(n, arm, k)] = n % 2 == 0 ? new FSprite("pixel") { scaleX = 5f, scaleY = 55f, anchorY = 0f } : new FSprite("Circle20") { scale = 0.5f };
                }
                for (int j = 0; j < Segs; j++)
                    sLeaser.sprites[20 + j] = new FSprite("Futile_White")
                    {
                        scale = ChunkRad(j) * 1.06f / 8f, shader = rCam.room.game.rainWorld.Shaders["JaggedCircle"], alpha = 0.35f, rotation = Random.value * 360f,
                    };
                var mesh = TriangleMesh.MakeLongMesh(Segs, false, true);
                mesh.shader = rCam.room.game.rainWorld.Shaders["EelBody"];
                for (int i = 0; i < mesh.verticeColors.Length; i++) mesh.verticeColors[i] = HSLColor.Lerp(_colorA, _colorB, Mathf.InverseLerp(0f, 40f, i)).rgb;
                mesh.alpha = _pattern;
                sLeaser.sprites[20 + Segs] = mesh;
                for (int n = 0; n < Eyes; n++)
                {
                    sLeaser.sprites[EyeSprite(n, 0)] = new FSprite("Cicada8head") { anchorY = 0.7f, scale = _eyeScales[n, 0] };
                    sLeaser.sprites[EyeSprite(n, 1)] = new FSprite("Cicada0shield") { anchorY = 0.4f, scale = _eyeScales[n, 1] };
                }
                sLeaser.sprites[Hole] = new FSprite("Circle20");
                AddToContainer(sLeaser, rCam, null);
            }

            private static int ArmSprite(int module, int arm, int side) => 4 + 8 * arm + side * 4 + module;
            private static int EyeSprite(int eye, int part) => 21 + Segs + part * Eyes + eye;

            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
                => base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Midground"));

            public override void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
            {
                Color black = palette.blackColor, b = palette.texture.GetPixel(3, 7);
                Shader.SetGlobalColor(RainWorld.ShadPropLeviathanColorA, black);
                Shader.SetGlobalColor(RainWorld.ShadPropLeviathanColorB, b);
                Shader.SetGlobalColor(RainWorld.ShadPropLeviathanColorHead, black);
                for (int i = 0; i < 20; i++) sLeaser.sprites[i].color = black;
                for (int k = 0; k < 2; k++) sLeaser.sprites[2 + k].color = Color.Lerp(black, Color.white, 0.07f);
                for (int j = 0; j < Segs; j++) sLeaser.sprites[20 + j].color = black;
                for (int n = 0; n < Eyes; n++)
                {
                    sLeaser.sprites[EyeSprite(n, 0)].color = black;
                    sLeaser.sprites[EyeSprite(n, 1)].color = HSLColor.Lerp(_colorA, _colorB, _eyeScales[n, 2]).rgb;
                }
                sLeaser.sprites[Hole].color = black;
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                float ext = Mathf.Lerp(_lastExt, _ext, timeStacker), charge = Mathf.Lerp(_lastCharge, _charge, timeStacker);
                Vector2 head = Head(ext), dir = _dir, side = Custom.PerpendicularVector(dir);

                var mesh = (TriangleMesh)sLeaser.sprites[20 + Segs];
                Vector2 prev = Seg(0, head);
                float prevRad = MeshRad(0);
                for (int j = 0; j < Segs; j++)
                {
                    Vector2 at = Seg(j, head);
                    sLeaser.sprites[20 + j].SetPosition(at - camPos);
                    sLeaser.sprites[20 + j].isVisible = Vector2.Dot(at - _base, dir) > 0f;
                    Vector2 n = (at - prev).sqrMagnitude > 0.01f ? (at - prev).normalized : -dir, perp = Custom.PerpendicularVector(n);
                    float rad = MeshRad(j), stretch = Vector2.Distance(at, prev) / 5f;
                    mesh.MoveVertice(j * 4, prev - perp * ((prevRad + rad) * 0.5f) + n * stretch - camPos);
                    mesh.MoveVertice(j * 4 + 1, prev + perp * ((prevRad + rad) * 0.5f) + n * stretch - camPos);
                    mesh.MoveVertice(j * 4 + 2, at - perp * rad - n * stretch - camPos);
                    mesh.MoveVertice(j * 4 + 3, at + perp * rad - n * stretch - camPos);
                    prev = at;
                    prevRad = rad;
                }

                float open = Mathf.Min(Mathf.InverseLerp(0f, 0.3f, charge), Mathf.InverseLerp(1f, 0.7f, charge));
                float t = charge > 0.35f ? Mathf.InverseLerp(1f, 0.65f, charge) : 0f;
                float push = open * Mathf.InverseLerp(0.7f, 0.4f, charge);
                for (int k = 0; k < 2; k++)
                {
                    float s = k == 0 ? -1f : 1f;
                    Vector2 jaw = head + dir * (60f * push) + side * (s * (Mathf.Lerp(30f, 12.5f, t) + 10f * Mathf.Sin(Mathf.Pow(open, 2f) * Mathf.PI)));
                    float rot = Custom.VecToDeg(dir) + Mathf.Sin(open * Mathf.PI) * (charge < 0.35f ? -20f : -10f) * s;
                    for (int m = 0; m < 2; m++)
                    {
                        sLeaser.sprites[m * 2 + k].SetPosition(jaw - camPos);
                        sLeaser.sprites[m * 2 + k].rotation = rot;
                        float spread = charge >= 0.35f
                            ? (m == 0 ? 43f * Mathf.Abs(Mathf.Cos(Mathf.InverseLerp(1f, 0.4f, charge) * Mathf.PI)) : 30f * Mathf.InverseLerp(1f, 0.4f, charge))
                            : (m == 0 ? Mathf.Lerp(15f, 43f, Mathf.InverseLerp(0.35f, 0.15f, charge)) : 30f * Mathf.Pow(Mathf.InverseLerp(0f, 0.5f, open), 0.2f));
                        Vector2 root = head + side * (s * spread) - dir * (m == 0 ? 22f : 30f);
                        Vector2 tip = jaw + Custom.DegToVec(rot) * (m == 0 ? -12f : 10f) + Custom.PerpendicularVector(Custom.DegToVec(rot)) * (15f * s);
                        Vector2 elbow = Custom.InverseKinematic(root, tip, 55f, 45f, -s);
                        for (int a = 0; a < 2; a++) sLeaser.sprites[ArmSprite(a, m, k)].SetPosition(elbow - camPos);
                        sLeaser.sprites[ArmSprite(0, m, k)].rotation = Custom.AimFromOneVectorToAnother(elbow, root);
                        for (int a = 2; a < 4; a++) sLeaser.sprites[ArmSprite(a, m, k)].SetPosition(tip - camPos);
                        sLeaser.sprites[ArmSprite(2, m, k)].rotation = Custom.AimFromOneVectorToAnother(tip, elbow);
                    }
                }
                for (int n = 0; n < Eyes; n++)
                {
                    Vector2 e = _eyes[n];
                    Vector2 at = head + Custom.RotateAroundOrigo(new Vector2(e.x, e.y * (e.y > 0f ? Custom.LerpMap(Mathf.Abs(e.x) * open, 0f, 1f, 1f, 1.5f) : 1f)), Custom.VecToDeg(dir)) * 45f;
                    for (int part = 0; part < 2; part++)
                    {
                        sLeaser.sprites[EyeSprite(n, part)].SetPosition(at - camPos);
                        sLeaser.sprites[EyeSprite(n, part)].rotation = Custom.AimFromOneVectorToAnother(head, at + dir * Mathf.Lerp(40f, 80f, open));
                    }
                }
                FSprite hole = sLeaser.sprites[Hole];
                hole.SetPosition(_base - camPos);
                hole.rotation = Custom.VecToDeg(dir);
                hole.scaleX = (ChunkRad(3) * 2f + 30f) / 20f * Mathf.Min(1f, _t / 4f) * Mathf.InverseLerp(Gone, Gone - 6, _t);
                hole.scaleY = 0.9f;
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }
        }
    }
}
