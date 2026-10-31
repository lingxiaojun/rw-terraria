using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 飞蜈蚣类身体：怪的 body 给了 segments / speed 时改节数与飞行推力；行为类经 Control 给目标点与速度倍率，Cut 截短身体。
    internal static class CentipedeBody
    {
        internal sealed class Control
        {
            internal Vector2? Target;
            internal float Speed = 1f;
        }

        private static readonly ConditionalWeakTable<Centipede, Control> Controls = new ConditionalWeakTable<Centipede, Control>();
        private static readonly PropertyInfo ChunksProp = typeof(PhysicalObject).GetProperty("bodyChunks");
        private static readonly FieldInfo LeasersField = typeof(RoomCamera).GetField("spriteLeasers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static int _pending;

        internal static void Enable()
        {
            On.Centipede.ctor += (orig, self, ac, world) =>
            {
                orig(self, ac, world);
                int n = _pending > 0 ? _pending : Combat.MonsterDefs.Of(ac)?.Body?.Segments ?? 0;
                _pending = 0;
                if (n >= 3 && n != self.bodyChunks.Length) Rebuild(self, n, null, 0, null);
            };
            On.Centipede.Fly += (orig, self) =>
            {
                Control k = Of(self);
                if (k.Target.HasValue) self.moveToPos = k.Target.Value - Custom.DegToVec((self.bodyWave + 1f) * 10f) * 60f;
                orig(self);
                float boost = k.Speed * (Combat.MonsterDefs.Of(self)?.Body?.Speed ?? 1f) - 1f;
                if (boost == 0f) return;
                int n = self.bodyChunks.Length;
                for (int i = 1; i < n - 1; i++)
                    self.bodyChunks[i].vel += (self.bodyChunks[i + (self.bodyDirection ? -1 : 1)].pos - self.bodyChunks[i].pos).normalized * (0.5f * Mathf.Lerp(0.5f, 1.5f, self.size) * boost);
                self.HeadChunk.vel += ((k.Target ?? self.moveToPos) - self.HeadChunk.pos).normalized * (4f * Mathf.Lerp(0.7f, 1.3f, self.size) * boost);
            };
        }

        internal static Control Of(Centipede c) => Controls.GetValue(c, _ => new Control());

        internal static BodyChunk Tail(Centipede c) => c.bodyChunks[c.HeadIndex == 0 ? c.bodyChunks.Length - 1 : 0];

        /// <summary>原地截短到 keep 节（保留 0 号一端），截下的节在 monster 的身体上生成为一只新的飞蜈蚣并返回；甲片随节分给两边。</summary>
        internal static Centipede Cut(Centipede c, int keep, string monster)
        {
            Room room = c.room;
            BodyChunk[] old = c.bodyChunks;
            bool[] shells = (bool[])c.CentiState.shells.Clone();
            float[] plates = Combat.CentipedePlates.Life(c);
            Rebuild(c, keep, old, 0, shells);
            Combat.CentipedePlates.Slice(c, plates, 0, keep);
            Regraphics(c, room);
            _pending = old.Length - keep;
            AbstractCreature ac = Monsters.Create(monster, room.world, room.GetWorldCoordinate(old[keep].pos), room.game.GetNewID());
            _pending = 0;
            if (ac == null) return null;
            ac.saveCreature = false;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            var piece = (Centipede)ac.realizedCreature;
            Rebuild(piece, old.Length - keep, old, keep, shells);
            Combat.CentipedePlates.Slice(piece, plates, keep, old.Length - keep);
            Regraphics(piece, room);
            return piece;
        }

        private static void Rebuild(Centipede c, int n, BodyChunk[] from, int offset, bool[] shells)
        {
            float size = c.size;
            var chunks = new BodyChunk[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / (n - 1);
                float r = Mathf.Lerp(Mathf.Lerp(2f, 3.5f, size), Mathf.Lerp(4f, 6.5f, size), Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.PI * t)), Mathf.Lerp(0.7f, 0.3f, size)));
                if (c.Centiwing) r = Mathf.Lerp(r, Mathf.Lerp(2f, 3.5f, size), 0.4f);
                chunks[i] = new BodyChunk(c, i, Vector2.zero, r, Mathf.Lerp(3f / 70f, 11f / 34f, Mathf.Pow(size, 1.4f))) { loudness = 0f };
                if (from == null) continue;
                BodyChunk src = from[offset + i];
                chunks[i].pos = src.pos; chunks[i].lastPos = src.lastPos; chunks[i].lastLastPos = src.lastLastPos; chunks[i].vel = src.vel;
            }
            ChunksProp.SetValue(c, chunks, null);
            c.mainBodyChunkIndex = n / 2;
            var s = new bool[n];
            for (int i = 0; i < n; i++) s[i] = shells == null || shells[offset + i];
            c.CentiState.shells = s;
            var conns = new PhysicalObject.BodyChunkConnection[n * (n - 1) / 2];
            int k = 0;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    conns[k++] = new PhysicalObject.BodyChunkConnection(chunks[i], chunks[j], chunks[i].rad + chunks[j].rad, PhysicalObject.BodyChunkConnection.Type.Push, 1f, -1f);
            c.bodyChunkConnections = conns;
            if (c.room == null) return;
            c.connectionRopes = new Rope[n - 1];
            for (int i = 0; i < n - 1; i++) c.connectionRopes[i] = new Rope(c.room, chunks[i].pos, chunks[i + 1].pos, 1f);
        }

        // 旧贴图按旧节数画，留到下一帧会越界：先从镜头摘掉再按新节数重建
        private static void Regraphics(Centipede c, Room room)
        {
            if (c.graphicsModule == null) return;
            DropGraphics(c, room);
            AddGraphics(c, room);
        }

        private static void DropGraphics(Centipede c, Room room)
        {
            GraphicsModule old = c.graphicsModule;
            room.drawableObjects.Remove(old);
            foreach (RoomCamera cam in room.game.cameras)
            {
                var leasers = (List<RoomCamera.SpriteLeaser>)LeasersField.GetValue(cam);
                for (int i = leasers.Count - 1; i >= 0; i--)
                    if (leasers[i].drawableObject == old) { leasers[i].CleanSpritesAndRemove(); leasers.RemoveAt(i); }
            }
            c.DisposeGraphicsModule();
        }

        private static void AddGraphics(Centipede c, Room room)
        {
            c.InitiateGraphicsModule();
            room.drawableObjects.Add(c.graphicsModule);
            foreach (RoomCamera cam in room.game.cameras)
                if (cam.room == room) cam.NewObjectInRoom(c.graphicsModule);
        }

        /// <summary>只用来画的 n 节飞蜈蚣：不进房间的生物与更新列表（没有 AI 与碰撞，别的生物也注意不到），只把原版画法挂进房间与镜头；调用方每 tick 摆身体、更新画法。</summary>
        internal static Centipede Puppet(Room room, int n)
        {
            var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Centiwing), null,
                new WorldCoordinate(room.abstractRoom.index, 0, 0, -1), room.game.GetNewID()) { saveCreature = false };
            _pending = n;
            var c = new Centipede(ac, room.world);
            _pending = 0;
            ac.realizedCreature = c;
            c.room = room;
            AddGraphics(c, room);
            return c;
        }

        internal static void RemovePuppet(Centipede c)
        {
            if (c.room != null && c.graphicsModule != null) DropGraphics(c, c.room);
            c.room = null;
        }
    }
}
