using System;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Bosses
{
    internal enum BossState { Idle, Present, Triggered, Emerging, Fight, Retreat, Defeated }

    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class BossBehaviorAttribute : Attribute
    {
        internal readonly string Id;
        internal BossBehaviorAttribute(string id) => Id = id;
    }

    // Boss 基类：一只 Boss 从待命、开战、脱战到击败重生的生命周期。
    internal abstract class Boss
    {
        internal BossDef Def { get; private set; }
        internal BossState State { get; set; }
        internal Room Room { get; set; }
        internal Creature Body { get; set; }
        internal int Phase;
        /// <summary>场地已清、外面的生物进不来。</summary>
        internal bool Guarded;
        /// <summary>对峙中被玩家打过。</summary>
        internal bool Provoked;
        /// <summary>本体还没放好，玩家先留在管道或黑屏里等。</summary>
        internal bool Holding;
        internal int RetreatTicks;
        internal int HoldTicks;
        internal float MirroredAt;
        internal Room MirroredRoom;
        internal bool Resuming;

        internal void Init(BossDef def) => Def = def;

        internal virtual string Move => null;

        internal virtual void Mirror(Room room) { }

        /// <summary>血量不在本体上的 Boss 各部位的血。</summary>
        internal virtual float[] Parts => null;

        internal virtual void PartHit(int part) { }

        internal virtual void RemoteEvent(string kind, Vector2 at, Vector2 look, Creature target) { }

        /// <summary>默认只有常驻型（战斗全在本体上）能接手别人打到一半的场。</summary>
        internal virtual bool Adopt(Room room, Creature body) => Def.Resident;

        internal virtual bool BarLife(out int life, out int max)
        {
            CreatureHealth h = Health;
            life = h?.Life ?? 0;
            max = h?.LifeMax ?? 0;
            return h != null;
        }

        internal virtual Creatures.CreatureBehavior Behavior => null;

        protected internal void Note(string msg)
        {
            // 联机测试两个进程共用一份 BepInEx 日志
            if (AutoTest.Runner.Game != null) AutoTest.Runner.Trace($"boss {Def.Id}: {msg}");
            else Log.Info($"boss {Def.Id}: {msg}");
        }

        private static readonly System.Collections.Generic.Dictionary<string, object> NoPhase = new System.Collections.Generic.Dictionary<string, object>();
        protected System.Collections.Generic.Dictionary<string, object> PhaseData =>
            Def.Phases.Count > 0 ? Def.Phases[Math.Min(Phase, Def.Phases.Count - 1)] : NoPhase;

        internal void Trigger()
        {
            if (State != BossState.Idle || Room == null || BossDirector.Unavailable(Room.game, Def) != null) return;
            State = BossState.Triggered;
            Log.Info($"boss {Def.Id}: triggered in {Room.abstractRoom.name}");
        }

        internal abstract Creature Spawn(Room room);

        internal virtual void IdleUpdate(Player player) { }

        internal virtual void FightUpdate(Player player) { }

        protected Creature FightTarget(Player player)
        {
            var m = Behavior as Creatures.Moves.MoveBehavior;
            Creature old = m?.Current != null ? m.Target : null;
            bool alive = old != null && !old.dead && !old.inShortcut && old.room == Body?.room;
            if (alive && m.Len <= Ticks(2f)) return old;
            Creature best = Nearest(player);
            if (old != null && best != old)
            {
                Note($"retarget {old.Template.type} -> {best?.Template.type}");
                m.Rest(0);
            }
            return best;
        }

        private Creature Nearest(Player player)
        {
            if (player == null || Body?.room == null) return player;
            Creature best = player;
            float bestD = player.room == Body.room ? Vector2.Distance(player.mainBodyChunk.pos, Body.mainBodyChunk.pos) : float.MaxValue;
            foreach (AbstractCreature ac in Body.room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && !c.dead && !c.inShortcut && c.room == Body.room && PlayerSys.Followers.Leader(c) == player
                    && Vector2.Distance(c.mainBodyChunk.pos, Body.mainBodyChunk.pos) is float d && d < bestD)
                {
                    best = c;
                    bestD = d;
                }
            return best;
        }

        protected virtual void Act(Creature target) { }

        private Creature _friendFoe;

        internal void FriendUpdate(Creature foe, bool ridden)
        {
            if (!(Behavior is Creatures.Moves.MoveBehavior m) || Body == null) return;
            if (ridden)
            {
                if (CreatureBehaviors.Get(Body) == m && m.Update(_friendFoe)) CreatureBehaviors.Detach(Body);
                return;
            }
            if (CreatureBehaviors.Get(Body) == m) foe = _friendFoe;
            else if (foe == null) return;
            else
            {
                m.Reset();
                CreatureBehaviors.Attach(Body, m);
            }
            _friendFoe = foe;
            Act(foe);
            if (m.Current == null) CreatureBehaviors.Detach(Body);
        }

        internal virtual void TesterRestart(RainWorldGame game) { }

        internal virtual bool ForceMove(string key, Player player) => false;

        internal virtual void Defeated() { }

        internal virtual bool Conceded => false;

        internal virtual bool Withdrawn => false;

        internal virtual void DownUpdate(Player player) { }

        internal virtual void BeginRetreat()
        {
            RetreatTicks = 0;
            if (Body != null) Creatures.CreatureBehaviors.Detach(Body);
        }

        internal virtual bool Retreat()
        {
            Creature c = Body;
            if (c == null || c.slatedForDeletetion || c.room != Room || c.inShortcut) return true;
            int node = HomeNode(Room, Room.GetTilePosition(c.mainBodyChunk.pos));
            if (node < 0) return ++RetreatTicks > Ticks(1.5f);
            AbstractRoom ar = Room.abstractRoom;
            bool late = ++RetreatTicks > Ticks(ContentDb.Float(Def.Raw, "retreatSeconds", 12f));
            if (ar.nodes[node].type == AbstractRoomNode.Type.SkyExit)
            {
                Player soul = PlayerSys.TerraPlayers.Local(Room.game);
                if (RetreatTicks <= Ticks(2.5f) && soul != null && soul.room == Room)
                {
                    Vector2 over = soul.mainBodyChunk.pos + new Vector2(0f, 150f);
                    c.abstractCreature.abstractAI?.SetDestination(Room.GetWorldCoordinate(over));
                    foreach (BodyChunk ch in c.bodyChunks) ch.vel = Vector2.Lerp(ch.vel, Vector2.ClampMagnitude((over - c.mainBodyChunk.pos) * 0.08f, 14f), 0.2f);
                    return false;
                }
                c.abstractCreature.abstractAI?.SetDestination(new WorldCoordinate(ar.index, -1, -1, node));
                foreach (BodyChunk ch in c.bodyChunks) ch.vel.y = Mathf.Min(ch.vel.y + 0.9f, 9f);
                return !InView(c) && (late || c.mainBodyChunk.pos.y > Room.PixelHeight);
            }
            c.abstractCreature.abstractAI?.SetDestination(new WorldCoordinate(ar.index, -1, -1, node));
            ShortcutData door = Room.ShortcutLeadingToNode(node);
            if (!RWCustom.Custom.DistLess(c.mainBodyChunk.pos, Room.MiddleOfTile(door.StartTile), 60f))
            {
                if (!late || InView(c)) return false;
                Note("did not reach home in time");
            }
            c.LoseAllGrasps();
            Room.game.shortcuts.SuckInCreature(c, Room, door);
            return true;
        }

        /// <summary>退场到家：默认收起本体，留在场上的 Boss 改为就地复位。</summary>
        internal virtual void Rest() => Despawn();

        internal virtual void Rejoin()
        {
            if (Body != null && Behavior != null) Creatures.CreatureBehaviors.Attach(Body, Behavior);
        }

        internal virtual void Despawn()
        {
            if (Body == null) return;
            Creatures.CreatureBehaviors.Detach(Body);
            AbstractCreature ac = Body.abstractCreature;
            // 还在管道里时撤掉管道容器，否则稍后会被吐进房间。
            if (Body.inShortcut && ac.world?.game?.shortcuts is ShortcutHandler sh)
            {
                Creature body = Body;
                sh.transportVessels.RemoveAll(v => v.creature == body);
                sh.betweenRoomsWaitingLobby.RemoveAll(v => v.creature == body);
            }
            Body.Destroy();
            ac.Room?.RemoveEntity(ac);
            ac.Destroy();
            Body = null;
        }

        internal Player CalledBy;

        protected IntVector2 SpawnTile(Room room) => CalledBy?.room == room && room.abstractRoom.name != Def.Room
            ? room.GetTilePosition(CalledBy.mainBodyChunk.pos) : Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2);

        internal readonly System.Collections.Generic.List<AbstractCreature> Minions = new System.Collections.Generic.List<AbstractCreature>();

        protected System.Collections.Generic.Dictionary<string, object> MonsterData => Def.MonsterDef?.Raw ?? new System.Collections.Generic.Dictionary<string, object>();

        protected static float[] Range(System.Collections.Generic.Dictionary<string, object> d, string key, float lo, float hi)
        {
            float[] r = ContentDb.Floats(d, key);
            return r.Length < 2 ? new[] { lo, hi } : new[] { r[0], r[1] };
        }

        internal CreatureHealth Health => Body != null && CreatureHealth.TryGet(Body, out CreatureHealth h) ? h : null;

        internal static bool InView(Creature c) => c.room != null && Array.Exists(c.bodyChunks, ch => c.room.ViewedByAnyCamera(ch.pos, ch.rad + 60f));

        internal static int Ticks(float seconds) => UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(seconds * 40f));

        protected int HomeNode(Room room, IntVector2 near)
        {
            if (Def.Den >= 0) return Def.Den;
            switch (Def.Home)
            {
                case "den": return Nearest(room, AbstractRoomNode.Type.Den, Def.Spawn ?? near);
                case "sky": return Array.FindIndex(room.abstractRoom.nodes, n => n.type == AbstractRoomNode.Type.SkyExit);
                case "exit": return Nearest(room, AbstractRoomNode.Type.Exit, near);
                default: return -1;
            }
        }

        private static int Nearest(Room room, AbstractRoomNode.Type type, IntVector2 tile)
        {
            int best = -1;
            float bestD = float.MaxValue;
            AbstractRoomNode[] nodes = room.abstractRoom.nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].type != type) continue;
                float d = RWCustom.Custom.Dist(room.ShortcutLeadingToNode(i).StartTile.ToVector2(), tile.ToVector2());
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        // 外观在构造时才套上，须实体化前登记怪 id；EntityID 决定外观与性格，死后重生才换新。
        private AbstractCreature NewBody(Room room, WorldCoordinate pos) => Monsters.Create(Def.Id, room.world, pos, BodyId(room.game));

        private EntityID BodyId(RainWorldGame game)
        {
            int.TryParse(Progression.SaveFlags.Value(game, "bossCycle:" + Def.Id), out int died);
            int h = 17 + died * 7919;
            foreach (char ch in Def.Id) h = unchecked(h * 31 + ch);
            return new EntityID(-2, (h & 0x7fffffff) % 1000000);
        }

        protected Creature SpawnCreature(Room room, IntVector2 tile)
        {
            AbstractCreature ac = NewBody(room, room.GetWorldCoordinate(tile));
            if (ac == null) return null;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            return ac.realizedCreature;
        }

        protected Creature SpawnAtDenOr(Room room, IntVector2 tile)
        {
            AbstractRoom ar = room.abstractRoom;
            int den = Def.Den >= 0 ? Def.Den : Def.Home == "den" ? Nearest(room, AbstractRoomNode.Type.Den, tile) : -1;
            if (den < 0) return SpawnCreature(room, tile);
            if (den >= ar.nodes.Length || ar.nodes[den].type != AbstractRoomNode.Type.Den || !room.shortCutsReady)
            {
                Log.Error($"boss {Def.Id}: node {den} of {ar.name} is not a usable den, spawning at {tile}");
                return SpawnCreature(room, tile);
            }
            AbstractCreature ac = NewBody(room, new WorldCoordinate(ar.index, -1, -1, den));
            if (ac == null) return null;
            ar.MoveEntityToDen(ac);
            ar.MoveEntityOutOfDen(ac);
            Note($"emerging from den {den} at {room.ShortcutLeadingToNode(den).StartTile}");
            return ac.realizedCreature;
        }

        protected Creature SpawnFromSkyOr(Room room, IntVector2 tile)
        {
            int sky = PlayerSys.Followers.SkyExit(room, tile.x);
            if (sky < 0 || !room.shortCutsReady) return SpawnCreature(room, tile);
            return EnterFrom(room, sky, "flying in from sky exit");
        }

        protected Creature SpawnFromExitOr(Room room, IntVector2 tile)
        {
            int exit = room.shortCutsReady ? Nearest(room, AbstractRoomNode.Type.Exit, tile) : -1;
            return exit < 0 ? SpawnCreature(room, tile) : EnterFrom(room, exit, "coming in from exit");
        }

        private Creature EnterFrom(Room room, int node, string how)
        {
            AbstractRoom ar = room.abstractRoom;
            int sky = node;
            AbstractCreature ac = NewBody(room, new WorldCoordinate(ar.index, -1, -1, sky));
            if (ac == null) return null;
            ar.AddEntity(ac);
            ac.Realize();
            ac.realizedCreature.inShortcut = true;
            room.game.shortcuts.CreatureEnterFromAbstractRoom(ac.realizedCreature, ar, sky);
            Note($"{how} {sky}");
            return ac.realizedCreature;
        }
    }

    internal class CreatureBoss : Boss
    {
        internal override Creature Spawn(Room room) =>
            SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
    }
}
