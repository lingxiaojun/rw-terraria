using System;
using System.Collections.Generic;
using RainMeadow;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Online
{
    // 化身的弹幕：本机把自己宿主里当前房间的弹幕状态发出去，远端在对方化身的宿主里摆成镜像弹幕。
    internal sealed class TerraProjData : OnlineEntity.EntityData
    {
        // 一次同步的弹幕上限，超出的不发（大量同时存在的弹幕只影响别人眼里的画面）
        private const int Max = 64;

        private State _latest, _applied;

        public override EntityDataState MakeState(OnlineEntity entity, OnlineResource inResource) =>
            ((OnlinePhysicalObject)entity).apo.realizedObject is Player p && p.room != null && ProjectileHost.TryGet(p, out ProjectileHost h) ? new State(h) : null;

        internal void ApplyTo(Player p)
        {
            ProjectileHost h = ProjectileHost.For(p);
            State s = _latest;
            if (s != null && s != _applied)
            {
                _applied = s;
                for (int i = 0; i < s.serial.Length; i++)
                {
                    Proj m = h.Mirror(s.serial[i], s.type[i]);
                    if (m == null) continue;
                    m.Position = s.pos[i];
                    m.Velocity = s.vel[i];
                    m.Rotation = s.rot[i];
                    m.Frame = s.frame[i];
                    m.Direction = s.dir[i];
                    m.SpriteDirection = s.spriteDir[i];
                    m.Alpha = s.alpha[i];
                    m.Scale = s.scale[i];
                    m.Width = s.size[i * 2];
                    m.Height = s.size[i * 2 + 1];
                    m.Damage = s.damage[i];
                    m.Hostile = s.hostile[i];
                    m.Friendly = !s.hostile[i];
                    m.HostileSource = s.source[i] == "" ? null : s.source[i];
                    for (int k = 0; k < 3; k++)
                    {
                        m.Ai[k] = s.ai[i * 3 + k];
                        m.LocalAi[k] = s.localAi[i * 3 + k];
                    }
                }
                h.EndMirror();
            }
            h.TickMirror(PlayerSys.TerraPlayers.Local(p.room));
        }

        internal sealed class State : EntityDataState
        {
            [OnlineField(group: "id")] internal int[] serial;
            [OnlineField(group: "id")] internal int[] type;
            [OnlineField(group: "id")] internal int[] size;
            [OnlineField(group: "id")] internal bool[] hostile;
            [OnlineField(group: "id")] internal int[] damage;
            [OnlineField(group: "id")] internal string[] source;
            [OnlineField] internal Vector2[] pos;
            [OnlineField] internal Vector2[] vel;
            [OnlineField] internal float[] rot;
            [OnlineField] internal int[] frame;
            [OnlineField] internal sbyte[] dir;
            [OnlineField] internal sbyte[] spriteDir;
            [OnlineField] internal int[] alpha;
            [OnlineField] internal float[] scale;
            [OnlineField] internal float[] ai;
            [OnlineField] internal float[] localAi;

            public State() { }

            internal State(ProjectileHost h)
            {
                var list = new List<Proj>();
                foreach (Proj p in h.All)
                    if (p.Active && p.RemoteSerial == 0 && p.Room == h.Player.room && list.Count < Max) list.Add(p);
                int n = list.Count;
                serial = new int[n]; type = new int[n]; size = new int[n * 2]; hostile = new bool[n]; damage = new int[n]; source = new string[n];
                pos = new Vector2[n]; vel = new Vector2[n]; rot = new float[n]; frame = new int[n]; dir = new sbyte[n]; spriteDir = new sbyte[n];
                alpha = new int[n]; scale = new float[n]; ai = new float[n * 3]; localAi = new float[n * 3];
                for (int i = 0; i < n; i++)
                {
                    Proj p = list[i];
                    serial[i] = p.Serial;
                    type[i] = p.Type;
                    size[i * 2] = p.Width;
                    size[i * 2 + 1] = p.Height;
                    hostile[i] = p.Hostile;
                    damage[i] = p.Damage;
                    source[i] = p.HostileSource ?? "";
                    pos[i] = p.Position;
                    vel[i] = p.Velocity;
                    rot[i] = p.Rotation;
                    frame[i] = p.Frame;
                    dir[i] = (sbyte)p.Direction;
                    spriteDir[i] = (sbyte)p.SpriteDirection;
                    alpha[i] = p.Alpha;
                    scale[i] = p.Scale;
                    for (int k = 0; k < 3; k++)
                    {
                        ai[i * 3 + k] = p.Ai[k];
                        localAi[i * 3 + k] = p.LocalAi[k];
                    }
                }
            }

            public override void ReadTo(OnlineEntity.EntityData data, OnlineEntity onlineEntity) => ((TerraProjData)data)._latest = this;

            public override Type GetDataType() => typeof(TerraProjData);
        }
    }
}
