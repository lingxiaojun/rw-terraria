using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 泰拉身体的绘制：主层、按 npc.color 着色的半透明层、发光层与 AI 的附加贴图。着色层在普通混合下近似为按最亮通道归一的颜色、不透明度取最亮通道的 0.6 倍（不低于 color.a）。
    internal sealed class TerraCreatureGraphics : GraphicsModule
    {
        private TerraCreature N => (TerraCreature)owner;
        // 精灵下标：附加贴图（后）…、主层、着色层、发光层、附加贴图（前）…；_overlay[i] 为第 i 个附加贴图的下标
        private int _main;
        private int[] _overlay;

        internal TerraCreatureGraphics(TerraCreature owner) : base(owner, false) { }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            NpcAi ai = N.Ai;
            int k = ai.OverlayCount, behind = 0;
            for (int i = 0; i < k; i++) if (ai.OverlayBehind(i)) behind++;
            _overlay = new int[k];
            _main = behind;
            int back = 0, front = behind + 3;
            for (int i = 0; i < k; i++) _overlay[i] = ai.OverlayBehind(i) ? back++ : front++;
            sLeaser.sprites = new FSprite[k + 3];
            for (int i = 0; i < sLeaser.sprites.Length; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0.5f, anchorY = 0.5f };
            AddToContainer(sLeaser, rCam, null);
            if (ai.DrawBehind(N))
                for (int i = sLeaser.sprites.Length - 1; i >= 0; i--) sLeaser.sprites[i].MoveToBack();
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
            Vector2 mid = TerraScale.ToRoom(new Vector2(tl.x + n.Width * 0.5f, tl.y + n.Height + 4f + s.AddHeight - fh * n.Scale * 0.5f), n.RoomH);
            Vector2 at = new Vector2(Mathf.Round(mid.x - camPos.x), Mathf.Round(mid.y - camPos.y));
            Color light = TerraLight.Tint(n.room, rCam, TerraScale.ToRoom(n.Center, n.RoomH));
            float sx = (n.SpriteDirection == 1 ? -1f : 1f) * TerraScale.Px * n.Scale, sy = TerraScale.Px * n.Scale;
            bool show = !n.dead && !n.Hidden && el != null;
            FSprite main = sLeaser.sprites[_main], tint = sLeaser.sprites[_main + 1];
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
            FSprite glow = sLeaser.sprites[_main + 2];
            bool lit = n.Ai.Glow(n, out string gs, out Color gc, out bool add) && show;
            string ge = null;
            if (lit)
            {
                Vector2 gz = Textures.Size(gs);
                int gh = Mathf.Max(1, Mathf.RoundToInt(gz.y / s.Frames));
                ge = Textures.Element(gs, new RectInt(0, gh * Mathf.Clamp(n.Frame, 0, s.Frames - 1), (int)gz.x, gh));
            }
            glow.isVisible = ge != null;
            if (ge != null)
            {
                glow.element = Futile.atlasManager.GetElementWithName(ge);
                glow.shader = add ? rCam.game.rainWorld.Shaders["BasicAdditive"] : FShader.defaultShader;
                glow.SetPosition(at);
                glow.scaleX = sx;
                glow.scaleY = sy;
                glow.rotation = main.rotation;
                glow.color = gc;
            }
            Vector2 lag = tl - n.Shown;
            for (int i = 0; i < _overlay.Length; i++)
            {
                FSprite sp = sLeaser.sprites[_overlay[i]];
                TerraOverlay o = default;
                string oe = null;
                bool on = show && n.Ai.Overlay(n, i, out o) && (oe = Textures.Element(o.Sprite)) != null;
                sp.isVisible = on;
                if (!on) continue;
                sp.element = Futile.atlasManager.GetElementWithName(oe);
                Vector2 p = TerraScale.ToRoom(o.Center + lag, n.RoomH);
                sp.SetPosition(Mathf.Round(p.x - camPos.x), Mathf.Round(p.y - camPos.y));
                sp.scaleX = (o.Flip ? -1f : 1f) * TerraScale.Px * o.Scale;
                sp.scaleY = TerraScale.Px * o.Scale;
                sp.rotation = o.Rotation * Mathf.Rad2Deg;
                sp.color = new Color(light.r, light.g, light.b, 1f);
            }
        }
    }
}
