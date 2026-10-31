using UnityEngine;

namespace RwTerraria.Items
{
    // 手持网格：喙形曲线、闭合方式和内侧细齿。
    internal static class MirosBeakArt
    {
        internal const float Length = 100f;
        internal const float Unit = Length / 65f;
        internal const int Teeth = 14;

        internal static float Shape(float t) => Mathf.Max(1f - t, Mathf.Sin(t * Mathf.PI));
        internal static Vector2 Dir(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        internal static Vector2 Vertex(int jaw, int vertex, float open)
        {
            float side = jaw == 0 ? -1f : 1f;
            if (vertex == 0) return new Vector2(6f, 0f) * Unit;
            if (vertex == 1) return new Vector2(0f, side * 6f) * Unit;
            Vector2 dir = Dir(side * open * Mathf.PI / 3f);
            Vector2 inward = new Vector2(dir.y, -dir.x) * side;
            float width = Mathf.Lerp(5f, 7f, open);
            if (vertex == 12) return (dir * 65f + inward * (width * 0.75f * open)) * Unit;
            float t = (vertex / 2) / 6f;
            Vector2 at = Vector2.right * (6f * (1f - t) * open) + dir * (65f * t);
            return (at - (vertex % 2 == 1 ? inward * (width * Shape(t)) : Vector2.zero)) * Unit;
        }

        internal static void Tooth(int jaw, int tooth, float open, out Vector2 at, out Vector2 direction, out float length)
        {
            float side = jaw == 0 ? -1f : 1f;
            float t = Mathf.Lerp(0.12f, 0.9f, tooth / (float)(Teeth - 1));
            Vector2 dir = Dir(side * open * Mathf.PI / 3f);
            Vector2 inward = new Vector2(dir.y, -dir.x) * side;
            at = (Vector2.right * (6f * (1f - t) * open) + dir * (65f * t)) * Unit;
            direction = (-inward - dir * Mathf.Lerp(-1f, 1f, t)).normalized;
            length = Shape(t) * Mathf.InverseLerp(0f, 0.1f, open) * (3f + tooth % 3) * Unit;
        }
    }
}
