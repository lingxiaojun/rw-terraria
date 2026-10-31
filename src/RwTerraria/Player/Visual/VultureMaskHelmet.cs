using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 面具的原版实体只负责识别与配色，侧面图集接入角色画布，共用动作偏移、翻转、闪烁和隐身。
    internal static class VultureMaskHelmet
    {
        private sealed class State
        {
            internal readonly List<TerraLayer> Layers = new List<TerraLayer>();
        }
        private static readonly ConditionalWeakTable<VultureMask, State> Table = new ConditionalWeakTable<VultureMask, State>();

        internal static void Enable()
        {
            On.MoreSlugcats.VultureMaskGraphics.DrawSprites += (orig, graphics, sprites, camera, time, position) =>
            {
                var mask = graphics.attachedTo as VultureMask;
                Player wearer = mask != null && mask.grabbedBy.Count > 0 ? mask.grabbedBy[0].grabber as Player : null;
                if (wearer == null || HeldRwObject.WornMask(wearer) != mask)
                {
                    orig(graphics, sprites, camera, time, position);
                    return;
                }
                Vector2? draw = graphics.overrideDrawVector, rotation = graphics.overrideRotationVector, anchor = graphics.overrideAnchorVector;
                bool ignore = graphics.ignoreDarkness;
                graphics.overrideDrawVector = position;
                graphics.overrideRotationVector = Vector2.up;
                graphics.overrideAnchorVector = Vector2.left;
                graphics.ignoreDarkness = true;
                try { orig(graphics, sprites, camera, time, position); }
                finally
                {
                    graphics.overrideDrawVector = draw;
                    graphics.overrideRotationVector = rotation;
                    graphics.overrideAnchorVector = anchor;
                    graphics.ignoreDarkness = ignore;
                }
                State state = Table.GetValue(mask, _ => new State());
                state.Layers.Clear();
                for (int i = 0; i < graphics.BaseTotalSprites; i++)
                {
                    FSprite sprite = sprites.sprites[graphics.firstSprite + i];
                    Texture2D texture = Textures.Load("atlas:" + sprite.element.name);
                    if (texture == null) continue;
                    state.Layers.Add(new TerraLayer { Tex = texture, Src = new RectInt(0, 0, texture.width, texture.height),
                        Dx = Mathf.RoundToInt(-sprite.anchorX * texture.width), Dy = Mathf.RoundToInt(-(1f - sprite.anchorY) * texture.height),
                        Scale = sprite.scaleX, ScaleY = sprite.scaleY, Tint = sprite.color });
                }
                foreach (FSprite sprite in sprites.sprites) sprite.isVisible = false;
            };
        }

        internal static void Add(List<TerraLayer> layers, VultureMask mask, TerraFrames frames, Color32 tint)
        {
            if (mask == null || !Table.TryGetValue(mask, out State state) || state.Layers.Count == 0) return;
            TerraLayer shell = state.Layers[0];
            RectInt bounds = Textures.VisibleBounds(shell.Tex);
            float scale = 18f / bounds.height;
            Vector2 center = new Vector2((shell.Dx + bounds.x + bounds.width * 0.5f) * shell.Scale,
                (shell.Dy + shell.Tex.height - bounds.y - bounds.height * 0.5f) * shell.ScaleY);
            Vector2 pivot = new Vector2(24f, 14f + TerraBodyLayers.HeadgearY[frames.BodyFrame] - 2f) - center * scale;
            pivot = new Vector2(Mathf.Round(pivot.x), Mathf.Round(pivot.y));
            for (int i = 0; i < state.Layers.Count; i++)
            {
                TerraLayer source = state.Layers[i < 3 ? 2 - i : i];
                TerraLayer layer = source;
                layer.Dx += (int)pivot.x;
                layer.Dy += (int)pivot.y;
                layer.Pivot = pivot;
                layer.Scale *= scale;
                layer.ScaleY *= scale;
                layer.Tint = (Color)source.Tint * (Color)tint;
                layers.Add(layer);
            }
        }
    }
}
