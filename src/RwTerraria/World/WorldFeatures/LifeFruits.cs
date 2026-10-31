using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    internal sealed class LifeFruit
    {
        internal string Room;
        internal int Sx, Sy;
        internal LifeFruitView View;
    }

    // 生命果：株数、房间与落点按存档种子定，摘下后存下次结果的周期，未到该周期不结果。
    internal static class LifeFruits
    {
        internal const int Item = 1291, LifeStep = 5, LifeCap = 500;
        private const string NextFlag = "lifeFruit:", VoidFlag = "lifeFruitVoid:";

        private static readonly ConditionalWeakTable<Room, LifeFruit> InRoom = new ConditionalWeakTable<Room, LifeFruit>();

        internal static List<string> Rooms(World world)
        {
            string region = world?.region?.name;
            RainWorldGame game = world?.game;
            if (region == null || game == null) return new List<string>();
            int[] n = ContentDb.Ints(Stages.Region(region), "lifeFruits");
            if (n.Length != 2) return new List<string>();
            int count = new System.Random(WorldGen.Hash(WorldGen.Seed(game), region + ":fruitCount")).Next(n[0], n[1] + 1);
            return WorldGen.PickRooms(world, region + ":fruit", count, VoidFlag);
        }

        internal static bool Ripe(RainWorldGame game, string room)
        {
            string v = SaveFlags.Value(game, NextFlag + room);
            return v == null || !int.TryParse(v, out int cycle) || Stages.Cycle(game) >= cycle;
        }

        internal static LifeFruit In(Room room) => room != null && InRoom.TryGetValue(room, out LifeFruit f) ? f : null;

        internal static LifeFruit At(Room room, int sx, int sy)
        {
            LifeFruit f = In(room);
            return f != null && sx >= f.Sx && sx <= f.Sx + 1 && sy >= f.Sy && sy <= f.Sy + 1 ? f : null;
        }

        internal static void OnRoomLoaded(Room room)
        {
            if (!(room.game?.session is StoryGameSession) || Aftermath.Closed(room.game)) return;
            string name = room.abstractRoom.name;
            if (In(room) != null || !Ripe(room.game, name) || !Rooms(room.world).Contains(name)) return;
            IntVector2? spot = WorldGen.FindSpot(room, WorldGen.Hash(WorldGen.Seed(room.game), name + ":fruit"));
            if (!spot.HasValue)
            {
                SaveFlags.Set(room.game, VoidFlag + name);
                Log.Info($"life fruit: no spot in {name}, moved to the next room");
                return;
            }
            var f = new LifeFruit { Room = name, Sx = spot.Value.x * 2, Sy = spot.Value.y * 2 };
            InRoom.Add(room, f);
            f.View = new LifeFruitView(f);
            room.AddObject(f.View);
            Log.Info($"life fruit: {name} at tile {spot.Value}");
        }

        internal static void Break(Room room, LifeFruit f)
        {
            if (In(room) != f) return;
            InRoom.Remove(room);
            f.View?.Destroy();
            FineGrid g = FineGrid.For(room);
            WorldItem.Spawn(room, new Vector2((f.Sx + 1) * 16f, (g.Height - 1 - f.Sy) * 16f), Item, 1);
            LifeCrystals.KillSounds(room, f.Sx, f.Sy);
            int cycle = Stages.Cycle(room.game);
            int[] r = ContentDb.Ints(ContentDb.Game, "lifeFruitRegrow");
            int lo = r.Length == 2 ? r[0] : 2, hi = r.Length == 2 ? r[1] : 3;
            int next = cycle + new System.Random(WorldGen.Hash(WorldGen.Seed(room.game), f.Room + ":" + cycle)).Next(lo, hi + 1);
            SaveFlags.SetValue(room.game, NextFlag + f.Room, next.ToString());
            AutoTest.Runner.Trace($"life fruit picked in {f.Room} -> drop {Item}, ripe again at cycle {next}");
        }

        internal static bool CanUse(Player p)
        {
            int max = PlayerHealth.For(p).MaxLife;
            return max >= LifeCrystals.LifeCap && max < LifeCap;
        }

        internal static void Use(Player p)
        {
            PlayerHealth h = PlayerHealth.For(p);
            h.MaxLife = Mathf.Min(LifeCap, h.MaxLife + LifeStep);
            h.Heal(LifeStep);
            Saves.CharacterStore.Current.MaxLife = h.MaxLife;
            AutoTest.Runner.Trace($"life fruit used: max life {h.MaxLife}, life {h.Life}");
        }

        internal static void Tick(Player p)
        {
            if (p.room?.game == null) return;
            LifeFruit f = In(p.room);
            if (f == null) return;
            FineGrid g = FineGrid.For(p.room);
            if (!g.Solid(f.Sx, f.Sy - 1) && !g.Solid(f.Sx + 1, f.Sy - 1)) Break(p.room, f);
        }
    }

    internal sealed class LifeFruitView : CosmeticSprite
    {
        private readonly LifeFruit _f;
        private float _frames;

        internal LifeFruitView(LifeFruit f) { _f = f; }

        public override void Update(bool eu)
        {
            base.Update(eu);
            int before = (int)_frames;
            _frames += TerraScale.FramesPerTick;
            if (room == null || !Senses.Spelunker(room)) return;
            float roomH = FineGrid.For(room).Height * 10f;
            for (int f = before; f < (int)_frames; f++)
                for (int k = 0; k < 4; k++)
                    Senses.TreasureSparkle(room, TerraScale.ToTerra(new Vector2((_f.Sx + (k & 1)) * 10f, (_f.Sy + 2 - (k >> 1)) * 10f), roomH));
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[4];
            for (int i = 0; i < 4; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 1f, scale = TerraScale.Px };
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
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            Vector2 mid = new Vector2(_f.Sx * 10f + 10f, _f.Sy * 10f + 10f);
            float dark = room == null ? 0f : TerraLight.Darkness(room, mid);
            Color tint = Color.Lerp(Color.white, rCam.currentPalette.blackColor, Mathf.Min(0.6f, 0.5f * dark));
            if (room != null && Senses.Spelunker(room)) tint = Senses.Treasure(tint);
            for (int k = 0; k < 4; k++)
            {
                int col = k & 1, row = k >> 1;
                string el = Textures.Element("Images/Tiles_236", new RectInt(col * 18, row * 18, 16, 16));
                FSprite sp = sLeaser.sprites[k];
                if (el == null) { sp.isVisible = false; continue; }
                sp.element = Futile.atlasManager.GetElementWithName(el);
                sp.SetPosition(new Vector2((_f.Sx + col) * 10f, (_f.Sy + 2 - row) * 10f) - cam);
                sp.color = tint;
                sp.isVisible = true;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
