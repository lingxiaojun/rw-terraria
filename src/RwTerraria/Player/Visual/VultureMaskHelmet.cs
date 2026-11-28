using System.Collections.Generic;
using System.Globalization;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 戴着的面具：按物品记下的颜色种子在角色画布上画手绘的侧面头盔帧；盔甲栏的原版实体只管效果，贴图藏起。
    internal static class VultureMaskHelmet
    {
        private const string Normal = "items/sprites/vulture_mask_worn.png", King = "items/sprites/vulture_mask_king_worn.png",
            KingMark = "items/sprites/vulture_mask_king_mark_worn.png", Chief = "items/sprites/vulture_mask_chief_worn.png";

        internal sealed class Look
        {
            internal Texture2D Sheet, MarkSheet;
            internal Color Shell = Color.white, Mark = Color.white;
            internal bool Chief;

            internal Color32 Tint(Color32 light) => Chief ? light : (Color)light * Shell;

            internal Color32 MarkTint(Color32 light) => (Color)light * Mark;
        }

        private static readonly Dictionary<string, Look> Cache = new Dictionary<string, Look>();

        internal static void Enable()
        {
            On.MoreSlugcats.VultureMaskGraphics.DrawSprites += (orig, graphics, sprites, camera, time, position) =>
            {
                orig(graphics, sprites, camera, time, position);
                var mask = graphics.attachedTo as VultureMask;
                Player wearer = mask != null && mask.grabbedBy.Count > 0 ? mask.grabbedBy[0].grabber as Player : null;
                if (wearer != null && HeldRwObject.WornMask(wearer) == mask)
                    foreach (FSprite sprite in sprites.sprites) sprite.isVisible = false;
            };
        }

        /// <summary>物品数据是 "图标|原版存档串"；串里依次是编号、类型、位置、颜色种子、王、酋长。</summary>
        internal static Look Of(Items.ItemStack s)
        {
            string data = s?.Data ?? "";
            if (Cache.TryGetValue(data, out Look l)) return l;
            int bar = data.IndexOf('|');
            string[] f = bar >= 0 ? data.Substring(bar + 1).Split(new[] { "<oA>" }, System.StringSplitOptions.None) : new string[0];
            int.TryParse(f.Length > 3 ? f[3] : "", NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed);
            bool king = f.Length > 4 && f[4] == "1", chief = f.Length > 5 && f[5] == "1";
            l = new Look { Chief = chief, Sheet = Textures.Load(chief ? Chief : king ? King : Normal), MarkSheet = king ? Textures.Load(KingMark) : null };
            if (!chief && f.Length > 3) Colors(seed, king, out l.Shell, out l.Mark);
            return Cache[data] = l;
        }

        // 须与雨世界秃鹫面具实物的配色一致（取不受光照时的着色）
        internal static void Colors(int colorSeed, bool king, out Color shell, out Color mark)
        {
            Random.State state = Random.state;
            Random.InitState(colorSeed);
            HSLColor a, b;
            if (king)
            {
                b = new HSLColor(Mathf.Lerp(0.93f, 1.07f, Random.value), Mathf.Lerp(0.8f, 1f, 1f - Random.value * Random.value), Mathf.Lerp(0.45f, 1f, Random.value * Random.value));
                a = new HSLColor(b.hue + Mathf.Lerp(-0.25f, 0.25f, Random.value), Mathf.Lerp(0.5f, 0.7f, Random.value), Mathf.Lerp(0.7f, 0.8f, Random.value));
            }
            else
            {
                a = new HSLColor(Mathf.Lerp(0.9f, 1.6f, Random.value), Mathf.Lerp(0.5f, 0.7f, Random.value), Mathf.Lerp(0.7f, 0.8f, Random.value));
                b = new HSLColor(a.hue + Mathf.Lerp(-0.25f, 0.25f, Random.value), Mathf.Lerp(0.8f, 1f, 1f - Random.value * Random.value), Mathf.Lerp(0.45f, 1f, Random.value * Random.value));
            }
            Random.state = state;
            shell = Color.Lerp(a.rgb, Color.white, 0.35f);
            mark = Color.Lerp(Color.Lerp(HSLColor.Lerp(a, b, 0.5f).rgb, Color.black, 0.53f), shell, 0.1f);
        }
    }
}
