using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>把生物的增益与受击冷却接入雨世界每 tick 更新并染色。</summary>
    internal static class CreatureHooks
    {
        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (!self.GamePaused) CreatureHealth.Tick(self);
            };
            On.RoomCamera.SpriteLeaser.Update += SpriteLeaser_Update;
        }

        private sealed class Painted
        {
            internal Color[] Original, Written;
        }

        private static readonly GameTable<RoomCamera.SpriteLeaser, Painted> Paint = new GameTable<RoomCamera.SpriteLeaser, Painted>();

        private static void SpriteLeaser_Update(On.RoomCamera.SpriteLeaser.orig_Update orig, RoomCamera.SpriteLeaser self, float timeStacker, RoomCamera rCam, Vector2 camPos)
        {
            bool had = Paint.TryGetValue(self, out Painted painted);
            if (had) Restore(self, painted);
            orig(self, timeStacker, rCam, camPos);
            if (!(self.drawableObject is GraphicsModule gm) || !(gm.owner is Creature c) || !CreatureHealth.TryGet(c, out CreatureHealth h) || !h.Buffs.Tint(out Color m))
            {
                if (had) Paint.Remove(self);
                return;
            }
            FSprite[] sprites = self.sprites;
            if (sprites == null) return;
            if (!had)
            {
                painted = new Painted();
                Paint.Add(self, painted);
            }
            if (painted.Original == null || painted.Original.Length != sprites.Length)
            {
                painted.Original = new Color[sprites.Length];
                painted.Written = new Color[sprites.Length];
            }
            FShader basic = rCam.game.rainWorld.Shaders.TryGetValue("Basic", out FShader b) ? b : null;
            for (int i = 0; i < sprites.Length; i++)
            {
                FSprite s = sprites[i];
                painted.Original[i] = painted.Written[i] = s?.color ?? default;
                if (s == null || !(s.shader == FShader.defaultShader || s.shader == basic)) continue;
                Color o = s.color;
                Color t = new Color(o.r * m.r, o.g * m.g, o.b * m.b, o.a);
                if (m.r != m.g || m.g != m.b) t = Color.Lerp(t, new Color(m.r * 0.6f, m.g * 0.6f, m.b * 0.6f, o.a), 0.2f);
                s.color = t;
                painted.Written[i] = t;
            }
        }

        private static void Restore(RoomCamera.SpriteLeaser sl, Painted p)
        {
            if (sl.sprites == null || p.Original == null || p.Original.Length != sl.sprites.Length) return;
            for (int i = 0; i < sl.sprites.Length; i++)
            {
                FSprite s = sl.sprites[i];
                if (s != null && s.color == p.Written[i]) s.color = p.Original[i];
            }
        }
    }
}
