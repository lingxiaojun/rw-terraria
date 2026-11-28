using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>蜥蜴头盾：挡下头前方的攻击，打进张开的嘴里加伤。</summary>
    internal static class HeadShield
    {
        internal enum Result { None, Shield, Mouth }

        internal const float ShieldMult = 0.1f, MouthMult = 1.5f, ShieldKnockBack = 1f / 3f;

        internal static Result Check(Creature c, Vector2 point, Vector2 dir)
        {
            if (!(c is Lizard l) || l.dead || l.room == null || dir.sqrMagnitude < 1e-6f) return Result.None;
            float h = H(l.room);
            if (Nearest(l, TerraScale.ToRoom(point, h)) != 0) return Result.None;
            return Judge(l, new Vector2(dir.x, -dir.y).normalized);
        }

        internal static Result CheckSwing(Creature c, Rect box, Vector2 from)
        {
            if (!(c is Lizard l) || l.dead || l.room == null) return Result.None;
            float h = H(l.room);
            for (int i = 1; i < l.bodyChunks.Length; i++)
                if (Items.ItemUser.Touches(box, TerraScale.ToTerra(l.bodyChunks[i].pos, h), Creatures.MonsterBody.HitRadius(l.bodyChunks[i]), default)) return Result.None;
            Vector2 head = TerraScale.ToTerra(l.bodyChunks[0].pos, h);
            return Check(c, head, head - from);
        }

        internal static float Mult(Result r) => r == Result.Shield ? ShieldMult : r == Result.Mouth ? MouthMult : 1f;

        internal static void Feedback(Creature c, Result r, Vector2 point, Vector2 dir)
        {
            if (r == Result.Mouth) return;
            if (r != Result.Shield) return;
            Room room = c.room;
            if (room == null) return;
            room.PlaySound(SoundID.Lizard_Head_Shield_Deflect, c.bodyChunks[0]);
            Vector2 at = TerraScale.ToRoom(point, H(room)), back = -new Vector2(dir.x, -dir.y).normalized;
            for (int i = 0; i < 6; i++)
                room.AddObject(new Spark(at, back * Random.Range(2f, 6f) + Custom.RNV() * Random.Range(1f, 4f), Color.white, null, 10, 20));
        }

        private static Result Judge(Lizard l, Vector2 dir) => Judge(dir, l.bodyChunks[0].Rotation, l.JawOpen, l.lizardParams.headShieldAngle);

        // dir 是打来的方向，face 是头节的 Rotation（指离参照节）；用托管的转角算，模拟器里也对
        internal static Result Judge(Vector2 dir, Vector2 face, float jaw, float shieldAngle)
        {
            if (dir.y <= 0f)
            {
                float t = Vector2.SignedAngle(dir, Vector2.up) * 0.1f * Mathf.Deg2Rad, c = Mathf.Cos(t), s = Mathf.Sin(t);
                if (Vector2.Angle(new Vector2(dir.x * c - dir.y * s, dir.x * s + dir.y * c), -face) < Mathf.Lerp(-15f, 11f, jaw)) return Result.Mouth;
            }
            return Vector2.Angle(dir, -face) < shieldAngle + 20f * jaw ? Result.Shield : Result.None;
        }

        private static float H(Room room) => FineGrid.For(room).Height * 10f;

        internal static int Nearest(Creature c, Vector2 roomPoint)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < c.bodyChunks.Length; i++)
            {
                float d = Vector2.Distance(c.bodyChunks[i].pos, roomPoint) - Creatures.MonsterBody.HitRadius(c.bodyChunks[i]);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
    }
}
