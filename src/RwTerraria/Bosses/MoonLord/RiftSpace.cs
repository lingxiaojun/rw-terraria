using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    // 裂隙空间（月亮领主 Boss 房）的背景、入口与崩塌。
    internal sealed class RiftSpace : CosmeticSprite
    {
        private const int Ribbons = 9, Seg = 28, Stars = 110, Drifts = 8, DriftRim = 10, DimRim = 32, CollapseTicks = 120;
        private const float DimR = 0.75f;
        private const int Base = 0, Drift0 = 1, Ribbon0 = Drift0 + Drifts, Star0 = Ribbon0 + Ribbons, Membrane = Star0 + Stars, Glow = Membrane + 1, Core = Glow + 1, Warp = Core + 1, Shift = Warp + 1, Dim = Shift + 1, White = Dim + 1, Count = White + 1;
        private static readonly GameTable<Room, RiftSpace> InRoom = new GameTable<Room, RiftSpace>();
        private static readonly Color Top = new Color(0.005f, 0.012f, 0.025f), Bottom = new Color(0.015f, 0.05f, 0.07f), Edge = new Color(0.4f, 1f, 0.85f), Violet = new Color(0.4f, 0.3f, 0.85f),
            DriftFace = new Color(0.03f, 0.05f, 0.065f), DriftRimColor = new Color(0.06f, 0.14f, 0.15f);

        private sealed class Band
        {
            internal float Y, Amp, Freq, Speed, Phase, Depth, Width, Alpha;
            internal Color Color;
        }

        private sealed class Drift
        {
            internal Vector2 At;
            internal float Depth, Size, Spin;
            internal float[] Radii;
        }

        internal readonly Vector2 Entry;
        /// <summary>每拍由倒计时写入，读后清零。</summary>
        internal float Shake;
        internal float Wrap;
        private readonly Band[] _bands = new Band[Ribbons];
        private readonly Vector3[] _stars = new Vector3[Stars];
        private readonly Drift[] _drifts = new Drift[Drifts];
        private float _flow, _lastFlow, _time, _shake, _lastShake, _white, _lastWhite;
        private int _collapse;

        private RiftSpace(Room room, Vector2 entry)
        {
            this.room = room;
            Entry = pos = lastPos = entry;
            for (int i = 0; i < Ribbons; i++)
                _bands[i] = new Band
                {
                    Y = Random.Range(0.1f, 0.9f), Amp = Random.Range(30f, 110f), Freq = Random.Range(0.002f, 0.005f), Speed = Random.Range(0.4f, 1f) * (i % 2 == 0 ? 1f : -0.7f),
                    Phase = Random.value * 10f, Depth = Random.Range(0.05f, 0.35f), Width = Random.Range(60f, 220f), Alpha = Random.Range(0.05f, 0.11f),
                    Color = i % 3 == 2 ? Violet : Edge,
                };
            for (int i = 0; i < Stars; i++) _stars[i] = new Vector3(Random.value, Random.value, Random.Range(0.03f, 0.3f));
            for (int i = 0; i < Drifts; i++)
            {
                var d = new Drift { At = new Vector2(Random.value, Random.Range(0.15f, 0.95f)), Depth = Random.Range(0.08f, 0.3f), Size = Random.Range(25f, 80f), Spin = Random.Range(-0.05f, 0.05f), Radii = new float[DriftRim] };
                for (int k = 0; k < DriftRim; k++) d.Radii[k] = Random.Range(0.55f, 1f);
                _drifts[i] = d;
            }
        }

        internal static RiftSpace In(Room room) => room != null && InRoom.TryGetValue(room, out RiftSpace s) && !s.slatedForDeletetion ? s : null;

        internal static bool IsRiftRoom(Room room) => room?.abstractRoom != null && BossDirector.Get("moon_lord")?.Def.Room == room.abstractRoom.name;

        internal static void Ensure(Room room)
        {
            if (In(room) != null || !IsRiftRoom(room)) return;
            int[] at = ContentDb.Ints(BossDirector.Get("moon_lord").Def.Raw, "entry");
            var s = new RiftSpace(room, at.Length == 2 ? room.MiddleOfTile(at[0], at[1]) : new Vector2(room.PixelWidth / 2f, room.PixelHeight * 0.75f));
            InRoom.Remove(room);
            InRoom.Add(room, s);
            room.AddObject(s);
        }

        internal static Vector2? Landing(Room room)
        {
            Ensure(room);
            RiftSpace s = In(room);
            if (s == null) return Developer.DeveloperTravel.Landing(room, null);
            IntVector2 t = room.GetTilePosition(s.Entry);
            while (t.y > 1 && !room.GetTile(t.x, t.y - 1).Solid) t.y--;
            return Developer.DeveloperTravel.Landing(room, t);
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (room == null) return;
            _time += 1f / 40f;
            _lastFlow = _flow;
            _lastShake = _shake;
            _lastWhite = _white;
            _shake = Shake;
            Shake = 0f;
            RiftLoop.Update(room, this);
            if (_collapse > 0) Collapsing();
            _flow += (1f + 3f * _shake) / 40f;
        }

        internal void Collapse()
        {
            if (_collapse == 0) _collapse = 1;
        }

        private void Collapsing()
        {
            float t = (float)_collapse / CollapseTicks;
            _shake = Mathf.Max(_shake, t);
            _white = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, t));
            if (_collapse % 8 == 0) room.ScreenMovement(null, Vector2.zero, 0.2f + t);
            if (_collapse++ < CollapseTicks) return;
            _collapse = -1;
            Player p = PlayerSys.TerraPlayers.Local(room);
            if (p != null && !p.dead) Rift.Return(p);
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Count];
            sLeaser.sprites[Base] = new TriangleMesh("Futile_White", new[] { new TriangleMesh.Triangle(0, 1, 2), new TriangleMesh.Triangle(1, 2, 3) }, true);
            var fan = new TriangleMesh.Triangle[DriftRim];
            for (int k = 0; k < DriftRim; k++) fan[k] = new TriangleMesh.Triangle(0, 1 + k, 1 + (k + 1) % DriftRim);
            for (int i = 0; i < Drifts; i++) sLeaser.sprites[Drift0 + i] = new TriangleMesh("Futile_White", (TriangleMesh.Triangle[])fan.Clone(), true);
            var strip = new TriangleMesh.Triangle[Seg * 4];
            for (int i = 0; i < Seg; i++)
                for (int r = 0; r < 2; r++)
                {
                    int a = i * 3 + r, b = a + 3;
                    strip[i * 4 + r * 2] = new TriangleMesh.Triangle(a, a + 1, b);
                    strip[i * 4 + r * 2 + 1] = new TriangleMesh.Triangle(a + 1, b, b + 1);
                }
            for (int i = 0; i < Ribbons; i++) sLeaser.sprites[Ribbon0 + i] = new TriangleMesh("Futile_White", (TriangleMesh.Triangle[])strip.Clone(), true);
            sLeaser.sprites[Membrane] = new TriangleMesh("Futile_White", (TriangleMesh.Triangle[])strip.Clone(), true);
            for (int i = 0; i < Stars; i++) sLeaser.sprites[Star0 + i] = new FSprite("pixel") { scale = _stars[i].z > 0.2f ? 2f : 1f };
            sLeaser.sprites[Glow] = new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["FlatLight"], color = Edge };
            sLeaser.sprites[Core] = new FSprite("Circle20") { color = Color.Lerp(Edge, Color.white, 0.6f) };
            sLeaser.sprites[Warp] = new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["GhostDistortion"] };
            sLeaser.sprites[Shift] = new TriangleMesh("Futile_White", new[] { new TriangleMesh.Triangle(0, 1, 2), new TriangleMesh.Triangle(1, 2, 3) }, true) { shader = rCam.game.rainWorld.Shaders["ShockWave"] };
            var ring = new TriangleMesh.Triangle[DimRim];
            for (int k = 0; k < DimRim; k++) ring[k] = new TriangleMesh.Triangle(0, 1 + k, 1 + (k + 1) % DimRim);
            sLeaser.sprites[Dim] = new TriangleMesh("Futile_White", ring, true);
            sLeaser.sprites[White] = new FSprite("Futile_White") { anchorX = 0f, anchorY = 0f, color = Color.Lerp(Edge, Color.white, 0.7f) };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer back = rCam.ReturnFContainer("Background");
            for (int i = 0; i < Count; i++)
            {
                sLeaser.sprites[i].RemoveFromContainer();
                (i >= Warp ? rCam.ReturnFContainer("Bloom") : back).AddChild(sLeaser.sprites[i]);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 size = rCam.sSize, view = camPos + new Vector2(Wrap, 0f);
            float flow = Mathf.Lerp(_lastFlow, _flow, timeStacker), shake = Mathf.Lerp(_lastShake, _shake, timeStacker), roomH = room.PixelHeight;
            var bg = (TriangleMesh)sLeaser.sprites[Base];
            bg.MoveVertice(0, new Vector2(0f, 0f));
            bg.MoveVertice(1, new Vector2(size.x, 0f));
            bg.MoveVertice(2, new Vector2(0f, size.y));
            bg.MoveVertice(3, size);
            Color low = Color.Lerp(Bottom, Edge * 0.2f, 0.3f * shake);
            bg.verticeColors[0] = bg.verticeColors[1] = low;
            bg.verticeColors[2] = bg.verticeColors[3] = Top;

            for (int i = 0; i < Drifts; i++)
            {
                Drift d = _drifts[i];
                var m = (TriangleMesh)sLeaser.sprites[Drift0 + i];
                Vector2 c = new Vector2(Mod(d.At.x * (size.x + 300f) - view.x * d.Depth + flow * 3f * d.Depth, size.x + 300f) - 150f, d.At.y * roomH - camPos.y * d.Depth);
                m.MoveVertice(0, c);
                m.verticeColors[0] = DriftFace;
                for (int k = 0; k < DriftRim; k++)
                {
                    float a = k * Mathf.PI * 2f / DriftRim + _time * d.Spin;
                    m.MoveVertice(1 + k, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f) * d.Size * d.Radii[k]);
                    m.verticeColors[1 + k] = DriftRimColor;
                }
            }

            for (int i = 0; i < Ribbons; i++)
            {
                Band b = _bands[i];
                var m = (TriangleMesh)sLeaser.sprites[Ribbon0 + i];
                float baseY = b.Y * roomH - camPos.y * b.Depth;
                float a = b.Alpha * (1f + shake);
                for (int k = 0; k <= Seg; k++)
                {
                    float t = k / (float)Seg, x = Mathf.Lerp(-100f, size.x + 100f, t);
                    float wx = x + view.x * b.Depth;
                    float y = baseY + b.Amp * Mathf.Sin(wx * b.Freq + flow * b.Speed + b.Phase) + 0.4f * b.Amp * Mathf.Sin(wx * b.Freq * 2.7f - flow * b.Speed * 1.6f);
                    float w = b.Width * (0.5f + 0.5f * Mathf.Sin(wx * b.Freq * 1.9f + flow * 0.7f + b.Phase));
                    m.MoveVertice(k * 3, new Vector2(x, y - w / 2f));
                    m.MoveVertice(k * 3 + 1, new Vector2(x, y));
                    m.MoveVertice(k * 3 + 2, new Vector2(x, y + w / 2f));
                    Color c = b.Color;
                    c.a = a * Mathf.Sin(Mathf.PI * t);
                    m.verticeColors[k * 3 + 1] = c;
                    c.a = 0f;
                    m.verticeColors[k * 3] = m.verticeColors[k * 3 + 2] = c;
                }
            }

            for (int i = 0; i < Stars; i++)
            {
                Vector3 s = _stars[i];
                FSprite sp = sLeaser.sprites[Star0 + i];
                sp.SetPosition(Mod(s.x * (size.x + 40f) - view.x * s.z + flow * 6f * s.z, size.x + 40f) - 20f, Mod(s.y * (size.y + 40f) - camPos.y * s.z, size.y + 40f) - 20f);
                sp.color = i % 5 == 0 ? Edge : Color.white;
                sp.alpha = (0.2f + 0.6f * Mathf.Abs(Mathf.Sin(_time * (0.5f + i * 0.07f) + i))) * (0.4f + s.z * 2f);
            }

            DrawMembrane((TriangleMesh)sLeaser.sprites[Membrane], size, camPos, view.x, roomH);

            Vector2 entry = Entry - camPos;
            if (RiftLoop.Of(room, out _, out float period)) entry.x += period * Mathf.Round((camPos.x + size.x / 2f - Entry.x) / period);
            float beat = 1f + 0.08f * Mathf.Sin(_time * 2.3f);
            FSprite glow = sLeaser.sprites[Glow], core = sLeaser.sprites[Core];
            glow.SetPosition(entry);
            glow.scale = 14f * beat;
            glow.alpha = 0.45f;
            core.SetPosition(entry);
            core.scaleX = 0.45f * beat;
            core.scaleY = 1.6f * beat;
            core.alpha = 0.85f;

            bool collapsing = _collapse != 0;
            FSprite warp = sLeaser.sprites[Warp];
            warp.isVisible = collapsing && shake > 0.01f;
            warp.SetPosition(size / 2f);
            warp.scaleX = size.x / 16f * 1.2f;
            warp.scaleY = size.y / 16f * 1.2f;
            warp.alpha = shake;

            // 叠影效果这里只能整体平移，幅度取两侧叠影权重之和 0.3。
            float doom = collapsing ? 0f : shake;
            float jitter = 0.3f * 0.01f * doom * Mathf.Sin(20f * (_time + timeStacker / 40f));
            var shift = (TriangleMesh)sLeaser.sprites[Shift];
            shift.isVisible = doom > 0f;
            for (int k = 0; k < 4; k++)
            {
                shift.UVvertices[k] = new Vector2(jitter >= 0f ? 0.75f : 0.25f, 0.5f);
                shift.verticeColors[k] = new Color(4f * Mathf.Abs(jitter), 1f, 0f, 1f);
            }
            shift.MoveVertice(0, new Vector2(0f, 0f));
            shift.MoveVertice(1, new Vector2(size.x, 0f));
            shift.MoveVertice(2, new Vector2(0f, size.y));
            shift.MoveVertice(3, size);
            var dim = (TriangleMesh)sLeaser.sprites[Dim];
            dim.isVisible = doom > 0f;
            dim.MoveVertice(0, size / 2f);
            dim.verticeColors[0] = new Color(0f, 0f, 0f, 0f);
            for (int k = 0; k < DimRim; k++)
            {
                float a = k * Mathf.PI * 2f / DimRim;
                dim.MoveVertice(1 + k, size / 2f + Vector2.Scale(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * DimR, size));
                dim.verticeColors[1 + k] = new Color(0f, 0f, 0f, 1.3f * doom * DimR);
            }
            FSprite white = sLeaser.sprites[White];
            float fade = Mathf.Lerp(_lastWhite, _white, timeStacker);
            white.isVisible = fade > 0.001f;
            white.alpha = fade;
            white.SetPosition(-20f, -20f);
            white.scaleX = (size.x + 40f) / 16f;
            white.scaleY = (size.y + 40f) / 16f;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        private void DrawMembrane(TriangleMesh m, Vector2 size, Vector2 camPos, float viewX, float roomH)
        {
            float top = roomH - camPos.y;
            m.isVisible = top < size.y + 120f;
            if (!m.isVisible) return;
            for (int k = 0; k <= Seg; k++)
            {
                float x = Mathf.Lerp(-100f, size.x + 100f, k / (float)Seg), wx = x + viewX;
                float depth = 90f + 30f * Mathf.Sin(wx * 0.004f + _time * 0.7f) + 15f * Mathf.Sin(wx * 0.011f - _time * 1.3f);
                m.MoveVertice(k * 3, new Vector2(x, top + 60f));
                m.MoveVertice(k * 3 + 1, new Vector2(x, top - depth * 0.35f));
                m.MoveVertice(k * 3 + 2, new Vector2(x, top - depth));
                float hue = Mod(wx * 0.0006f + _time * 0.04f + 0.12f * Mathf.Sin(wx * 0.003f + _time * 0.5f), 1f);
                Color c = Color.HSVToRGB(hue, 0.55f, 1f);
                c.a = 0.85f;
                m.verticeColors[k * 3] = m.verticeColors[k * 3 + 1] = c;
                c = Color.HSVToRGB(Mod(hue + 0.15f, 1f), 0.6f, 1f);
                c.a = 0f;
                m.verticeColors[k * 3 + 2] = c;
            }
        }

        private static float Mod(float a, float m) => a - m * Mathf.Floor(a / m);
    }
}
