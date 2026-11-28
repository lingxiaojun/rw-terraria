using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Items
{
    // Emissive pixels retain their source colour while the casing follows the room palette.
    internal class FurnitureGlow : CosmeticSprite
    {
        private PlacedObject _owner;
        internal static void Attach(Room room, WorldSys.FineGrid grid, PlacedObject o)
        {
            o.Glow?.Destroy();o.Glow=null;
            string art=BuildingItems.ArtFor(o);
            if(o.Light==null || art==null)return;
            var effect=new FurnitureGlow { _owner=o };
            effect.Add(BuildingArt.Texture(art),o.X*10,(grid.Height-o.Y-o.H)*10,BuildingItems.Lamp(o.Item),o.Light);
            o.Glow=effect;room.AddObject(effect);
        }
        private struct Pixel
        {
            internal Vector2 Position;
            internal Color Color;
            internal int Emitter, Column, Row;
        }

        private sealed class Emitter
        {
            internal bool Lamp;
            internal int Height, Phase;
            internal int[] Columns;
            internal LightSource Light;
        }

        private readonly List<Pixel> _pixels = new List<Pixel>();
        private readonly List<Emitter> _emitters = new List<Emitter>();
        private static readonly int[] TipShift = { 0, 1, 0, -1, 0, 1, -1, 0 };

        internal static bool IsEmissive(Color32 color) =>
            color.a >= 128 && (color.r > 210 && color.r > color.b * 1.5f ||
                              color.g > 180 && color.b > 160 && color.r < 140 || color.r > 175 && color.g < 160 && color.b < 190);

        internal void Add(Texture2D texture, int x, int y, bool lamp, LightSource light)
        {
            Color32[] source = texture.GetPixels32();
            int left = texture.width, bottom = texture.height, right = -1, top = -1;
            for (int row = 0; row < texture.height; row++)
                for (int column = 0; column < texture.width; column++)
                {
                    if (!IsEmissive(source[row * texture.width + column])) continue;
                    left = Mathf.Min(left, column);
                    right = Mathf.Max(right, column);
                    bottom = Mathf.Min(bottom, row);
                    top = Mathf.Max(top, row);
                }
            if (right < left) return;
            int index = _emitters.Count;
            var emitter = new Emitter {
                Lamp = lamp, Height = top - bottom + 1, Phase = (x * 13 + y * 7) & 7,
                Columns = new int[right - left + 1], Light = light
            };
            for (int row = bottom; row <= top; row++)
                for (int column = left; column <= right; column++)
                {
                    Color32 color = source[row * texture.width + column];
                    if (!IsEmissive(color)) continue;
                    emitter.Columns[column - left] = row - bottom + 1;
                    if (lamp)
                        _pixels.Add(new Pixel { Position = new Vector2(x + column, y + row),
                            Color = color, Emitter = index });
                }
            if (!lamp)
                for (int column = 0; column < emitter.Columns.Length; column++)
                {
                    if (emitter.Columns[column] == 0) continue;
                    for (int row = 0; row < emitter.Height; row++)
                        _pixels.Add(new Pixel { Position = new Vector2(x + left + column, y + bottom + row),
                            Emitter = index, Column = column, Row = row });
                }
            _emitters.Add(emitter);
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (slatedForDeletetion) return;
            if(_owner!=null && !FurnitureGrid.For(WorldSys.FineGrid.For(room)).Objects.Contains(_owner)){Destroy();return;}
            foreach (Emitter emitter in _emitters)
            {
                if (emitter.Light == null) continue;
                float pulse = Mathf.Sin(Time.time * 7.85f + emitter.Phase);
                emitter.Light.setAlpha = emitter.Lamp ? 0.85f * (0.97f + 0.03f * pulse) : 0.94f + 0.06f * pulse;
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[_pixels.Count];
            for (int i = 0; i < _pixels.Count; i++)
                sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0, anchorY = 0 };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer container = newContatiner ?? rCam.ReturnFContainer("Midground");
            foreach (FSprite sprite in sLeaser.sprites)
            {
                sprite.RemoveFromContainer();
                container.AddChildAtIndex(sprite, 0);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null)
            {
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
                return;
            }
            Vector2 camera = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            int frame = Mathf.FloorToInt(Time.time * 10);
            for (int i = 0; i < _pixels.Count; i++)
            {
                Pixel pixel = _pixels[i];
                Emitter emitter = _emitters[pixel.Emitter];
                FSprite sprite = sLeaser.sprites[i];
                sprite.SetPosition(pixel.Position - camera);
                float pulse = Mathf.Sin(Time.time * 7.85f + emitter.Phase);
                if (emitter.Lamp)
                {
                    sprite.isVisible = true;
                    sprite.color = Color.Lerp(pixel.Color, new Color(1, 0.91f, 0.6f), 0.1f + 0.06f * pulse);
                    sprite.alpha = 0.97f + 0.03f * pulse;
                }
                else
                {
                    int height = Mathf.Clamp(emitter.Columns[pixel.Column] +
                        TipShift[(frame + emitter.Phase + pixel.Column * 2) & 7], 1, emitter.Height);
                    sprite.isVisible = pixel.Row < height;
                    float heat = (pixel.Row + 0.5f) / height;
                    sprite.color = Color.Lerp(new Color(1, 0.38f, 0.08f), new Color(1, 0.92f, 0.55f), heat);
                    sprite.alpha = 1;
                }
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
