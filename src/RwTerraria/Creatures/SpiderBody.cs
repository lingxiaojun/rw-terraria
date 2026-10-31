using UnityEngine;

namespace RwTerraria.Creatures
{
    // 狼蛛类身体的外观：怪的 body 给了 scale / legs / bulk / tint / bristle 时在构造时改质量、连接长度与图形；半径保持原版（寻路按原版体型规划），受击范围由 body.hitScale 放大。
    internal static class SpiderBody
    {
        internal static void Enable()
        {
            On.BigSpider.ctor += (orig, self, ac, world) =>
            {
                orig(self, ac, world);
                MonsterBody b = Combat.MonsterDefs.Of(ac)?.Body;
                if (b == null || !b.Spider) return;
                float s = b.Scale;
                if (s != 1f)
                {
                    foreach (BodyChunk c in self.bodyChunks) c.mass *= s * s;
                    self.bodyChunkConnections[0].distance *= s;
                }
                if (b.Tint.HasValue) self.yellowCol = b.Tint.Value;
            };
            On.BigSpiderGraphics.ctor += (orig, self, ow) =>
            {
                orig(self, ow);
                MonsterBody b = Of(self);
                if (b == null) return;
                float s = b.Scale;
                if (b.Legs > 0f) self.legLength = b.Legs;
                if (b.Bulk > 0f) self.bodyThickness = b.Bulk;
                self.legLength *= s;
                self.bodyThickness *= s;
                self.legsThickness *= s;
            };
            On.BigSpiderGraphics.InitiateSprites += (orig, self, sLeaser, rCam) =>
            {
                orig(self, sLeaser, rCam);
                MonsterBody b = Of(self);
                if (b == null || b.Scale == 1f) return;
                sLeaser.sprites[self.HeadSprite].scaleX *= b.Scale;
                sLeaser.sprites[self.HeadSprite].scaleY *= b.Scale;
            };
            On.BigSpiderGraphics.ApplyPalette += (orig, self, sLeaser, rCam, palette) =>
            {
                orig(self, sLeaser, rCam, palette);
                MonsterBody b = Of(self);
                if (b == null || b.Bristle <= 0f) return;
                for (int i = 0; i < self.scales.Length; i++)
                    for (int m = 0; m < self.scales[i].GetLength(0); m++)
                    {
                        float t = (Mathf.InverseLerp(0f, self.scales[i].GetLength(0) - 1, m) + Mathf.InverseLerp(0f, 5f, m)) / 2f;
                        sLeaser.sprites[self.FirstScaleSprite + (int)self.scales[i][m, 3].x].color = Color.Lerp(palette.blackColor, self.bug.yellowCol, Mathf.Clamp01(t * b.Bristle));
                    }
            };
        }

        private static MonsterBody Of(BigSpiderGraphics g)
        {
            MonsterBody b = Combat.MonsterDefs.Of(g.bug.abstractCreature)?.Body;
            return b != null && b.Spider ? b : null;
        }
    }
}
