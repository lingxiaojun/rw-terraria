using System.Collections.Generic;
using RWCustom;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal sealed class CornerRope
    {
        private struct Corner
        {
            internal Vector2 Pos;
            internal int Dx, Dy;
        }

        private const float Thickness = 1f;

        internal Vector2 A, B;
        private Vector2 _lastA, _lastB;
        internal float TotalLength;
        private readonly List<Corner> _bends = new List<Corner>();

        internal CornerRope(Vector2 a, Vector2 b)
        {
            A = _lastA = a;
            B = _lastB = b;
            TotalLength = Vector2.Distance(a, b);
        }

        internal int Count => 2 + _bends.Count;
        internal Vector2 Position(int i) => i == 0 ? A : i - 1 >= _bends.Count ? B : _bends[i - 1].Pos;
        internal Vector2 AConnect => _bends.Count == 0 ? B : _bends[0].Pos;
        internal Vector2 BConnect => _bends.Count == 0 ? A : _bends[_bends.Count - 1].Pos;

        internal void Update(in TerraTiles t, Vector2 a, Vector2 b)
        {
            _lastA = A;
            _lastB = B;
            A = a;
            B = b;
            if (_bends.Count == 0) Collide(t, _lastA, A, _lastB, B, 0, 0);
            else
            {
                Collide(t, BConnect, BConnect, _lastB, B, _bends.Count, 0);
                Collide(t, _lastA, A, AConnect, AConnect, 0, 0);
            }
            var unwrapped = new List<int>();
            for (int i = 0; i < _bends.Count; i++)
                if (!Overlaps(i > 0 ? _bends[i - 1].Pos : A, i < _bends.Count - 1 ? _bends[i + 1].Pos : B, _bends[i])) unwrapped.Add(i);
            for (int i = unwrapped.Count - 1; i >= 0; i--) _bends.RemoveAt(unwrapped[i]);
            TotalLength = 0f;
            for (int i = 1; i < Count; i++) TotalLength += Vector2.Distance(Position(i - 1), Position(i));
            if (_bends.Count > 50) _bends.Clear();
        }

        private void Collide(in TerraTiles t, Vector2 la, Vector2 a, Vector2 lb, Vector2 b, int bend, int recursion)
        {
            if (recursion > 10) return;
            int x0 = TerraCollision.Cell(Mathf.Min(Mathf.Min(la.x, a.x), Mathf.Min(lb.x, b.x))) - 1, x1 = TerraCollision.Cell(Mathf.Max(Mathf.Max(la.x, a.x), Mathf.Max(lb.x, b.x))) + 1;
            int y0 = TerraCollision.Cell(Mathf.Min(Mathf.Min(la.y, a.y), Mathf.Min(lb.y, b.y))) - 1, y1 = TerraCollision.Cell(Mathf.Max(Mathf.Max(la.y, a.y), Mathf.Max(lb.y, b.y))) + 1;
            Corner? best = null;
            float f = float.MaxValue;
            for (int i = x0; i <= x1; i++)
                for (int j = y0; j <= y1; j++)
                {
                    if (!t.Solid(i, j)) continue;
                    for (int dx = -1; dx <= 1; dx += 2)
                    {
                        if (t.Solid(i + dx, j)) continue;
                        for (int dy = -1; dy <= 1; dy += 2)
                        {
                            if (t.Solid(i, j + dy) || t.Solid(i + dx, j + dy)) continue;
                            float r = TerraTiles.Tile * 0.5f + Thickness;
                            var c = new Corner { Pos = new Vector2(i * TerraTiles.Tile + TerraTiles.Tile * 0.5f + dx * r, j * TerraTiles.Tile + TerraTiles.Tile * 0.5f + dy * r), Dx = dx, Dy = dy };
                            if (Overlaps(a, b, c) && c.Pos != la && c.Pos != a && c.Pos != lb && c.Pos != b
                                && (Custom.PointInTriangle(c.Pos, a, la, b) || Custom.PointInTriangle(c.Pos, a, lb, b) || Custom.PointInTriangle(c.Pos, a, la, lb) || Custom.PointInTriangle(c.Pos, la, lb, b))
                                && LineDistance(c.Pos, la, lb) < f)
                            {
                                best = c;
                                f = LineDistance(c.Pos, _lastA, _lastB);
                            }
                        }
                    }
                }
            if (!best.HasValue) return;
            Vector2 pos = best.Value.Pos;
            _bends.Insert(bend, best.Value);
            Vector2 cross = Custom.ClosestPointOnLine(la, lb, pos);
            Collide(t, cross, pos, lb, b, bend + 1, recursion + 1);
            Collide(t, la, a, cross, pos, bend, recursion + 1);
        }

        private static float LineDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            return len < 1e-4f ? Vector2.Distance(p, a) : Mathf.Abs(d.x * (p.y - a.y) - d.y * (p.x - a.x)) / len;
        }

        private static bool Overlaps(Vector2 l1, Vector2 l2, Corner c)
        {
            if (l1.y != l2.y)
            {
                float x = l1.x + (c.Pos.y - l1.y) * (l2.x - l1.x) / (l2.y - l1.y);
                if ((c.Dx < 0 && x < c.Pos.x) || (c.Dx > 0 && x > c.Pos.x)) return false;
            }
            if (l1.x != l2.x)
            {
                float y = l1.y + (c.Pos.x - l1.x) * (l2.y - l1.y) / (l2.x - l1.x);
                if ((c.Dy < 0 && y < c.Pos.y) || (c.Dy > 0 && y > c.Pos.y)) return false;
            }
            return true;
        }
    }
}
