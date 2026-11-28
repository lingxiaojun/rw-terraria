using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 导航从真实状态起算时身边别的身体：按质量比推开猫，别的身体只按此刻速度平移
    internal sealed class NavBodies
    {
        private struct Chunk { internal Vector2 pos, vel; internal float rad, mass; }
        private readonly Chunk[] chunks;
        private readonly float m0, m1;
        private const float Range = 300f;

        private NavBodies(Chunk[] chunks, float m0, float m1) { this.chunks = chunks; this.m0 = m0; this.m1 = m1; }

        internal static NavBodies Of(Player me)
        {
            Room room = me?.room;
            if (room == null || me.collisionLayer < 0 || me.collisionLayer >= room.physicalObjects.Length) return null;
            var l = new List<Chunk>();
            foreach (PhysicalObject o in room.physicalObjects[me.collisionLayer])
            {
                if (o == me || o.room != room || !o.CollideWithObjects || Paired(me, o) || o == me.slugOnBack?.slugcat) continue;
                foreach (BodyChunk c in o.bodyChunks)
                    if (c.collideWithObjects && (c.pos - me.mainBodyChunk.pos).sqrMagnitude < Range * Range) l.Add(new Chunk { pos = c.pos, vel = c.vel, rad = c.rad, mass = c.mass });
            }
            return l.Count == 0 ? null : new NavBodies(l.ToArray(), me.bodyChunks[0].mass, me.bodyChunks[1].mass);
        }

        private static bool Paired(Player me, PhysicalObject o)
        {
            foreach (var g in me.grasps) if (g?.grabbed == o) return true;
            if (o is Creature c && c.grasps != null) foreach (var g in c.grasps) if (g?.grabbed == me) return true;
            return false;
        }

        internal void Push(ref NavPhys q, int t)
        {
            foreach (Chunk c in chunks)
            {
                Vector2 p = c.pos + c.vel * t;
                Shove(ref q.c0, p, c.rad, c.mass, m0);
                Shove(ref q.c1, p, c.rad, c.mass, m1);
            }
        }

        private static void Shove(ref NavPhys.Chunk me, Vector2 p, float rad, float mass, float mine)
        {
            float rr = me.rad + rad; Vector2 d = me.pos - p; float d2 = d.sqrMagnitude;
            if (d2 >= rr * rr) return;
            float dist = Mathf.Sqrt(d2);
            Vector2 dir = dist > 0f ? d / dist : Vector2.up, push = dir * ((rr - dist) * mass / (mine + mass));
            me.pos += push; me.vel += push;
        }
    }
}
