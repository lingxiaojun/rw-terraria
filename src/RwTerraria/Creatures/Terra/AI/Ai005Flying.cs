using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Creatures
{
    [NpcAiStyle(5)]
    internal sealed class Ai005Flying : NpcAi
    {
        private const float Bounce = 0.7f;

        internal override void AI(TerraCreature n)
        {
            var data = n.AiData;
            float speed = ContentDb.Float(data, "speed", 5f), acc = ContentDb.Float(data, "accel", 0.1f);
            n.TargetClosest();
            Vector2 want;
            if (n.Target == null) want = new Vector2(n.Direction * speed / 2f, -speed / 2f);
            else
            {
                Vector2 t = PlayerSys.PlayerBody.For(n.Target).Center, c = n.Center;
                want = new Vector2((int)(t.x / 8f) * 8 - (int)(c.x / 8f) * 8, (int)(t.y / 8f) * 8 - (int)(c.y / 8f) * 8);
                float len = want.magnitude;
                want = len == 0f ? n.Velocity : want * (speed / len);
            }
            ref Vector2 v = ref n.Velocity;
            if (v.x < want.x) { v.x += acc; if (v.x < 0f && want.x > 0f) v.x += acc; }
            else if (v.x > want.x) { v.x -= acc; if (v.x > 0f && want.x < 0f) v.x -= acc; }
            if (v.y < want.y) { v.y += acc; if (v.y < 0f && want.y > 0f) v.y += acc; }
            else if (v.y > want.y) { v.y -= acc; if (v.y > 0f && want.y < 0f) v.y -= acc; }
            if (ContentDb.Bool(data, "faceTarget"))
            {
                if (want.x > 0f) { n.SpriteDirection = 1; n.Rotation = Mathf.Atan2(want.y, want.x); }
                else if (want.x < 0f) { n.SpriteDirection = -1; n.Rotation = Mathf.Atan2(want.y, want.x) + 3.14f; }
            }
            if (n.CollideX)
            {
                v.x = n.OldVelocity.x * -Bounce;
                if (n.Direction == -1 && v.x > 0f && v.x < 2f) v.x = 2f;
                if (n.Direction == 1 && v.x < 0f && v.x > -2f) v.x = -2f;
            }
            if (n.CollideY)
            {
                v.y = n.OldVelocity.y * -Bounce;
                if (v.y > 0f && v.y < 1.5f) v.y = 2f;
                if (v.y < 0f && v.y > -1.5f) v.y = -2f;
            }
        }

        internal override bool FallThroughPlatforms(TerraCreature n) => true;

        internal override void FindFrame(TerraCreature n)
        {
            var data = n.AiData;
            int dust = ContentDb.Int(data, "dust", -1);
            if (dust >= 0)
            {
                TerraDust d = TileFeedback.For(n.room).NewDustDirect(n.Position - n.Velocity, n.Width, n.Height, dust, n.Velocity.x * 0.2f, n.Velocity.y * 0.2f, 100, default, 2f);
                d.NoGravity = true;
                d.Velocity *= 0.3f;
            }
            if (!ContentDb.Bool(data, "faceTarget"))
            {
                if (n.Velocity.x > 0f) n.SpriteDirection = 1;
                if (n.Velocity.x < 0f) n.SpriteDirection = -1;
                n.Rotation = n.Velocity.x * 0.2f;
            }
            n.FrameCounter += 1.0;
            if (n.FrameCounter >= ContentDb.Int(data, "frameTicks", 3))
            {
                n.Frame++;
                n.FrameCounter = 0.0;
            }
            if (n.Frame >= n.Spec.Frames) n.Frame = 0;
        }
    }
}
