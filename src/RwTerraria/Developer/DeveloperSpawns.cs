using System.Collections.Generic;
using RWCustom;
using RwTerraria.Bosses;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Developer
{
    internal static class DeveloperSpawns
    {
        private static readonly HashSet<AbstractCreature> Spawned = new HashSet<AbstractCreature>();
        private static readonly Dictionary<AbstractCreature, AbstractCreature> Parents = new Dictionary<AbstractCreature, AbstractCreature>();
        internal static int Count => Spawned.Count;
        internal static void Enable()
        {
            TerraCreature.NpcSpawned += (parent, child) =>
            {
                if (!Spawned.Contains(parent.abstractCreature)) return;
                Spawned.Add(child); Parents[child] = parent.abstractCreature; child.saveCreature = false;
            };
        }
        internal static AbstractCreature Selected { get; private set; }
        internal static void Reset() { Spawned.Clear(); Parents.Clear(); Selected = null; }
        internal static void Prune()
        {
            Spawned.RemoveWhere(ac => ac.slatedForDeletion);
            var expired = new List<AbstractCreature>();
            foreach (var pair in Parents) if (pair.Key.slatedForDeletion) expired.Add(pair.Key);
            foreach (AbstractCreature ac in expired) Parents.Remove(ac);
            if (Selected?.slatedForDeletion == true) Selected = null;
        }

        internal static string Boss(Player p, MonsterCatalog.Entry e)
        {
            if (DeveloperTravel.Busy) return Lang.Get("developer.travel.busy");
            string unavailable = e.Unavailable(p?.room?.game);
            if (unavailable != null) return Lang.Get("availability." + unavailable);
            if (e.Arena)
            {
                BossDef def = BossDirector.Def(e.Boss);
                return DeveloperTravel.Go(p, def.Region, def.Room, null, e.Boss);
            }
            if (BossDirector.EndsRoam(p.room) || !BossDirector.Def(e.Boss).InRegion(p.room.world.region?.name))
                return Lang.Get("developer.monsters.bossUnavailable");
            BossDirector.Restart(p.room.game, e.Boss);
            return BossDirector.SummonNow(e.Boss, p) ? null : Lang.Get("developer.monsters.bossUnavailable");
        }

        internal static string Place(Player p, MonsterCatalog.Entry e, Vector2 position)
        {
            Room room = p.room;
            if (p.dead || p.inShortcut || !room.readyForAI) return Lang.Get("developer.monsters.waitRoom");
            string unavailable = e.Unavailable(room.game);
            if (unavailable != null) return Lang.Get("availability." + unavailable);
            IntVector2 tile = room.GetTilePosition(position);
            tile.x = Mathf.Clamp(tile.x, 1, room.TileWidth - 2);
            tile.y = Mathf.Clamp(tile.y, 1, room.TileHeight - 2);
            WorldCoordinate at = room.GetWorldCoordinate(tile);
            if (e.FixedSpot)
            {
                int node = -1; float distance = float.MaxValue;
                for (int i = 0; i < room.abstractRoom.nodes.Length; i++)
                {
                    if (room.abstractRoom.nodes[i].type != AbstractRoomNode.Type.Den) continue;
                    float d = Vector2.Distance(room.MiddleOfTile(room.LocalCoordinateOfNode(i).Tile), position);
                    if (d < distance) { distance = d; node = i; }
                }
                if (node < 0) return Lang.Get("developer.monsters.noDen");
                at = room.LocalCoordinateOfNode(node); at.abstractNode = node;
            }
            else if (room.GetTile(tile).Solid) return Lang.Get("developer.monsters.noSpace");
            AbstractCreature ac = Monsters.Create(e.Id, room.world, at, room.game.GetNewID());
            if (ac == null) return Lang.Get("developer.monsters.unavailable");
            ac.saveCreature = false;
            room.abstractRoom.AddEntity(ac);
            ac.setCustomFlags();
            Spawned.Add(ac);
            try { ac.RealizeInRoom(); }
            catch { Remove(ac); throw; }
            Selected = ac;
            return null;
        }

        internal static void Select(Room room, Vector2 position)
        {
            Selected = null;
            float best = 60f;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                if (Protected(ac) || ac.realizedCreature == null) continue;
                foreach (BodyChunk chunk in ac.realizedCreature.bodyChunks)
                {
                    float d = Vector2.Distance(chunk.pos, position) - chunk.rad;
                    if (d < best) { best = d; Selected = ac; }
                }
            }
        }

        internal static void RemoveSelected()
        {
            if (Selected == null) return;
            Remove(Selected);
            Selected = null;
        }

        internal static void Clear(Room room, bool onlySpawned)
        {
            var targets = new HashSet<AbstractCreature>();
            if (onlySpawned) targets.UnionWith(Spawned);
            else
            {
                targets.UnionWith(room.abstractRoom.creatures);
                foreach (AbstractWorldEntity entity in room.abstractRoom.entitiesInDens)
                    if (entity is AbstractCreature ac) targets.Add(ac);
                foreach (List<PhysicalObject> layer in room.physicalObjects)
                    foreach (PhysicalObject obj in layer) if (obj is Creature c) targets.Add(c.abstractCreature);
                ShortcutHandler sh = room.game.shortcuts;
                foreach (ShortcutHandler.Vessel vessel in sh.transportVessels) if (vessel.room == room.abstractRoom && vessel.creature != null) targets.Add(vessel.creature.abstractCreature);
                foreach (ShortcutHandler.Vessel vessel in sh.borderTravelVessels) if (vessel.room == room.abstractRoom && vessel.creature != null) targets.Add(vessel.creature.abstractCreature);
                foreach (ShortcutHandler.Vessel vessel in sh.betweenRoomsWaitingLobby) if (vessel.room == room.abstractRoom && vessel.creature != null) targets.Add(vessel.creature.abstractCreature);
            }
            foreach (AbstractCreature ac in targets) if (!Protected(ac)) Remove(ac);
        }

        private static bool Protected(AbstractCreature ac) => ac == null || ac.world.game.Players.Contains(ac);

        private static void Remove(AbstractCreature ac)
        {
            if (Protected(ac)) return;
            if (ac.slatedForDeletion) { Spawned.Remove(ac); Parents.Remove(ac); return; }
            var children = new List<AbstractCreature>();
            foreach (var pair in Parents) if (pair.Value == ac) children.Add(pair.Key);
            foreach (AbstractCreature child in children) Remove(child);
            Parents.Remove(ac);
            foreach (AbstractCreature player in ac.world.game.Players)
                if (player.realizedCreature is Player p && Projectiles.ProjectileHost.TryGet(p, out Projectiles.ProjectileHost host))
                    host.DiscardHostile(ac);
            // Let the director dispose its own encounter; deleting just the body would count as a victory.
            if (ac.realizedCreature is Creature body && BossDirector.IsBody(body))
                foreach (BossDef def in BossDirector.Defs)
                    if (BossDirector.Get(def.Id)?.Body == body) { BossDirector.Restart(ac.world.game, def.Id, false); return; }
            ShortcutHandler sh = ac.world.game.shortcuts;
            sh.transportVessels.RemoveAll(v => v.creature?.abstractCreature == ac);
            sh.borderTravelVessels.RemoveAll(v => v.creature?.abstractCreature == ac);
            sh.betweenRoomsWaitingLobby.RemoveAll(v => v.creature?.abstractCreature == ac);
            ac.realizedCreature?.LoseAllGrasps();
            ac.realizedCreature?.Destroy();
            ac.Room?.RemoveEntity(ac);
            ac.Destroy();
            Spawned.Remove(ac);
        }
    }
}
