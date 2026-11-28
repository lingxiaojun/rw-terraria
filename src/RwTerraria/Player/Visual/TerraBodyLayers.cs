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
        internal readonly float[] AntennaRot = { -0.55f, -0.25f };
        internal readonly float[] AntennaBend = { 0.22f, 0.22f };
        internal float AntennaGlow;
        /// <summary>触角根部只转目标角度的 AntennaRootShare，且限在头顶左右约 75° 内，保证先翘出头盔。</summary>
        private const float AntennaReach = 1.3f, AntennaRootShare = 0.6f;
        internal bool WhiskerTwitch, Wet;
        internal int GasFlame;
        internal Vector2 GasExhaust;
        internal bool CapeGlide, EchoEyes;
        private readonly float[] _antennaVel = new float[2], _antennaJitter = new float[2];
        internal bool Sitting;
        internal int SeatTorso;
        private double _legCounter;
        private float _lastWalk = float.NaN;
        private float _blinkTime;

        private void Antennae(TerraPlayerState s, float bodyDeg)
        {
            bool point = s.HunterA != Vector2.zero;
            for (int i = 0; i < 2; i++)
            {
                float target, bend = 0.22f;
                if (point)
                {
                    Vector2 aim = i == 1 && s.HunterB != Vector2.zero ? s.HunterB : s.HunterA;
                    if (MiscCounter % 12 == i * 6) _antennaJitter[i] = Random.Range(-1f, 1f) * (0.015f + 0.05f * s.HunterHeat);
                    float want = Direction * Mathf.DeltaAngle(bodyDeg, Mathf.Atan2(aim.x, aim.y) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    float root = Mathf.Clamp(want * AntennaRootShare, -AntennaReach, AntennaReach);
                    target = root + _antennaJitter[i];
                    // 整根触角逐格累计的弯曲约为每格弯曲的 2.5 倍
                    bend = (root - want) / 2.5f;
                }
                else target = (i == 0 ? -0.5f : -0.25f) + Mathf.Clamp(-s.Vel.x * Direction * 0.04f, -0.3f, 0.3f)
                    + Mathf.Clamp(s.Vel.y * 0.025f, -0.15f, 0.15f) + 0.03f * Mathf.Sin(MiscCounter * 0.04f + i * 2f);
                float pull = point ? 0.06f : 0.05f;
                _antennaVel[i] = _antennaVel[i] * 0.8f + Mathf.DeltaAngle(AntennaRot[i] * Mathf.Rad2Deg, target * Mathf.Rad2Deg) * Mathf.Deg2Rad * pull;
                AntennaRot[i] += _antennaVel[i];
                AntennaRot[i] = Mathf.Clamp(Mathf.DeltaAngle(0f, AntennaRot[i] * Mathf.Rad2Deg) * Mathf.Deg2Rad, -AntennaReach, AntennaReach);
                AntennaBend[i] = Mathf.MoveTowards(AntennaBend[i], bend, 0.015f);
            }
            AntennaGlow = point ? 0.55f + 0.45f * Mathf.Sin(MiscCounter * (0.08f + 0.25f * s.HunterHeat)) : 0.3f;
        }

        internal void Update(TerraPlayerState s, float bodyDeg)
        {
            float walked = float.IsNaN(_lastWalk) ? 0f : Mathf.Max(0f, s.WalkDistance - _lastWalk);
            _lastWalk = s.WalkDistance;
            Direction = s.Direction;
            WingFrame = s.WingFrame;
            MiscCounter = s.MiscCounter;
            ShieldRaised = s.ShieldRaised;
            ShieldParryTimeLeft = s.ShieldParryTimeLeft;
            CentiPlates = s.CentiPlates;
            Antennae(s, bodyDeg);
            WhiskerTwitch = s.WhiskerTwitch > 0;
            GasFlame = s.GasFlame;
            GasExhaust = s.GasExhaust;
            CapeGlide = s.CapeGlide;
            EchoEyes = s.EchoEyes;
            Wet = s.SwimTime > 0;
            Sitting = s.Pose == TerraPose.Sit && !s.Crawling;
            SeatTorso = s.SeatTorso;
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
            if (s.SandStorm) LegFrame = 0;
            if (s.Crawling)
            {
                swimming = false;
                _legCounter += s.Vel.magnitude / TerraScale.Px * 1.3;
                while (_legCounter > 8.0) { _legCounter -= 8.0; LegFrame++; }
                if (LegFrame < 7) LegFrame = 19;
                else if (LegFrame > 19) LegFrame = 7;
                if (s.Vel.magnitude < 0.05f || s.Pose == TerraPose.Sit) LegFrame = 0;
                BodyFrame = LegFrame;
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
        internal VultureMaskHelmet.Look Mask;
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

        internal static string HeadPath(int n, int plates = 15) => n == Items.RwItems.LizardHelmet ? Items.RwItems.LizardHelmetSheet
            : Items.CentiItems.IsArmor(n) ? Items.CentiItems.WornSheet(n, plates)
            : n > 0 && n != Items.RwItems.VultureMask ? IdStrings.Of("Images/Armor_Head_", n) : null;
        internal static Texture2D HeadTex(int n, int plates = 15) => HeadPath(n, plates) is string path ? Textures.Load(path) : null;
        internal static Texture2D BodyTex(int n, int plates = 15) => n == Items.RwItems.LizardMail ? Textures.Load(Items.RwItems.LizardMailSheet)
            : Items.CentiItems.IsArmor(n) ? Textures.Load(Items.CentiItems.WornSheet(n, plates)) : n > 0 ? Textures.Load(IdStrings.Of("Images/Armor/Armor_", n)) : null;
        internal static Texture2D LegsTex(int n, int plates = 15) => n == Items.RwItems.LizardGreaves ? Textures.Load(Items.RwItems.LizardGreavesSheet)
            : Items.CentiItems.IsArmor(n) ? Textures.Load(Items.CentiItems.WornSheet(n, plates)) : n > 0 ? Textures.Load(IdStrings.Of("Images/Armor_Legs_", n)) : null;

        private static readonly HashSet<int> FullHair = new HashSet<int> { 10, 12, 42 };
        private static readonly HashSet<int> HatHair = new HashSet<int> { 13, 15, 26, 29, 59, 60, 190, 289 };
        internal static readonly HashSet<int> ShouldersWhileJumping = new HashSet<int> { 24, 54, 55, 56, 187 };
        internal static readonly HashSet<int> MissingHand = new HashSet<int> { 10, 14, 15, 39, 40, 168, 187, 191, 199, 58, 59, 60, 61, 62, 63 };

        internal bool FullHairShown => Head == 0 || FullHair.Contains(Items.RwItems.ArmorBase(Head));
        internal bool HatHairShown => Head != 0 && HatHair.Contains(Items.RwItems.ArmorBase(Head));
    }

    internal static class TerraBodyLayers
    {
        private const int FW = 40, FH = 56;
        private static readonly Color32 White = new Color32(255, 255, 255, 255);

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

        internal static void Build(TerraAppearance a, TerraFrames f, ArmorLook armor, List<TerraLayer> back, List<TerraLayer> front) =>
            Build(a, f, armor, AccessoryLook.None, false, back, front);

        /// <summary>back：手持物品之下的层；front：前臂与前肩。hideSkin：无敌闪烁较淡的半程不画皮肤层。</summary>
        internal static void Build(TerraAppearance a, TerraFrames f, ArmorLook armor, AccessoryLook acc, bool hideSkin, List<TerraLayer> back, List<TerraLayer> front)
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

            var frontArm = new TerraLayer { Src = Cell(fa.x, fa.y), Dy = ty };
            var backArm = new TerraLayer { Src = Cell(fa.x, fa.y + 2), Dy = ty };
            if (f.FrontArm.Enabled)
                frontArm = new TerraLayer { Src = Cell(7, (int)f.FrontArm.Stretch), Dx = 1, Dy = ty + 1, Rot = f.FrontArm.Rotation * f.Direction, Pivot = new Vector2(16f, 29f + ty) };
            if (f.BackArm.Enabled)
                backArm = new TerraLayer { Src = Cell(8, (int)f.BackArm.Stretch), Dy = ty, Rot = f.BackArm.Rotation * f.Direction, Pivot = new Vector2(26f, 30f + ty) };

            void Add(List<TerraLayer> list, Texture2D tex, RectInt src, int dy, Color32 c, TerraLayer.Kinds kind = TerraLayer.Kinds.Normal)
            {
                if (tex != null) list.Add(new TerraLayer { Tex = tex, Src = src, Dx = 0, Dy = dy, Tint = c, Kind = kind });
            }
            void AddArm(List<TerraLayer> list, Texture2D tex, TerraLayer arm, Color32 c, TerraLayer.Kinds kind = TerraLayer.Kinds.Normal)
            {
                if (tex == null) return;
                arm.Tex = tex;
                arm.Tint = c;
                arm.Kind = kind;
                list.Add(arm);
            }
            void Skin(List<TerraLayer> list, Texture2D tex, RectInt src, int dy, Color32 c) { if (!hideSkin) Add(list, tex, src, dy, c, TerraLayer.Kinds.Skin); }
            void SkinArm(List<TerraLayer> list, Texture2D tex, TerraLayer arm, Color32 c) { if (!hideSkin) AddArm(list, tex, arm, c, TerraLayer.Kinds.Skin); }

            Texture2D bodyTex = ArmorLook.BodyTex(armor.Body, f.CentiPlates), legsArmor = ArmorLook.LegsTex(armor.Legs, f.CentiPlates),
                headArmor = armor.Mask != null ? armor.Mask.Sheet : ArmorLook.HeadTex(armor.Head, f.CentiPlates);
            bool shoulders = bodyTex != null && (f.BodyFrame != 5 || ArmorLook.ShouldersWhileJumping.Contains(Items.RwItems.ArmorBase(armor.Body)))
                && !ArmorSets.Has("Front", "HidesCompositeShoulders", acc.Front);

            AccessoryLayers.Behind(back, acc, f, White, !a.Male);
            int torsoFrom = back.Count, n;
            RectInt hairFrame = Vertical(Mathf.Max(0, body - 6));
            if (a.BackHair)
            {
                Texture2D backHair = headArmor == null || armor.FullHairShown ? a.HairTexture : armor.HatHairShown ? a.HairAltTexture : null;
                Skin(back, backHair, hairFrame, 0, a.Hair);
                hairFrame.height = 26;
            }
            AccessoryLayers.BackAcc(back, acc, f, White);

            Skin(back, a.Part(TerraAppearance.PartTorsoSkin), torso, ty, a.Skin);
            n = back.Count;
            Skin(back, a.Part(TerraAppearance.PartLegSkin), legs, 0, a.Skin);
            SitLegs(back, n, f, armor, armor.Legs, true);
            SkinArm(back, a.Part(TerraAppearance.PartArmSkin), backArm, a.Skin);
            SkinArm(back, a.Part(TerraAppearance.PartHands), backArm, a.Skin);
            if (bodyTex == null)
            {
                AddArm(back, a.Part(TerraAppearance.PartArmUndershirt), backArm, a.Undershirt);
                AccessoryLayers.BalloonFront(back, acc, f, White);
                AddArm(back, a.Part(TerraAppearance.PartArmShirt), backArm, a.Shirt);
            }
            else
            {
                if (shoulders) Add(back, bodyTex, backShoulder, ty, White);
                AccessoryLayers.BalloonFront(back, acc, f, White);
                AddArm(back, bodyTex, backArm, White);
            }
            AddArm(back, AccessoryLayers.HandOffComposite(acc), backArm, White);
            bool shoesFirst = armor.WearsRobe;
            n = back.Count;
            if (shoesFirst) AccessoryLayers.Shoes(back, acc, f, White);
            SitLegs(back, n, f, armor, armor.Legs, false);
            n = back.Count;
            if (legsArmor != null) Add(back, legsArmor, legs, 0, White);
            else
            {
                Add(back, a.Part(TerraAppearance.PartPants), legs, 0, a.Pants);
                Add(back, a.Part(TerraAppearance.PartShoes), legs, 0, a.Shoes);
            }
            SitLegs(back, n, f, armor, armor.Legs, legsArmor == null);
            n = back.Count;
            if (!shoesFirst) AccessoryLayers.Shoes(back, acc, f, White);
            SitLegs(back, n, f, armor, armor.Legs, false);
            // 长摆在泰拉里画在上身偏移之后，坐姿下移量叠了两次
            n = back.Count;
            if (bodyTex == null && a.LongCoat) Add(back, a.Part(TerraAppearance.PartLongCoat), legs, 0, a.Shirt);
            SitLegs(back, n, f, armor, armor.Legs, true, f.SeatTorso);
            int ext = armor.BodyExtension();
            n = back.Count;
            Add(back, ArmorLook.LegsTex(ext), legs, 0, White);
            if (ext != 195) SitLegs(back, n, f, armor, ext, false, f.SeatTorso);
            if (bodyTex != null) Add(back, bodyTex, torso, ty, White);
            else
            {
                Add(back, a.Part(TerraAppearance.PartUndershirt), backShoulder, ty, a.Undershirt);
                Add(back, a.Part(TerraAppearance.PartShirt), backShoulder, ty, a.Shirt);
                Add(back, a.Part(TerraAppearance.PartUndershirt), torso, ty, a.Undershirt);
                Add(back, a.Part(TerraAppearance.PartShirt), torso, ty, a.Shirt);
            }
            AccessoryLayers.Offhand(back, acc, f, White);
            AccessoryLayers.Waist(back, acc, f, White);
            Skin(back, a.Part(TerraAppearance.PartHead), head, 0, a.Skin);
            Skin(back, a.Part(TerraAppearance.PartEyeWhites), head, 0, TerraAppearance.EyeWhites);
            Skin(back, a.Part(TerraAppearance.PartEyes), head, 0, f.EchoEyes ? White : a.Eyes);
            if (f.EchoEyes && !hideSkin)
            {
                Add(back, a.Part(TerraAppearance.PartEyeWhites), head, 0, White, TerraLayer.Kinds.Glow);
                Add(back, a.Part(TerraAppearance.PartEyes), head, 0, White, TerraLayer.Kinds.Glow);
            }
            else Skin(back, a.Part(TerraAppearance.PartEyelid), Vertical(f.EyeFrame), ty, a.Skin);
            if (headArmor == null) Skin(back, a.HairTexture, hairFrame, 0, a.Hair);
            else
            {
                if (armor.HatHairShown) Skin(back, a.HairAltTexture, hairFrame, 0, a.Hair);
                if (armor.Mask == null) Add(back, headArmor, head, 0, White);
                else
                {
                    Add(back, headArmor, head, 0, armor.Mask.Tint(White));
                    Add(back, armor.Mask.MarkSheet, head, 0, armor.Mask.MarkTint(White));
                }
                if (armor.FullHairShown) Skin(back, a.HairTexture, hairFrame, 0, a.Hair);
            }
            AccessoryLayers.LizardParts(back, acc, f, White);
            bool frontInNeck = AccessoryLayers.FrontInNeckLayer(acc, f);
            if (frontInNeck) AccessoryLayers.FrontPart(back, acc, f, White);
            AccessoryLayers.BackPart(back, acc, f, White);
            AccessoryLayers.Shield(back, acc, f, White);
            for (int pass = 0; pass < 2; pass++)
            {
                if ((pass == 1) == shoulderOverArm)
                {
                    if (bodyTex != null)
                    {
                        if (shoulders) Add(front, bodyTex, frontShoulder, ty, White);
                        continue;
                    }
                    Skin(front, a.Part(TerraAppearance.PartArmSkin), frontShoulder, ty, a.Skin);
                    Add(front, a.Part(TerraAppearance.PartArmUndershirt), frontShoulder, ty, a.Undershirt);
                    Add(front, a.Part(TerraAppearance.PartArmShirt), frontShoulder, ty, a.Shirt);
                    Add(front, a.Part(TerraAppearance.PartShirt), frontShoulder, ty, a.Shirt);
                }
                else
                {
                    SkinArm(front, a.Part(TerraAppearance.PartArmSkin), frontArm, a.Skin);
                    if (bodyTex != null)
                    {
                        if (ArmorLook.MissingHand.Contains(Items.RwItems.ArmorBase(armor.Body))) SkinArm(front, a.Part(TerraAppearance.PartFrontHand), frontArm, a.Skin);
                        AddArm(front, bodyTex, frontArm, White);
                        continue;
                    }
                    AddArm(front, a.Part(TerraAppearance.PartArmUndershirt), frontArm, a.Undershirt);
                    AddArm(front, a.Part(TerraAppearance.PartArmShirt), frontArm, a.Shirt);
                    AddArm(front, a.Part(TerraAppearance.PartShirt), frontArm, a.Shirt);
                }
            }
            AddArm(front, AccessoryLayers.HandOnComposite(acc), frontArm, White);
            AccessoryLayers.OnhandOld(front, acc, f, White);
            if (!frontInNeck) AccessoryLayers.FrontPart(front, acc, f, White);
            if (f.Sitting)
            {
                Lower(back, torsoFrom, f.SeatTorso);
                Lower(front, 0, f.SeatTorso);
            }
        }

        private static void Lower(List<TerraLayer> list, int from, int dy)
        {
            for (int i = from; i < list.Count; i++)
            {
                TerraLayer l = list[i];
                l.Dy += dy;
                l.Pivot.y += dy;
                list[i] = l;
            }
        }

        private static void SitLegs(List<TerraLayer> list, int from, TerraFrames f, ArmorLook armor, int legIndex, bool skin, int extraY = 0)
        {
            if (!f.Sitting || from >= list.Count) return;
            int dx0 = 2, cut = 42, slices = 2, step = 2, dy0 = 0, dx7 = 0, dx8 = 0, dy9 = 0, dy = extraY, frameY = -1;
            bool whole = false;
            if (legIndex == 169 || !skin)
            {
                switch (legIndex)
                {
                    case 217: dx0 = 0; step = 0; slices = 1; cut = 0; whole = true; break;
                    case 149: case 171: case 172: dx0 = -6; dy0 = 2; slices = 4; cut = 6; dy += 6 - f.SeatTorso; break;
                    case 169:
                        if (skin) { dx0 = -6; dy0 = 2; slices = 4; cut = 6; dy += 6; }
                        else { dx0 = 0; step = 0; slices = 1; cut = 0; dy -= f.SeatTorso; }
                        break;
                    case 238: case 239: dy0 = -2; dy -= f.SeatTorso; break;
                    case 214: case 215: case 216: dx0 = -6; dy0 = 2; slices = 4; cut = 6; dy += 6; break;
                    case 106: case 143: case 226: dx0 = 0; step = 0; cut = 6; dy += 4; frameY = 5; break;
                    case 222: dx0 -= 2; break;
                    case 223: dx0 -= 2; dy -= f.SeatTorso; break;
                    case 132: dx0 = -2; dx7 = 2; break;
                    case 193: case 194:
                        if (armor.Body == 218) { dx0 = -2; dx7 = 2; dy += 2; }
                        break;
                    case 177: case 178: case 181: case 182: case 206: dx0 = 0; step = 0; slices = 1; cut = 0; dx8 = 4; dy9 = 6; break;
                }
            }
            var src = list.GetRange(from, list.Count - from);
            list.RemoveRange(from, src.Count);
            foreach (TerraLayer l in src)
            {
                RectInt frame = l.Src;
                if (frameY >= 0) frame.y = frameY * FH;
                for (int k = slices; k >= 0; k--)
                {
                    TerraLayer s = l;
                    RectInt r = frame;
                    if (!whole)
                    {
                        r.y += k * 2 + cut;
                        r.height = k == slices ? r.height - cut - k * 2 : 2;
                    }
                    s.Src = r;
                    s.Dx = l.Dx + dx0 + step * k + (k != 0 ? dx7 : 0) + dx8;
                    s.Dy = l.Dy + dy + cut + dy0 + dy9;
                    list.Add(s);
                }
            }
        }
    }
}
