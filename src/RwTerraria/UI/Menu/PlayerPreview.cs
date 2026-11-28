using System.Collections.Generic;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal static class PlayerPreview
    {
        private static readonly Dictionary<string, TerraCanvas> Canvases = new Dictionary<string, TerraCanvas>();
        private static readonly List<TerraLayer> Back = new List<TerraLayer>(), Front = new List<TerraLayer>();

        internal static void Body(FSprite sprite, string slot, TerraAppearance look, ArmorLook armor, AccessoryLook acc, bool animated, float time,
            float x, float y, float scale, bool flip)
        {
            int frame = animated ? (int)(time / 0.07f) % 14 + 6 : 0;
            int blink = (int)(time * 60f) % 240 - 234;
            var f = new TerraFrames { BodyFrame = frame, LegFrame = frame, EyeFrame = blink < 0 ? 0 : blink < 2 ? 1 : blink < 4 ? 2 : 1 };
            TerraBodyLayers.Build(look, f, armor, acc, false, Back, Front);
            Back.AddRange(Front);
            if (!Canvases.TryGetValue(slot, out TerraCanvas c)) Canvases[slot] = c = new TerraCanvas();
            c.Compose(Back);
            sprite.element = c.Element;
            float left = x - TerraCanvas.PadX * scale;
            sprite.scaleX = flip ? -scale : scale;
            sprite.scaleY = scale;
            sprite.x = Mathf.Round(flip ? left + TerraCanvas.W * scale : left);
            sprite.y = Ui.H - Mathf.Round(y - TerraCanvas.PadTop * scale);
            sprite.color = Color.white;
            sprite.isVisible = true;
        }

        internal static (ArmorLook armor, AccessoryLook acc) Gear(Saves.CharacterData c, Items.PlayerInventory inv)
        {
            int Slot(int k, System.Func<VanillaDataSys.ItemDef, int> slot) => inv?.LookArmor(k)?.Def is VanillaDataSys.ItemDef d ? Mathf.Max(0, slot(d)) : 0;
            Items.ItemStack head = inv?.LookArmor(0);
            var armor = new ArmorLook
            {
                Head = Slot(0, d => d.HeadSlot), Body = Slot(1, d => d.BodySlot), Legs = Slot(2, d => d.LegSlot),
                Mask = head?.Type == Items.RwItems.VultureMask ? VultureMaskHelmet.Of(head) : null,
            }.Matched(c.Look.Male);
            var accs = new List<VanillaDataSys.ItemDef>();
            if (inv != null) foreach (Items.ItemStack s in System.Linq.Enumerable.Concat(inv.Accessories, inv.VanityAccessories)) accs.Add(s?.Def);
            return (armor, AccessoryLook.Preview(armor, accs));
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
