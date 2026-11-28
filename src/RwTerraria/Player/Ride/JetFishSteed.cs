using RWCustom;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 喷射鱼坐骑：只在水里听方向，离水就把人放下；好感取个体好感（它的关系判断也只读这个）。
    internal static class JetFishSteed
    {
        internal sealed class Steed : Riding.Kind
        {
            internal override bool Is(Creature c) => c is JetFish;
            internal override float Like(Creature c, Player p) => c.State.socialMemory.GetLike(p.abstractCreature.ID);

            internal override string Lost(Riding.Ride r) =>
                r.Steed.Submersion == 0f && (r.Steed.bodyChunks[0].ContactPoint.y < 0 || r.Steed.bodyChunks[1].ContactPoint.y < 0) ? "stranded" : null;

            internal override void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing)
            {
                BodyChunk head = c.bodyChunks[0], tail = c.bodyChunks[1];
                Vector2 along = Custom.DirVec(tail.pos, head.pos);
                up = Custom.PerpendicularVector(along);
                if (up.y < 0f) up = -up;
                feet = Vector2.Lerp(head.pos, tail.pos, 0.5f) + up * head.rad * 0.5f;
                facing = along.x < 0f ? -1 : 1;
            }
        }

        internal static void Enable()
        {
            On.JetFishAI.Update += (orig, self) =>
            {
                orig(self);
                if (Riding.Drive(self, out _, out _, out _) || self.behavior != JetFishAI.Behavior.Flee && Followers.Steer(self, out _)) self.behavior = JetFishAI.Behavior.Idle;
            };
        }
    }
}
