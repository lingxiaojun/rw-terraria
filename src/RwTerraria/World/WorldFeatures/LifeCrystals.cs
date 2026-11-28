using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    internal sealed class LifeCrystal
    {
        internal string Room;
        internal int Sx, Sy;
        internal LifeCrystalView View;
    }

    // 生命水晶：每区域按存档种子放一颗，挖掉或脚下地面没了即掉出物品。
    internal static class LifeCrystals
    {
        internal const int Item = 29, LifeStep = 20, LifeCap = 400, BaseLife = 100;
        private const string TakenFlag = "lifeCrystal:", VoidFlag = "lifeCrystalVoid:";

        private static readonly GameTable<Room, LifeCrystal> InRoom = new GameTable<Room, LifeCrystal>();

        internal static List<string> Rooms(World world)
        {
            string region = world?.region?.name;
            if (region == null || world.game == null) return new List<string>();
            return WorldGen.PickRooms(world, region, ContentDb.Int(Stages.Region(region), "lifeCrystals", 0), VoidFlag);
        }

        internal static bool Taken(RainWorldGame game, string room) => SaveFlags.Has(game, TakenFlag + room);

        internal static LifeCrystal In(Room room) => room != null && InRoom.TryGetValue(room, out LifeCrystal c) ? c : null;

        internal static LifeCrystal At(Room room, int sx, int sy)
        {
            LifeCrystal c = In(room);
            return c != null && sx >= c.Sx && sx <= c.Sx + 1 && sy >= c.Sy && sy <= c.Sy + 1 ? c : null;
        }

        internal static void OnRoomLoaded(Room room)
        {
            if (!(room.game?.session is StoryGameSession) || Aftermath.Closed(room.game)) return;
            string name = room.abstractRoom.name;
            if (In(room) != null || Taken(room.game, name) || !Rooms(room.world).Contains(name)) return;
            IntVector2? spot = WorldGen.FindSpot(room, WorldGen.Hash(WorldGen.Seed(room.game), name));
            if (!spot.HasValue)
            {
                SaveFlags.Set(room.game, VoidFlag + name);
                Log.Info($"life crystal: no spot in {name}, moved to the next room");
                return;
            }
            var c = new LifeCrystal { Room = name, Sx = spot.Value.x * 2, Sy = spot.Value.y * 2 };
            InRoom.Add(room, c);
            c.View = new LifeCrystalView(c);
            room.AddObject(c.View);
            Log.Info($"life crystal: {name} at tile {spot.Value}");
        }

        internal static void Break(Room room, LifeCrystal c)
        {
            if (In(room) != c) return;
            InRoom.Remove(room);
            c.View?.Destroy();
            FineGrid g = FineGrid.For(room);
            WorldItem.Spawn(room, new Vector2((c.Sx + 1) * TerraTiles.Tile, (g.Height - 1 - c.Sy) * TerraTiles.Tile), Item, 1);
            KillSounds(room, c.Sx, c.Sy);
            SaveFlags.Set(room.game, TakenFlag + c.Room);
        }

        internal static void TakenElsewhere(RainWorldGame game, string key)
        {
            if (!key.StartsWith(TakenFlag)) return;
            Room room = game.world?.GetAbstractRoom(key.Substring(TakenFlag.Length))?.realizedRoom;
            LifeCrystal c = In(room);
            if (c == null) return;
            InRoom.Remove(room);
            c.View?.Destroy();
        }

        internal static void KillSounds(Room room, int sx, int sy)
        {
            FineGrid g = FineGrid.For(room);
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                    Audio.TerraSound.Play(Audio.TerraSoundID.Dig, room, TerraScale.ToRoom(new Vector2((sx + i) * TerraTiles.Tile, (g.Height - 1 - (sy + j)) * TerraTiles.Tile), g.Height * 10f));
        }

        internal static bool CanUse(Player p) => PlayerHealth.For(p).MaxLife < LifeCap;

        internal static void Use(Player p)
        {
            PlayerHealth h = PlayerHealth.For(p);
            h.MaxLife = Mathf.Min(LifeCap, h.MaxLife + LifeStep);
            h.Heal(LifeStep);
            DamageNumber.OnPlayer(p, LifeStep.ToString(), DamageNumber.HealLife);
            Saves.CharacterStore.Current.MaxLife = h.MaxLife;
        }

        internal static void Tick(Player p)
        {
            if (p.room?.game == null) return;
            LifeCrystal c = In(p.room);
            if (c != null)
            {
                FineGrid g = FineGrid.For(p.room);
                if (!g.Solid(c.Sx, c.Sy - 1) && !g.Solid(c.Sx + 1, c.Sy - 1)) Break(p.room, c);
            }
        }
    }

    internal sealed class LifeCrystalView : CosmeticSprite
    {
        private readonly LifeCrystal _c;
        private LightSource _light;
        private float _frames;

        internal LifeCrystalView(LifeCrystal c) { _c = c; }

        public override void Update(bool eu)
        {
            base.Update(eu);
            int before = (int)_frames;
            _frames += Core.TerraScale.FramesPerTick;
            if (room != null && PlayerSys.Senses.Spelunker(room))
            {
                float roomH = WorldSys.FineGrid.For(room).Height * 10f;
                for (int f = before; f < (int)_frames; f++)
                    for (int k = 0; k < 4; k++)
                        PlayerSys.Senses.TreasureSparkle(room, Core.TerraScale.ToTerra(new Vector2((_c.Sx + (k & 1)) * 10f, (_c.Sy + 2 - (k >> 1)) * 10f), roomH));
            }
            if (_light == null && room != null)
            {
                _light = new LightSource(new Vector2(_c.Sx * 10f + 10f, _c.Sy * 10f + 10f), false, new Color(1f, 0.35f, 0.45f), this) { setRad = 70f, setAlpha = 0.6f };
                room.AddObject(_light);
            }
        }

        public override void Destroy()
        {
            _light?.Destroy();
            base.Destroy();
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[4];
            for (int i = 0; i < 4; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 1f, scale = Core.TerraScale.Px };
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
            int f = (int)(_frames / 6f) % 10;
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            Vector2 mid = new Vector2(_c.Sx * 10f + 10f, _c.Sy * 10f + 10f);
            float dark = room == null ? 0f : Core.TerraLight.Darkness(room, mid);
            Color tint = Color.Lerp(Color.white, rCam.currentPalette.blackColor, Mathf.Min(0.6f, 0.5f * dark));
            if (room != null && PlayerSys.Senses.Spelunker(room)) tint = PlayerSys.Senses.Treasure(tint);
            for (int k = 0; k < 4; k++)
            {
                int col = k & 1, row = k >> 1;
                string el = Core.Textures.Element("Images/Tiles_12", new RectInt(col * 18, f * 36 + row * 18, 16, 16));
                FSprite sp = sLeaser.sprites[k];
                if (el == null) { sp.isVisible = false; continue; }
                sp.element = Futile.atlasManager.GetElementWithName(el);
                sp.SetPosition(new Vector2((_c.Sx + col) * 10f, (_c.Sy + 2 - row) * 10f) - cam);
                sp.color = tint;
                sp.isVisible = true;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
