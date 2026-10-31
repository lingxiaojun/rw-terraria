using RwTerraria.Audio;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>鱼叉：飞出时让物品保持使用、玩家朝向它。</summary>
    [AiStyle(13)]
    internal sealed class Ai013Harpoon : ProjAi
    {
        internal override void AI(Proj p)
        {
            ItemUser u = p.Owner;
            if (u.Player.dead || Vector2.Distance(u.Center, p.Center) > 2000f) { p.Kill(); return; }
            u.SetDummyItemTime(5);
            if (p.Alpha == 0) u.ChangeDir(p.Center.x > u.Center.x ? 1 : -1);
            Vector2 d = u.Center - p.Center;
            float dist = d.magnitude;
            if (p.Ai[1] > 10f && !u.ControlUseItem) p.Ai[0] = 1f;
            if (p.Ai[0] == 0f)
            {
                if (dist > 1000f) p.Ai[0] = 1f;
                p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 1.57f;
                p.Ai[1] += 1f;
                if (p.Ai[1] > 5f) p.Alpha = 0;
                if (p.Ai[1] >= 17f)
                {
                    p.Ai[1] = 17f;
                    p.Velocity.y += 0.6f;
                    p.Velocity.x *= 0.995f;
                }
            }
            else if (p.Ai[0] == 1f)
            {
                p.TileCollide = false;
                p.Rotation = Mathf.Atan2(d.y, d.x) - 1.57f;
                if (dist < 50f) { p.Kill(); return; }
                p.Velocity = d * (20f / dist);
            }
            if (p.Ai[0] == 0f) u.FaceProjectile(p.Center, p.Alpha, p.Type, 50f);
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            p.Velocity = Vector2.zero;
            p.Ai[0] = 1f;
            ProjSound.Play(p, TerraSoundID.Dig, p.Position);
            return false;
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Penetrate != 1) return;
            if (p.Ai[0] == 0f) p.Velocity = Vector2.zero;
            p.Penetrate = -1;
            p.Ai[0] = 1f;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            Vector2 owner = p.OwnerBody.Center;
            Vector2 v = p.Velocity.sqrMagnitude < 1e-8f ? new Vector2(0f, 0.0001f) : p.Velocity;
            float k = 40f / v.magnitude;
            Vector2 tail = new Vector2(p.Position.x + 8f, p.Position.y + 2f) + (p.Ai[0] == 0f ? -v * k : v * k);
            if (p.Ai[0] == 0f)
            {
                p.LocalAi[1] = (-p.Velocity.x + p.LocalAi[1]) / 2f;
                p.LocalAi[2] = (-p.Velocity.y + p.LocalAi[2]) / 2f;
            }
            else
            {
                p.LocalAi[1] = (p.Velocity.x + p.LocalAi[1] * 4f) / 5f;
                p.LocalAi[2] = (p.Velocity.y + p.LocalAi[2] * 4f) / 5f;
            }
            Vector2 toTail = tail - owner;
            if (toTail.magnitude > 20f) owner += toTail.normalized * 20f;
            Vector2 back = owner - tail;
            tail -= back * (12f / Mathf.Max(1e-3f, back.magnitude)) / 2f;
            string el = RwTerraria.Core.Textures.Element("Images/Chain");
            Vector2 size = RwTerraria.Core.Textures.Size("Images/Chain");
            Vector2 at = tail;
            Vector2 sway = new Vector2(p.LocalAi[1], p.LocalAi[2]);
            for (int n = 0; n < 400; n++)
            {
                Vector2 rest = owner - at;
                float len = rest.magnitude;
                if (len < 25f || float.IsNaN(len)) break;
                at += rest * (12f / len);
                rest = owner - at;
                float rot = Mathf.Atan2(rest.y, rest.x) - 1.57f;
                if (len > 12f && sway.sqrMagnitude > 1e-8f)
                {
                    float w = Mathf.Min(0.5f, len / 1000f);
                    Vector2 m = rest.normalized * rest.magnitude * (1f - w) + sway.normalized * rest.magnitude * w;
                    rot = Mathf.Atan2(m.y, m.x) - 1.57f;
                }
                if (el != null) g.Sprite(el, at, size, size * 0.5f, rot, 1f, false, Color.white);
            }
            g.Generic(p);
        }
    }
}
