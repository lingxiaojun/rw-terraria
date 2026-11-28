using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>一个玩家的全部弹幕：每泰拉帧在物品逻辑之后推进。</summary>
    internal sealed class ProjectileHost
    {
        private static readonly GameTable<Player, ProjectileHost> Table = new GameTable<Player, ProjectileHost>();

        internal static ProjectileHost For(Player p) => Table.GetValue(p, x => new ProjectileHost(x));

        internal static bool TryGet(Player p, out ProjectileHost h) => Table.TryGetValue(p, out h);

        internal readonly Player Player;
        internal readonly List<Proj> All = new List<Proj>();
        internal readonly HashSet<(int, int)> NoLatch = new HashSet<(int, int)>();

        internal void DiscardHostile(AbstractCreature source)
        {
            foreach (Proj p in All) if (p.Hostile && p.HostileOwner == source) p.Active = false;
            All.RemoveAll(p => !p.Active);
        }
        private readonly ProjDraw _draw = new ProjDraw();
        private ProjView _view;
        private Room _room;

        internal Creature MinionTarget;

        private ProjectileHost(Player p) => Player = p;

        private bool _suspending;

        internal ItemUser Owner => ItemUser.For(Player);
        internal PlayerSys.PlayerBody OwnerBody => PlayerSys.PlayerBody.For(Player);
        internal float RoomH => Owner.RoomH;
        internal Rect RoomBounds { get; private set; }

        internal Vector2 ToRoom(Vector2 t) => TerraScale.ToRoom(t, RoomH);
        internal Vector2 ToTerra(Vector2 r) => TerraScale.ToTerra(r, RoomH);

        internal Proj Spawn(int type, Vector2 center, Vector2 velocity, int damage, float knockBack, ItemDef source, float ai0 = 0f, float ai1 = 0f, float ai2 = 0f)
        {
            ProjDef def = ProjDef.Get(type);
            if (def == null || Player.room == null || _suspending) return null;
            if (Player.room != _room) EnterRoom(Player.room);
            var p = new Proj(this, def, source)
            {
                Room = Player.room,
                Velocity = velocity,
                Damage = damage,
                OriginalDamage = damage,
                KnockBack = knockBack,
                Aimed = Targeting.AimedFriends(Player),
            };
            p.Center = center;
            p.Ai[0] = ai0;
            p.Ai[1] = ai1;
            p.Ai[2] = ai2;
            ProjSpawn.Apply(p);
            for (int i = 0; i < p.OldPos.Length; i++) p.OldPos[i] = p.Position;
            All.Add(p);
            Owner.TrackChannel(p);
            p.Behavior.OnSpawn(p);
            return p;
        }

        internal Proj BySerial(int serial)
        {
            foreach (Proj p in All) if (p.Serial == serial) return p;
            return null;
        }

        internal int Count(int type)
        {
            int n = 0;
            foreach (Proj p in All) if (p.Active && p.Type == type) n++;
            return n;
        }

        internal int CountStyle(int aiStyle)
        {
            int n = 0;
            foreach (Proj p in All) if (p.Active && p.Def.AiStyle == aiStyle) n++;
            return n;
        }

        internal void Frame()
        {
            Room room = Player.room;
            if (room == null) return;
            if (room != _room) EnterRoom(room);
            _frames++;
            if (MinionTarget != null && (!Targeting.CanBeChasedBy(MinionTarget, room, true) || Vector2.Distance(CreatureCenter(MinionTarget), OwnerBody.Center) > 3000f)) MinionTarget = null;
            WhipTags.For(Player).Tick();
            MinionRespawner.TryRestore(this);
            Minions.Upkeep(this);
            for (int i = 0; i < All.Count; i++)
            {
                Proj p = All[i];
                if (!p.Active) continue;
                if (p.Room != room)
                {
                    if (p.Def.Minion) Minions.Relocate(this, p, room);
                    else { p.Vanish(); continue; }
                }
                p.Update();
            }
            All.RemoveAll(p => !p.Active);
        }

        internal bool SilentKills { get; private set; }

        internal void OwnerDied()
        {
            MinionRespawner.Collect(this);
            _suspending = true;
            SilentKills = true;
            foreach (Proj p in All.ToArray()) p.Kill();
            _suspending = false;
            SilentKills = false;
            All.RemoveAll(p => !p.Active);
            if (_view != null) { _view.Destroy(); _view = null; }
        }

        private float _awayAcc;

        /// <summary>主人钻管、被抓住时每 tick 调：拴在手上的收走，其余在原房间照常推进，免得靠钻管攒弹幕。</summary>
        internal void TickAway()
        {
            foreach (Proj p in All)
                if (!p.Def.Minion && !p.Behavior.Independent) p.Vanish();
            All.RemoveAll(p => !p.Active);
            Room real = Player.room;
            if (_room == null || real != null && real != _room || _room.abstractRoom.realizedRoom != _room)
            {
                if (_view != null && All.Count == 0) { _view.Destroy(); _view = null; }
                return;
            }
            // 管道里的玩家没有房间；结算链上到处读玩家房间，推进期间借用弹幕所在的房间
            Player.room = _room;
            try
            {
                for (_awayAcc += TerraScale.FramesPerTick; _awayAcc >= 1f; _awayAcc -= 1f) Frame();
                Capture();
            }
            finally { Player.room = real; }
        }

        private void EnterRoom(Room room)
        {
            _room = room;
            if (_view != null) _view.Destroy();
            _view = null;
            MinionTarget = null;
            FineGrid g = FineGrid.For(room);
            const float margin = 200f;
            RoomBounds = new Rect(-margin, -margin, g.Width * TerraTiles.Tile + margin * 2f, g.Height * TerraTiles.Tile + margin * 2f);
        }

        private readonly HashSet<int> _mirrored = new HashSet<int>();
        private float _mirrorAcc;

        internal Proj Mirror(int serial, int type)
        {
            if (Player.room == null) return null;
            if (Player.room != _room) EnterRoom(Player.room);
            _mirrored.Add(serial);
            foreach (Proj p in All)
            {
                if (p.RemoteSerial != serial || !p.Active) continue;
                if (p.Type == type) return p;
                p.Active = false;
            }
            ProjDef def = ProjDef.Get(type);
            if (def == null) return null;
            var m = new Proj(this, def, null) { Room = Player.room, RemoteSerial = serial };
            All.Add(m);
            return m;
        }

        internal void EndMirror()
        {
            foreach (Proj p in All) if (!_mirrored.Contains(p.RemoteSerial)) p.Active = false;
            All.RemoveAll(p => !p.Active);
            _mirrored.Clear();
        }

        internal void TickMirror(Player local)
        {
            if (Player.room == null) return;
            if (Player.room != _room) EnterRoom(Player.room);
            for (_mirrorAcc += TerraScale.FramesPerTick; _mirrorAcc >= 1f; _mirrorAcc -= 1f)
                foreach (Proj p in All)
                    if (p.Active && p.Room == Player.room) p.MirrorFrame(local);
            Capture();
        }

        internal void Capture()
        {
            Room room = Player.room;
            if (room == null || room != _room) return;
            _draw.Cmds.Clear();
            foreach (Proj p in All)
            {
                if (!p.Active || p.Room != room) continue;
                _draw.Begin(p);
                try
                {
                    if (p.Rule == null || !p.Rule.Draw(p, _draw)) p.Behavior.Draw(p, _draw);
                }
                catch (System.Exception e) when (p.RemoteSerial != 0)
                {
                    p.Active = false;
                    Log.Warn($"online: cannot draw mirrored proj {p.Type}: {e.Message}");
                }
            }
            if (_draw.Cmds.Count == 0 && _view == null) return;
            if (_view == null || _view.slatedForDeletetion || _view.room != room)
            {
                _view = new ProjView(RoomH);
                room.AddObject(_view);
            }
            _view.Capture(_draw.Cmds);
        }

        internal int NpcImmune(Creature c) => CreatureHealth.TryGet(c, out CreatureHealth h) ? h.Immune : 0;

        internal void SetNpcImmune(Creature c, int frames) => CreatureHealth.For(c).Immune = Mathf.Max(0, frames);

        private static uint _frames;
        private static readonly Dictionary<int, Dictionary<Creature, uint>> Static = new Dictionary<int, Dictionary<Creature, uint>>();

        internal static bool StaticReady(int type, Creature c) => !Static.TryGetValue(type, out var d) || !d.TryGetValue(c, out uint t) || t <= _frames;

        internal static void SetStatic(int type, Creature c, int cooldown)
        {
            if (!Static.TryGetValue(type, out var d)) Static[type] = d = new Dictionary<Creature, uint>();
            if (d.Count > 64)
                foreach (Creature k in new List<Creature>(d.Keys))
                    if (d[k] <= _frames || k.slatedForDeletetion) d.Remove(k);
            d[c] = _frames + (uint)Mathf.Max(0, cooldown);
        }

        internal bool Overlaps(Creature c, Rect box, Vector2 sweep = default) => ItemUser.Overlaps(c, box, RoomH, sweep);

        internal Rect CreatureRect(Creature c)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var (pos, rad) in Creatures.MonsterBody.HitCircles(c))
            {
                Vector2 t = ToTerra(pos);
                float r = rad / TerraScale.Px;
                x0 = Mathf.Min(x0, t.x - r); x1 = Mathf.Max(x1, t.x + r);
                y0 = Mathf.Min(y0, t.y - r); y1 = Mathf.Max(y1, t.y + r);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        internal Vector2 CreatureCenter(Creature c) => ToTerra(c.mainBodyChunk.pos);

        internal bool Chaseable(Creature c) => Targeting.CanBeChasedBy(c, Player.room, c == MinionTarget);

        internal bool CanHitWithMelee(Creature c) => Player.room.VisualContact(Player.mainBodyChunk.pos, c.mainBodyChunk.pos);

        internal bool CanHitLine(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            int n = Mathf.CeilToInt(d.magnitude / 8f);
            for (int i = 1; i < n; i++)
                if (SolidAt(a + d * ((float)i / n))) return false;
            return true;
        }

        private Room _gridRoom;
        private FineGrid _grid;

        internal bool SolidAt(Vector2 t)
        {
            if (Player.room != _gridRoom) _grid = FineGrid.For(_gridRoom = Player.room);
            return new TerraTiles(_grid).Solid(Mathf.FloorToInt(t.x / TerraTiles.Tile), Mathf.FloorToInt(t.y / TerraTiles.Tile));
        }

        internal bool SolidCollision(Vector2 topLeft, int w, int h) => TerraCollision.SolidCollision(new TerraTiles(FineGrid.For(Player.room)), topLeft, w, h);
    }
}
