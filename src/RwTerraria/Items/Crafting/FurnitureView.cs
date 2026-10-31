using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 逐格画房间家具，16px 帧缩到 1 小格；在 Midground 最底层，颜色按房间暗度压暗。
    /// </summary>
    internal sealed class FurnitureView : CosmeticSprite
    {
        private const int Pool = 256;
        private static readonly ConditionalWeakTable<Room, FurnitureView> Table = new ConditionalWeakTable<Room, FurnitureView>();

        private readonly FurnitureGrid _f;

        private FurnitureView(FurnitureGrid f) { _f = f; }

        internal static void Ensure(Room room, FurnitureGrid f)
        {
            if (Table.TryGetValue(room, out FurnitureView v) && !v.slatedForDeletetion) return;
            if (v != null) Table.Remove(room);
            v = new FurnitureView(f);
            Table.Add(room, v);
            room.AddObject(v);
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Pool];
            for (int i = 0; i < Pool; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 1f, isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer c = newContatiner ?? rCam.ReturnFContainer("Midground");
            foreach (FSprite s in sLeaser.sprites)
            {
                s.RemoveFromContainer();
                c.AddChildAtIndex(s, 0);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            float roomH = _f.Grid.Height * 10f;
            int n = 0;
            foreach (PlacedObject o in _f.Objects)
                for (int a = 0; a < o.W; a++)
                    for (int b = 0; b < o.H && n < Pool; b++)
                    {
                        int i = o.X + a, j = o.Y + b;
                        Vector2Int fr = o.Frame(i, j);
                        if (o.Tile == 19) fr.x = _f.PlatformColumn(i, j);
                        int h = o.Height(b);
                        string el = Core.Textures.Element("Images/Tiles_" + o.Tile, new RectInt(fr.x, fr.y, o.P.CoordWidth, h));
                        if (el == null) continue;
                        FSprite sp = sLeaser.sprites[n++];
                        sp.element = Futile.atlasManager.GetElementWithName(el);
                        float x = i * 10f - (o.P.CoordWidth - 16) * 0.5f * TerraScale.Px;
                        float y = roomH - (j * 10f + o.P.DrawYOffset * TerraScale.Px);
                        sp.SetPosition(new Vector2(x, y) - cam);
                        sp.scale = TerraScale.Px;
                        Vector2 c = new Vector2(i * 10f + 5f, roomH - j * 10f - 5f);
                        sp.color = o.Light != null ? Color.white : TerraLight.Object(room, rCam, c);
                        sp.shader = FShader.defaultShader;
                        sp.anchorX = 0f;
                        sp.anchorY = 1f;
                        sp.isVisible = true;
                    }
            for (; n < Pool; n++) sLeaser.sprites[n].isVisible = false;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
