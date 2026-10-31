using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 合成站与家具：放置、一镐拆回、右键开关门与增益站、失去支撑掉落；每 tick 算附近的站和水，以及泰拉场景增益（篝火、心灯等）。
    internal static class Stations
    {
        private const int SceneScanW = 169, SceneScanH = 124;

        private static readonly ConditionalWeakTable<Player, CraftEnv> Envs = new ConditionalWeakTable<Player, CraftEnv>();
        private static readonly HashSet<FineGrid> Dirty = new HashSet<FineGrid>();

        internal static CraftEnv Env(Player p) => Envs.GetValue(p, x => new CraftEnv());

        internal static void Enable()
        {
            // 联机套用别人的地形改动时不查：失去支撑的家具由改地形的人打掉并同步
            FineGrid.TileChanged += (g, tx, ty) => { if (!Online.OnlineModule.Applying && FurnitureGrid.TryGet(g, out _)) Dirty.Add(g); };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (TerraBody.Of(self) == null || self.room == null || self.dead) return;
                FineGrid g = FineGrid.For(self.room);
                if (Dirty.Remove(g)) DropUnsupported(self.room, g);
                Vector2 pos = new TerraTiles(g).ToTerra(TerraPlayerState.For(self).Feet, TerraScale.PlayerW, TerraScale.PlayerH);
                AdjTiles(self, g, pos, Env(self));
                SceneBuffs(self, g, pos);
                if (TerraInput.Pressed(TerraAction.Interact) && !TerraInput.UiCapturesMouse && !PlayerStats.Of(self).CCed
                    && !RwPickup.TakesRightClick(self, TerraInput.MouseRoom(self.room.game.cameras[0]))) TryInteract(self, g, pos);
            };
        }

        internal static void Region(Player p, Vector2 pos, int boost, out int lx, out int hx, out int ly, out int hy)
        {
            PlayerStats st = PlayerStats.Of(p);
            int x = st.TileRangeX + boost, y = st.TileRangeY + boost;
            lx = (int)(pos.x / 16f) - x;
            hx = Mathf.CeilToInt((pos.x + TerraScale.PlayerW) / 16f) - 1 + x;
            ly = (int)(pos.y / 16f) - y;
            hy = Mathf.CeilToInt((pos.y + TerraScale.PlayerH) / 16f) - 1 + y;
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

        internal static string TryPlace(Room room, ItemDef def, int i, int j, Rect playerBox)
        {
            FineGrid g = FineGrid.For(room);
            if (g.Locked && System.Array.IndexOf(g.LockAllowedTiles, def.CreateTile) < 0) return "boss arena";
            FurnitureGrid f = FurnitureGrid.For(g);
            string why = f.CanPlace(def, i, j, out int x0, out int y0, out int fx);
            if (why != null) return why;
            for (int x = x0; x < x0 + def.Place.W; x++)
                for (int y = y0; y < y0 + def.Place.H; y++)
                    if (g.NearDen(x, g.Height - 1 - y)) return "near a den";
            TileProps tp = TileProps.Get(def.CreateTile);
            if (tp != null && tp.Solid && !tp.SolidTop && new Rect(x0 * 16f, y0 * 16f, def.Place.W * 16f, def.Place.H * 16f).Overlaps(playerBox)) return "overlaps player";
            PlacedObject o = f.Place(def, x0, y0, fx);
            Attach(room, g, f, o);
            Edited?.Invoke(room, o, true);
            AutoTest.Runner.Trace($"placed furniture {def.Type} tile {def.CreateTile} at ({x0},{y0}) {o.W}x{o.H} frame ({o.FrameX},{o.FrameY})");
            return null;
        }

        /// <summary>玩家放下（true）或打掉（false）一件家具；读档恢复不算。</summary>
        internal static event System.Action<Room, PlacedObject, bool> Edited;

        internal static void Restore(Room room, int item, int x0, int y0, int frameX, int frameY, int door)
        {
            ItemDef def = ItemDef.Get(item);
            if (def?.Place == null) return;
            FineGrid g = FineGrid.For(room);
            FurnitureGrid f = FurnitureGrid.For(g);
            PlacedObject o = f.Place(def, x0, y0, frameX);
            o.FrameY = frameY;
            if (door != 0) f.ToggleDoor(o, door);
            Attach(room, g, f, o);
        }

        private static void Attach(Room room, FineGrid g, FurnitureGrid f, PlacedObject o)
        {
            if (o.Tile == 4)
            {
                float roomH = g.Height * 10f;
                o.Light = new LightSource(new Vector2(o.X * 10f + 5f, roomH - o.Y * 10f - 3f), false, new Color(1f, 0.95f, 0.8f), null) { setRad = 130f, setAlpha = 1f };
                room.AddObject(o.Light);
            }
            FurnitureView.Ensure(room, f);
        }

        internal static PlacedObject At(Room room, int i, int j) =>
            FurnitureGrid.TryGet(FineGrid.For(room), out FurnitureGrid f) ? f.At(i, j) : null;

        internal static bool Supports(Room room, int i, int j)
        {
            PlacedObject o = At(room, i, j - 1);
            return o != null && o.Y + o.H == j && Placement.Has(o.P.Bottom);
        }

        internal static void Break(Room room, PlacedObject o)
        {
            FineGrid g = FineGrid.For(room);
            FurnitureGrid.For(g).Remove(o);
            Edited?.Invoke(room, o, false);
            Vector2 center = new Vector2((o.X + o.W * 0.5f) * 16f, (o.Y + o.H * 0.5f) * 16f);
            WorldItem.Spawn(room, center, o.Item, 1);
            AutoTest.Runner.Trace($"broke furniture {o.Item} tile {o.Tile} at ({o.X},{o.Y}) -> drop {o.Item}");
        }

        private static void DropUnsupported(Room room, FineGrid g)
        {
            if (!FurnitureGrid.TryGet(g, out FurnitureGrid f)) return;
            foreach (PlacedObject o in f.Unsupported()) Break(room, o);
        }

        private static void SceneBuffs(Player p, FineGrid g, Vector2 pos)
        {
            if (!FurnitureGrid.TryGet(g, out FurnitureGrid f) || f.Objects.Count == 0) return;
            int ci = (int)((pos.x + TerraScale.PlayerW * 0.5f) / 16f), cj = (int)((pos.y + TerraScale.PlayerH * 0.5f) / 16f);
            int lx = ci - SceneScanW / 2, ly = cj - SceneScanH / 2, hx = lx + SceneScanW, hy = ly + SceneScanH;
            bool campfire = false, heart = false;
            foreach (PlacedObject o in f.Objects)
            {
                if (o.X + o.W <= lx || o.X >= hx || o.Y + o.H <= ly || o.Y >= hy) continue;
                switch (o.Tile)
                {
                    case 215: campfire |= o.FrameY < 36; break;
                    case 405: campfire |= o.FrameX < 54; break;
                    case 42: heart |= o.FrameY >= 324 && o.FrameY <= 358; break;
                }
            }
            PlayerBuffs b = PlayerBuffs.For(p);
            if (campfire) b.Add(87, 2);
            if (heart) b.Add(89, 2);
        }

        private static int StationBuff(int tile, out int frames, out int sound)
        {
            frames = 108000;
            sound = 4;
            switch (tile)
            {
                case 125: return 29;
                case 377: sound = 37; return 159;
                case 354: return 150;
                case 287: sound = 149; return 93;
            }
            return 0;
        }

        internal static bool Hovering(Player p, Vector2 mouseRoom)
        {
            FineGrid g = FineGrid.For(p.room);
            if (!FurnitureGrid.TryGet(g, out FurnitureGrid f)) return false;
            float roomH = g.Height * 10f;
            int i = Mathf.FloorToInt(mouseRoom.x / 10f), j = Mathf.FloorToInt((roomH - mouseRoom.y) / 10f);
            PlacedObject o = f.At(i, j);
            if (o == null || (o.Tile != 10 && o.Tile != 11 && StationBuff(o.Tile, out _, out _) == 0)) return false;
            Vector2 pos = new TerraTiles(g).ToTerra(TerraPlayerState.For(p).Feet, TerraScale.PlayerW, TerraScale.PlayerH);
            Region(p, pos, 0, out int lx, out int hx, out int ly, out int hy);
            return i >= lx && i <= hx && j >= ly && j <= hy;
        }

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
            int buff = StationBuff(o.Tile, out int frames, out int sound);
            if (buff > 0)
            {
                PlayerBuffs.For(p).Add(buff, frames);
                PlayerStats.Invalidate(p);
                Audio.TerraSound.Play(Audio.TerraSoundID.ItemN(sound), p.room, p.mainBodyChunk.pos);
                AutoTest.Runner.Trace($"station {o.Tile} at ({o.X},{o.Y}) -> buff {buff}");
                return true;
            }
            if (o.Tile != 10 && o.Tile != 11) return false;
            int hinge = o.DoorOpen > 0 ? o.X : o.X + 1;
            if (o.Tile == 11 && new Rect(hinge * 16f, o.Y * 16f, 16f, 48f).Overlaps(new Rect(pos.x, pos.y, TerraScale.PlayerW, TerraScale.PlayerH))) return false;
            int dir = TerraPlayerState.For(p).Direction;
            if (!f.ToggleDoor(o, dir) && !(o.Tile == 10 && f.ToggleDoor(o, -dir))) return false;
            float roomH = FineGrid.For(p.room).Height * 10f;
            Audio.TerraSound.Play(o.Tile == 11 ? Audio.TerraSoundID.DoorOpen : Audio.TerraSoundID.DoorClosed, p.room, new Vector2(i * 10f, roomH - j * 10f));
            AutoTest.Runner.Trace($"door {(o.Tile == 11 ? "opened" : "closed")} at ({o.X},{o.Y})");
            return true;
        }
    }
}
