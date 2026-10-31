using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 泰拉风格身体（body.from = "terra"）的外形字段：贴图、碰撞箱、帧数、颜色、外观变体。
    internal sealed class TerraSpec
    {
        internal int Npc, AiStyle, Frames = 1, Alpha;
        internal float AddHeight;
        internal string Sprite;
        internal string[] Variants = new string[0];
        internal float[] VariantWeights = new float[0];
        internal int Width, Height;
        internal float Scale = 1f;
        internal Color32 Color;
        internal bool HasColor, NoGravity, NoTileCollide;

        internal static TerraSpec Parse(Dictionary<string, object> d, float scale)
        {
            var s = new TerraSpec
            {
                Npc = ContentDb.Int(d, "npc", 0),
                AiStyle = ContentDb.Int(d, "aiStyle", -1),
                Frames = Mathf.Max(1, ContentDb.Int(d, "frames", 1)),
                Alpha = ContentDb.Int(d, "alpha", 0),
                AddHeight = ContentDb.Float(d, "addHeight", 0f),
                Scale = scale,
                NoGravity = ContentDb.Bool(d, "noGravity"),
                NoTileCollide = ContentDb.Bool(d, "noTileCollide"),
            };
            s.Sprite = ContentDb.Str(d, "sprite", "Images/NPC_" + s.Npc);
            int w = ContentDb.Int(d, "width", 16), h = ContentDb.Int(d, "height", 16);
            s.Width = (int)(w * scale);
            s.Height = (int)(h * scale);
            if (scale != 1f && (s.Height == 16 || s.Height == 32)) s.Height++;
            var vs = new List<string>();
            var ws = new List<float>();
            foreach (object o in ContentDb.List(d, "variants"))
                if (o is Dictionary<string, object> v)
                {
                    vs.Add(ContentDb.Str(v, "sprite", "Images/NPC_" + ContentDb.Int(v, "npc", s.Npc)));
                    ws.Add(ContentDb.Float(v, "weight", 1f));
                }
            s.Variants = vs.ToArray();
            s.VariantWeights = ws.ToArray();
            int[] c = ContentDb.Ints(d, "color");
            if (c.Length >= 3)
            {
                s.HasColor = true;
                s.Color = new Color32((byte)c[0], (byte)c[1], (byte)c[2], (byte)(c.Length > 3 ? c[3] : 255));
            }
            return s;
        }

        internal string PickSprite(float u)
        {
            float sum = 0f;
            foreach (float w in VariantWeights) sum += w;
            u *= sum;
            for (int i = 0; i < Variants.Length; i++)
                if ((u -= VariantWeights[i]) < 0f) return Variants[i];
            return Variants.Length > 0 ? Variants[Variants.Length - 1] : Sprite;
        }

        internal void Check(string monster)
        {
            if (!NpcAi.Implemented(AiStyle)) Log.Warn($"monster {monster}: terra aiStyle {AiStyle} has no NpcAi class, body only falls");
        }
    }
}
