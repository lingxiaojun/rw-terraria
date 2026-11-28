using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    internal sealed class TerraCreatureGraphics : GraphicsModule
    {
        private TerraCreature N => (TerraCreature)owner;

        internal TerraCreatureGraphics(TerraCreature owner) : base(owner, false) { }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[2];
            for (int i = 0; i < sLeaser.sprites.Length; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0.5f, anchorY = 0.5f };
            AddToContainer(sLeaser, rCam, null);
            base.InitiateSprites(sLeaser, rCam);
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            if (owner.slatedForDeletetion || owner.room != rCam.room) return;
            TerraCreature n = N;
            TerraSpec s = n.Spec;
            Vector2 size = Textures.Size(n.Sprite);
            int fh = Mathf.Max(1, Mathf.RoundToInt(size.y / s.Frames));
            string el = Textures.Element(n.Sprite, new RectInt(0, fh * Mathf.Clamp(n.Frame, 0, s.Frames - 1), (int)size.x, fh));
            Vector2 tl = Vector2.Lerp(n.LastShown, n.Shown, timeStacker);
            if (n.stun > 0) tl += new Vector2(Mathf.Sin(n.room.game.clock * 2.4f + n.abstractCreature.ID.RandomSeed), Mathf.Cos(n.room.game.clock * 3.1f)) * 2f;
            Vector2 mid = TerraScale.ToRoom(new Vector2(tl.x + n.Width * 0.5f, tl.y + n.Height + 4f - fh * n.Scale * 0.5f), n.RoomH);
            Vector2 at = new Vector2(Mathf.Round(mid.x - camPos.x), Mathf.Round(mid.y - camPos.y));
            Color light = TerraLight.Tint(n.room, rCam, TerraScale.ToRoom(n.Center, n.RoomH));
            float sx = (n.SpriteDirection == 1 ? -1f : 1f) * TerraScale.Px * n.Scale, sy = TerraScale.Px * n.Scale;
            bool show = !n.dead && !n.Hidden && el != null;
            FSprite main = sLeaser.sprites[0], tint = sLeaser.sprites[1];
            foreach (FSprite sp in new[] { main, tint })
            {
                if (el != null) sp.element = Futile.atlasManager.GetElementWithName(el);
                sp.SetPosition(at);
                sp.scaleX = sx;
                sp.scaleY = sy;
                sp.rotation = n.Rotation * Mathf.Rad2Deg;
            }
            float opaque = (255 - Mathf.Clamp(n.Alpha, 0, 255)) / 255f;
            main.color = new Color(light.r, light.g, light.b, opaque);
            main.isVisible = show;
            Color32 c = n.Color;
            int top = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            bool colored = s.HasColor && (top > 0 || c.a > 0);
            if (colored && top > 0)
                tint.color = new Color(c.r / (float)top * light.r, c.g / (float)top * light.g, c.b / (float)top * light.b, Mathf.Clamp01(Mathf.Max(top / 255f * 0.6f, c.a / 255f)));
            else if (colored)
                tint.color = new Color(0f, 0f, 0f, c.a / 255f);
            tint.isVisible = show && colored;
        }
    }
}
