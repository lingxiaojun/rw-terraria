using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>角色外观；存档与剪贴板都用泰拉建角界面的模板格式。</summary>
    internal sealed class TerraAppearance
    {
        internal Color32 Hair = new Color32(215, 90, 55, 255);
        internal Color32 Skin = new Color32(255, 125, 90, 255);
        internal Color32 Eyes = new Color32(105, 90, 75, 255);
        internal Color32 Shirt = new Color32(175, 165, 140, 255);
        internal Color32 Undershirt = new Color32(160, 180, 215, 255);
        internal Color32 Pants = new Color32(255, 230, 175, 255);
        internal Color32 Shoes = new Color32(160, 105, 60, 255);
        internal static readonly Color32 EyeWhites = new Color32(255, 255, 255, 255);

        /// <summary>hair（贴图编号减一）、skinVariant、voiceVariant（1 男 2 女 3 其他）、voicePitchOffset（-1~1）。</summary>
        internal int HairStyle, SkinVariant, Voice = 1;
        internal float VoicePitch;

        internal const int PartHead = 0, PartEyeWhites = 1, PartEyes = 2, PartTorsoSkin = 3, PartUndershirt = 4, PartHands = 5,
            PartShirt = 6, PartArmSkin = 7, PartArmUndershirt = 8, PartFrontHand = 9, PartLegSkin = 10, PartPants = 11, PartShoes = 12, PartArmShirt = 13,
            PartLongCoat = 14, PartEyelid = 15;

        private static readonly bool[] MaleVariants = { true, true, true, true, false, false, false, false, true, false, true, false };
        private static readonly int[] AltGender = { 4, 5, 6, 7, 0, 1, 2, 3, 9, 8, 11, 10 };
        /// <summary>建角界面的衣服款式，按界面顺序：前五男、后五女。</summary>
        internal static readonly int[] ClothStyles = { 0, 2, 1, 3, 8, 9, 7, 5, 6, 4 };
        internal static readonly int[] Voices = { 1, 2, 3 };
        internal static readonly List<int> CreationHairs = BuildHairs();

        private static List<int> BuildHairs()
        {
            var l = new List<int>();
            for (int i = 0; i < 51; i++) l.Add(i);
            l.AddRange(new[] { 136, 137, 138, 139, 140, 141, 142, 143, 144, 147, 148, 149, 150, 151, 154, 155, 157, 158, 161 });
            for (int i = 51; i < 123; i++) l.Add(i);
            l.AddRange(new[] { 134, 135, 146, 152, 153, 156, 159, 165, 160 });
            for (int i = 166; i < 228; i++) l.Add(i);
            return l;
        }

        internal TerraAppearance Clone() => (TerraAppearance)MemberwiseClone();

        internal bool Male
        {
            get => MaleVariants[SkinVariant];
            set { if (value != Male) SkinVariant = AltGender[SkinVariant]; }
        }

        internal bool LongCoat => SkinVariant == 3 || SkinVariant == 7 || SkinVariant == 8;

        // 各款式只带自己的衣服贴图，其余借同性别初始款，女款的头部再借男款
        internal Texture2D Part(int part)
        {
            if (part == PartLongCoat && !LongCoat) return null;
            int v = SkinVariant;
            bool own = v == 0 || (v == 4 ? part >= PartTorsoSkin && part <= PartArmShirt
                : part == PartUndershirt || part == PartShirt || part == PartArmUndershirt || part == PartPants || part == PartShoes || part == PartArmShirt || part == PartLongCoat);
            if (!own) v = !Male && part >= PartTorsoSkin && part <= PartArmShirt ? 4 : 0;
            if (!PartPaths.TryGetValue((v, part), out string path)) PartPaths[(v, part)] = path = $"Images/Player_{v}_{part}";
            return Textures.Load(path);
        }

        private static readonly Dictionary<(int, int), string> PartPaths = new Dictionary<(int, int), string>();

        internal string HairPath(bool alt) => (alt ? "Images/Player_HairAlt_" : "Images/Player_Hair_") + (HairStyle + 1);
        internal Texture2D HairTexture => Textures.Load(HairPath(false));
        internal Texture2D HairAltTexture => Textures.Load(HairPath(true));

        internal bool BackHair
        {
            get
            {
                int n = HairStyle;
                return n > 50 && (n < 56 || n > 63) && (n < 74 || n > 77) && (n < 88 || n > 89) && n != 94 && n != 100 && n != 104 && n != 112 && n < 116
                    || n == 133 || n == 134 || n == 146 || n == 162 || n == 6;
            }
        }

        internal bool Available => Part(PartHead) != null && Part(PartTorsoSkin) != null && Part(PartLegSkin) != null;

        internal void PlayVoice()
        {
            float pitch = VoicePitch * 0.7f;
            switch (Voice)
            {
                case 1: Audio.TerraSound.PlayUi(Audio.TerraSoundID.PlayerHit, 1, 1f, pitch); break;
                case 2: Audio.TerraSound.PlayUi(Audio.TerraSoundID.FemaleHit, 1, 1f, pitch); break;
                case 3: Audio.TerraSound.PlayUi(Audio.TerraSoundID.DefaultPlayerHurt, pitch); break;
            }
        }

        internal Dictionary<string, object> Template() => new Dictionary<string, object>
        {
            ["version"] = 1,
            ["hairStyle"] = HairStyle,
            ["clothingStyle"] = SkinVariant,
            ["voiceStyle"] = Voice,
            ["voicePitch"] = VoicePitch,
            ["hairColor"] = Hex(Hair),
            ["eyeColor"] = Hex(Eyes),
            ["skinColor"] = Hex(Skin),
            ["shirtColor"] = Hex(Shirt),
            ["underShirtColor"] = Hex(Undershirt),
            ["pantsColor"] = Hex(Pants),
            ["shoeColor"] = Hex(Shoes),
        };

        /// <summary>键不分大小写；scaled 时颜色按界面取色范围换算（粘贴），否则原样（读档）。</summary>
        internal bool Apply(Dictionary<string, object> template, bool scaled)
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in template) d[kv.Key.ToLowerInvariant()] = kv.Value;
            int hair = ContentDb.Int(d, "hairstyle", -1);
            bool hairSet = CreationHairs.Contains(hair);
            if (hairSet) HairStyle = hair;
            int cloth = ContentDb.Int(d, "clothingstyle", -1);
            if (Array.IndexOf(ClothStyles, cloth) >= 0) SkinVariant = cloth;
            int voice = ContentDb.Int(d, "voicestyle", -1);
            if (Array.IndexOf(Voices, voice) >= 0) Voice = voice;
            if (ContentDb.Has(d, "voicepitch")) VoicePitch = Mathf.Clamp(ContentDb.Float(d, "voicepitch", 0f), -1f, 1f);
            void SetColor(string key, ref Color32 c)
            {
                if (TryHex(ContentDb.Str(d, key), out Color32 v)) c = scaled ? ScaledHslToRgb(RgbToScaledHsl(v)) : v;
            }
            SetColor("haircolor", ref Hair);
            SetColor("eyecolor", ref Eyes);
            SetColor("skincolor", ref Skin);
            SetColor("shirtcolor", ref Shirt);
            SetColor("undershirtcolor", ref Undershirt);
            SetColor("pantscolor", ref Pants);
            SetColor("shoecolor", ref Shoes);
            return hairSet;
        }

        internal static string Hex(Color32 c) => $"#{c.r:X2}{c.g:X2}{c.b:X2}";

        internal static bool TryHex(string s, out Color32 c)
        {
            c = default;
            if (s == null) return false;
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length > 6 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
            c = new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
            return true;
        }

        internal static Color32 ScaledHslToRgb(Vector3 hsl) => Projectiles.MagicFx.Hsl(hsl.x, hsl.y, hsl.z * 0.85f + 0.15f);

        internal static Vector3 RgbToScaledHsl(Color32 c)
        {
            float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
            float max = Mathf.Max(r, g, b), min = Mathf.Min(r, g, b), l = (max + min) / 2f, h = 0f, s = 0f;
            if (max != min)
            {
                float d = max - min;
                s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6f : 0f);
                if (max == g) h = (b - r) / d + 2f;
                if (max == b) h = (r - g) / d + 4f;
                h /= 6f;
            }
            return new Vector3(Mathf.Clamp01(h), Mathf.Clamp01(s), Mathf.Clamp01((l - 0.15f) / 0.85f));
        }
    }
}
