using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 飞行眼（恶魔眼一类）：逐轴加速追目标，撞墙反弹，水里上浮。
    [NpcAiStyle(2)]
    internal sealed class Ai002FloatingEye : NpcAi
    {
        internal override void AI(TerraCreature n)
        {
            Bounce(n);
            n.TargetClosest();
            float k = 1f + (1f - n.Scale);
            Steer(n, 4f * k, 1.5f * k, 0.1f, 0.04f);
            int dust = ContentDb.Int(n.AiData, "dust", 5);
            if (dust >= 0 && Random.Range(0, 40) == 0)
            {
                TerraDust d = TileFeedback.For(n.room).NewDustDirect(new Vector2(n.Position.x, n.Position.y + n.Height * 0.25f), n.Width, (int)(n.Height * 0.5f), dust, n.Velocity.x, 2f);
                d.Velocity.x *= 0.5f;
                d.Velocity.y *= 0.1f;
            }
            if (n.Wet) Surface(n);
        }

        internal static void Bounce(TerraCreature n)
        {
            ref Vector2 v = ref n.Velocity;
            if (n.CollideX)
            {
                v.x = n.OldVelocity.x * -0.5f;
                if (n.Direction == -1 && v.x > 0f && v.x < 2f) v.x = 2f;
                if (n.Direction == 1 && v.x < 0f && v.x > -2f) v.x = -2f;
            }
            if (n.CollideY)
            {
                v.y = n.OldVelocity.y * -0.5f;
                if (v.y > 0f && v.y < 1f) v.y = 1f;
                if (v.y < 0f && v.y > -1f) v.y = -1f;
            }
        }

        internal static void Steer(TerraCreature n, float maxX, float maxY, float ax, float ay)
        {
            ref Vector2 v = ref n.Velocity;
            if (n.Direction == -1 && v.x > -maxX)
            {
                v.x -= ax;
                if (v.x > maxX) v.x -= ax;
                else if (v.x > 0f) v.x += ax * 0.5f;
                if (v.x < -maxX) v.x = -maxX;
            }
            else if (n.Direction == 1 && v.x < maxX)
            {
                v.x += ax;
                if (v.x < -maxX) v.x += ax;
                else if (v.x < 0f) v.x -= ax * 0.5f;
                if (v.x > maxX) v.x = maxX;
            }
            if (n.DirectionY == -1 && v.y > -maxY)
            {
                v.y -= ay;
                if (v.y > maxY) v.y -= ay * 1.25f;
                else if (v.y > 0f) v.y += ay * 0.75f;
                if (v.y < -maxY) v.y = -maxY;
            }
            else if (n.DirectionY == 1 && v.y < maxY)
            {
                v.y += ay;
                if (v.y < -maxY) v.y += ay * 1.25f;
                else if (v.y < 0f) v.y -= ay * 0.75f;
                if (v.y > maxY) v.y = maxY;
            }
        }

        internal static void Surface(TerraCreature n)
        {
            if (n.Velocity.y > 0f) n.Velocity.y *= 0.95f;
            n.Velocity.y -= 0.5f;
            if (n.Velocity.y < -4f) n.Velocity.y = -4f;
            n.TargetClosest();
        }

        internal override bool FallThroughPlatforms(TerraCreature n) => true;

        internal override void FindFrame(TerraCreature n)
        {
            if (n.Velocity.x > 0f) { n.SpriteDirection = 1; n.Rotation = Mathf.Atan2(n.Velocity.y, n.Velocity.x); }
            if (n.Velocity.x < 0f) { n.SpriteDirection = -1; n.Rotation = Mathf.Atan2(n.Velocity.y, n.Velocity.x) + 3.14f; }
            n.FrameCounter += 1.0;
            if (n.FrameCounter >= 8.0)
            {
                n.Frame++;
                n.FrameCounter = 0.0;
            }
            if (n.Frame >= n.Spec.Frames) n.Frame = 0;
        }
    }
}
