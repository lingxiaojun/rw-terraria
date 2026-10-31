using System;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Bosses
{
    internal enum BossState { Idle, Triggered, Emerging, Fight, Defeated }

    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class BossBehaviorAttribute : Attribute
    {
        internal readonly string Id;
        internal BossBehaviorAttribute(string id) => Id = id;
    }

    // 生命周期：Idle → Triggered → Spawn →（出巢时 Emerging）→ Fight；玩家离开或死亡回到 Idle 并销毁本体；
    // 本体死亡为 Defeated，过 respawnCycles 个周期重生。游荡型由物品召唤，Spawn 换成 SpawnRoaming / Follow，打败后立即回到 Idle。
    internal abstract class Boss
    {
        internal BossDef Def { get; private set; }
        internal BossState State { get; set; }
        internal Room Room { get; set; }
        internal Creature Body { get; set; }
        internal int Phase;

        internal void Init(BossDef def) => Def = def;

        internal virtual bool Announced => true;

        internal virtual string Move => null;

        internal virtual bool BarLife(out int life, out int max)
        {
            CreatureHealth h = Health;
            life = h?.Life ?? 0;
            max = h?.LifeMax ?? 0;
            return h != null;
        }

        /// <summary>开战时挂到本体上的生物行为（招式、伤害映射）；null 不挂，沿用按怪 id 登记的行为。</summary>
        internal virtual Creatures.CreatureBehavior Behavior => null;

        protected internal void Note(string msg) => Log.Info($"boss {Def.Id}: {msg}");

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

        /// <summary>Idle 且玩家在房间里时每 tick 调用；自定义触发在此判断并调 Trigger()。</summary>
        internal virtual void IdleUpdate(Player player) { }

        internal virtual void FightUpdate(Player player) { }

        /// <summary>测试器重开开战前调用：准备开战所需的剧情状态。</summary>
        internal virtual void TesterRestart(RainWorldGame game) { }

        /// <summary>测试用：按招式键直接出招；不支持返回 false。</summary>
        internal virtual bool ForceMove(string key, Player player) => false;

        internal virtual void Defeated() { }

        internal virtual void Despawn()
        {
            if (Body == null) return;
            Creatures.CreatureBehaviors.Detach(Body);
            AbstractCreature ac = Body.abstractCreature;
            // 还在管道里：撤掉管道容器，否则稍后会被吐进房间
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

        internal TerraCarry Carry;
        internal int Away;

        internal readonly System.Collections.Generic.List<AbstractCreature> Minions = new System.Collections.Generic.List<AbstractCreature>();

        /// <summary>游荡型开战：在玩家附近、尽量高处生成本体让它落下（泰拉召唤从屏外上方落下）。返回的本体必须已放进 room。</summary>
        internal virtual Creature SpawnRoaming(Room room, Player player)
        {
            TerraSpec spec = Def.MonsterDef?.Body?.Terra;
            Vector2 pc = PlayerTerraCenter(room, player);
            if (spec == null) return SpawnCreature(room, room.GetTilePosition(player.mainBodyChunk.pos) + new IntVector2(0, 3));
            var t = new PlayerSys.TerraTiles(WorldSys.FineGrid.For(room));
            Vector2? top = DropSpot(t, pc, spec.Width, spec.Height);
            return SpawnTerra(room, top ?? pc - new Vector2(spec.Width * 0.5f, spec.Height * 0.5f));
        }

        /// <summary>游荡型追进玩家所在房间：在玩家旁生成新本体、拷回上一个身体的泰拉状态；随后由框架设好血量、交 AI 的 Arrive 决定出场。</summary>
        internal virtual Creature Follow(Room room, Player player, TerraCarry carry)
        {
            TerraSpec spec = Def.MonsterDef?.Body?.Terra;
            Vector2 pc = PlayerTerraCenter(room, player);
            if (spec == null) return SpawnCreature(room, room.GetTilePosition(player.mainBodyChunk.pos));
            Creature c = SpawnTerra(room, pc - new Vector2(spec.Width * 0.5f, spec.Height * 0.5f));
            if (c is TerraCreature n) carry?.Restore(n);
            return c;
        }

        private static Vector2 PlayerTerraCenter(Room room, Player player) =>
            TerraScale.ToTerra(player.mainBodyChunk.pos, WorldSys.FineGrid.For(room).Height * 10f);

        private Creature SpawnTerra(Room room, Vector2 topLeft)
        {
            float roomH = WorldSys.FineGrid.For(room).Height * 10f;
            AbstractCreature ac = NewBody(room, room.GetWorldCoordinate(TerraScale.ToRoom(topLeft, roomH)));
            if (ac == null) return null;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            if (ac.realizedCreature is TerraCreature n)
            {
                n.PlaceAt(topLeft);
                n.PlaceAt(n.FreeSpot(topLeft));
            }
            return ac.realizedCreature;
        }

        // 中心离玩家 12~28 格（不够再 6~11 格、玩家头顶）的列里，先找与玩家同高放得下碰撞箱的位置，再往上抬到顶（至多 20 格），下方须有地面接住
        private static Vector2? DropSpot(PlayerSys.TerraTiles t, Vector2 pc, int w, int h)
        {
            var cols = new System.Collections.Generic.List<float>();
            Shuffled(cols, 12, 28);
            Shuffled(cols, 6, 11);
            cols.Add(0f);
            foreach (float d in cols)
            {
                var p = new Vector2(pc.x + d * 16f - w * 0.5f, pc.y - h * 0.5f);
                if (PlayerSys.TerraCollision.SolidCollision(t, p, w, h)) continue;
                for (int k = 0; k < 20 && p.y > 16f && !PlayerSys.TerraCollision.SolidCollision(t, p - new Vector2(0f, 16f), w, h); k++) p.y -= 16f;
                var below = p;
                while (below.y < t.HeightPx && !PlayerSys.TerraCollision.SolidCollision(t, below + new Vector2(0f, 16f), w, h)) below.y += 16f;
                if (below.y < t.HeightPx) return p;
            }
            return null;
        }

        private static void Shuffled(System.Collections.Generic.List<float> into, int lo, int hi)
        {
            int start = into.Count;
            for (int d = lo; d <= hi; d++) { into.Add(d); into.Add(-d); }
            for (int i = into.Count - 1; i > start; i--)
            {
                int j = UnityEngine.Random.Range(start, i + 1);
                float x = into[i]; into[i] = into[j]; into[j] = x;
            }
        }

        protected System.Collections.Generic.Dictionary<string, object> MonsterData => Def.MonsterDef?.Raw ?? new System.Collections.Generic.Dictionary<string, object>();

        protected static float[] Range(System.Collections.Generic.Dictionary<string, object> d, string key, float lo, float hi)
        {
            float[] r = ContentDb.Floats(d, key);
            return r.Length < 2 ? new[] { lo, hi } : new[] { r[0], r[1] };
        }

        internal CreatureHealth Health => Body != null && CreatureHealth.TryGet(Body, out CreatureHealth h) ? h : null;

        internal static int Ticks(float seconds) => UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(seconds * 40f));

        // 本体的怪按其身体生成，实体化前登记怪 id（身体外观在构造时套上）
        private AbstractCreature NewBody(Room room, WorldCoordinate pos) => Monsters.Create(Def.Monster, room.world, pos, room.game.GetNewID());

        protected Creature SpawnCreature(Room room, IntVector2 tile)
        {
            AbstractCreature ac = NewBody(room, room.GetWorldCoordinate(tile));
            if (ac == null) return null;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            return ac.realizedCreature;
        }

        /// <summary>有 den 时放进巢穴、经管道出巢；否则在 tile 生成。</summary>
        protected Creature SpawnAtDenOr(Room room, IntVector2 tile)
        {
            AbstractRoom ar = room.abstractRoom;
            int den = Def.Den;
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
    }

    /// <summary>游荡型 Boss 换房时带走的状态：血量与泰拉身体的 ai/localAI。</summary>
    internal sealed class TerraCarry
    {
        internal int Life;
        internal float[] Ai, Local;

        internal static TerraCarry Of(Creature c)
        {
            if (c == null || !CreatureHealth.TryGet(c, out CreatureHealth h)) return null;
            var t = c as TerraCreature;
            return new TerraCarry { Life = h.Life, Ai = (float[])t?.AiState.Clone(), Local = (float[])t?.LocalAi.Clone() };
        }

        internal void Restore(TerraCreature n)
        {
            if (Ai != null) System.Array.Copy(Ai, n.AiState, Ai.Length);
            if (Local != null) System.Array.Copy(Local, n.LocalAi, Local.Length);
        }
    }

    internal class CreatureBoss : Boss
    {
        internal override Creature Spawn(Room room) =>
            SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
    }
}
