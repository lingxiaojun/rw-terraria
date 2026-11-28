using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    internal sealed class TerraSpec
    {
        internal int Npc, AiStyle, Frames = 1, Alpha;
        internal string Sprite;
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
                Scale = scale,
                NoGravity = ContentDb.Bool(d, "noGravity"),
                NoTileCollide = ContentDb.Bool(d, "noTileCollide"),
            };
            s.Sprite = ContentDb.Str(d, "sprite", "Images/NPC_" + s.Npc);
            int w = ContentDb.Int(d, "width", 16), h = ContentDb.Int(d, "height", 16);
            s.Width = (int)(w * scale);
            s.Height = (int)(h * scale);
            if (scale != 1f && (s.Height == 16 || s.Height == 32)) s.Height++;
            int[] c = ContentDb.Ints(d, "color");
            if (c.Length >= 3)
            {
                s.HasColor = true;
                s.Color = new Color32((byte)c[0], (byte)c[1], (byte)c[2], (byte)(c.Length > 3 ? c[3] : 255));
            }
            return s;
        }

        internal void Check(string monster)
        {
            if (!NpcAi.Implemented(AiStyle)) Log.Warn($"monster {monster}: terra aiStyle {AiStyle} has no NpcAi class, body only falls");
        }
    }
}
