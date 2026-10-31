using RwTerraria.Core;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 饰品层，按朝右合成（整张画布随朝向镜像）。坐标为帧内泰拉 px：碰撞箱左上角在 (10, 10)，
    /// 身体中心 (20, 31)。泰拉以 origin 为中心的绘制换算成左上角 = 位置 − origin（四舍五入到整像素）。
    /// </summary>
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

        private static Texture2D Tex(string kind, int id) => id > 0 ? Textures.Load("Images/" + kind + id) : null;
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
            Texture2D pack = Tex("BackPack_", acc.ArmorPack);
            if (pack != null) Add(back, pack, acc.ArmorPack == 7 ? new RectInt(0, f.BodyFrame * FH, pack.width, FH) : bodyFrame, acc.ArmorPack == 7 ? FW / 2 - pack.width / 2 : 0, 0, body);
            Add(back, Tex("Acc_Back_", acc.Backpack), bodyFrame, 0, 0, body);
            Add(back, Tex("Acc_Back_", acc.Tail), bodyFrame, female ? 2 : 0, 0, body);
            Wings(back, acc.Wings, f, body);
        }

        internal static void BackAcc(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            Texture2D t = acc.Back == Items.RwItems.VultureFeatherCape ? Textures.Load(Items.RwItems.VultureFeatherCapeSheet) : Tex("Acc_Back_", acc.Back);
            Add(back, t, Vertical(f.BodyFrame), 0, 0, body);
            if (f.CentiPlates > 0)
                Add(back, Textures.Load(Items.RwItems.CentiwingPlatesSheet), new RectInt((f.CentiPlates - 1) * FW, f.BodyFrame * FH, FW, FH), 0, 0, body);
            Balloon(back, acc.Balloon, f, body);
        }

        internal static void BalloonFront(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body) => Balloon(back, acc.BalloonFront, f, body);

        private static void Balloon(List<TerraLayer> list, int id, TerraFrames f, Color32 body)
        {
            Texture2D t = Tex("Acc_Balloon_", id);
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
                : w == Items.RwItems.MirosWings ? Textures.Load(Items.RwItems.MirosWingsSheet) : Tex("Wings_", w);
            if (t == null) return;
            int dy = 0, dx = 0, frames = 4;
            if (w == Items.RwItems.CentiwingWings) frames = 6;
            else if (w == Items.RwItems.MirosWings) frames = 8;
            else if (w == 12) { dx = -1; dy = -1; }
            int h = t.height / frames;
            var r = new RectInt(0, h * f.WingFrame, t.width, h);
            var origin = new Vector2(t.width / 2, t.height / frames / 2);
            AddCentered(back, t, r, Floor(Center + new Vector2(dx - 9, dy + 2)), origin, body);
        }


        internal static void Shoes(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 legs)
        {
            if (acc.Shoe <= 0) return;
            Add(back, Tex("Acc_Shoes_", acc.Shoe), Vertical(f.LegFrame), 0, 0, legs);
        }

        internal static void Offhand(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (acc.HandOff > 0 && !ArmorSets.Has("HandOff", "UsesNewFramingCode", acc.HandOff))
                Add(back, Tex("Acc_HandsOff_", acc.HandOff), Vertical(f.BodyFrame), 0, 0, body);
        }

        internal static void WaistAndNeck(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (acc.Waist > 0)
                Add(back, Tex("Acc_Waist_", acc.Waist), Vertical(ArmorSets.Has("Waist", "UsesTorsoFraming", acc.Waist) ? f.BodyFrame : f.LegFrame), 0, 0, body);
            Add(back, Tex("Acc_Neck_", acc.Neck), Vertical(f.BodyFrame), 0, 0, body);
        }

        internal static bool ReplacesFace(AccessoryLook acc, ArmorLook armor) => acc.FaceHead > 0 && !ArmorSets.Has("Head", "HidesHead", armor.Head);

        internal static void FaceHead(List<TerraLayer> back, AccessoryLook acc, ArmorLook armor, TerraFrames f, Color32 head)
        {
            if (!ReplacesFace(acc, armor)) return;
            Add(back, Tex("Acc_Face_", acc.FaceHead), Vertical(f.BodyFrame), 0, 0, head);
        }

        internal static void FaceUnderHair(List<TerraLayer> back, AccessoryLook acc, ArmorLook armor, TerraFrames f, Color32 head)
        {
            if (acc.Face <= 0 || !ArmorSets.Has("Face", "DrawInFaceUnderHairLayer", acc.Face) || ArmorSets.Has("Head", "HidesHead", armor.Head)) return;
            int dx = acc.Face == 5 && acc.FaceHead >= 10 && acc.FaceHead <= 13 ? 2 : 0;
            Add(back, Tex("Acc_Face_", acc.Face), Vertical(f.BodyFrame), dx, 0, head);
        }

        internal static bool HidesHair(AccessoryLook acc) => ArmorSets.Has("Face", "PreventHairDraw", acc.Face);

        internal static void FaceMaskUnderHead(List<TerraLayer> back, AccessoryLook acc, ArmorLook armor, TerraFrames f, Color32 head)
        {
            if (acc.FaceMask <= 0 || armor.Head <= 0 || !ArmorSets.Has("Head", "DrawFaceMaskUnderHeadLayer", armor.Head)) return;
            Vector2Int off = FaceOffset(acc.FaceMask, armor.Head);
            Add(back, Tex("Acc_Face_", acc.FaceMask), Vertical(f.BodyFrame), off.x, off.y, head);
        }

        internal static void Face(List<TerraLayer> back, AccessoryLook acc, ArmorLook armor, TerraFrames f, Color32 head)
        {
            RectInt frame = Vertical(f.BodyFrame);
            if (acc.Face > 0 && !ArmorSets.Has("Face", "DrawInFaceUnderHairLayer", acc.Face))
            {
                Vector2Int off = FaceOffset(acc.Face, armor.Head);
                Add(back, Tex("Acc_Face_", acc.Face), frame, off.x, off.y, head);
            }
            bool mask = acc.FaceMask > 0 && !(armor.Head > 0 && (ArmorSets.Has("Head", "PreventFaceMaskDraw", armor.Head) || ArmorSets.Has("Head", "DrawFaceMaskUnderHeadLayer", armor.Head)));
            if (mask)
            {
                Vector2Int off = FaceOffset(acc.FaceMask, armor.Head);
                Add(back, Tex("Acc_Face_", acc.FaceMask), frame, off.x, off.y, head);
            }
            if (acc.FaceFlower > 0 && !(armor.Head > 0 && ArmorSets.Has("Head", "PreventFaceFlowerDraw", armor.Head)))
            {
                Vector2Int off = FaceOffset(acc.FaceFlower, armor.Head);
                Add(back, Tex("Acc_Face_", acc.FaceFlower), frame, off.x, off.y, head);
            }
        }

        private static Vector2Int FaceOffset(int face, int head)
        {
            switch (face)
            {
                case 1:
                case 8:
                case 9:
                    return head == 268 ? new Vector2Int(0, 6) : Vector2Int.zero;
                case 22:
                    switch (head)
                    {
                        case 3: case 7: case 8: case 9: case 32: case 83: case 86: case 89: case 160:
                            return new Vector2Int(0, -2);
                        case 37: return new Vector2Int(0, -4);
                    }
                    return Vector2Int.zero;
            }
            return Vector2Int.zero;
        }


        internal static bool FrontInNeckLayer(AccessoryLook acc, TerraFrames f) =>
            acc.Front > 0 && (ArmorSets.Has("Front", "DrawsInNeckLayerRegardlessOfPlayerFrame", acc.Front) || f.BodyFrame == 5 && ArmorSets.Has("Front", "DrawsInNeckLayer", acc.Front));

        private static bool FrontShown(AccessoryLook acc) =>
            acc.Front > 0 && !(ArmorSets.Has("Front", "DontDrawIfWearingAScarfOrCape", acc.Front)
                && (ArmorSets.Has("Neck", "IsAScarf", acc.Neck) || ArmorSets.Has("Back", "IsACape", acc.Back)));

        internal static void FrontPart(List<TerraLayer> list, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (!FrontShown(acc)) return;
            Add(list, Tex("Acc_Front_", acc.Front), new RectInt(0, f.BodyFrame * FH, FW / 2, FH), 0, 0, body);
        }

        internal static void BackPart(List<TerraLayer> list, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (!FrontShown(acc)) return;
            Add(list, Tex("Acc_Front_", acc.Front), new RectInt(FW / 2, f.BodyFrame * FH, FW / 2, FH), FW / 2, 0, body);
        }

        internal static void Shield(List<TerraLayer> back, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            Texture2D t = acc.Shield == Items.RwItems.LizardSkullShield ? Textures.Load(Items.RwItems.LizardSkullShieldSheet) : Tex("Acc_Shield_", acc.Shield);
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
            if (f.ShieldParryTimeLeft <= 0) return;
            float p = f.ShieldParryTimeLeft / 20f;
            var fade = new Color32((byte)(body.r * (1f - p)), (byte)(body.g * (1f - p)), (byte)(body.b * (1f - p)), (byte)(body.a * (1f - p) * (1f - p)));
            back.Add(new TerraLayer { Tex = t, Src = src, Dy = up, Tint = fade, Scale = 1f + 1.5f * p, Pivot = Center });
        }


        internal static Texture2D HandOnComposite(AccessoryLook acc) => acc.HandOn > 0 && ArmorSets.Has("HandOn", "UsesNewFramingCode", acc.HandOn) ? Tex("Accessories/Acc_HandsOn_", acc.HandOn) : null;
        internal static Texture2D HandOffComposite(AccessoryLook acc) => acc.HandOff > 0 && ArmorSets.Has("HandOff", "UsesNewFramingCode", acc.HandOff) ? Tex("Accessories/Acc_HandsOff_", acc.HandOff) : null;

        internal static void OnhandOld(List<TerraLayer> front, AccessoryLook acc, TerraFrames f, Color32 body)
        {
            if (acc.HandOn <= 0) return;
            bool composite = f.BodyFrame <= 5 || !ArmorSets.Has("HandOn", "UsesOldFramingTexturesForWalking", acc.HandOn);
            if (!composite) Add(front, Tex("Acc_HandsOn_", acc.HandOn), Vertical(f.BodyFrame), 0, 0, body);
        }
    }
}
