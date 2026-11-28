using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.City;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    internal static class CitySteps
    {
        internal static void Register()
        {
            Steps.Register("scavLike", a =>
            {
                Player p = Runner.Player;
                var id = new CreatureCommunities.CommunityID(a.Str("community", "Scavengers"), false);
                p.room.game.session.creatureCommunities.SetLikeOfPlayer(id, p.room.world.RegionNumber, p.playerState.playerNumber, a.Float("value", 0f));
                Runner.Write($"scavLike {id}: {a.Float("value", 0f)}");
                return () => true;
            });

            Steps.Register("building", a =>
            {
                Room room = Runner.Room;
                IntVector2 tile = a.Has("tile") ? a.Tile("tile") : room.GetTilePosition(Runner.Player.mainBodyChunk.pos) + (a.Has("offset") ? a.Tile("offset") : new IntVector2(0, 0));
                var b = new BuildingItem { Kind = a.Str("kind", "stall"), X = tile.x, Y = tile.y, Variant = a.Int("variant", 0), Flip = a.Bool("flip") };
                if (Array.IndexOf(Buildings.Kinds, b.Kind) < 0) { Runner.Fail($"building: unknown kind '{b.Kind}'"); return () => true; }
                b.W = Buildings.ClampW(b.Kind, a.Int("w", 0));
                CityDecor.Add(room, b);
                string anchors = string.Join(" ", b.Anchors.ConvertAll(x => $"{x.Role}@({x.Tile.x},{x.Tile.y})").ToArray());
                Runner.Write($"building {b.Kind} at {tile} w {b.W} variant {b.Variant} flip {b.Flip} tier {Settlement.TierOf(b.Kind)}: {b.Decor.Count} decor, anchors {anchors}");
                if (a.Has("built") && a.Bool("built") != CityDecor.For(room).Built.Contains(b)) Runner.Fail($"building {b.Kind} at {tile}: expected built {a.Bool("built")}");
                return () => true;
            });


            Steps.Register("residents", a =>
            {
                Room room = Runner.Room;
                int ticks = a.Int("ticks", 0), max = a.Int("maxDist", -1), t = 0;
                void Clear()
                {
                    foreach (AbstractCreature ac in new List<AbstractCreature>(room.abstractRoom.creatures))
                        if (!(ac.abstractAI is ScavengerAbstractAI)) Developer.DeveloperSpawns.Remove(ac);
                }
                if (a.Bool("clear")) Clear();
                if (a.Bool("fill")) Runner.Write($"residents: filled {Residents.Fill(room)}");
                return () =>
                {
                    if (t++ < ticks) { if (a.Bool("clear")) Clear(); return false; }
                    foreach (Residents.Post p in Residents.Posts(room))
                    {
                        if (!(p.Who?.realizedCreature is Scavenger s))
                        {
                            Runner.Write($"resident {p.Role}@{p.Tile}: empty");
                            if (max >= 0) Runner.Fail($"residents: {p.Role}@{p.Tile} is empty");
                            continue;
                        }
                        IntVector2 at = room.GetTilePosition(s.mainBodyChunk.pos);
                        int dist = Mathf.Max(Mathf.Abs(at.x - p.Tile.x), Mathf.Abs(at.y - p.Tile.y));
                        var ai = p.Who.abstractAI as ScavengerAbstractAI;
                        Runner.Write($"resident {p.Role}@{p.Tile}: {p.Who.creatureTemplate.type} at {at} dist {dist} room {s.room?.abstractRoom.name ?? "none"} behavior {s.AI.behavior} mission {ai?.squad?.missionType} anim {s.animation?.id?.value ?? "-"}");
                        if (max >= 0 && (s.room != room || dist > max)) Runner.Fail($"residents: {p.Role}@{p.Tile} is {dist} tiles away in {s.room?.abstractRoom.name ?? "none"}");
                    }
                    foreach (AbstractCreature ac in Creatures.ScavengerSquads.In(room))
                        if (Residents.RoleOf(ac) == null && ac.realizedCreature is Scavenger s)
                            Runner.Write($"scavenger off duty: {ac.creatureTemplate.type} at {room.GetTilePosition(s.mainBodyChunk.pos)} behavior {s.AI.behavior} mission {(ac.abstractAI as ScavengerAbstractAI)?.squad?.missionType}");
                    return true;
                };
            });

            Steps.Register("stairProbe", a => () =>
            {
                Room room = Runner.Room;
                CreatureTemplate scav = StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Scavenger);
                IntVector2 from = a.Tile("from"), to = a.Tile("to");
                var seen = new HashSet<IntVector2> { from };
                var open = new Queue<IntVector2>(seen);
                while (open.Count > 0)
                {
                    IntVector2 t = open.Dequeue();
                    foreach (MovementConnection m in room.aimap.getAItile(t.x, t.y).outgoingPaths)
                    {
                        var dest = new IntVector2(m.destinationCoord.x, m.destinationCoord.y);
                        if (scav.ConnectionResistance(m.type).Allowed && room.aimap.TileAccessibleToCreature(dest.x, dest.y, scav) && seen.Add(dest)) open.Enqueue(dest);
                    }
                }
                Runner.Write($"stairProbe scav {from} -> {to}: {seen.Contains(to)}, reached {seen.Count} tiles");
                return true;
            });

            Steps.Register("cityPaths", a => () =>
            {
                Room room = Runner.Room;
                CreatureTemplate scav = StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Scavenger);
                var edges = new List<object>();
                for (int x = 0; x < room.TileWidth; x++)
                    for (int y = 0; y < room.TileHeight; y++)
                        foreach (MovementConnection m in room.aimap.getAItile(x, y).outgoingPaths)
                            if (room.aimap.IsConnectionAllowedForCreature(m, scav))
                                edges.Add(new List<object> { x, y, m.destinationCoord.x, m.destinationCoord.y });
                var exits = new List<object>();
                foreach (ShortcutData sc in room.shortcuts)
                    if (sc.shortCutType == ShortcutData.Type.RoomExit && sc.destNode >= 0 && sc.destNode < room.abstractRoom.connections.Length && room.abstractRoom.connections[sc.destNode] > -1)
                        exits.Add(new List<object> { sc.StartTile.x, sc.StartTile.y });
                System.IO.File.WriteAllText(System.IO.Path.Combine(Runner.OutputDir, room.abstractRoom.name + ".paths.json"), Json.Serialize(new Dictionary<string, object> { ["exits"] = exits, ["edges"] = edges }));
                Runner.Write($"cityPaths {room.abstractRoom.name}: {edges.Count} edges, {exits.Count} live exits");
                return true;
            });

            // <房间>_<机位>.bin：逐像素显示深度（低 5 位，图外 255，第 7 位受光）。
            Steps.Register("cityFacts", a => () =>
            {
                Room room = Runner.Room;
                RoomCamera cam = room.game.cameras[0];
                string name = room.abstractRoom.name;
                int w = room.TileWidth, h = room.TileHeight;
                int pw = w * 20, ph = h * 20;
                CreatureTemplate scav = StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Scavenger);
                var tiles = new List<object>(w * h);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Room.Tile t = room.GetTile(x, y);
                        bool reach = room.aimap != null && room.aimap.TileAccessibleToCreature(x, y, scav);
                        tiles.Add((int)t.Terrain +(t.verticalBeam ? 16 : 0) + (t.horizontalBeam ? 32 : 0) + (t.wallbehind ? 64 : 0) + (reach ? 128 : 0));
                    }
                var pipes = new List<object>();
                foreach (ShortcutData s in room.shortcuts)
                    pipes.Add(new List<object> { s.shortCutType.value, s.StartTile.x, s.StartTile.y, s.DestTile.x, s.DestTile.y });
                var cams = new List<object>();
                foreach (Vector2 c in room.cameraPositions) cams.Add(new List<object> { c.x, c.y });
                Vector2 zero = TerraScale.RoomToScreen(cam, Vector2.zero);
                System.IO.File.WriteAllText(System.IO.Path.Combine(Runner.OutputDir, name + ".json"), Json.Serialize(new Dictionary<string, object>
                {
                    ["room"] = name, ["w"] = w, ["h"] = h, ["gravity"] = room.gravity, ["cams"] = cams, ["pipes"] = pipes, ["tiles"] = tiles,
                }));
                var depth = new byte[pw * ph];
                int shown = 0;
                for (int ry = 0; ry < ph; ry++)
                    for (int rx = 0; rx < pw; rx++)
                    {
                        byte v = 255;
                        if (WorldSys.LevelPainter.ShownPixel(cam, rx, ry) is Color32 p)
                        {
                            v = (byte)(WorldSys.LevelPixel.Depth(p) + (WorldSys.LevelPixel.Lit(p) ? 64 : 0));
                            shown++;
                        }
                        depth[ry * pw + rx] = v;
                    }
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Runner.OutputDir, $"{name}_{cam.currentCameraPosition}.bin"), depth);
                Runner.Write($"cityFacts {name} cam {cam.currentCameraPosition}: {w}x{h}, {shown} pixels shown, screen origin {zero.x:0},{zero.y:0}");
                if (shown == 0) Runner.Fail($"cityFacts: {name} cam {cam.currentCameraPosition} has no shown pixels");
                return true;
            });

            Steps.Register("mapStyle", a => () =>
            {
                TerraSettings.MapStyle = a.Int("value", 0);
                return true;
            });

            Steps.Register("decorStage", a =>
            {
                if (a.Bool("clear"))
                {
                    CityDecor.RoomDecor d = CityDecor.For(Runner.Room);
                    foreach (DecorItem i in d.Items.FindAll(x => x.Owner == null)) CityDecor.Remove(Runner.Room, i);
                    d.Buildings.Clear();
                }
                CityDecor.SetStage(Runner.Room, a.Int("stage", 0));
                Runner.Write($"decorStage {CityDecor.ShowStage}");
                return () => true;
            });
        }
    }
}
