using System.Collections.Generic;
using System.IO;
using RwTerraria.PlayerSys;
using RwTerraria.Saves;
using UnityEngine;

namespace RwTerraria.UI
{
    // 冬眠/死亡画面：去掉成就圈、提示与梦境，猫换成睡着的泰拉人或墓碑。
    internal static class SleepScreen
    {
        // 场景层上半是颜色、下半红通道是深度；猫的位置、深度与光色从原图量出
        private static readonly Color SleepLight = new Color(1f, 0.93f, 0.82f);
        private static readonly Color DeathLight = new Color(122f / 209f, 122f / 209f, 192f / 209f);

        internal static void Enable()
        {
            On.Menu.KarmaLadder.AddEndgameMeters += (orig, self) => self.endGameMeters = new List<Menu.EndgameMeter>();
            On.MoreSlugcats.TipScreen.AnyTipsAvailable += (orig, slugcat, tip) => false;
            On.DreamsState.EndOfCycleProgress += (orig, self, save, region, room) => { };
            // 画质中低时 Remix 用平面图，里面的猫换不掉，固定用分层图
            On.Menu.MenuScene.BuildScene += (orig, self) =>
            {
                if (self.sceneID == Menu.MenuScene.SceneID.NewDeath || self.sceneID == Menu.MenuScene.SceneID.SleepScreen) self.flatMode = false;
                orig(self);
            };
            On.Menu.MenuIllustration.LoadFile_string += (orig, self, folder) =>
            {
                // 构造函数按原名建精灵，所以替换图用原名登记，每次重画
                string dir = Path.GetFileName(folder);
                Texture2D layer = dir == "New Death" && self.fileName == "New Death - 2" ? DeathLayer(Tombstones.Last)
                    : dir.StartsWith("Sleep Screen - ") && self.fileName.StartsWith("Sleep - 2 - ") ? SleepLayer()
                    : null;
                if (layer != null)
                {
                    HeavyTexturesCache.UnloadAtlasTexture(self.fileName, false);
                    HeavyTexturesCache.LoadAndCacheAtlasFromTexture(self.fileName, layer, false);
                }
                orig(self, folder);
            };
        }

        internal static Texture2D DeathLayer(int item)
        {
            Texture2D stone = Tombstones.Sprite(item);
            return Layer(331, 235, stone.GetPixels32(), stone.width, stone.height, false, 6, 222, 172, 240, DeathLight);
        }

        private static Texture2D SleepLayer()
        {
            CharacterData c = CharacterStore.Current;
            (ArmorLook armor, AccessoryLook acc) = PlayerPreview.Gear(c, c.Inventory != null ? Items.InventorySave.Decode(c.Inventory) : null);
            List<TerraLayer> back = new List<TerraLayer>(), front = new List<TerraLayer>();
            TerraBodyLayers.Build(c.Look, new TerraFrames { EyeFrame = 2 }, armor, acc, false, back, front);
            back.AddRange(front);
            var canvas = new TerraCanvas();
            canvas.Compose(back);
            Texture2D body = canvas.Texture;
            Texture2D layer = Layer(563, 302, body.GetPixels32(), body.width, body.height, true, 7, 247, 314, 150, SleepLight);
            canvas.Unload();
            return layer;
        }

        private static Texture2D Layer(int w, int half, Color32[] src, int srcW, int srcH, bool lying, int zoom, int ground, int centerX, byte depth, Color light)
        {
            int left = srcW, right = -1, bottom = srcH, top = -1;
            for (int y = 0; y < srcH; y++)
                for (int x = 0; x < srcW; x++)
                    if (src[y * srcW + x].a > 127)
                    {
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                        bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y);
                    }
            int bw = right - left + 1, bh = top - bottom + 1;
            int outW = lying ? bh : bw, outH = lying ? bw : bh;
            var dst = new Color32[w * half * 2];
            for (int i = 0; i < half * w; i++) dst[i] = new Color32(0, 0, 0, 255);
            int x0 = centerX - outW * zoom / 2, y0 = half * 2 - ground;
            for (int y = 0; y < outH * zoom; y++)
                for (int x = 0; x < outW * zoom; x++)
                {
                    int px = x0 + x, py = y0 + y;
                    if (px < 0 || px >= w || py >= half * 2) continue;
                    int ox = x / zoom, oy = y / zoom;
                    int sx = lying ? left + oy : left + ox, sy = lying ? top - ox : bottom + oy;
                    Color32 c = src[sy * srcW + sx];
                    if (c.a <= 127) continue;
                    Color lit = (Color)c * light;
                    lit.a = 1f;
                    dst[py * w + px] = lit;
                    dst[(py - half) * w + px] = new Color32(depth, 0, 0, 255);
                }
            var tex = new Texture2D(w, half * 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(dst);
            tex.Apply(false, false);
            return tex;
        }
    }
}
