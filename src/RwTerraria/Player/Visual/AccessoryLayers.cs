using RwTerraria.Core;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>饰品层，按朝右合成；坐标为帧内泰拉 px，碰撞箱左上角在 (10, 10)。</summary>
    internal static class AccessoryLayers
    {
        private const int FW = 40, FH = 56;
        private static readonly Vector2 Center = new Vector2(20f, 31f);

        private static readonly Vector2Int[] OffhandPos =
        {
            new Vector2Int(14, 20), new Vector2Int(14, 20), new Vector2Int(14, 20), new Vector2Int(14, 18), new Vector2Int(14, 20),
            new Vector2Int(16, 4), new Vector2Int(16, 16), new Vector2Int(18, 14), new Vector2Int(18, 14), new Vector2Int(18, 14),
            new Vector2Int(16, 16), new Vector2Int(16, 16), new Vector2Int(16, 16), new Vector2Int(16, 16), new Vector2Int(14, 14),
            new Vector2Int(14, 14), new Vector2Int(12, 14), new Vector2Int(14, 16), new Vector2Int(16, 16), new Vector2Int(16, 16),
        };

        private static Texture2D Tex(string kind, int id) => id > 0 ? Textures.Load(IdStrings.Of(kind, id)) : null;
        private static Texture2D FrontTex(AccessoryLook acc) =>
            acc.Front == Items.RwItems.VultureFeatherCape ? Textures.Load(Items.RwItems.VultureFeatherCapeFrontSheet) : Tex("Images/Acc_Front_", acc.Front);
        private static RectInt Vertical(int frame) => new RectInt(0, frame * FH, FW, FH);

        internal static Color32 Premul(Color32 c, float k) =>
            new Color32((byte)Mathf.Clamp(c.r * k, 0f, 255f), (byte)Mathf.Clamp(c.g * k, 0f, 255f), (byte)Mathf.Clamp(c.b * k, 0f, 255f), (byte)Mathf.Clamp(c.a * k, 0f, 255f));

        private static void Add(List<TerraLayer> list, Texture2D tex, RectInt src, int dx, int dy, Color32 tint)
        {
            if (tex != null) list.Add(new TerraLayer { Tex = tex, Src = src, Dx = dx, Dy = dy, Tint = tint });
        }

        private static void AddCentered(List<TerraLayer> list, Texture2D tex, RectInt src, Vector2 pos, Vector2 origin, Color32 tint) =>
            Add(list, tex, src, Mathf.FloorToInt(pos.x - origin.x + 0.5f), Mathf.FloorToInt(pos.y - origin.y + 0.5f), tint);

        private static Vector2 Floor(Vector2 v) => new Vector2(Mathf.Floor(v.x), Mathf.Floor(v.y));

        internal static void Behind(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body, bool female)
        {
            RectInt bodyFrame = Vertical(f.BodyFrame);
            Add(back, Tex("Images/Acc_Back_", acc.Backpack), bodyFrame, 0, 0, body);
            Add(back, Tex("Images/Acc_Back_", acc.Tail), bodyFrame, female ? 2 : 0, 0, body);
            Wings(back, acc.Wings, f, body);
        }

        internal static void BackAcc(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            bool cape = acc.Back == Items.RwItems.VultureFeatherCape;
            Texture2D t = cape ? Textures.Load(Items.RwItems.VultureFeatherCapeSheet) : Tex("Images/Acc_Back_", acc.Back);
            Add(back, t, Vertical(cape && f.CapeGlide ? 20 + f.MiscCounter / 6 % 4 : f.BodyFrame), 0, 0, body);
            Balloon(back, acc.Balloon, f, body);
        }

        internal static void BalloonFront(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body) => Balloon(back, acc.BalloonFront, f, body);

        private static void Balloon(List<TerraLayer> list, int id, TerraFrames f, Color32 body)
        {
            Texture2D t = Tex("Images/Acc_Balloon_", id);
            if (t == null) return;
            if (ArmorSets.Has("Balloon", "UsesTorsoFraming", id))
            {
                Add(list, t, Vertical(f.BodyFrame), 0, 0, body);
                return;
            }
            int frame = System.DateTime.Now.Millisecond % 800 / 200;
            Vector2Int off = OffhandPos[f.BodyFrame];
            int h = t.height / 4;
            Add(list, t, new RectInt(0, h * frame, t.width, h), 10 + off.x - 30, 10 + off.y - 34, body);
        }

        private static void Wings(List<TerraLayer> back, int w, TerraFrames f, Color32 body)
        {
            Texture2D t = w == Items.RwItems.CentiwingWings ? Textures.Load(Items.RwItems.CentiwingWingsSheet)
                : w == Items.RwItems.MirosWings ? Textures.Load(Items.RwItems.MirosWingsSheet) : Tex("Images/Wings_", w);
            if (t == null) return;
            int frames = w == Items.RwItems.CentiwingWings ? 6 : w == Items.RwItems.MirosWings ? 8 : 4;
            int h = t.height / frames;
            var r = new RectInt(0, h * f.WingFrame, t.width, h);
            var origin = new Vector2(t.width / 2, t.height / frames / 2);
            AddCentered(back, t, r, Floor(Center + new Vector2(-9, 2)), origin, body);
        }

        internal static void Shoes(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 legs)
        {
            if (acc.Shoe <= 0) return;
            bool jet = acc.Shoe == Items.RwItems.CompressedAirSac;
            Add(back, jet ? Textures.Load(Items.RwItems.JetRingBootsSheet) : Tex("Images/Acc_Shoes_", acc.Shoe), Vertical(f.LegFrame), 0, 0, legs);
            if (!jet || f.GasFlame <= 0) return;
            // 喷气越朝后越从脚踝后缘出，免得压在脚底线上被腿挡住。
            int len = 2 + f.GasFlame / 3;
            Vector2 dir = f.GasExhaust.sqrMagnitude > 0f ? f.GasExhaust : Vector2.up;
            Vector2 side = new Vector2(-dir.y, dir.x);
            Vector2 mid = new Vector2(21f, 54f) + dir * (10f * Mathf.Abs(dir.x));
            float spread = 8f * Mathf.Abs(dir.y) + Mathf.Abs(dir.x);
            foreach (float o in new[] { -spread, spread })
                for (int i = 0; i < len; i++)
                    for (int k = 0; k < (i < len - 1 ? 2 : 1); k++)
                    {
                        Vector2 p = mid + new Vector2(o, 0f) + dir * (2f * i) + side * (2f * k - 1f);
                        Color32 c = i == 0 ? FlameCore : i == len - 1 ? FlameTail : FlameMid;
                        var dot = new TerraLayer { Tex = Pixel, Src = new RectInt(0, 0, 2, 2), Dx = Mathf.RoundToInt(p.x / 2f) * 2, Dy = Mathf.RoundToInt(p.y / 2f) * 2,
                            Live = true, Tint = Premul(new Color32(c.r, c.g, c.b, 255), c.a / 255f) };
                        back.Add(dot);
                        dot.Kind = TerraLayer.Kinds.Glow;
                        dot.Tint = Premul(c, 0.4f);
                        back.Add(dot);
                    }
        }

        internal static void Offhand(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (acc.HandOff > 0 && !ArmorSets.Has("HandOff", "UsesNewFramingCode", acc.HandOff))
                Add(back, Tex("Images/Acc_HandsOff_", acc.HandOff), Vertical(f.BodyFrame), 0, 0, body);
        }

        internal static void Waist(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (acc.Waist > 0)
                Add(back, Tex("Images/Acc_Waist_", acc.Waist), Vertical(ArmorSets.Has("Waist", "UsesTorsoFraming", acc.Waist) ? f.BodyFrame : f.LegFrame), 0, 0, body);
        }

        internal static bool FrontInNeckLayer(AccessoryLook acc, TerraFrames f) =>
            acc.Front > 0 && (ArmorSets.Has("Front", "DrawsInNeckLayerRegardlessOfPlayerFrame", acc.Front) || f.BodyFrame == 5 && ArmorSets.Has("Front", "DrawsInNeckLayer", acc.Front));

        private static bool FrontShown(AccessoryLook acc) =>
            acc.Front > 0 && !(ArmorSets.Has("Front", "DontDrawIfWearingAScarfOrCape", acc.Front) && ArmorSets.Has("Back", "IsACape", acc.Back));

        internal static void FrontPart(List<TerraLayer> list, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (!FrontShown(acc)) return;
            Add(list, FrontTex(acc), new RectInt(0, f.BodyFrame * FH, FW / 2, FH), 0, 0, body);
        }

        internal static void BackPart(List<TerraLayer> list, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (!FrontShown(acc)) return;
            Add(list, FrontTex(acc), new RectInt(FW / 2, f.BodyFrame * FH, FW / 2, FH), FW / 2, 0, body);
        }

        internal static void Shield(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            Texture2D t = acc.Shield == Items.RwItems.LizardSkullShield ? Textures.Load(Items.RwItems.LizardSkullShieldSheet) : Tex("Images/Acc_Shield_", acc.Shield);
            if (t == null) return;
            var src = new RectInt(0, f.BodyFrame * FH, t.width, FH);
            if (!f.ShieldRaised)
            {
                Add(back, t, src, 0, 0, body);
                return;
            }
            const int up = -4;
            float s = Mathf.Sin(f.MiscCounter / 60f * Mathf.PI * 2f);
            float r = 2.5f + 1.5f * s;
            Color32 glow = Premul(new Color32(body.r, body.g, body.b, 0), 0.45f - s * 0.15f);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI / 2f;
                Add(back, t, src, Mathf.RoundToInt(r * Mathf.Cos(a)), up + Mathf.RoundToInt(r * Mathf.Sin(a)), glow);
            }
            Add(back, t, src, 0, up, body);
            if (f.ShieldParryTimeLeft <= 0 || f.ShieldParryTimeLeft > 20) return;
            float p = f.ShieldParryTimeLeft / 20f;
            var fade = new Color32((byte)(body.r * (1f - p)), (byte)(body.g * (1f - p)), (byte)(body.b * (1f - p)), (byte)(body.a * (1f - p) * (1f - p)));
            back.Add(new TerraLayer { Tex = t, Src = src, Dy = up, Tint = fade, Scale = 1f + 1.5f * p, Pivot = Center });
        }

        /// <summary>按朝右逐格点在 2×2 美术像素上，转动时也不拆散像素；鳃和触角逐帧摆动，标为 Live。</summary>
        internal static void LizardParts(List<TerraLayer> list, AccessoryLook acc, TerraFrames f, Color32 tint)
        {
            float bob = TerraBodyLayers.HeadgearY[f.BodyFrame] - 2;
            int liveFrom = list.Count;
            if (acc.Cheek == Items.RwItems.LizardGills)
                for (int i = 0; i < 3; i++)
                {
                    float wave = f.Wet ? 0.3f * Mathf.Sin(f.MiscCounter * 0.15f + i * 1.3f) : 0.35f;
                    Vector2 from = new Vector2(8f, 12f + 4f * i + bob);
                    float rot = -0.75f - 0.6f * i + wave;
                    Vector2 end = Strand(list, from, rot, 0f, 10f, GillStem, tint, GillOut);
                    Dot(list, from + Dir(rot) * 4f + new Vector2(Mathf.Cos(rot), Mathf.Sin(rot)) * -2f, GillFringe, tint);
                    Dot(list, end, GillTip, tint);
                }
            MarkLive(list, liveFrom);
            if (acc.Cheek == Items.RwItems.LizardWhiskers)
            {
                float twitch = f.WhiskerTwitch ? 0.2f : 0f;
                for (int i = 0; i < 4; i++)
                    Strand(list, new Vector2(10f, 15f + 2f * i + bob), -1.25f - 0.18f * i + (i % 2 == 0 ? -twitch : twitch), 0.06f, 13f - 2f * i, i % 2 == 0 ? WhiskerLight : WhiskerDark, tint, null);
            }
            if (!acc.Antennae) return;
            liveFrom = list.Count;
            for (int i = 1; i >= 0; i--)
            {
                Vector2 root = new Vector2(i == 0 ? 18f : 22f, 6f + bob);
                Vector2 tip = Strand(list, root, f.AntennaRot[i], f.AntennaBend[i] / 6f, 22f, AntennaColor, tint, AntennaOut);
                Vector2 side = new Vector2(-Mathf.Cos(f.AntennaRot[i]), -Mathf.Sin(f.AntennaRot[i])) * 2f;
                for (float t = 0f; t < 8f; t += 1.5f) Dot(list, root + Dir(f.AntennaRot[i]) * t + side, AntennaColor, tint);
                list.Add(new TerraLayer { Tex = Pixel, Src = new RectInt(0, 0, 2, 2), Dx = Snap(tip.x), Dy = Snap(tip.y), Kind = TerraLayer.Kinds.Glow,
                    Tint = Premul(AntennaGlow, f.AntennaGlow) });
                foreach (Vector2 o in new[] { new Vector2(2f, 0f), new Vector2(-2f, 0f), new Vector2(0f, 2f), new Vector2(0f, -2f) })
                    list.Add(new TerraLayer { Tex = Pixel, Src = new RectInt(0, 0, 2, 2), Dx = Snap(tip.x + o.x), Dy = Snap(tip.y + o.y), Kind = TerraLayer.Kinds.Glow,
                        Tint = Premul(AntennaHalo, f.AntennaGlow * 0.6f) });
            }
            MarkLive(list, liveFrom);
        }

        private static void MarkLive(List<TerraLayer> list, int from)
        {
            for (int i = from; i < list.Count; i++)
            {
                TerraLayer l = list[i];
                l.Live = true;
                list[i] = l;
            }
        }

        private static readonly Color32 FlameCore = new Color32(230, 255, 255, 255), FlameMid = new Color32(90, 230, 240, 230), FlameTail = new Color32(20, 120, 150, 160);

        private static readonly Color32 AntennaColor = new Color32(246, 148, 10, 255), AntennaOut = new Color32(110, 46, 0, 255), AntennaGlow = new Color32(255, 246, 196, 255), AntennaHalo = new Color32(255, 214, 110, 255),
            WhiskerLight = new Color32(170, 166, 156, 255), WhiskerDark = new Color32(128, 124, 116, 255),
            GillStem = new Color32(186, 92, 120, 255), GillOut = new Color32(96, 36, 56, 255), GillFringe = new Color32(255, 178, 198, 255), GillTip = new Color32(255, 222, 232, 255);

        private static Texture2D _pixel;
        private static Texture2D Pixel
        {
            get
            {
                if (_pixel != null) return _pixel;
                _pixel = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                _pixel.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) });
                _pixel.Apply();
                return _pixel;
            }
        }

        private static int Snap(float v) => Mathf.FloorToInt(v / 2f) * 2;

        private static Vector2 Dir(float rot) => new Vector2(Mathf.Sin(rot), -Mathf.Cos(rot));

        private static void Dot(List<TerraLayer> list, Vector2 at, Color32 c, Color32 light) =>
            list.Add(new TerraLayer { Tex = Pixel, Src = new RectInt(0, 0, 2, 2), Dx = Snap(at.x), Dy = Snap(at.y),
                Tint = new Color32((byte)(c.r * light.r / 255), (byte)(c.g * light.g / 255), (byte)(c.b * light.b / 255), (byte)(c.a * light.a / 255)) });

        /// <summary>rot 顺时针、0 朝上；有 edge 时先在背光一侧点一道暗边。返回末端。</summary>
        private static Vector2 Strand(List<TerraLayer> list, Vector2 from, float rot, float bend, float len, Color32 c, Color32 light, Color32? edge)
        {
            for (int pass = edge.HasValue ? 0 : 1; pass < 2; pass++)
            {
                Vector2 at = from;
                float r = rot;
                for (float t = 0f; t < len; t += 1.5f)
                {
                    Vector2 side = pass == 0 ? new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * 2f : Vector2.zero;
                    Dot(list, at + side, pass == 0 ? edge.Value : c, light);
                    at += Dir(r) * 1.5f;
                    r -= bend;
                }
                if (pass == 1) return at;
            }
            return from;
        }

        internal static Texture2D HandOnComposite(AccessoryLook acc) => acc.HandOn > 0 && ArmorSets.Has("HandOn", "UsesNewFramingCode", acc.HandOn) ? Tex("Images/Accessories/Acc_HandsOn_", acc.HandOn) : null;
        internal static Texture2D HandOffComposite(AccessoryLook acc) => acc.HandOff > 0 && ArmorSets.Has("HandOff", "UsesNewFramingCode", acc.HandOff) ? Tex("Images/Accessories/Acc_HandsOff_", acc.HandOff) : null;

        internal static void OnhandOld(List<TerraLayer> front, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (acc.HandOn <= 0) return;
            bool composite = f.BodyFrame <= 5 || !ArmorSets.Has("HandOn", "UsesOldFramingTexturesForWalking", acc.HandOn);
            if (!composite) Add(front, Tex("Images/Acc_HandsOn_", acc.HandOn), Vertical(f.BodyFrame), 0, 0, body);
        }
    }
}
