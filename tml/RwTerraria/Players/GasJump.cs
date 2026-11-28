using Microsoft.Xna.Framework;
using RwTerraria.Common;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 压缩气囊：优先于瓶跳的空中弹射，每次腾空 1 次（穿齐蜥鳞套 2 次）。
    public class GasJump : ExtraJump
    {
        private const float Speed = 11.5f;

        public override Position GetDefaultPosition() => BeforeBottleJumps;

        public override float GetDurationMultiplier(Player player) => 0f;

        public override void OnRefreshed(Player player) => player.GetModPlayer<GasPlayer>().Left = player.GetModPlayer<RwPlayer>().LizardSet ? 2 : 1;

        // 起跳前竖直速度会先被改成跳跃速度，所以先记下
        public override bool CanStart(Player player)
        {
            player.GetModPlayer<GasPlayer>().Before = player.velocity;
            return true;
        }

        public override void OnStarted(Player player, ref bool playSound)
        {
            playSound = false;
            GasPlayer g = player.GetModPlayer<GasPlayer>();
            int x = (player.controlRight ? 1 : 0) - (player.controlLeft ? 1 : 0);
            Vector2 dir = Vector2.Normalize(new Vector2(x, x == 0 || player.controlUp ? -player.gravDir : 0f));
            Vector2 v = g.Before;
            if (v.Y * player.gravDir > 0f) v.Y = 0f;
            if (x != 0 && v.X * x < 0f) v.X = 0f;
            float along = Vector2.Dot(v, dir);
            if (along < Speed) v += dir * (Speed - along);
            player.velocity = v;
            player.jump = 0;
            player.fallStart = (int)(player.position.Y / 16f);
            if (x != 0) player.direction = x;
            g.Frames = 20;
            g.Flame = 21;
            g.Exhaust = new Vector2(-dir.X * player.direction, -dir.Y * player.gravDir);
            if (--g.Left > 0) player.GetJumpState(this).Available = true;
            RwSound.Play("Cyan_Lizard_Medium_Jump", player.Center);
            for (int i = 0; i < 12; i++)
            {
                Dust d = Dust.NewDustDirect(player.Center - dir * 10f - new Vector2(3f), 6, 6, DustID.Smoke, 0f, 0f, 80, new Color(0.05f, 0.8f, 0.85f), 1.2f);
                d.noGravity = true;
                d.velocity = -dir * Main.rand.NextFloat(3f, 7f) + Main.rand.NextVector2Circular(2f, 2f);
            }
        }
    }

    public class GasPlayer : ModPlayer
    {
        public int Left, Frames, Flame;
        public Vector2 Before;
        public Vector2 Exhaust;
        private float _wingTime;

        // 弹射后翅膀不接手：先收起剩余飞行时间，结束时还回去
        public override void PreUpdateMovement()
        {
            if (Flame > 0) Flame--;
            if (Frames <= 0) return;
            if (Player.wingTime > 0f) (_wingTime, Player.wingTime) = (Player.wingTime, 0f);
            if (--Frames == 0) Player.wingTime = System.Math.Max(Player.wingTime, _wingTime);
        }
    }
}
