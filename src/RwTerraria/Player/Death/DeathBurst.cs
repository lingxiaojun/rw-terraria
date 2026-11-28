using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal sealed class DeathBurst : CosmeticSprite
    {
        private static readonly Vector2[] Pivots = { new Vector2(20f, 22.4f), new Vector2(20f, 28f), new Vector2(20f, 42f) };
        private const int Head = 0, Body = 1, Legs = 2;

        private sealed class Piece
        {
            internal TerraCanvas Canvas;
            internal Vector2 Pos, LastPos, Vel;
            internal float Rot, LastRot;
        }

        internal static int Active { get; private set; }

        private readonly Piece[] _pieces = new Piece[3];
        private readonly Vector2 _frameTopLeft;
        private readonly bool _flip;
        private float _frameAcc, _immuneAlpha;
        private bool _counted;

        private DeathBurst(Vector2 frameTopLeft, bool flip)
        {
            _frameTopLeft = frameTopLeft;
            _flip = flip;
        }

        internal static void Spawn(global::Player p)
        {
            Room room = p.room;
            TerraPlayerState s = TerraPlayerState.For(p);
            int dir = -s.Direction;
            Vector2 feet = s.Feet;
            BloodDust(room, feet, dir, EquipVisuals.HurtDust(p));
            TerraPlayerVisual v = VisualModule.For(p);
            if (v == null) return;

            var back = new List<TerraLayer>();
            var front = new List<TerraLayer>();
            Items.PlayerInventory inv = Items.PlayerInventory.For(p);
            var armor = new ArmorLook
            {
                Head = Mathf.Max(0, inv.LookArmor(0)?.Def?.HeadSlot ?? 0),
                Body = Mathf.Max(0, inv.LookArmor(1)?.Def?.BodySlot ?? 0),
                Legs = Mathf.Max(0, inv.LookArmor(2)?.Def?.LegSlot ?? 0),
            }.Matched(v.Appearance.Male);
            TerraBodyLayers.Build(v.Appearance, v.Frames, armor, back, front);
            back.AddRange(front);
            var parts = new[] { new List<TerraLayer>(), new List<TerraLayer>(), new List<TerraLayer>() };
            HashSet<Texture2D> heads = PartTextures(v.Appearance, armor, true), legs = PartTextures(v.Appearance, armor, false);
            foreach (TerraLayer l in back) parts[heads.Contains(l.Tex) ? Head : legs.Contains(l.Tex) ? Legs : Body].Add(l);

            var b = new DeathBurst(new Vector2(feet.x - TerraCanvas.FrameW * 0.5f * TerraScale.Px, feet.y + (TerraCanvas.FrameH - 4f) * TerraScale.Px), s.Direction < 0);
            for (int i = 0; i < 3; i++)
            {
                var c = new TerraCanvas();
                c.Compose(parts[i]);
                b._pieces[i] = new Piece
                {
                    Canvas = c,
                    Vel = new Vector2(Random.Range(-20, 21) * 0.1f + 2 * dir, Random.Range(-40, -10) * 0.1f),
                };
            }
            room.AddObject(b);
        }

        private static HashSet<Texture2D> PartTextures(TerraAppearance a, ArmorLook armor, bool head)
        {
            var set = new HashSet<Texture2D>();
            if (head)
            {
                foreach (int part in new[] { TerraAppearance.PartHead, TerraAppearance.PartEyeWhites, TerraAppearance.PartEyes, TerraAppearance.PartEyelid }) set.Add(a.Part(part));
                set.Add(a.HairTexture);
                set.Add(a.HairAltTexture);
                set.Add(ArmorLook.HeadTex(armor.Head));
            }
            else
            {
                foreach (int part in new[] { TerraAppearance.PartLegSkin, TerraAppearance.PartPants, TerraAppearance.PartShoes, TerraAppearance.PartLongCoat }) set.Add(a.Part(part));
                set.Add(ArmorLook.LegsTex(armor.Legs));
                set.Add(ArmorLook.LegsTex(armor.BodyExtension()));
            }
            set.Remove(null);
            return set;
        }

        private static void BloodDust(Room room, Vector2 feet, int dir, int type)
        {
            Vector2 topLeft = TerraScale.ToTerra(feet + new Vector2(-TerraScale.HitboxW * 0.5f, TerraScale.HitboxH), FineGrid.For(room).Height * 10f);
            TileFeedback fx = TileFeedback.For(room);
            for (int i = 0; i < 100; i++) fx.NewDust(topLeft, TerraScale.PlayerW, TerraScale.PlayerH, type, new Vector2(2f * dir, -2f));
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (!_counted) { _counted = true; Active++; }
            foreach (Piece p in _pieces)
            {
                p.LastPos = p.Pos;
                p.LastRot = p.Rot;
            }
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                foreach (Piece p in _pieces)
                {
                    p.Pos += p.Vel;
                    p.Rot += p.Vel.x * 0.1f;
                    p.Vel.y += 0.1f;
                    p.Vel.x *= 0.99f;
                }
                _immuneAlpha += 2f;
            }
            if (_immuneAlpha >= 255f) Destroy();
        }

        public override void Destroy()
        {
            if (_counted && !slatedForDeletetion) Active--;
            base.Destroy();
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[3];
            for (int i = 0; i < 3; i++)
                sLeaser.sprites[i] = new FSprite(_pieces[i].Canvas.Element)
                {
                    anchorX = (Pivots[i].x + TerraCanvas.PadX) / TerraCanvas.W,
                    anchorY = 1f - (Pivots[i].y + TerraCanvas.PadTop) / TerraCanvas.H,
                    scaleX = _flip ? -TerraScale.Px : TerraScale.Px,
                    scaleY = TerraScale.Px,
                };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Water"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room != rCam.room)
            {
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
                if (slatedForDeletetion) foreach (Piece p in _pieces) p.Canvas.Unload();
                return;
            }
            Vector2 mid = _frameTopLeft + new Vector2(20f, -28f) * TerraScale.Px;
            Color tint = TerraLight.Tint(room, rCam, mid);
            tint.a = Mathf.Clamp01((255f - _immuneAlpha) / 255f);
            for (int i = 0; i < 3; i++)
            {
                Piece p = _pieces[i];
                Vector2 off = Vector2.Lerp(p.LastPos, p.Pos, timeStacker);
                Vector2 at = _frameTopLeft + new Vector2(Pivots[i].x + off.x, -(Pivots[i].y + off.y)) * TerraScale.Px;
                FSprite sp = sLeaser.sprites[i];
                sp.SetPosition(at - camPos);
                sp.rotation = Mathf.Lerp(p.LastRot, p.Rot, timeStacker) * Mathf.Rad2Deg;
                sp.color = tint;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
