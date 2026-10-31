using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
        private static readonly ConditionalWeakTable<Player, ProjectileHost> Table = new ConditionalWeakTable<Player, ProjectileHost>();

        internal static ProjectileHost For(Player p) => Table.GetValue(p, x => new ProjectileHost(x));

        internal static bool TryGet(Player p, out ProjectileHost h) => Table.TryGetValue(p, out h);

        internal readonly Player Player;
        internal readonly List<Proj> All = new List<Proj>();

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

        internal Proj Spawn(int type, Vector2 center, Vector2 velocity, int damage, float knockBack, int bonusCrit, ItemDef source, float ai0 = 0f, float ai1 = 0f, float ai2 = 0f)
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
                BonusCrit = bonusCrit,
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
            p.Rule?.OnSpawn(p);
            if (def.Sentry) Minions.LimitSentries(this);
            AutoTest.Runner.Trace($"spawn proj {type} ai {def.AiStyle} at ({center.x:0},{center.y:0}) vel ({velocity.x:0.00},{velocity.y:0.00}) dmg {damage}");
            return p;
        }

        internal Proj BySerial(int serial)
        {
            foreach (Proj p in All) if (p.Serial == serial) return p;
            return null;
        }

        internal static uint FrameCount => _frames;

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
            if (MinionTarget != null && (!Targeting.CanBeChasedBy(MinionTarget, room) || Vector2.Distance(CreatureCenter(MinionTarget), OwnerBody.Center) > 3000f)) MinionTarget = null;
            WhipTags.For(Player).Tick();
            MinionRespawner.TryRestore(this);
            Pets.Upkeep(this);
            Minions.Upkeep(this);
            for (int i = 0; i < All.Count; i++)
            {
                Proj p = All[i];
                if (!p.Active) continue;
                if (Minions.StaysBehind(this, p, room)) continue;
                if (p.Room != room)
                {
                    if (Minions.Survives(p, Minions.Transition.Room)) Minions.Relocate(this, p, room);
                    else { p.Kill(); continue; }
                }
                p.Update();
            }
            All.RemoveAll(p => !p.Active);
        }

        internal bool SilentKills { get; private set; }

        internal void Suspend(bool dead)
        {
            if (dead) MinionRespawner.Collect(this);
            Minions.Transition t = dead ? Minions.Transition.Death : Minions.Transition.Pipe;
            _suspending = true;
            SilentKills = true;
            foreach (Proj p in All.ToArray())
            {
                if (!Minions.Survives(p, t)) p.Kill();
                else Minions.Pause(this, p);
            }
            _suspending = false;
            SilentKills = false;
            All.RemoveAll(p => !p.Active);
            if (_view != null) { _view.Destroy(); _view = null; }
        }

        private void EnterRoom(Room room)
        {
            _room = room;
            if (_view != null) _view.Destroy();
            _view = null;
            MinionTarget = null;
            FineGrid g = FineGrid.For(room);
            const float margin = 200f;
            RoomBounds = new Rect(-margin, -margin, g.Width * 16f + margin * 2f, g.Height * 16f + margin * 2f);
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
                    using (Creatures.MonsterSprites.Use(p.HostileOwner))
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

        internal bool Overlaps(Creature c, Rect box) => ItemUser.Overlaps(c, box, RoomH);

        internal Rect CreatureRect(Creature c)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 t = ToTerra(ch.pos);
                float r = Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px;
                x0 = Mathf.Min(x0, t.x - r); x1 = Mathf.Max(x1, t.x + r);
                y0 = Mathf.Min(y0, t.y - r); y1 = Mathf.Max(y1, t.y + r);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        internal Vector2 CreatureCenter(Creature c) => ToTerra(c.mainBodyChunk.pos);

        internal bool Chaseable(Creature c) => Targeting.CanBeChasedBy(c, Player.room);

        internal bool CanHitWithMelee(Creature c) => Player.room.VisualContact(Player.mainBodyChunk.pos, c.mainBodyChunk.pos);

        internal bool CanHitLine(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            int n = Mathf.CeilToInt(d.magnitude / 8f);
            for (int i = 1; i < n; i++)
                if (SolidAt(a + d * ((float)i / n))) return false;
            return true;
        }

        internal bool SolidAt(Vector2 t)
        {
            return new TerraTiles(FineGrid.For(Player.room)).Solid(Mathf.FloorToInt(t.x / 16f), Mathf.FloorToInt(t.y / 16f));
        }

        internal bool SolidTile(int tx, int ty)
        {
            var t = new TerraTiles(FineGrid.For(Player.room));
            return t.Solid(tx, ty) || t.Platform(tx, ty);
        }

        internal bool SolidCollision(Vector2 topLeft, int w, int h) => TerraCollision.SolidCollision(new TerraTiles(FineGrid.For(Player.room)), topLeft, w, h);
    }
}
