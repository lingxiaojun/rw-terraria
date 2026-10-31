using UnityEngine;

namespace RwTerraria.Creatures
{
    // 跳跳兽：小跳接大跳追目标，卡住掉头。
    [NpcAiStyle(41)]
    internal sealed class Ai041Derpling : NpcAi
    {
        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            ref Vector2 v = ref n.Velocity;
            if (ai[2] > 1f) ai[2] -= 1f;
            if (ai[2] == 0f)
            {
                ai[0] = -100f;
                ai[2] = 1f;
                n.TargetClosest();
                n.SpriteDirection = n.Direction;
            }
            if (v.y == 0f)
            {
                if (ai[3] == n.Position.x)
                {
                    n.Direction *= -1;
                    ai[2] = 300f;
                }
                ai[3] = 0f;
                v.x *= 0.8f;
                if (v.x > -0.1f && v.x < 0.1f) v.x = 0f;
                ai[0] += 2f;
                float dist = n.Target != null ? (PlayerSys.PlayerBody.For(n.Target).Center - n.Center).magnitude : float.PositiveInfinity;
                ai[0] += (int)Mathf.Min(400f / dist * 5f, 30f);
                if (ai[0] >= 0f)
                {
                    if (ai[2] == 1f) n.TargetClosest();
                    bool mid = dist < 350f && dist > 200f;
                    if (ai[1] == 2f)
                    {
                        v.y = -11.5f;
                        v.x += 2f * n.Direction;
                        if (mid) v.x += n.Direction;
                        ai[0] = -200f;
                        ai[1] = 0f;
                        ai[3] = n.Position.x;
                    }
                    else
                    {
                        v.y = -7.5f;
                        v.x += 4 * n.Direction;
                        if (mid) v.x += n.Direction;
                        ai[0] = -120f;
                        ai[1] += 1f;
                    }
                }
                else if (ai[0] >= -30f) n.AiAction = 1;
                n.SpriteDirection = n.Direction;
                return;
            }
            if (n.Target == null) return;
            Rect box = PlayerSys.PlayerBody.For(n.Target).Hitbox;
            bool above = false;
            if (n.Position.y + n.Height < box.yMin && n.Position.x + n.Width > box.xMin && n.Position.x < box.xMax)
            {
                above = true;
                v.x *= 0.92f;
                if (v.y < 0f)
                {
                    v.y *= 0.9f;
                    v.y += 0.1f;
                }
            }
            if (!above && (n.Direction == 1 && v.x < 4f || n.Direction == -1 && v.x > -4f))
            {
                if (n.Direction == -1 && v.x < 0.1f || n.Direction == 1 && v.x > -0.1f) v.x += 0.2f * n.Direction;
                else v.x *= 0.93f;
            }
        }

        internal override void FindFrame(TerraCreature n)
        {
            if (n.Velocity.y == 0f)
            {
                n.FrameCounter += 1.0;
                if (n.FrameCounter >= 10.0)
                {
                    n.FrameCounter = 30.0;
                    n.Frame = 0;
                }
                else n.Frame = 1;
            }
            else
            {
                if (n.Velocity.y > 0f) n.FrameCounter = 0.0;
                n.Frame = 2;
            }
        }
    }
}
