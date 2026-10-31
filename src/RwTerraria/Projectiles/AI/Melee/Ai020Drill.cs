using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>钻头与链锯：贴在手上朝光标，按住期间续使用动画、转身。</summary>
    [AiStyle(20)]
    internal sealed class Ai020Drill : ProjAi
    {
        internal override void AI(Proj p)
        {
            ItemUser u = p.Owner;
            p.TimeLeft = 60;
            if (p.SoundDelay <= 0)
            {
                bool pick = (p.Item?.Pick ?? 0) > 0;
                ProjSound.Item(p, pick ? 190 : 189, p.Position);
                p.SoundDelay = pick ? 15 : 20;
            }
            Vector2 center = u.Center;
            if (!u.Channel || !u.Stats.CanUseItems || PlayerInventory.For(p.Host.Player).Held?.Type != p.Item?.Type) { p.Kill(); return; }
            float speed = (p.Item?.ShootSpeed ?? 32f) * p.Scale;
            Vector2 d = u.MouseWorld - center;
            p.Velocity = (d.sqrMagnitude < 1e-6f ? new Vector2(u.Direction, 0f) : d.normalized) * speed;
            if (p.Velocity.x > 0f) u.ChangeDir(1);
            else if (p.Velocity.x < 0f) u.ChangeDir(-1);
            p.Direction = u.Direction;
            p.SpriteDirection = p.Direction;
            u.SetDummyItemTime(2);
            p.Position = center - new Vector2(p.Width, p.Height) * 0.5f;
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 1.57f;
            u.ItemRotation = Mathf.Atan2(p.Velocity.y * p.Direction, p.Velocity.x * p.Direction);
            p.Velocity.x *= 1f + Random.Range(-3, 4) * 0.01f;
            if (Random.Range(0, 6) == 0)
            {
                TerraDust dust = TileFeedback.For(p.Room).NewDustDirect(p.Position + p.Velocity * (Random.Range(6, 10) * 0.1f), p.Width, p.Height, 31, 0f, 0f, 80, default, 1.4f);
                dust.Position.x -= 4f;
                dust.NoGravity = true;
                dust.Velocity *= 0.2f;
                dust.Velocity.y = -Random.Range(7, 13) * 0.15f;
            }
        }

        internal override bool Anchored(Proj p) => true;

        internal override bool AutoDirection => false;
    }
}
