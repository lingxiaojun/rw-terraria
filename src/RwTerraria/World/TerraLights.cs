using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    /// <summary>泰拉的瞬时光点：每帧加的彩色光，下一 tick 用雨世界 LightSource 池显示，不再加就熄灭；相距不到 2 格的并成一个。</summary>
    internal sealed class TerraLights : UpdatableAndDeletable
    {
        private const int Pool = 32;
        private const float MergeTiles = 2f, Fade = 0.2f, Decay = 0.91f;

        private struct Point
        {
            internal Vector2 Pos;
            internal Vector3 Rgb;
        }

        private static readonly ConditionalWeakTable<Room, TerraLights> Table = new ConditionalWeakTable<Room, TerraLights>();

        private readonly List<Point> _pending = new List<Point>();
        private readonly LightSource[] _sources = new LightSource[Pool];
        private int _lit;

        internal static int Lit(Room room) => room != null && Table.TryGetValue(room, out TerraLights l) && !l.slatedForDeletetion ? l._lit : 0;

        private TerraLights(Room room) { this.room = room; }

        private static TerraLights For(Room room)
        {
            if (Table.TryGetValue(room, out TerraLights l) && !l.slatedForDeletetion) return l;
            if (l != null) Table.Remove(room);
            l = new TerraLights(room);
            Table.Add(room, l);
            room.AddObject(l);
            return l;
        }

        /// <summary>pos 为泰拉 px（房间左上原点，y 向下）；rgb 为泰拉光照强度，可大于 1。</summary>
        internal static void Add(Room room, Vector2 pos, float r, float g, float b)
        {
            if (room == null || (r <= 0f && g <= 0f && b <= 0f)) return;
            TerraLights l = For(room);
            var rgb = new Vector3(r, g, b);
            float merge = MergeTiles * 16f;
            for (int i = 0; i < l._pending.Count; i++)
            {
                Point p = l._pending[i];
                if ((p.Pos - pos).sqrMagnitude > merge * merge) continue;
                if (rgb.magnitude > p.Rgb.magnitude) p.Pos = pos;
                p.Rgb = Vector3.Max(p.Rgb, rgb);
                l._pending[i] = p;
                return;
            }
            if (l._pending.Count < Pool) l._pending.Add(new Point { Pos = pos, Rgb = rgb });
        }

        internal static void AddTorch(Room room, Vector2 pos, int torchId, float amount = 1f)
        {
            Vector3 c = TorchColor(torchId) * amount;
            Add(room, pos, c.x, c.y, c.z);
        }

        internal static float Radius(float intensity, float decay = Decay) => intensity <= Fade ? 0f : Mathf.Log(Fade / intensity) / Mathf.Log(decay) * 10f;

        public override void Update(bool eu)
        {
            base.Update(eu);
            float roomH = WorldSys.FineGrid.For(room).Height * 10f;
            float decay = Decay * TerraLight.DecayScale(room);
            for (int i = 0; i < Pool; i++)
            {
                LightSource s = _sources[i];
                if (i < _pending.Count)
                {
                    Point p = _pending[i];
                    float max = Mathf.Max(p.Rgb.x, Mathf.Max(p.Rgb.y, p.Rgb.z));
                    Vector2 at = TerraScale.ToRoom(p.Pos, roomH);
                    Color col = new Color(p.Rgb.x / Mathf.Max(1f, max), p.Rgb.y / Mathf.Max(1f, max), p.Rgb.z / Mathf.Max(1f, max));
                    if (s == null || s.slatedForDeletetion || s.room != room)
                    {
                        s = _sources[i] = new LightSource(at, false, col, this) { requireUpKeep = false };
                        s.HardSetPos(at);
                        s.HardSetRad(Radius(max, decay));
                        s.HardSetAlpha(1f);
                        room.AddObject(s);
                    }
                    else
                    {
                        s.setPos = at;
                        s.setRad = Radius(max, decay);
                        s.setAlpha = 1f;
                        s.color = col;
                    }
                }
                else if (s != null && !s.slatedForDeletetion)
                {
                    s.setAlpha = 0f;
                    s.setRad = 0f;
                }
            }
            _lit = _pending.Count;
            _pending.Clear();
        }

        public override void Destroy()
        {
            foreach (LightSource s in _sources) s?.Destroy();
            base.Destroy();
        }

        private static readonly Vector3[] Torches =
        {
            new Vector3(1f, 0.95f, 0.8f), new Vector3(0f, 0.1f, 1.3f), new Vector3(1f, 0.1f, 0.1f), new Vector3(0f, 1f, 0.1f),
            new Vector3(0.9f, 0f, 0.9f), new Vector3(1.4f, 1.4f, 1.4f), new Vector3(0.9f, 0.9f, 0f), new Vector3(0.75f, 0.3f, 1f),
            new Vector3(1f, 1.6f, 0.5f), new Vector3(0.75f, 0.85f, 1.4f), new Vector3(1f, 0.5f, 0f), new Vector3(1.4f, 1.4f, 0.7f),
            new Vector3(0.75f, 1.35f, 1.5f), new Vector3(0.95f, 0.75f, 1.3f), new Vector3(1f, 1f, 1f), new Vector3(1f, 0f, 1f),
            new Vector3(1.4f, 0.85f, 0.55f), new Vector3(0.25f, 1.3f, 0.8f), new Vector3(0.95f, 0.4f, 1.4f), new Vector3(1.4f, 0.7f, 0.5f),
            new Vector3(1.25f, 0.6f, 1.2f), new Vector3(0.75f, 1.45f, 0.9f), new Vector3(0.3f, 0.78f, 1.2f), new Vector3(0.81f, 0.5f, 1.08f),
        };

        internal static Vector3 TorchColor(int torchId) => torchId >= 0 && torchId < Torches.Length ? Torches[torchId] : Vector3.zero;

        internal static int TorchOfItem(int item)
        {
            switch (item)
            {
                case 8: return 0;
                case 4388: return 21;
            }
            return item >= 427 && item <= 433 ? item - 426 : -1;
        }
    }
}
