using System.Collections.Generic;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 菜单里的泰拉角色：整身按位合成到画布，头像直接叠部件贴图。
    internal static class PlayerPreview
    {
        private static readonly Dictionary<string, TerraCanvas> Canvases = new Dictionary<string, TerraCanvas>();
        private static readonly List<TerraLayer> Back = new List<TerraLayer>(), Front = new List<TerraLayer>();

        /// <summary>(x, y) 为 40×56 帧左上角；animated 时播走路帧。slot 区分同时显示的几个角色。</summary>
        internal static void Body(FSprite sprite, string slot, TerraAppearance look, ArmorLook armor, AccessoryLook acc, bool animated, float time,
            float x, float y, float scale, bool flip)
        {
            int frame = animated ? (int)(time / 0.07f) % 14 + 6 : 0;
            int blink = (int)(time * 60f) % 240 - 234;
            var f = new TerraFrames { BodyFrame = frame, LegFrame = frame, EyeFrame = blink < 0 ? 0 : blink < 2 ? 1 : blink < 4 ? 2 : 1 };
            TerraBodyLayers.Build(look, f, armor, acc, ArmorFx.None, 0, Back, Front);
            Back.AddRange(Front);
            if (!Canvases.TryGetValue(slot, out TerraCanvas c)) Canvases[slot] = c = new TerraCanvas();
            c.Compose(Back);
            FAtlasElement e = Futile.atlasManager.GetElementWithName(c.ElementName);
            if (sprite.element != e) sprite.element = e;
            float left = x - TerraCanvas.PadX * scale;
            sprite.scaleX = flip ? -scale : scale;
            sprite.scaleY = scale;
            sprite.x = Mathf.Round(flip ? left + TerraCanvas.W * scale : left);
            sprite.y = Ui.H - Mathf.Round(y - TerraCanvas.PadTop * scale);
            sprite.color = Color.white;
            sprite.isVisible = true;
        }

        internal static void Head(UiPool ui, string id, TerraAppearance look, float x, float y)
        {
            void Put(string part, string tex, Color32 c)
            {
                FSprite s = ui.Sprite(id + part);
                FAtlasElement e = Core.Textures.Part(tex, 0, 0, TerraCanvas.FrameW, TerraCanvas.FrameH);
                if (s.element != e) s.element = e;
                s.scaleX = TerraCanvas.FrameW / e.sourceSize.x;
                s.scaleY = TerraCanvas.FrameH / e.sourceSize.y;
                s.x = Mathf.Round(x);
                s.y = Ui.H - Mathf.Round(y);
                s.color = c;
                s.isVisible = true;
            }
            Put("#skin", "Images/Player_0_0", look.Skin);
            Put("#white", "Images/Player_0_1", TerraAppearance.EyeWhites);
            Put("#eyes", "Images/Player_0_2", look.Eyes);
            Put("#hair", look.HairPath(false), look.Hair);
        }
    }
}
