using System;
using RWCustom;
using UnityEngine;

namespace RwTerraria.City
{
    // 工人的样子：拿着石头的手一下下敲向要放的格子，背上一捆木板随料用掉变少。
    internal static class WorkerView
    {
        private sealed class Swinging
        {
            internal Vector2 Cell;
            internal int T, Period, Stamp = -10;
        }

        private const int Period = 20;
        private const int Out = 6, Planks = 4;
        private const float Stretch = 55f;

        private static readonly GameTable<Scavenger, Swinging> Swings = new GameTable<Scavenger, Swinging>();
        private static readonly GameTable<Scavenger, Bundle> Bundles = new GameTable<Scavenger, Bundle>();

        internal static void Enable()
        {
            On.ScavengerGraphics.ScavengerHand.Update += (orig, self) =>
            {
                orig(self);
                Scavenger s = self.scavenger;
                if (self.limbNumber != 0 || !Swings.TryGetValue(s, out Swinging w) || w.Stamp < s.room.game.clock - 1) return;
                Vector2 body = s.mainBodyChunk.pos;
                bool strike = w.T <= Out;
                Vector2 to = strike ? w.Cell : body + new Vector2(Mathf.Sign(body.x - w.Cell.x) * 8f, 22f);
                self.mode = Limb.Mode.HuntAbsolutePosition;
                self.absoluteHuntPos = body + Vector2.ClampMagnitude(to - body, Stretch);
                self.huntSpeed = strike ? 9f : 3.5f;
                self.quickness = strike ? 0.6f : 0.3f;
            };
        }

        internal static bool Swing(Scavenger s, Vector2 cell)
        {
            Swinging w = Swings.GetValue(s, _ => new Swinging());
            if (w.Stamp < s.room.game.clock - 1) w.T = Period;
            w.Stamp = s.room.game.clock;
            if (w.T >= w.Period)
            {
                w.T = 0;
                w.Period = Mathf.RoundToInt(Period * UnityEngine.Random.Range(0.9f, 1.1f));
                w.Cell = cell + Custom.RNV() * (4f * UnityEngine.Random.value);
                if (!(s.animation is Scavenger.LookAnimation look) || look.point != cell) s.animation = new Scavenger.LookAnimation(s, null, cell, 1f, true);
            }
            return ++w.T == Out;
        }

        internal static void Carry(Scavenger s, Func<float> fill)
        {
            if (s.room == null || s.graphicsModule == null) return;
            if (Bundles.TryGetValue(s, out Bundle b) && !b.slatedForDeletetion && b.room == s.room) return;
            Bundles.Remove(s);
            Bundles.Add(s, b = new Bundle(s, fill));
            s.room.AddObject(b);
        }

        private sealed class Bundle : CosmeticSprite
        {
            private readonly Scavenger _s;
            private readonly Func<float> _fill;
            private Color _wood;

            internal Bundle(Scavenger s, Func<float> fill) { _s = s; _fill = fill; }

            public override void Update(bool eu)
            {
                base.Update(eu);
                if (_s.room != room || _s.slatedForDeletetion || !Workers.Is(_s.abstractCreature)) Destroy();
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new FSprite[Planks];
                for (int i = 0; i < Planks; i++) sLeaser.sprites[i] = new FSprite("pixel") { scaleX = 3f, scaleY = 22f };
                AddToContainer(sLeaser, rCam, null);
            }

            public override void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
            {
                _wood = Color.Lerp(palette.blackColor, new Color32(118, 90, 72, 255), 0.45f);
                for (int i = 0; i < Planks; i++) sLeaser.sprites[i].color = Color.Lerp(_wood, palette.blackColor, i % 2 * 0.3f);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                var g = _s.graphicsModule as ScavengerGraphics;
                int shown = g != null ? Mathf.CeilToInt(Mathf.Clamp01(_fill()) * Planks) : 0;
                for (int i = 0; i < Planks; i++)
                {
                    FSprite p = sLeaser.sprites[i];
                    p.isVisible = i < shown;
                    if (!p.isVisible) continue;
                    float flip = Mathf.Lerp(g.lastFlip, g.flip, timeStacker);
                    Unity.Mathematics.float2 at = g.OnBackSurfacePos(new Unity.Mathematics.float2(-flip * 0.9f, 0.3f + i * 0.08f), timeStacker), dir = g.OnSpineDir(0.4f, timeStacker);
                    p.SetPosition(new Vector2(at.x, at.y) - camPos);
                    p.rotation = Custom.VecToDeg(new Vector2(dir.x, dir.y)) + (40f - i * 12f) * (flip < 0f ? -1f : 1f);
                }
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }
        }
    }
}
