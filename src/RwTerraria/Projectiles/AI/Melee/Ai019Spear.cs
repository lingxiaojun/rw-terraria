using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>矛：前 2/3 动画伸出、后 1/3 收回。</summary>
    [AiStyle(19)]
    internal sealed class Ai019Spear : ProjAi
    {
        internal override bool AutoDirection => false;

        private static bool IsLance(int type) => type == 879;

        private static void Terms(int type, out float a, out float back, out float outward)
        {
            switch (type)
            {
                case 46: a = 3f; back = 1.6f; outward = 1.4f; break;
                case 105: a = 3f; back = 2.4f; outward = 2.1f; break;
                case 368: a = 3f; back = 1.5f; outward = 1.4f; break;
                case 47: a = 4f; back = 1.2f; outward = 0.9f; break;
                case 49: case 1103: a = 4f; back = 1.1f; outward = 0.85f; break;
                case 879: a = 28f; back = 0.4f; outward = 0.4f; break;
                case 64: case 215: a = 3f; back = 1.9f; outward = 1.7f; break;
                case 66: case 97: case 212: case 218: a = 3f; back = 2.1f; outward = 1.9f; break;
                default: a = 0f; back = 0f; outward = 0f; break;
            }
        }

        internal override void AI(Proj p)
        {
            var owner = p.Host.Owner;
            p.Direction = owner.Direction;
            owner.MatchItemTimeToItemAnimation();
            int max = Mathf.Max(1, owner.ItemAnimationMax), anim = owner.ItemAnimation, third = max / 3;
            bool lance = IsLance(p.Type);
            if (lance) p.Alpha = Mathf.Max(0, p.Alpha - 40);
            Terms(p.Type, out float a, out float back, out float outward);
            float early = Mathf.Min(anim, third), late = anim - early;
            float offset = a + outward * ((max - third) - late) - back * (third - early);
            p.Center = owner.Center;
            p.Position += p.Velocity * offset;
            p.SpriteDirection = -p.Direction;
            SubProjectiles(p, owner);
            if (lance && owner.Channel && anim < third) owner.SetDummyItemTime(third);
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + Mathf.PI / 2f + Mathf.PI / 4f;
            if (p.SpriteDirection == -1) p.Rotation -= Mathf.PI / 2f;
            Dust(p, owner);
            p.Ai[0] += 1f;
            bool done = p.Ai[0] >= max;
            if (lance) done &= !owner.Channel;
            if (done) p.Kill();
        }

        private static void SubProjectiles(Proj p, ItemUser owner)
        {
            ProjectileHost h = p.Host;
            switch (p.Type)
            {
                case 47:
                    if (PlayerSys.PlayerStats.Of(h.Player).Wet && Random.Range(0, 2) == 0)
                        TileFeedback.For(p.Room).NewDustDirect(owner.TopLeft, (int)Core.TerraScale.PlayerW, (int)Core.TerraScale.PlayerH, 15, 0f, 0f, 100, default, 0.8f).Velocity *= 0.1f;
                    break;
            }
        }

        private static void Dust(Proj p, ItemUser owner)
        {
            var fx = TileFeedback.For(p.Room);
            switch (p.Type)
            {
                case 879:
                {
                    Vector2 n = Proj.SafeNormalize(p.Velocity, Vector2.right * owner.Direction), mv = Proj.SafeNormalize(owner.Velocity, Vector2.right * owner.Direction);
                    float speed = owner.Velocity.magnitude;
                    if (speed <= 6f || Vector2.Dot(n, mv) <= 0.8f) break;
                    int chance = speed > 8f ? 2 : speed > 7f ? 5 : 8;
                    Vector2 at = p.Center - new Vector2(4f, 4f);
                    if (Random.Range(0, chance + 3) == 0) fx.NewDustDirect(at, 8, 8, 43, 0f, 0f, 150, default, 1.4f);
                    if (Random.Range(0, chance) == 0)
                    {
                        TerraDust d = fx.NewDustDirect(at, 8, 8, 57, p.Velocity.x * 0.2f + p.Direction * 3, p.Velocity.y * 0.2f, 100, default, 1.2f);
                        d.NoGravity = true;
                        d.Velocity *= 0.25f;
                        fx.NewDustDirect(at, 8, 8, 57, 0f, 0f, 150, default, 1.4f).Velocity *= 0.25f;
                    }
                    break;
                }
                case 46:
                {
                    if (Random.Range(0, 5) == 0) fx.NewDustDirect(p.Position, p.Width, p.Height, 14, 0f, 0f, 150, default, 1.4f);
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 27, p.Velocity.x * 0.2f + p.Direction * 3, p.Velocity.y * 0.2f, 100, default, 1.2f);
                    d.NoGravity = true;
                    d.Velocity /= 2f;
                    fx.NewDustDirect(p.Position - p.Velocity * 2f, p.Width, p.Height, 27, 0f, 0f, 150, default, 1.4f).Velocity /= 5f;
                    break;
                }
                case 105:
                    if (Random.Range(0, 3) == 0)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 57, p.Velocity.x * 0.2f, p.Velocity.y * 0.2f, 200, default, 1.2f);
                        d.Velocity = (d.Velocity + p.Velocity * 0.3f) * 0.2f;
                    }
                    if (Random.Range(0, 4) == 0)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 43, 0f, 0f, 254, default, 0.3f);
                        d.Velocity = (d.Velocity + p.Velocity * 0.5f) * 0.5f;
                    }
                    break;
                case 1103:
                    if (Random.Range(0, 3) == 0)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position - p.Velocity * 8f, p.Width, p.Height, 4, p.Velocity.x, p.Velocity.y, 84, new Color32(78, 136, 255, 127));
                        d.Scale = 1f + Random.value * 0.3f;
                        d.Velocity += p.Velocity * 0.5f;
                        if (Random.Range(0, 4) != 0)
                        {
                            d.Velocity *= 0.7f;
                            d.NoGravity = true;
                            d.Scale += 0.2f;
                        }
                        else
                        {
                            d.Velocity *= 0.3f;
                            d.Scale -= 0.5f;
                        }
                    }
                    break;
            }
        }

        internal static bool ExtensionBox(Proj p, out Rect box)
        {
            box = default;
            var owner = p.Host.Owner;
            int max = owner.ItemAnimationMax, anim = owner.ItemAnimation, third = max / 3;
            if (anim < third) return false;
            float reach, grow;
            switch (p.Type)
            {
                case 105: reach = 50f; grow = 20f; break;
                case 46: reach = 50f; grow = 15f; break;
                default: return false;
            }
            float t = Geom.Remap(anim, max, third, 0f, 1f);
            reach *= 1f / owner.Stats.MeleeSpeed;
            float dist = 10f + reach * t, size = 10f + grow * t;
            box = Geom.Centered(p.Center + Geom.Dir(Geom.Angle(p.Velocity)) * dist, new Vector2(size, size));
            return true;
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            Rect r = p.Host.CreatureRect(c);
            if (IsLance(p.Type))
            {
                float f = p.Rotation - Mathf.PI / 4f - Mathf.PI / 2f - (p.SpriteDirection == 1 ? Mathf.PI : Mathf.PI / 2f);
                return Geom.LineHits(r, p.Center, p.Center + Geom.Dir(f) * 95f, 23f * p.Scale);
            }
            if (!ExtensionBox(p, out Rect ext)) return null;
            Vector2 from = p.Center, to = ext.center;
            float dist = Vector2.Distance(to, from), step = Mathf.Max(12f, Mathf.Max(ext.width, ext.height));
            for (float k = step; k < dist; k += step)
                if (Geom.Centered(Vector2.Lerp(from, to, k / dist), ext.size).Overlaps(r)) return true;
            if (ext.Overlaps(r)) return true;
            return null;
        }

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            if (!IsLance(p.Type)) return;
            float v = p.Host.OwnerBody.Velocity.magnitude / 7f;
            damage = (int)(damage * (0.1f + v * 0.9f));
            knockBack *= v;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, 0, 1, out Vector2 size);
            float rot = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 2.355f;
            bool flip = p.Host.Owner.Direction > 0;
            Vector2 origin = Vector2.zero;
            if (flip)
            {
                origin.x = size.x;
                rot -= Mathf.PI / 2f;
            }
            g.Sprite(el, p.Center, size, origin, rot, p.Scale, flip, ProjDraw.Opacity(p));
        }
    }
}
