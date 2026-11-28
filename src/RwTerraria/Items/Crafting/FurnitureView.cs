using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>画平台以外的家具与放置预览。</summary>
    internal sealed class FurnitureView : CosmeticSprite
    {
        private const int Pool = 256;
        private static readonly GameTable<Room, FurnitureView> Table = new GameTable<Room, FurnitureView>();

        private readonly FurnitureGrid _f;

        private static PlacedObject _preview;
        private static bool _previewOk;
        private static Room _previewRoom;

        internal static void SetPreview(Room room, PlacedObject o, bool ok)
        {
            _previewRoom = room;
            _preview = o;
            _previewOk = ok;
            if (o != null) Ensure(room, FurnitureGrid.For(FineGrid.For(room)));
        }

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
                if (!City.PlacedLook.Baked(o)) Draw(sLeaser, rCam, o, null, cam, roomH, ref n);
            if (_preview != null && _previewRoom == room)
                Draw(sLeaser, rCam, _preview, _previewOk ? new Color(1f, 1f, 1f, 0.5f) : new Color(1f, 0f, 0f, 0.35f), cam, roomH, ref n);
            for (; n < Pool; n++) sLeaser.sprites[n].isVisible = false;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        private void Draw(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, PlacedObject o, Color? ghost, Vector2 cam, float roomH, ref int n)
        {
            if (BuildingItems.ArtFor(o) is string art)
            {
                string el = Core.Textures.Element(BuildingItems.Asset(art));
                if (el == null || n >= Pool) return;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = Futile.atlasManager.GetElementWithName(el);
                bool flip = BuildingItems.ArtMirrored(o);
                sp.SetPosition(new Vector2((o.X + (flip ? o.W : 0)) * 10f, roomH - o.Y * 10f) - cam);
                sp.scaleX = flip ? -1f : 1f;
                sp.scaleY = 1f;
                sp.color = ghost ?? Color.white;
                sp.shader = FShader.defaultShader;
                sp.anchorX = 0f;
                sp.anchorY = 1f;
                sp.isVisible = true;
                return;
            }
            for (int a = 0; a < o.W; a++)
                for (int b = 0; b < o.H && n < Pool; b++)
                {
                    int i = o.X + a, j = o.Y + b;
                    Vector2Int fr = o.Frame(i, j);
                    int h = o.Height(b);
                    string el = Core.Textures.Element("Images/Tiles_" + o.Tile, new RectInt(fr.x, fr.y + Chests.FrameOffset(o), o.P.CoordWidth, h));
                    if (el == null) continue;
                    FSprite sp = sLeaser.sprites[n++];
                    sp.element = Futile.atlasManager.GetElementWithName(el);
                    float x = i * 10f - (o.P.CoordWidth - 16) * 0.5f * TerraScale.Px;
                    float y = roomH - (j * 10f + o.P.DrawYOffset * TerraScale.Px);
                    sp.SetPosition(new Vector2(x, y) - cam);
                    sp.scale = TerraScale.Px;
                    Vector2 c = new Vector2(i * 10f + 5f, roomH - j * 10f - 5f);
                    sp.color = ghost ?? (o.Light != null ? Color.white : TerraLight.Object(room, rCam, c));
                    sp.shader = FShader.defaultShader;
                    sp.anchorX = 0f;
                    sp.anchorY = 1f;
                    sp.isVisible = true;
                }
            if (RwItems.Relics.TryGetValue(o.Item, out string relic)) DrawRelic(sLeaser, rCam, o, relic, ghost, cam, roomH, ref n);
        }

        // 不画光晕：在雨世界合成后会成一圈黑影。
        private void DrawRelic(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, PlacedObject o, string relic, Color? ghost, Vector2 cam, float roomH, ref int n)
        {
            string el = Core.Textures.Element("items/sprites/" + relic + "_head.png");
            if (el == null || n >= Pool) return;
            float bob = Mathf.Sin(Time.time * Mathf.PI * 2f / 5f);
            FSprite sp = sLeaser.sprites[n++];
            sp.element = Futile.atlasManager.GetElementWithName(el);
            sp.SetPosition(new Vector2(o.X * 10f + 24f * TerraScale.Px, roomH - o.Y * 10f - (64f - 40f + bob * 4f) * TerraScale.Px) - cam);
            sp.scaleX = (o.FrameY / 72 != 0 ? -1f : 1f) * TerraScale.Px;
            sp.scaleY = TerraScale.Px;
            sp.anchorX = sp.anchorY = 0.5f;
            sp.color = ghost ?? TerraLight.Object(room, rCam, new Vector2(o.X * 10f + 5f, roomH - o.Y * 10f - 5f));
            sp.shader = FShader.defaultShader;
            sp.isVisible = true;
        }
    }
}
