using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 合成站与家具的放置、拆除和交互。
    internal static class Stations
    {
        private const int SceneScanW = 169, SceneScanH = 124;

        private static readonly GameTable<Player, CraftEnv> Envs = new GameTable<Player, CraftEnv>();
        private static readonly GameTable<Player, List<PlacedObject>> AutoOpened = new GameTable<Player, List<PlacedObject>>();

        internal static CraftEnv Env(Player p) => Envs.GetValue(p, x => new CraftEnv());

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (TerraBody.Of(self) == null || self.room == null || self.dead) return;
                FineGrid g = FineGrid.For(self.room);
                Vector2 pos = new TerraTiles(g).ToTerra(TerraPlayerState.For(self).Feet, TerraScale.PlayerW, TerraScale.PlayerH);
                AdjTiles(self, g, pos, Env(self));
                if (TerraPlayers.IsLocal(self) && FurnitureGrid.TryGet(g, out FurnitureGrid fg)) AutoDoors(self, fg, pos);
                if (TerraPlayers.IsLocal(self)) Chests.Update(self, g, pos);
                SceneBuffs(self, g, pos);
                PlayerStats st = PlayerStats.Of(self);
                if (TerraInput.Pressed(TerraAction.Interact) && !TerraInput.UiCapturesMouse && UI.NpcUi.Hovered == null && st.CanInteract && !st.CCed && !PlayerHold.Grabbed(self)
                    && !RwPickup.TakesRightClick(self, TerraInput.MouseRoom(self.room.game.cameras[0]))) TryInteract(self, g, pos);
            };
        }

        internal static void Region(Player p, Vector2 pos, int boost, out int lx, out int hx, out int ly, out int hy)
        {
            PlayerStats st = PlayerStats.Of(p);
            int x = st.TileRangeX + boost, y = st.TileRangeY + boost;
            lx = (int)(pos.x / TerraTiles.Tile) - x;
            hx = Mathf.CeilToInt((pos.x + TerraScale.PlayerW) / TerraTiles.Tile) - 1 + x;
            ly = (int)(pos.y / TerraTiles.Tile) - y;
            hy = Mathf.CeilToInt((pos.y + TerraScale.PlayerH) / TerraTiles.Tile) - 1 + y;
        }

        internal static CraftEnv ReachableEnv() => new CraftEnv { Water = true };

        private static void AdjTiles(Player p, FineGrid g, Vector2 pos, CraftEnv env)
        {
            Room room = p.room;
            env.AdjTile.Clear();
            env.Water = env.Lava = env.Honey = env.Snow = env.Graveyard = env.TorchGod = false;
            Region(p, pos, 0, out int lx, out int hx, out int ly, out int hy);
            FurnitureGrid.TryGet(g, out FurnitureGrid f);
            float roomH = g.Height * 10f;
            for (int i = Mathf.Max(0, lx); i <= Mathf.Min(g.Width - 1, hx); i++)
                for (int j = Mathf.Max(0, ly); j <= Mathf.Min(g.Height - 1, hy); j++)
                {
                    int t = f?.TileAt(i, j) ?? -1;
                    if (t >= 0)
                    {
                        env.SetAdjTile(t);
                        if (TileProps.WaterTiles.Contains(t)) env.Water = true;
                    }
                    if (!env.Water && !g.Solid(i, g.Height - 1 - j) && room.PointSubmerged(new Vector2(i * 10f + 5f, roomH - j * 10f - 10f * (1f - 200f / 255f))))
                        env.Water = true;
                }
        }

        internal static bool IsFurniture(ItemDef d)
        {
            if (d.Place == null || d.CreateTile < 0) return false;
            TileProps t = TileProps.Get(d.CreateTile);
            return t == null || t.FrameImportant || !t.Solid;
        }

        internal static string TryPlace(Room room, ItemDef def, int i, int j, int dir, Rect playerBox)
        {
            FineGrid g = FineGrid.For(room);
            if (g.Locked && System.Array.IndexOf(g.LockAllowedTiles, def.CreateTile) < 0) return "boss arena";
            FurnitureGrid f = FurnitureGrid.For(g);
            string why = f.CanPlace(def, i, j, dir, out int x0, out int y0, out int fx, out Placement p);
            if (why != null) return why;
            for (int x = x0; x < x0 + p.W; x++)
                for (int y = y0; y < y0 + p.H; y++)
                {
                    if (g.NearDen(x, g.Height - 1 - y)) return "near a den";
                    if (City.CityDecor.Footprint(room, x >> 1, (g.Height - 1 - y) >> 1)) return "protected";
                }
            TileProps tp = TileProps.Get(def.CreateTile);
            if (tp != null && tp.Solid && !tp.SolidTop && new Rect(x0 * TerraTiles.Tile, y0 * TerraTiles.Tile, p.W * TerraTiles.Tile, p.H * TerraTiles.Tile).Overlaps(playerBox)) return "overlaps player";
            PlacedObject o = f.Place(def, p, x0, y0, fx);
            Attach(room, g, f, o);
            Edited?.Invoke(room, o, true);
            return null;
        }

        internal static event System.Action<Room, PlacedObject, bool> Edited;

        internal static void Restore(Room room, int item, int x0, int y0, int frameX, int frameY, int door, string chest = null, string text = null)
        {
            ItemDef def = ItemDef.Get(item);
            if (def?.Place == null) return;
            FineGrid g = FineGrid.For(room);
            FurnitureGrid f = FurnitureGrid.For(g);
            PlacedObject o = f.Place(def, f.FittingVariant(def, x0, y0), x0, y0, frameX);
            o.FrameY = frameY;
            if (door != 0) f.ToggleDoor(o, door);
            if (o.Items != null) o.Items = Chests.Decode(chest, out o.Name);
            if(o.Tile==55)o.Name=text??"";
            Attach(room, g, f, o);
        }

        private static void Attach(Room room, FineGrid g, FurnitureGrid f, PlacedObject o)
        {
            Relight(room, g, o);
            FurnitureGlow.Attach(room, g, o);
            ConstructionUnits.Furniture(room,g,f,o);
            FurnitureView.Ensure(room, f);
        }

        private static void Relight(Room room, FineGrid g, PlacedObject o)
        {
            Vector3 c = BuildingItems.LightFor(o);
            float max = Mathf.Max(c.x, Mathf.Max(c.y, c.z));
            if (max <= 0f)
            {
                o.Light?.Destroy();
                o.Light = null;
                return;
            }
            var col = new Color(c.x / Mathf.Max(1f, max), c.y / Mathf.Max(1f, max), c.z / Mathf.Max(1f, max));
            float rad = 130f * TerraLights.Radius(max) / TerraLights.Radius(1f);
            if (o.Light == null)
            {
                Vector2 at = new Vector2((o.X + o.W * 0.5f) * 10f, g.Height * 10f - (o.Y + o.H * 0.5f) * 10f);
                // 只受一半房间暗度影响，亮房间里也看得出灯光
                o.Light = new LightSource(at, false, col, null) { setRad = rad, setAlpha = 1f, affectedByPaletteDarkness = 0.5f };
                room.AddObject(o.Light);
            }
            o.Light.color = col;
            o.Light.setRad = rad;
        }

        internal static PlacedObject At(Room room, int i, int j) =>
            FurnitureGrid.TryGet(FineGrid.For(room), out FurnitureGrid f) ? f.At(i, j) : null;

        internal static bool Supports(Room room, int i, int j)
        {
            PlacedObject o = At(room, i, j - 1);
            return o != null && o.Y + o.H == j && Placement.Has(o.P.Bottom);
        }

        internal static bool BlocksKill(Room room, int i, int j)
        {
            PlacedObject o = At(room, i, j - 1);
            return o != null && o.Y + o.H == j && Chests.IsContainer(o.Tile);
        }

        internal static void Break(Room room, PlacedObject o)
        {
            if (Chests.HasItems(o)) return;
            ConstructionUnits.Break(room,o);
        }

        internal static void Remove(Room room, PlacedObject o)
        {
            FineGrid g = FineGrid.For(room);
            FurnitureGrid.For(g).Remove(o);
            Edited?.Invoke(room, o, false);
        }

        private static void SceneBuffs(Player p, FineGrid g, Vector2 pos)
        {
            if (!FurnitureGrid.TryGet(g, out FurnitureGrid f) || f.Objects.Count == 0) return;
            int ci = (int)((pos.x + TerraScale.PlayerW * 0.5f) / TerraTiles.Tile), cj = (int)((pos.y + TerraScale.PlayerH * 0.5f) / TerraTiles.Tile);
            int lx = ci - SceneScanW / 2, ly = cj - SceneScanH / 2, hx = lx + SceneScanW, hy = ly + SceneScanH;
            bool heart = false;
            foreach (PlacedObject o in f.Objects)
            {
                if (o.X + o.W <= lx || o.X >= hx || o.Y + o.H <= ly || o.Y >= hy) continue;
                if (o.Tile == 42) heart |= o.FrameY >= 324 && o.FrameY <= 358;
            }
            if (heart) PlayerBuffs.For(p).Add(89, 2);
        }

        internal static bool Hovering(Player p, Vector2 mouseRoom) => Under(p, mouseRoom, out int j, out bool reach) is PlacedObject o && reach && Interactive(o, j);

        internal static PlacedObject Under(Player p, Vector2 mouseRoom, out int j, out bool reach)
        {
            FineGrid g = FineGrid.For(p.room);
            float roomH = g.Height * 10f;
            int i = Mathf.FloorToInt(mouseRoom.x / 10f);
            j = Mathf.FloorToInt((roomH - mouseRoom.y) / 10f);
            reach = false;
            PlacedObject o = FurnitureGrid.TryGet(g, out FurnitureGrid f) ? f.At(i, j) : null;
            if (o == null) return null;
            Vector2 pos = new TerraTiles(g).ToTerra(TerraPlayerState.For(p).Feet, TerraScale.PlayerW, TerraScale.PlayerH);
            Region(p, pos, 0, out int lx, out int hx, out int ly, out int hy);
            reach = i >= lx && i <= hx && j >= ly && j <= hy;
            return o;
        }

        private static bool Interactive(PlacedObject o, int j) => Chests.Opens(o, j) || Interactive(o.Tile);

        private static bool Interactive(int tile) => tile == 55 || tile == 10 || tile == 11 || tile == BedSleep.BedTile || TerraBody.IsSeat(tile);

        private static void TryInteract(Player p, FineGrid g, Vector2 pos)
        {
            RoomCamera cam = p.room.game.cameras[0];
            if (cam.room != p.room || !FurnitureGrid.TryGet(g, out FurnitureGrid f)) return;
            Vector2 m = TerraInput.MouseRoom(cam);
            float roomH = g.Height * 10f;
            int i = Mathf.FloorToInt(m.x / 10f), j = Mathf.FloorToInt((roomH - m.y) / 10f);
            Interact(p, f, f.At(i, j), i, j, pos);
        }

        internal static bool Interact(Player p, FurnitureGrid f, PlacedObject o, int i, int j, Vector2 pos)
        {
            if (o == null) return false;
            Region(p, pos, 0, out int lx, out int hx, out int ly, out int hy);
            if (i < lx || i > hx || j < ly || j > hy) return false;
            if(o.Tile==55){Signs.Open(p,o);return true;}
            if (o.Tile == BedSleep.BedTile)
            {
                BedSleep.Try(p, o);
                return true;
            }
            if (TerraBody.IsSeat(o.Tile)) return TerraBody.Of(p)?.SitDown(f, i, j) ?? false;
            if (Chests.Opens(o, j))
            {
                Chests.Toggle(p, o);
                return true;
            }
            if (o.Tile != 10 && o.Tile != 11) return OpenCraftingFilter(p, o.Tile);
            int hinge = o.DoorOpen > 0 ? o.X : o.X + 1;
            if (o.Tile == 11 && new Rect(hinge * TerraTiles.Tile, o.Y * TerraTiles.Tile, TerraTiles.Tile, 48f).Overlaps(new Rect(pos.x, pos.y, TerraScale.PlayerW, TerraScale.PlayerH))) return false;
            int dir = TerraPlayerState.For(p).Direction;
            if (!f.ToggleDoor(o, dir) && !(o.Tile == 10 && f.ToggleDoor(o, -dir))) return false;
            float roomH = f.Grid.Height * 10f;
            Audio.TerraSound.Play(o.Tile == 11 ? Audio.TerraSoundID.DoorOpen : Audio.TerraSoundID.DoorClosed, p.room, new Vector2(i * 10f, roomH - j * 10f));
            return true;
        }

        private static bool OpenCraftingFilter(Player p, int tile)
        {
            if (tile == 215 || tile == 207) return false;
            bool station = Recipe.IsStation(tile);
            if (!station && !TileProps.WaterTiles.Contains(tile)) return false;
            var f = new UI.RecipeFilter(tile, !station);
            if (TerraSettings.CraftingModern) UI.CraftingWindow.OpenCloseFilter(f);
            else UI.CraftingPanel.ClassicOpenCloseFilter(PlayerInventory.For(p), f);
            return true;
        }

        private static void AutoDoors(Player p, FurnitureGrid f, Vector2 pos)
        {
            List<PlacedObject> opened = AutoOpened.GetValue(p, x => new List<PlacedObject>());
            var box = new Rect(pos.x, pos.y, TerraScale.PlayerW, TerraScale.PlayerH);
            float roomH = f.Grid.Height * 10f;
            for (int k = opened.Count - 1; k >= 0; k--)
            {
                PlacedObject o = opened[k];
                int hinge = o.DoorOpen > 0 ? o.X : o.X + 1;
                bool live = o.Tile == 11 && f.Objects.Contains(o);
                if (live && new Rect(hinge * 16f - 1f, o.Y * 16f, 18f, 48f).Overlaps(box)) continue;
                opened.RemoveAt(k);
                if (live && f.ToggleDoor(o, 0)) Audio.TerraSound.Play(Audio.TerraSoundID.DoorClosed, p.room, new Vector2(hinge * 10f, roomH - o.Y * 10f));
            }
            int dir = (TerraInput.IsHeld(TerraAction.Right) ? 1 : 0) - (TerraInput.IsHeld(TerraAction.Left) ? 1 : 0);
            if (dir == 0 || PlayerStats.Of(p).CCed) return;
            float v = dir + TerraPlayerState.For(p).Vel.x / (TerraScale.Px * TerraScale.FramesPerTick);
            var hit = new Rect(pos.x + Mathf.Sign(v) * Mathf.Ceil(Mathf.Abs(v)), pos.y + 1f, TerraScale.PlayerW, TerraScale.PlayerH - 2f);
            foreach (PlacedObject o in f.Objects)
            {
                if (o.Tile != 10) continue;
                var door = new Rect(o.X * TerraTiles.Tile, o.Y * TerraTiles.Tile, TerraTiles.Tile, 64f);
                if (!door.Overlaps(hit) || hit.yMin < door.yMin || hit.yMax > door.yMax) continue;
                if (!f.ToggleDoor(o, dir) && !f.ToggleDoor(o, -dir)) continue;
                opened.Add(o);
                Audio.TerraSound.Play(Audio.TerraSoundID.DoorOpen, p.room, new Vector2(o.X * 10f, roomH - o.Y * 10f));
                break;
            }
        }
    }
}
