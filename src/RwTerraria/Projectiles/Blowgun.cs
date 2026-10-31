using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiType(RwItems.Blowgun)]
    internal sealed class Blowgun : ProjAi
    {
        internal const int Capacity = 4, RefillDelay = 20, RefillEvery = 20, StickTicks = 200, PinTicks = 80, PinImmuneTicks = 200;
        private const float StraightDistance = 1280f, Drop = 0.1f;
        private static readonly float[] SlowByCount = { 1f, 0.93f, 0.85f, 0.78f };

        private sealed class Tube
        {
            internal int Darts = Capacity, LastShot = int.MinValue / 2;
        }

        private sealed class Dart
        {
            internal Proj Flight;
            internal int Left = StickTicks;
        }

        private static readonly ConditionalWeakTable<Player, Tube> Tubes = new ConditionalWeakTable<Player, Tube>();
        private static readonly ConditionalWeakTable<DartMaggot, Dart> Darts = new ConditionalWeakTable<DartMaggot, Dart>();
        private static readonly ConditionalWeakTable<Creature, StrongBox<int>> PinImmuneUntil = new ConditionalWeakTable<Creature, StrongBox<int>>();
        private static readonly Dictionary<Proj, DartMaggot> Flying = new Dictionary<Proj, DartMaggot>();

        internal static void Enable()
        {
            On.DartMaggot.Update += (orig, self, eu) =>
            {
                if (!Darts.TryGetValue(self, out Dart d)) { orig(self, eu); return; }
                if (d.Flight != null && d.Flight.Active && d.Flight.Room == self.room) { Follow(self, d.Flight); return; }
                if (d.Flight != null && Land(d.Flight, out _)) self.ChangeMode(DartMaggot.Mode.Free);
                self.sleepCounter = DartMaggot.UntilSleepDelay;
                orig(self, eu);
                if (!self.Stuck || --d.Left > 0) return;
                self.Unstuck();
                self.age = Mathf.Max(self.age, 0.75f);
            };
        }

        internal static int Loaded(Player p)
        {
            Tube t = Tubes.GetValue(p, _ => new Tube());
            int idle = TerraInput.Ticks - t.LastShot;
            return Mathf.Min(Capacity, t.Darts + (idle < RefillDelay ? 0 : (idle - RefillDelay) / RefillEvery));
        }

        private static void TakeOne(Player p)
        {
            Tube t = Tubes.GetValue(p, _ => new Tube());
            t.Darts = Mathf.Max(0, Loaded(p) - 1);
            t.LastShot = TerraInput.Ticks;
        }

        internal static string Label(Player p, ItemStack item) => item?.Type == RwItems.Blowgun ? Loaded(p).ToString() : null;

        internal override void OnSpawn(Proj p)
        {
            TakeOne(p.Host.Player);
            Room room = p.Room;
            Vector2 at = p.Host.ToRoom(p.Center), dir = RoomDir(p);
            var a = new AbstractPhysicalObject(room.world, AbstractPhysicalObject.AbstractObjectType.DartMaggot, null, room.GetWorldCoordinate(at), room.game.GetNewID());
            room.abstractRoom.AddEntity(a);
            a.RealizeInRoom();
            var m = (DartMaggot)a.realizedObject;
            m.firstChunk.HardSetPosition(at);
            m.ResetBody(dir);
            m.needleDir = m.lastNeedleDir = dir;
            m.shotBy = p.Host.Player;
            m.newAndPink = 1f;
            m.ChangeMode(DartMaggot.Mode.Shot);
            Darts.Add(m, new Dart { Flight = p });
            Flying[p] = m;
            room.PlaySound(SoundID.Dart_Maggot_Whizz_By, at);
        }

        internal override void AI(Proj p)
        {
            if (++p.Ai[0] * p.Velocity.magnitude > StraightDistance) p.Velocity.y += Drop;
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x);
        }

        private static Vector2 RoomDir(Proj p) => Proj.SafeNormalize(new Vector2(p.Velocity.x, -p.Velocity.y), Vector2.right);

        private static void Follow(DartMaggot m, Proj p)
        {
            BodyChunk c = m.firstChunk;
            c.lastLastPos = c.lastPos;
            c.lastPos = c.pos;
            c.pos = p.Host.ToRoom(p.Center);
            c.vel = c.pos - c.lastPos;
            m.lastNeedleDir = m.needleDir;
            m.needleDir = RoomDir(p);
            for (int i = 0; i < m.body.GetLength(0); i++)
            {
                m.body[i, 1] = m.body[i, 0];
                m.body[i, 2] = c.vel * 0.5f;
            }
            m.body[0, 0] = Vector2.Lerp(m.body[0, 0], (c.lastPos + c.pos) / 2f, Mathf.InverseLerp(0f, 50f, Vector2.Distance((c.lastPos + c.pos) / 2f, m.body[0, 0])));
            m.body[1, 0] = Vector2.Lerp(m.body[1, 0], (c.lastLastPos + c.lastPos) / 2f, Mathf.InverseLerp(0f, 50f, Vector2.Distance((c.lastLastPos + c.lastPos) / 2f, m.body[1, 0])));
        }

        internal override void Draw(Proj p, ProjDraw g) { }

        internal override bool OnTileCollide(Proj p, Vector2 lastVelocity)
        {
            if (Land(p, out DartMaggot m))
            {
                m.stuckPos = m.firstChunk.pos;
                m.stuckDir = m.needleDir;
                m.room.PlaySound(SoundID.Dart_Maggot_Stick_In_Wall, m.firstChunk);
                m.ChangeMode(DartMaggot.Mode.StuckInTerrain);
            }
            return true;
        }

        internal override void OnKill(Proj p)
        {
            if (Land(p, out DartMaggot m)) m.ChangeMode(DartMaggot.Mode.Free);
        }

        private static bool Land(Proj p, out DartMaggot m)
        {
            if (!Flying.TryGetValue(p, out m)) return false;
            Flying.Remove(p);
            if (Darts.TryGetValue(m, out Dart d)) d.Flight = null;
            return m.room != null && !m.slatedForDeletetion;
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (!Land(p, out DartMaggot m)) return;
            BodyChunk chunk = c.bodyChunks[0];
            foreach (BodyChunk b in c.bodyChunks)
                if (Vector2.Distance(b.pos, m.firstChunk.pos) < Vector2.Distance(chunk.pos, m.firstChunk.pos)) chunk = b;
            float back = RWCustom.Custom.VecToDeg(chunk.Rotation) * Mathf.Deg2Rad;
            m.stuckInChunk = chunk;
            m.stuckPos = Geom.Rotate(m.firstChunk.pos - m.StuckInChunkPos(chunk), back);
            m.stuckDir = Geom.Rotate(m.needleDir, back);
            new DartMaggot.DartMaggotStick(m.abstractPhysicalObject, c.abstractPhysicalObject);
            m.room.PlaySound(SoundID.Dart_Maggot_Stick_In_Creature, m.firstChunk);
            m.ChangeMode(DartMaggot.Mode.StuckInChunk);
            CreatureHealth.For(c).Track();
            if (Count(c) >= Capacity) Pin(c);
        }

        private static List<DartMaggot> StuckIn(Creature c)
        {
            var l = new List<DartMaggot>();
            foreach (AbstractPhysicalObject.AbstractObjectStick s in c.abstractPhysicalObject.stuckObjects)
                if (s is DartMaggot.DartMaggotStick && s.A.realizedObject is DartMaggot m && m.stuckInChunk?.owner == c && Darts.TryGetValue(m, out _)) l.Add(m);
            return l;
        }

        private static int Count(Creature c) => StuckIn(c).Count;

        private static bool Pinnable(Creature c)
        {
            CreatureHealth h = CreatureHealth.For(c), root = h.RealLife ?? h;
            return !h.IsBossPart && !h.IsImmune(CreatureBuffs.Frozen) && !root.IsImmune(CreatureBuffs.Frozen);
        }

        private static void Pin(Creature c)
        {
            StrongBox<int> until = PinImmuneUntil.GetValue(c, _ => new StrongBox<int>(int.MinValue));
            if (!Pinnable(c) || TerraInput.Ticks < until.Value) return;
            until.Value = TerraInput.Ticks + PinTicks + PinImmuneTicks;
            c.Stun(PinTicks);
            foreach (DartMaggot m in StuckIn(c))
            {
                m.Unstuck();
                m.age = Mathf.Max(m.age, 0.75f);
            }
            AutoTest.Runner.Trace($"blowgun pinned {c.Template.type}");
        }

        internal static float Slow(Creature c)
        {
            int n = Mathf.Min(Count(c), SlowByCount.Length - 1);
            if (CreatureHealth.For(c).IsBossPart) n = Mathf.Min(n, 1);
            return SlowByCount[n];
        }

        internal static bool Any(Creature c) => Count(c) > 0;
    }
}
