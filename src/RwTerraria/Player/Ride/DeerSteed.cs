using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 雨鹿坐骑：谁都能骑、不会甩人；坐在背最高处，只听左右，不进管。
    internal static class DeerSteed
    {
        internal sealed class Steed : Riding.Kind
        {
            internal override bool Is(Creature c) => c is Deer;
            internal override float Like(Creature c, Player p) => 1f;
            internal override bool Pipes => false;
            internal override bool Sideways => true;
            internal override bool Befriends => false;
            internal override int Lead => 10;

            // 0 头、1 到 4 由前往后是躯干（腿挂在 1、2 上）、5 鹿角
            internal override void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing)
            {
                BodyChunk front = c.bodyChunks[1], back = c.bodyChunks[2];
                up = Vector2.up;
                feet = new Vector2((front.pos.x + back.pos.x) / 2f, Mathf.Max(front.pos.y + front.rad, back.pos.y + back.rad) - 4f);
                facing = c.bodyChunks[0].pos.x < back.pos.x ? -1 : 1;
            }
        }

        internal static void Enable()
        {
            On.DeerAI.Update += (orig, self) =>
            {
                orig(self);
                if (Riding.Drive(self, out _, out _, out _)) self.behavior = DeerAI.Behavior.Idle;
            };
        }
    }
}
