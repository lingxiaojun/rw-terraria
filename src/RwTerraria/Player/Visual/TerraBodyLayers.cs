using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>帧选择，按泰拉 60 帧计时。身体优先级：使用物品 > 绳索 > 划水 > 滑墙/空中 > 行走 > 站立。</summary>
    internal sealed class TerraFrames
    {
        internal int BodyFrame, LegFrame, EyeFrame;
        internal CompositeArm FrontArm, BackArm;
        internal int Direction = 1;
        internal int WingFrame, MiscCounter;
        internal bool ShieldRaised;
        internal int ShieldParryTimeLeft;
        internal int CentiPlates;
        private double _legCounter;
        private float _lastWalk = float.NaN;
        private float _blinkTime;

        internal void Update(TerraPlayerState s)
        {
            float walked = float.IsNaN(_lastWalk) ? 0f : Mathf.Max(0f, s.WalkDistance - _lastWalk);
            _lastWalk = s.WalkDistance;
            Direction = s.Direction;
            WingFrame = s.WingFrame;
            MiscCounter = s.MiscCounter;
            ShieldRaised = s.ShieldRaised;
            ShieldParryTimeLeft = s.ShieldParryTimeLeft;
            CentiPlates = s.CentiPlates;
            bool swimming = s.SwimTime > 0 && s.Pose != TerraPose.Climb;
            int swimLeg = LegFrame;
            double swimCounter = _legCounter;
            switch (s.Pose)
            {
                case TerraPose.Jump:
                case TerraPose.Fall:
                    _legCounter = 0;
                    LegFrame = 5;
                    BodyFrame = 5;
                    break;
                case TerraPose.WallSlide:
                    _legCounter = 0;
                    LegFrame = 5;
                    BodyFrame = 3;
                    break;
                case TerraPose.Climb:
                    _legCounter = 0;
                    LegFrame = s.Vel.y != 0f ? 5 : 0;
                    BodyFrame = s.RopeSide ? 1 : 2;
                    break;
                case TerraPose.Walk:
                    _legCounter += walked / TerraScale.Px * 1.3;
                    while (_legCounter > 8.0) { _legCounter -= 8.0; LegFrame++; }
                    if (LegFrame < 7) LegFrame = 19;
                    else if (LegFrame > 19) LegFrame = 7;
                    BodyFrame = LegFrame;
                    break;
                default:
                    _legCounter = 0;
                    LegFrame = 0;
                    BodyFrame = 0;
                    break;
            }
            MountDef mount = s.MountType >= 0 ? MountDef.Get(s.MountType) : null;
            if (s.Crawling)
            {
                swimming = false;
                _legCounter += s.Vel.magnitude / TerraScale.Px * 1.3;
                while (_legCounter > 8.0) { _legCounter -= 8.0; LegFrame++; }
                if (LegFrame < 7) LegFrame = 19;
                else if (LegFrame > 19) LegFrame = 7;
                if (s.Vel.magnitude < 0.05f) LegFrame = 0;
                BodyFrame = LegFrame;
            }
            else if (mount != null)
            {
                swimming = false;
                _legCounter = 0;
                if (mount.OverridesLegFrames) LegFrame = 6;
                if (mount.OverridesBodyFrames) BodyFrame = mount.BodyFrame;
            }
            if (swimming)
            {
                LegFrame = swimLeg;
                _legCounter = swimCounter + 2.0 * TerraScale.FramesPerTick;
                while (_legCounter > 8.0) { _legCounter -= 8.0; LegFrame++; }
                if (LegFrame < 7) LegFrame = 19;
                else if (LegFrame > 19) LegFrame = 7;
                BodyFrame = s.SwimTime > 20 ? 0 : s.SwimTime > 10 ? 5 : 0;
            }
            if (ShieldRaised) BodyFrame = 10;
            int useBody = s.UseItemType != 0 && s.ItemAnimation > 0 ? UseBodyFrame(s) : -1;
            if (useBody >= 0) BodyFrame = useBody;
            s.BodyFrame = BodyFrame;
            FrontArm = useBody >= 0 ? s.FrontArm : default;
            BackArm = useBody >= 0 ? s.BackArm : default;
            _blinkTime += TerraScale.FramesPerTick;
            int t = (int)_blinkTime % 240 - 234;
            EyeFrame = t < 0 ? 0 : t < 2 ? 1 : t < 4 ? 2 : 1;
        }

        private static int UseBodyFrame(TerraPlayerState s)
        {
            float frac = (float)s.ItemAnimation / s.ItemAnimationMax;
            switch (s.UseStyle)
            {
                case 1:
                case 13:
                    return frac < 0.333f ? 3 : frac < 0.666f ? 2 : 1;
                case 2:
                case 3:
                    return 3;
                case 4:
                    return 2;
                case 5:
                {
                    float r = s.ItemRotation * s.Direction;
                    return r < -0.75f ? 2 : r > 0.6f ? 4 : 3;
                }
                default:
                    return -1;
            }
        }
    }

    internal struct ArmorLook
    {
        internal int Head, Body, Legs;
        internal VultureMask Mask;
        /// <summary>由 Matched 定：女性角色（胸甲自带披风分男女）；穿着长袍类胸甲（腿部换成袍摆，鞋子画在腿下）。</summary>
        internal bool Female, WearsRobe;

        internal ArmorLook Matched(bool male)
        {
            ArmorLook a = this;
            a.Female = !male;
            int legs = RobeLegs(Body);
            if (legs != -1) { a.Legs = legs; a.WearsRobe = true; }
            legs = GenderLegs(a.Legs, male);
            if (legs != -1) a.Legs = legs;
            return a;
        }

        private static int RobeLegs(int body)
        {
            switch (body)
            {
                case 15: return 88;
                case 58: return 91;
                case 59: return 92;
                case 60: return 93;
                case 61: return 94;
                case 62: return 95;
                case 63: return 96;
                case 191: return 131;
                case 256: return 244;
                default: return -1;
            }
        }

        private static int GenderLegs(int legs, bool male)
        {
            switch (legs)
            {
                case 232: return male ? -1 : 233;
                default: return -1;
            }
        }

        internal int BodyExtension()
        {
            switch (Body)
            {
                case 168: return 164;
                case 187: return 173;
                default: return 0;
            }
        }

        internal static Texture2D HeadTex(int n) => n > 0 && n != Items.RwItems.VultureMask ? Textures.Load("Images/Armor_Head_" + n) : null;
        internal static Texture2D BodyTex(int n) => n > 0 ? Textures.Load("Images/Armor/Armor_" + n) : null;
        internal static Texture2D LegsTex(int n) => n > 0 ? Textures.Load("Images/Armor_Legs_" + n) : null;

        private static readonly HashSet<int> FullHair = new HashSet<int> { 10, 12, 42 };
        private static readonly HashSet<int> HatHair = new HashSet<int> { 13, 15, 26, 29, 59, 60, 190, 289 };
        internal static readonly HashSet<int> ShouldersWhileJumping = new HashSet<int> { 24, 54, 55, 56, 187 };
        internal static readonly HashSet<int> MissingHand = new HashSet<int> { 10, 14, 15, 39, 40, 168, 187, 191, 199, 58, 59, 60, 61, 62, 63 };

        internal bool FullHairShown => Head == 0 || FullHair.Contains(Head);
        internal bool HatHairShown => Head != 0 && HatHair.Contains(Head);
    }

    internal static class TerraBodyLayers
    {
        private const int FW = 40, FH = 56;

        internal static readonly int[] HeadgearY = { 2, 2, 2, 2, 2, 2, 2, 0, 0, 0, 2, 2, 2, 2, 0, 0, 0, 2, 2, 2 };

        private static RectInt Cell(int x, int y) => new RectInt(x * FW, y * FH, FW, FH);
        private static RectInt Vertical(int frame) => new RectInt(0, frame * FH, FW, FH);

        private static Vector2Int FrontArmCell(int body, out bool shoulderOverArm)
        {
            shoulderOverArm = true;
            switch (body)
            {
                case 0: return new Vector2Int(2, 0);
                case 1: shoulderOverArm = false; return new Vector2Int(3, 0);
                case 2: shoulderOverArm = false; return new Vector2Int(4, 0);
                case 3: return new Vector2Int(5, 0);
                case 4: return new Vector2Int(6, 0);
                case 5: shoulderOverArm = false; return new Vector2Int(2, 1);
                case 6: return new Vector2Int(3, 1);
                case 7: case 8: case 9: case 10: return new Vector2Int(4, 1);
                case 14: case 17: return new Vector2Int(5, 1);
                case 15: case 16: return new Vector2Int(6, 1);
                default: return new Vector2Int(3, 1);
            }
        }

        internal static void Build(TerraAppearance a, TerraFrames f, ArmorLook armor, int immuneAlpha, List<TerraLayer> back, List<TerraLayer> front) =>
            Build(a, f, armor, AccessoryLook.None, ArmorFx.None, immuneAlpha, back, front);

        /// <summary>back：手持物品之下的层；front：前臂与前肩。饰品层按泰拉层序插在身体各层之间；发光层紧跟所属部件。</summary>
        internal static void Build(TerraAppearance a, TerraFrames f, ArmorLook armor, AccessoryLook acc, ArmorFx fx, int immuneAlpha, List<TerraLayer> back, List<TerraLayer> front)
        {
            back.Clear();
            front.Clear();
            int body = f.BodyFrame;
            int ty = HeadgearY[body] - 2;
            Vector2Int fa = FrontArmCell(body, out bool shoulderOverArm);
            int row = a.Male ? 0 : 2;
            RectInt torso = body == 5 ? Cell(1, row) : Cell(0, row);
            RectInt backShoulder = Cell(1, row + 1), frontShoulder = Cell(0, row + 1);
            RectInt legs = Vertical(f.LegFrame), head = Vertical(body);
            float fade = (255 - immuneAlpha) / 255f;
            byte clothA = (byte)Mathf.RoundToInt(255 * fade), skinA = immuneAlpha > 125 ? (byte)0 : clothA;

            var frontArm = new TerraLayer { Src = Cell(fa.x, fa.y), Dy = ty };
            var backArm = new TerraLayer { Src = Cell(fa.x, fa.y + 2), Dy = ty };
            if (f.FrontArm.Enabled)
                frontArm = new TerraLayer { Src = Cell(7, (int)f.FrontArm.Stretch), Dx = 1, Dy = ty + 1, Rot = f.FrontArm.Rotation * f.Direction, Pivot = new Vector2(16f, 29f + ty) };
            if (f.BackArm.Enabled)
                backArm = new TerraLayer { Src = Cell(8, (int)f.BackArm.Stretch), Dy = ty, Rot = f.BackArm.Rotation * f.Direction, Pivot = new Vector2(26f, 30f + ty) };

            void Add(List<TerraLayer> list, Texture2D tex, RectInt src, int dy, Color32 c, byte alpha, TerraLayer.Kinds kind = TerraLayer.Kinds.Normal)
            {
                if (tex != null) list.Add(new TerraLayer { Tex = tex, Src = src, Dx = 0, Dy = dy, Tint = WithAlpha(c, alpha), Kind = kind });
            }
            void AddArm(List<TerraLayer> list, Texture2D tex, TerraLayer arm, Color32 c, byte alpha, TerraLayer.Kinds kind = TerraLayer.Kinds.Normal)
            {
                if (tex == null) return;
                arm.Tex = tex;
                arm.Tint = WithAlpha(c, alpha);
                arm.Kind = kind;
                list.Add(arm);
            }
            void Skin(List<TerraLayer> list, Texture2D tex, RectInt src, int dy, Color32 c) => Add(list, tex, src, dy, c, skinA, TerraLayer.Kinds.Skin);
            void SkinArm(List<TerraLayer> list, Texture2D tex, TerraLayer arm, Color32 c) => AddArm(list, tex, arm, c, skinA, TerraLayer.Kinds.Skin);
            void Glow(List<TerraLayer> list, Texture2D tex, RectInt src, int dy, Color32 c)
            {
                if (tex != null && (c.r | c.g | c.b | c.a) != 0) list.Add(new TerraLayer { Tex = tex, Src = src, Dy = dy, Tint = c, Kind = TerraLayer.Kinds.Glow });
            }

            Texture2D bodyTex = ArmorLook.BodyTex(armor.Body), legsArmor = ArmorLook.LegsTex(armor.Legs), headArmor = ArmorLook.HeadTex(armor.Head);
            bool shoulders = bodyTex != null && (f.BodyFrame != 5 || ArmorLook.ShouldersWhileJumping.Contains(armor.Body))
                && !ArmorSets.Has("Front", "HidesCompositeShoulders", acc.Front);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 accTint = WithAlpha(white, clothA);

            AccessoryLayers.Behind(back, acc, f, accTint, !a.Male);
            bool hideHair = AccessoryLayers.HidesHair(acc) || acc.FaceHead > 0;
            RectInt hairFrame = Vertical(Mathf.Max(0, body - 6));
            if (!hideHair && a.BackHair)
            {
                Texture2D backHair = headArmor == null || armor.FullHairShown ? a.HairTexture : armor.HatHairShown ? a.HairAltTexture : null;
                Skin(back, backHair, hairFrame, 0, a.Hair);
                hairFrame.height = 26;
            }
            AccessoryLayers.BackAcc(back, acc, f, accTint);

            Skin(back, a.Part(TerraAppearance.PartTorsoSkin), torso, ty, a.Skin);
            Skin(back, a.Part(TerraAppearance.PartLegSkin), legs, 0, a.Skin);
            SkinArm(back, a.Part(TerraAppearance.PartArmSkin), backArm, a.Skin);
            SkinArm(back, a.Part(TerraAppearance.PartHands), backArm, a.Skin);
            if (bodyTex == null)
            {
                AddArm(back, a.Part(TerraAppearance.PartArmUndershirt), backArm, a.Undershirt, clothA);
                AccessoryLayers.BalloonFront(back, acc, f, accTint);
                AddArm(back, a.Part(TerraAppearance.PartArmShirt), backArm, a.Shirt, clothA);
            }
            else
            {
                if (shoulders) Add(back, bodyTex, backShoulder, ty, fx.BodyColor, clothA);
                AccessoryLayers.BalloonFront(back, acc, f, accTint);
                AddArm(back, bodyTex, backArm, fx.BodyColor, clothA);
            }
            AddArm(back, AccessoryLayers.HandOffComposite(acc), backArm, white, clothA);
            bool shoesFirst = armor.WearsRobe;
            if (shoesFirst) AccessoryLayers.Shoes(back, acc, f, accTint);
            if (legsArmor != null) Add(back, legsArmor, legs, 0, fx.LegsColor, clothA);
            else
            {
                Add(back, a.Part(TerraAppearance.PartPants), legs, 0, a.Pants, clothA);
                Add(back, a.Part(TerraAppearance.PartShoes), legs, 0, a.Shoes, clothA);
            }
            if (!shoesFirst) AccessoryLayers.Shoes(back, acc, f, accTint);
            if (bodyTex == null && a.LongCoat) Add(back, a.Part(TerraAppearance.PartLongCoat), legs, 0, a.Shirt, clothA);
            Add(back, ArmorLook.LegsTex(armor.BodyExtension()), legs, 0, fx.BodyColor, clothA);
            if (bodyTex != null) Add(back, bodyTex, torso, ty, fx.BodyColor, clothA);
            else
            {
                Add(back, a.Part(TerraAppearance.PartUndershirt), backShoulder, ty, a.Undershirt, clothA);
                Add(back, a.Part(TerraAppearance.PartShirt), backShoulder, ty, a.Shirt, clothA);
                Add(back, a.Part(TerraAppearance.PartUndershirt), torso, ty, a.Undershirt, clothA);
                Add(back, a.Part(TerraAppearance.PartShirt), torso, ty, a.Shirt, clothA);
            }
            AccessoryLayers.Offhand(back, acc, f, accTint);
            AccessoryLayers.WaistAndNeck(back, acc, f, accTint);
            if (AccessoryLayers.ReplacesFace(acc, armor)) AccessoryLayers.FaceHead(back, acc, armor, f, accTint);
            else
            {
                Skin(back, a.Part(TerraAppearance.PartHead), head, 0, a.Skin);
                Skin(back, a.Part(TerraAppearance.PartEyeWhites), head, 0, TerraAppearance.EyeWhites);
                Skin(back, a.Part(TerraAppearance.PartEyes), head, 0, a.Eyes);
                Skin(back, a.Part(TerraAppearance.PartEyelid), Vertical(f.EyeFrame), ty, a.Skin);
            }
            AccessoryLayers.FaceUnderHair(back, acc, armor, f, accTint);
            AccessoryLayers.FaceMaskUnderHead(back, acc, armor, f, accTint);
            if (headArmor == null)
            {
                if (!hideHair) Skin(back, a.HairTexture, hairFrame, 0, a.Hair);
            }
            else
            {
                if (!hideHair && armor.HatHairShown) Skin(back, a.HairAltTexture, hairFrame, 0, a.Hair);
                Add(back, headArmor, head, 0, fx.HeadColor, clothA);
                Glow(back, fx.HeadGlow, head, 0, fx.HeadGlowColor);
                if (!hideHair && armor.FullHairShown) Skin(back, a.HairTexture, hairFrame, 0, a.Hair);
            }
            VultureMaskHelmet.Add(back, armor.Mask, f, fx.HeadColor);
            Glow(back, fx.NeckGlow, Vertical(body), 0, fx.NeckGlowColor);
            AccessoryLayers.Face(back, acc, armor, f, accTint);
            bool frontInNeck = AccessoryLayers.FrontInNeckLayer(acc, f);
            if (frontInNeck) AccessoryLayers.FrontPart(back, acc, f, accTint);
            AccessoryLayers.BackPart(back, acc, f, accTint);
            AccessoryLayers.Shield(back, acc, f, accTint);
            for (int pass = 0; pass < 2; pass++)
            {
                if ((pass == 1) == shoulderOverArm)
                {
                    if (bodyTex != null)
                    {
                        if (shoulders) Add(front, bodyTex, frontShoulder, ty, fx.BodyColor, clothA);
                        continue;
                    }
                    Skin(front, a.Part(TerraAppearance.PartArmSkin), frontShoulder, ty, a.Skin);
                    Add(front, a.Part(TerraAppearance.PartArmUndershirt), frontShoulder, ty, a.Undershirt, clothA);
                    Add(front, a.Part(TerraAppearance.PartArmShirt), frontShoulder, ty, a.Shirt, clothA);
                    Add(front, a.Part(TerraAppearance.PartShirt), frontShoulder, ty, a.Shirt, clothA);
                }
                else
                {
                    SkinArm(front, a.Part(TerraAppearance.PartArmSkin), frontArm, a.Skin);
                    if (bodyTex != null)
                    {
                        if (ArmorLook.MissingHand.Contains(armor.Body)) SkinArm(front, a.Part(TerraAppearance.PartFrontHand), frontArm, a.Skin);
                        AddArm(front, bodyTex, frontArm, fx.BodyColor, clothA);
                        continue;
                    }
                    AddArm(front, a.Part(TerraAppearance.PartArmUndershirt), frontArm, a.Undershirt, clothA);
                    AddArm(front, a.Part(TerraAppearance.PartArmShirt), frontArm, a.Shirt, clothA);
                    AddArm(front, a.Part(TerraAppearance.PartShirt), frontArm, a.Shirt, clothA);
                }
            }
            AddArm(front, AccessoryLayers.HandOnComposite(acc), frontArm, white, clothA);
            AccessoryLayers.OnhandOld(front, acc, f, accTint);
            if (!frontInNeck) AccessoryLayers.FrontPart(front, acc, f, accTint);
        }

        private static Color32 WithAlpha(Color32 c, byte a) => new Color32((byte)(c.r * a / 255), (byte)(c.g * a / 255), (byte)(c.b * a / 255), (byte)(c.a * a / 255));
    }
}
