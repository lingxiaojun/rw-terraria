using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 地面蜘蛛：走向目标、按墙高起跳，背后有墙时变成 ai.wall 的爬墙形态。
    [NpcAiStyle(3)]
    internal sealed class Ai003Fighter : NpcAi
    {
        private const int StuckAt = 60;
        private const float StepBoost = 8f, PlayerWidth = 20f;

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            var data = n.AiData;
            float speed = ContentDb.Float(data, "speed", 2f), accel = ContentDb.Float(data, "accel", 0.07f);
            ref Vector2 v = ref n.Velocity;
            if (n.Target != null && PlayerSys.PlayerBody.For(n.Target).Hitbox.yMax == n.Position.y + n.Height) n.DirectionY = -1;
            bool stopped = v.x == 0f;
            bool turning = v.y == 0f && (v.x > 0f && n.Direction < 0 || v.x < 0f && n.Direction > 0);
            if (n.Position.x == n.OldPosition.x || ai[3] >= StuckAt || turning) ai[3] += 1f;
            else if (Mathf.Abs(v.x) > 0.9f && ai[3] > 0f) ai[3] -= 1f;
            if (ai[3] > StuckAt * 10) ai[3] = 0f;
            if (n.Target != null && PlayerSys.PlayerBody.For(n.Target).Hitbox.Overlaps(n.Hitbox)) ai[3] = 0f;
            if (ai[3] < StuckAt)
            {
                n.TargetClosest();
                if (n.DirectionY > 0 && n.Target != null && PlayerSys.PlayerBody.For(n.Target).Center.y <= n.Position.y + n.Height) n.DirectionY = -1;
            }
            else
            {
                if (v.x != 0f) ai[0] = 0f;
                else if (v.y == 0f && ++ai[0] >= 2f)
                {
                    n.Direction *= -1;
                    n.SpriteDirection = n.Direction;
                    ai[0] = 0f;
                }
                if (n.Direction == 0) n.Direction = 1;
            }
            if (v.x < -speed || v.x > speed)
            {
                if (v.y == 0f) v *= 0.8f;
            }
            else if (v.x < speed && n.Direction == 1) v.x = Mathf.Min(speed, v.x + accel);
            else if (v.x > -speed && n.Direction == -1) v.x = Mathf.Max(-speed, v.x - accel);

            Ai040Climber.Spit(n);
            if (v.y == 0f && Ai040Climber.WallForm(n) is TerraSpec wall && Ai040Climber.CanStickToWalls(n) && n.Transform(wall, "wall")) return;

            PlayerSys.TerraTiles t = n.Tiles;
            bool onGround = false;
            if (v.y == 0f)
            {
                int below = (int)(n.Position.y + n.Height + 7f) / 16, above = (int)(n.Position.y - 9f) / 16;
                int x0 = (int)n.Position.x / 16, x1 = (int)(n.Position.x + n.Width) / 16;
                for (int x = (int)(n.Position.x + 8f) / 16; x <= (int)(n.Position.x + n.Width - 8f) / 16; x++)
                {
                    if (t.Solid(x, above)) { onGround = false; break; }
                    if (x >= x0 && x <= x1 && Floor(t, x, below)) onGround = true;
                }
            }
            if (v.y >= 0f) StepUp(n, t);
            if (onGround) Jump(n, t, stopped);
        }

        private static bool Floor(in PlayerSys.TerraTiles t, int i, int j) => t.Solid(i, j) || t.Platform(i, j);

        private static void StepUp(TerraCreature n, in PlayerSys.TerraTiles t)
        {
            int dir = n.Velocity.x < 0f ? -1 : n.Velocity.x > 0f ? 1 : 0;
            float x = n.Position.x + n.Velocity.x, bottom = n.Position.y + n.Height;
            int i = (int)((x + n.Width / 2 + (n.Width / 2 + 1) * dir) / 16f), j = (int)((bottom - 1f) / 16f);
            if (!(i * 16f < x + n.Width && i * 16f + 16f > x)) return;
            if (!t.Solid(i, j) || t.Solid(i, j - 1) || t.Solid(i, j - 2) || t.Solid(i, j - 3) || t.Solid(i - dir, j - 3)) return;
            float top = j * 16f;
            if (top < bottom && bottom - top <= 16.1f + StepBoost) n.Position.y = top - n.Height;
        }

        private static void Jump(TerraCreature n, in PlayerSys.TerraTiles t, bool stopped)
        {
            ref Vector2 v = ref n.Velocity;
            if (!(v.x < 0f && n.SpriteDirection == -1 || v.x > 0f && n.SpriteDirection == 1)) return;
            int i = (int)((n.Position.x + n.Width / 2 + (n.Width / 2 + 16) * n.Direction) / 16f), j = (int)((n.Position.y + n.Height - 15f) / 16f);
            if (n.Height >= 32 && t.Solid(i, j - 2)) v.y = t.Solid(i, j - 3) ? -8f : -7f;
            else if (t.Solid(i, j - 1)) v.y = -6f;
            else if (n.Position.y + n.Height - j * 16 > 20f && t.Solid(i, j)) v.y = -5f;
            else if (n.DirectionY < 0 && !Floor(t, i, j + 1) && !Floor(t, i + n.Direction, j + 1))
            {
                v.y = -8f;
                v.x *= 1.5f;
            }
            if (v.y == 0f && stopped && n.AiState[3] == 1f) v.y = -5f;
            if (v.y != 0f || WorldOptions.Difficulty < Difficulty.Expert || n.Target == null) return;
            Rect box = PlayerSys.PlayerBody.For(n.Target).Hitbox;
            Vector2 tc = PlayerSys.PlayerBody.For(n.Target).Center;
            if (!(box.yMax < n.Position.y) || Mathf.Abs(n.Center.x - tc.x) >= PlayerWidth * 3f || !n.CanHitLine(n.Center, tc)) return;
            if (box.yMax > n.Position.y - 6 * 16) { v.y = -7.9f; return; }
            int cx = (int)(n.Center.x / 16f), cy = (int)((n.Position.y + n.Height) / 16f) - 1;
            for (int y = cy; y > cy - 6; y--)
                if (t.Platform(cx, y)) { v.y = -7.9f; return; }
        }

        internal override bool FallThroughPlatforms(TerraCreature n) => n.DirectionY == 1;

        internal override void FindFrame(TerraCreature n)
        {
            if (n.Velocity.y != 0f)
            {
                n.FrameCounter = -12.0;
                n.Frame = n.Velocity.y < 0f ? 5 : 6;
                return;
            }
            n.SpriteDirection = n.Direction;
            n.FrameCounter += Mathf.Abs(n.Velocity.x) * 1.1f;
            if (n.FrameCounter < -6.0) n.Frame = 6;
            else if (n.FrameCounter < 0.0) n.Frame = 7;
            else if (n.FrameCounter < 6.0) n.Frame = 1;
            else if (n.FrameCounter < 12.0) n.Frame = 2;
            else if (n.FrameCounter < 18.0) n.Frame = 3;
            else n.FrameCounter = 0.0;
        }
    }
}
