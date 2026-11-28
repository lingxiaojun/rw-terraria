using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>受伤生物脚下的血条，压在 HUD 层最底，伤害数字在其上。</summary>
    internal static class CreatureHealthBars
    {
        private const int Width = 36;
        private const float BelowFeet = 10f;
        private static readonly List<FSprite[]> Pool = new List<FSprite[]>();
        private static readonly string[] FillElements = new string[Width + 1];
        private static string _back;
        private static float _barH;

        internal static void Enable()
        {
            On.RoomCamera.DrawUpdate += (orig, self, timeStacker, timeSpeed) =>
            {
                orig(self, timeStacker, timeSpeed);
                if (self.cameraNumber == 0) Draw(self, timeStacker);
            };
        }

        private static void Draw(RoomCamera cam, float timeStacker)
        {
            int used = 0;
            if (cam.room != null && !UI.TerraHud.HideUI && Load())
            {
                foreach (AbstractCreature ac in cam.room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || PlayerSys.TerraPlayers.IsTerra(c) || c.dead || c.room != cam.room) continue;
                    if (!CreatureHealth.TryGet(c, out CreatureHealth h) || h.Boss || Bosses.BossDirector.Showing?.Body == c || h.Life <= 0 || h.Life >= h.LifeMax) continue;
                    Place(Sprites(cam, used++), cam, c, h, timeStacker);
                }
            }
            for (int i = used; i < Pool.Count; i++)
                foreach (FSprite s in Pool[i]) s.isVisible = false;
        }

        private static void Place(FSprite[] s, RoomCamera cam, Creature c, CreatureHealth h, float timeStacker)
        {
            float bottom = float.MaxValue, x = 0f;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 p = Vector2.Lerp(ch.lastPos, ch.pos, timeStacker);
                bottom = Mathf.Min(bottom, p.y - Creatures.MonsterBody.HitRadius(ch));
                x += p.x;
            }
            x /= c.bodyChunks.Length;
            float frac = Mathf.Min(1f, (float)h.Life / h.LifeMax);
            int fill = Mathf.Clamp((int)(Width * frac), 3, Width);
            float k = frac - 0.1f, r, g;
            if (k > 0.5f) { g = 1f; r = (1f - k) * 2f; }
            else { g = k * 2f; r = 1f; }
            var col = new Color(Mathf.Clamp01(r * 0.95f), Mathf.Clamp01(g * 0.95f), 0f, 0.95f);
            float scale = TerraScale.Px;
            Vector2 feet = TerraScale.RoomToScreen(cam, new Vector2(x, bottom));
            Vector2 at = new Vector2(Mathf.Floor(feet.x - Width / 2f * scale), Mathf.Floor(feet.y - BelowFeet * scale - _barH * scale));
            s[0].SetPosition(at);
            s[1].SetPosition(at);
            s[1].element = Futile.atlasManager.GetElementWithName(FillElements[fill]);
            foreach (FSprite sp in s)
            {
                sp.scale = scale;
                sp.color = col;
                sp.isVisible = true;
            }
        }

        private static FSprite[] Sprites(RoomCamera cam, int i)
        {
            if (i < Pool.Count && Pool[i][0].container != null) return Pool[i];
            var s = new[] { new FSprite(_back) { anchorX = 0f, anchorY = 0f }, new FSprite(FillElements[Width]) { anchorX = 0f, anchorY = 0f } };
            FContainer hud = cam.ReturnFContainer("HUD");
            hud.AddChildAtIndex(s[1], 0);
            hud.AddChildAtIndex(s[0], 0);
            if (i < Pool.Count) Pool[i] = s; else Pool.Add(s);
            return s;
        }

        private static bool Load()
        {
            if (_back != null) return true;
            Vector2 size = Textures.Size("Images/HealthBar1");
            if (size.y <= 0f) return false;
            _barH = size.y;
            for (int w = 1; w <= Width; w++)
                FillElements[w] = Textures.Element("Images/HealthBar1", new RectInt(0, 0, w, (int)size.y));
            FillElements[0] = FillElements[1];
            _back = Textures.Element("Images/HealthBar2");
            return _back != null && FillElements[Width] != null;
        }
    }
}
