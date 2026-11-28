using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    /// <summary>月亮领主的画面：各部件经 PhantomLayer 合成为半透明幻影。</summary>
    internal sealed class MoonLordView : CosmeticSprite
    {
        private const int Pool = 320, Strips = 6, White = Pool, Image = Pool + 1;
        private const float Phantom = 0.62f;
        private static readonly GameTable<Room, MoonLordView> InRoom = new GameTable<Room, MoonLordView>();

        private float _white, _lastWhite, _requested, _acc, _glitch, _glitchWant;
        private int _used, _tick, _stutter, _part;

        internal static MoonLordView For(Room room)
        {
            if (room == null) return null;
            if (InRoom.TryGetValue(room, out MoonLordView v) && !v.slatedForDeletetion) return v;
            InRoom.Remove(room);
            v = new MoonLordView();
            InRoom.Add(room, v);
            room.AddObject(v);
            return v;
        }

        internal static void RequestLight(Room room, float light)
        {
            MoonLordView v = For(room);
            if (v != null) v._requested = Mathf.Max(v._requested, Mathf.Min(1f, light));
        }

        internal static void RequestGlitch(Room room, float t)
        {
            MoonLordView v = For(room);
            if (v != null) v._glitchWant = Mathf.Clamp01(t);
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (room == null) return;
            _lastWhite = _white;
            for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f) _white = Mathf.MoveTowards(_white, _requested, 0.02f);
            _requested = 0f;
            _glitch = _glitchWant;
            if (++_tick >= _stutter)
            {
                _tick = 0;
                _stutter = Random.Range(2, 7);
                _seed = Random.Range(0, int.MaxValue);
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Pool + 2];
            for (int i = 0; i < Pool; i++) sLeaser.sprites[i] = new FSprite("pixel") { isVisible = false };
            sLeaser.sprites[White] = new FSprite("Futile_White") { isVisible = false, anchorX = 0f, anchorY = 0f };
            _ = PhantomLayer.Stage;
            sLeaser.sprites[Image] = new FSprite(PhantomLayer.Element) { isVisible = false, anchorX = 0f, anchorY = 0f };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer back = rCam.ReturnFContainer("Background"), bloom = rCam.ReturnFContainer("Bloom");
            for (int i = 0; i < sLeaser.sprites.Length; i++)
            {
                sLeaser.sprites[i].RemoveFromContainer();
                (i == White ? bloom : i == Image ? back : (FContainer)PhantomLayer.Stage).AddChild(sLeaser.sprites[i]);
            }
        }

        private int _seed;
        private FSprite[] _sprites;
        private Vector2 _cam;
        private float _roomH;
        private RoomCamera _rCam;

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            _sprites = sLeaser.sprites;
            _cam = camPos;
            _rCam = rCam;
            _used = 0;
            _part = 0;
            if (room != null && !slatedForDeletetion)
            {
                _roomH = FineGrid.For(room).Height * 10f;
                foreach (TerraCreature core in MoonLordParts.CoresIn(room))
                {
                    if (core.AiState[0] < 0f) continue;
                    DrawCore(core, timeStacker);
                    TerraCreature left = MoonLordParts.HandOf(core, 0), right = MoonLordParts.HandOf(core, 1), head = MoonLordParts.HeadOf(core);
                    if (left != null) DrawHand(core, left, timeStacker);
                    if (right != null) DrawHand(core, right, timeStacker);
                    if (head != null) DrawHead(head, timeStacker);
                    foreach (TerraCreature e in MoonLordParts.Of(core, MoonLordParts.FreeEye)) DrawEye(e, timeStacker);
                }
            }
            for (int i = _used; i < Pool; i++) sLeaser.sprites[i].isVisible = false;
            PhantomLayer.Sync(_used > 0);
            FSprite image = sLeaser.sprites[Image];
            image.isVisible = _used > 0;
            image.alpha = Phantom * (1f - _glitch * _glitch);
            image.SetPosition(0f, 0f);
            image.width = rCam.sSize.x;
            image.height = rCam.sSize.y;
            FSprite white = sLeaser.sprites[White];
            float w = Mathf.Lerp(_lastWhite, _white, timeStacker);
            white.isVisible = w > 0.001f;
            white.color = new Color(1f, 1f, 1f, w);
            white.SetPosition(-20f, -20f);
            white.scaleX = (rCam.sSize.x + 40f) / 16f;
            white.scaleY = (rCam.sSize.y + 40f) / 16f;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        private static Vector2 Mid(TerraCreature n, float ts) => Vector2.Lerp(n.LastShown, n.Shown, ts) + new Vector2(n.Width, n.Height) * 0.5f;

        private Color Lit(Vector2 terra) => Color.Lerp(TerraLight.Tint(room, _rCam, TerraScale.ToRoom(terra, _roomH)), Color.white, 0.3f);

        private void Put(string asset, RectInt? src, Vector2 at, Vector2 origin, float rot, float scale, bool flip, Color color)
        {
            var rng = new System.Random(_seed + _part++ * 7919);
            if (_glitch > 0f && rng.NextDouble() < 0.25f * _glitch) color.a *= 0.3f;
            if (_glitch <= 0f || rng.NextDouble() > 0.1f + 0.4f * _glitch)
            {
                Sprite(asset, src, at, origin, rot, scale, flip, color);
                return;
            }
            Vector2 full = Textures.Size(asset);
            RectInt r = src ?? new RectInt(0, 0, (int)full.x, (int)full.y);
            int h = Mathf.Max(1, r.height / Strips);
            for (int y = 0; y < r.height; y += h)
            {
                var strip = new RectInt(r.x, r.y + y, r.width, Mathf.Min(h, r.height - y));
                float shift = rng.NextDouble() < 0.6 ? 0f : ((float)rng.NextDouble() - 0.5f) * 40f * _glitch;
                Sprite(asset, strip, at + new Vector2(shift, 0f), origin - new Vector2(0f, y), rot, scale, flip, color);
            }
        }

        // origin 为（翻转后）图里的像素，rot 顺时针为正。
        private void Sprite(string asset, RectInt? src, Vector2 at, Vector2 origin, float rot, float scale, bool flip, Color color)
        {
            if (_used >= Pool) return;
            string el = Textures.Element(asset, src);
            if (el == null) return;
            Vector2 size = src.HasValue ? new Vector2(src.Value.width, src.Value.height) : Textures.Size(asset);
            FSprite sp = _sprites[_used++];
            sp.element = Futile.atlasManager.GetElementWithName(el);
            float ox = flip ? size.x - origin.x : origin.x;
            sp.anchorX = ox / Mathf.Max(1f, size.x);
            sp.anchorY = 1f - origin.y / Mathf.Max(1f, size.y);
            sp.SetPosition(TerraScale.ToRoom(at, _roomH) - _cam);
            sp.scaleX = (flip ? -1f : 1f) * TerraScale.Px * scale;
            sp.scaleY = TerraScale.Px * scale;
            sp.rotation = rot * Mathf.Rad2Deg;
            sp.color = color;
            sp.isVisible = true;
        }

        private static RectInt Frame(string asset, int frame, int frames)
        {
            Vector2 s = Textures.Size(asset);
            int fh = (int)s.y / frames;
            return new RectInt(0, fh * Mathf.Clamp(frame, 0, frames - 1), (int)s.x, fh);
        }

        private void DrawCore(TerraCreature core, float ts)
        {
            Vector2 c = Mid(core, ts);
            Color col = Lit(c + new Vector2(0f, -150f));
            const string arm = "Images/Extra_14";
            float armW = Textures.Size(arm).x;
            for (int side = 0; side < 2; side++)
            {
                TerraCreature hand = MoonLordParts.HandOf(core, side);
                if (hand == null) continue;
                bool left = side == 0;
                float s = left ? -1f : 1f;
                Vector2 shoulder = c + new Vector2(220f * s, -60f), reach = (Mid(hand, ts) + new Vector2(0f, 76f) - shoulder) * 0.5f;
                float bend = Mathf.Acos(Mathf.Clamp01(reach.magnitude / 340f)) * -s;
                Vector2 origin = new Vector2(left ? 76f : armW - 76f, 66f);
                Put(arm, null, shoulder, origin, Projectiles.Geom.Angle(reach) - bend - Mathf.PI / 2f, 1f, !left, col);
            }
            const string ribs = "Images/Extra_13";
            Vector2 rs = Textures.Size(ribs);
            Put(ribs, null, c, new Vector2(rs.x, 278f), 0f, 1f, false, col);
            Put(ribs, null, c, new Vector2(0f, 278f), 0f, 1f, true, col);
            Put("Images/Extra_16", null, c, new Vector2(112f, 101f), 0f, 1f, false, col);
            string heart = core.Spec.Sprite;
            RectInt f = Frame(heart, core.Frame, core.Spec.Frames);
            Put(heart, f, c, new Vector2(f.width, f.height) / 2f, 0f, 1f, false, col);
        }

        private void DrawHand(TerraCreature core, TerraCreature hand, float ts)
        {
            Vector2 c = Mid(hand, ts), cc = Mid(core, ts);
            Color col = Lit(c);
            bool left = hand.AiState[2] == 0f, flip = !left;
            float s = left ? -1f : 1f;
            const string fore = "Images/Extra_15", white = "Images/Extra_17", pupil = "Images/Extra_19", hole = "Images/Extra_26";
            Vector2 foreSize = Textures.Size(fore), whiteSize = Textures.Size(white);
            Vector2 wrist = c + new Vector2(0f, 76f), v = (cc + new Vector2(220f * s, -60f) - wrist) * 0.5f;
            float bend = Mathf.Acos(Mathf.Clamp01(v.magnitude / 340f)) * -s;
            Vector2 fo = new Vector2(60f, 30f);
            if (!left) fo.x = foreSize.x - fo.x;
            Put(fore, null, wrist, fo, Projectiles.Geom.Angle(v) + bend - Mathf.PI / 2f, 1f, flip, col);
            Vector2 wo = new Vector2(26f, 42f);
            if (!left) wo.x = whiteSize.x - wo.x;
            if (hand.AiState[0] == -2f)
                Put(hole, Frame(hole, (int)hand.AiState[1] / 8, 4), c, wo - new Vector2(4f, 4f), 0f, 1f, flip, col);
            else
            {
                Put(white, null, c, wo, 0f, 1f, flip, col);
                Vector2 e = MoonLordParts.Elipse(hand.LocalAi[0], new Vector2(30f, 66f) * hand.LocalAi[1]);
                Put(pupil, null, c + e + new Vector2(-s, 3f), Textures.Size(pupil) / 2f, 0f, 1f, false, col);
            }
            string tex = hand.Spec.Sprite;
            RectInt f = Frame(tex, hand.Frame, hand.Spec.Frames);
            Vector2 ho = new Vector2(120f, 180f);
            if (!left) ho.x = f.width - ho.x;
            Put(tex, f, c, ho, 0f, 1f, flip, col);
        }

        private void DrawHead(TerraCreature head, float ts)
        {
            Vector2 c = Mid(head, ts);
            Color col = Lit(c);
            float rot = head.Rotation;
            const string white = "Images/Extra_18", pupil = "Images/Extra_19", hole = "Images/Extra_26", lid = "Images/Extra_29", mouth = "Images/Extra_25";
            if (head.AiState[0] < 0f)
                Put(hole, Frame(hole, (int)head.AiState[1] / 8, 4), c, new Vector2(19f, 34f) + new Vector2(4f, 4f), rot, 1f, false, col);
            else
            {
                Put(white, null, c, new Vector2(19f, 34f), rot, 1f, false, col);
                Vector2 e = MoonLordParts.Elipse(head.LocalAi[0], new Vector2(27f, 59f) * head.LocalAi[1]);
                Put(pupil, null, c + e, Textures.Size(pupil) / 2f, rot, 1f, false, col);
            }
            string tex = head.Spec.Sprite;
            Vector2 full = Textures.Size(tex);
            int cw = (int)full.x / 3, ch = (int)full.y / 3, y = Mathf.Clamp(head.Frame, 0, 8);
            Put(tex, new RectInt(cw * (y / 3), ch * (y % 3), cw, ch), c, new Vector2(191f, 130f) / 2f, rot, 2f, false, col);
            RectInt lf = Frame(lid, (int)(head.LocalAi[3] / 5f), 4);
            Put(lid, lf, Floor(c + Projectiles.Geom.Rotate(new Vector2(0f, 4f), rot)), new Vector2(lf.width, lf.height) / 2f, rot, 1f, false, col);
            RectInt mf = Frame(mouth, (int)(head.LocalAi[2] / 7f), 3);
            Put(mouth, mf, Floor(c + Projectiles.Geom.Rotate(new Vector2(0f, 214f), rot)), new Vector2(mf.width, mf.height) / 2f, rot, 1f, false, col);
        }

        private void DrawEye(TerraCreature eye, float ts)
        {
            Vector2 c = Mid(eye, ts);
            Color col = Lit(c);
            string tex = eye.Spec.Sprite;
            Put(tex, Frame(tex, eye.Frame, eye.Spec.Frames), c, new Vector2(40f, 40f), eye.Rotation, 1f, false, col);
            const string pupil = "Images/Extra_19";
            Vector2 e = MoonLordParts.Elipse(eye.LocalAi[0], new Vector2(30f, 30f) * eye.LocalAi[1]);
            Put(pupil, null, c + e, Textures.Size(pupil) / 2f, eye.Rotation, eye.LocalAi[2], false, col);
        }

        private static Vector2 Floor(Vector2 v) => new Vector2(Mathf.Floor(v.x), Mathf.Floor(v.y));
    }
}
