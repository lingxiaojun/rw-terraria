using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.WorldSys;

namespace RwTerraria.Bosses
{
    // 共用战斗场地规则：清场、巢穴占用、出入限制与挖放限制；战斗状态和进度由 BossDirector 提供。
    internal static class BossArena
    {
        internal static void Enable()
        {
            // 先于 Creature.Update 撤销进出房间的管道（出口、巢穴等），把本体与随从关在房间里；房内两头都在本房的管道照常走
            On.Creature.Update += (orig, self, eu) =>
            {
                if (self.enteringShortCut.HasValue && (BossDirector.IsBody(self) || BossDirector.IsMinion(self.abstractCreature)) && !InRoomPipe(self.room, self.enteringShortCut.Value)) self.enteringShortCut = null;
                orig(self, eu);
            };
            // 战斗中别的生物进不了 Boss 房
            On.ShortcutHandler.CreatureAllowedInRoom += (orig, self, crit, room) => !Barred(crit, room.abstractRoom) && orig(self, crit, room);
            // 本体与随从在 Boss 房是 Stay：雨世界按类型的那条也会把它们判成禁止，AI 就一直想迁出房间而不追玩家
            On.AbstractRoom.AttractionForCreature_AbstractCreature += (orig, self, crit) =>
                BossDirector.Arena(self)?.Body?.abstractCreature == crit || (BossDirector.Arena(self) != null && BossDirector.IsMinion(crit)) ? AbstractRoom.CreatureRoomAttraction.Stay
                : Barred(crit, self) ? AbstractRoom.CreatureRoomAttraction.Forbidden : orig(self, crit);
            On.AbstractRoom.AttractionForCreature_Type += (orig, self, tp) =>
                tp != CreatureTemplate.Type.Slugcat && tp != CreatureTemplate.Type.Overseer && tp != CreatureTemplate.Type.Fly && BossDirector.Arena(self) != null ? AbstractRoom.CreatureRoomAttraction.Forbidden : orig(self, tp);
        }

        private static bool InRoomPipe(Room room, RWCustom.IntVector2 entrance) =>
            room != null && room.GetTile(entrance).Terrain == Room.Tile.TerrainType.ShortcutEntrance && room.shortcutData(entrance).shortCutType == ShortcutData.Type.Normal;

        private static bool Barred(AbstractCreature c, AbstractRoom r) => c != null && BossDirector.Arena(r) != null && !Allowed(c);

        private static bool Allowed(AbstractCreature ac)
        {
            Creature c = ac.realizedCreature;
            CreatureTemplate.Type t = ac.creatureTemplate.type;
            return t == CreatureTemplate.Type.Slugcat || t == CreatureTemplate.Type.Overseer || t == CreatureTemplate.Type.Fly || (ac.state?.dead ?? false) || (c != null && (c.dead || BossDirector.IsBody(c) || HeldByPlayer(c))) || BossDirector.IsMinion(ac);
        }

        internal static void Guard(Boss b)
        {
            AbstractRoom ar = b.Room.abstractRoom;
            List<AbstractCreature> found = null;
            foreach (AbstractCreature ac in ar.creatures)
                if (!Allowed(ac) && !(ac.realizedCreature?.inShortcut ?? false)) (found ?? (found = new List<AbstractCreature>())).Add(ac);
            if (found == null) return;
            foreach (AbstractCreature ac in found)
            {
                if (ac.realizedCreature != null)
                {
                    ac.realizedCreature.LoseAllGrasps();
                    ac.realizedCreature.Destroy();
                }
                ar.RemoveEntity(ac);
                ac.Destroy();
                b.Note($"removed intruder {ac.creatureTemplate.type} from {ar.name}");
            }
        }

        internal static void ClaimDen(World world, BossDef d)
        {
            if (d.Den < 0 || world.region?.name != d.Region || world.spawners == null || BossDirector.Unavailable(world.game, d) != null) return;
            AbstractRoom ar = world.GetAbstractRoom(d.Room);
            if (ar == null) return;
            var ids = new HashSet<int>();
            foreach (World.CreatureSpawner s in world.spawners)
                if (s.den.room == ar.index && s.den.abstractNode == d.Den) ids.Add(s.SpawnerID);
            if (ids.Count == 0) return;
            var rooms = new List<AbstractRoom>(world.abstractRooms);
            if (world.offScreenDen != null && !rooms.Contains(world.offScreenDen)) rooms.Add(world.offScreenDen);
            int n = 0;
            foreach (AbstractRoom r in rooms)
            {
                var found = new List<AbstractCreature>();
                foreach (AbstractCreature ac in r.creatures) if (ids.Contains(ac.ID.spawner) && ac.realizedCreature == null) found.Add(ac);
                foreach (AbstractWorldEntity e in r.entitiesInDens) if (e is AbstractCreature ac && ids.Contains(ac.ID.spawner) && ac.realizedCreature == null) found.Add(ac);
                foreach (AbstractCreature ac in found)
                {
                    r.RemoveEntity(ac);
                    ac.Destroy();
                    n++;
                }
            }
            Log.Info($"boss {d.Id}: den {d.Den} of {d.Room} claimed (spawners {string.Join(",", new List<int>(ids).ConvertAll(i => i.ToString()).ToArray())}), removed {n} creatures");
        }

        internal static void ClearRoom(Room room, Boss b)
        {
            AbstractRoom ar = room.abstractRoom;
            var victims = new List<AbstractCreature>();
            foreach (AbstractCreature ac in ar.creatures) victims.Add(ac);
            foreach (AbstractWorldEntity e in ar.entitiesInDens)
                if (e is AbstractCreature ac) victims.Add(ac);
            int n = 0;
            foreach (AbstractCreature ac in victims)
            {
                Creature c = ac.realizedCreature;
                if (ac.creatureTemplate.type == CreatureTemplate.Type.Slugcat || ac.creatureTemplate.type == CreatureTemplate.Type.Overseer || (c != null && (BossDirector.IsBody(c) || HeldByPlayer(c)))) continue;
                if (c != null)
                {
                    c.LoseAllGrasps();
                    c.Destroy();
                }
                ar.RemoveEntity(ac);
                ac.Destroy();
                n++;
            }
            b.Note($"cleared {n} creatures from {ar.name}");
        }

        private static bool HeldByPlayer(Creature c)
        {
            foreach (Creature.Grasp g in c.grabbedBy)
                if (g?.grabber is Player) return true;
            return false;
        }

        internal static void Lock(Boss b, bool on)
        {
            if (b.Room == null) return;
            FineGrid g = FineGrid.For(b.Room);
            g.Locked = on;
            g.LockAllowedTiles = on ? b.Def.AllowPlace : new int[0];
        }
    }
}
