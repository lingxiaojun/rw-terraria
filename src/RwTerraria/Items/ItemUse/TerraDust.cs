using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 一粒泰拉粉尘（泰拉 px，y 向下，帧）。Update 为各类型的每帧行为，无地形碰撞。
    /// customData 支持 Player（跟随玩家位移）、Proj（跟随弹幕位移）、int、float（每帧加竖直速度）、Color。
    /// </summary>
    internal sealed class TerraDust
    {
        internal Vector2 Position, Velocity, LastPos;
        internal float Scale, Rotation, LastRot, FadeIn;
        internal int Type, Alpha, FrameY;
        internal Color Color;
        internal bool NoGravity, NoLight, NoLightEmittance, FullBright, Active;
        internal object CustomData;
        internal Vector2 OwnerLastPos;

        internal static readonly TerraDust Dummy = new TerraDust();

        /// <summary>本地玩家速度（泰拉 px/帧，y 向下）与是否在水中，由移动每帧写入。</summary>
        internal static Vector2 PlayerVel;
        internal static bool PlayerWet;

        internal void Follow(Player p)
        {
            CustomData = p;
            OwnerLastPos = ItemUser.For(p).TopLeft;
        }

        internal void Init(Vector2 pos, int w, int h, int type, Vector2 speed, int alpha, Color color, float scale)
        {
            int ww = Mathf.Max(5, w), hh = Mathf.Max(5, h);
            FadeIn = 0f;
            Active = true;
            Type = type;
            NoGravity = false;
            Color = color;
            Alpha = alpha;
            Position = pos + new Vector2(Random.Range(0, ww - 4) + 4f, Random.Range(0, hh - 4) + 4f);
            Velocity = new Vector2(Random.Range(-20, 21) * 0.1f + speed.x, Random.Range(-20, 21) * 0.1f + speed.y);
            FrameY = 10 * Random.Range(0, 3);
            CustomData = null;
            OwnerLastPos = Vector2.zero;
            NoLightEmittance = FullBright = false;
            Rotation = LastRot = 0f;
            Scale = (1f + Random.Range(-20, 21) * 0.01f) * scale;
            NoLight = false;
            if (IsFire(type))
            {
                Velocity.y = Random.Range(-10, 6) * 0.1f;
                Velocity.x *= 0.3f;
                Scale *= 0.7f;
            }
            if (type == 127 || type == 187)
            {
                Velocity *= 0.3f;
                Scale *= 0.7f;
            }
            if (type == 33 || type == 52 || type == 266 || (type >= 98 && type <= 105))
            {
                Alpha = 170;
                Velocity *= 0.5f;
                Velocity.y += 1f;
            }
            if (type == 41) Velocity = Vector2.zero;
            if (type == 80) Alpha = 50;
            LastPos = Position;
        }

        private static bool IsFire(int t) => t == 228 || t == 279 || t == 269 || t == 135 || t == 6 || t == 242 || t == 75 || t == 169 || t == 29
            || (t >= 59 && t <= 65) || t == 158 || (t >= 293 && t <= 298) || t == 302 || t == 307 || t == 310;

        private Vector2 OwnerDelta()
        {
            Vector2 now;
            switch (CustomData)
            {
                case Player p: now = ItemUser.For(p).TopLeft; break;
                case Projectiles.Proj pr when pr.Active: now = pr.Position; break;
                default: return Vector2.zero;
            }
            Vector2 d = OwnerLastPos == Vector2.zero ? Vector2.zero : now - OwnerLastPos;
            OwnerLastPos = now;
            return d;
        }

        private void Light(Room room, float r, float g, float b) => TerraLights.Add(room, Position, r, g, b);

        /// <summary>返回 false 即消失。solid 判断泰拉 px 处是否实心。</summary>
        internal bool Update(Room room, System.Func<Vector2, bool> solid)
        {
            if (Scale > 10f) return false;
            Position += Velocity;
            int t = Type;
            if (((t >= 86 && t <= 92) || t == 286) && !NoLight && !NoLightEmittance)
            {
                float n = Mathf.Min(1f, Scale * 0.6f), r = n, g = n, b = n;
                switch (t - 85)
                {
                    case 3: r *= 0f; g *= 0.1f; b *= 1.3f; break;
                    case 5: g *= 0.1f; b *= 0.1f; break;
                    case 4: r *= 0f; b *= 0.1f; break;
                    case 1: r *= 0.9f; g *= 0f; b *= 0.9f; break;
                    case 6: r *= 1.3f; g *= 1.3f; b *= 1.3f; break;
                    case 2: r *= 0.9f; g *= 0.9f; b *= 0f; break;
                }
                Light(room, n * r, n * g, n * b);
            }
            if ((t >= 86 && t <= 92) || t == 286 || t == 226 || (t == 229 || t == 261 || t == 43) && CustomData is Player) Position += OwnerDelta();
            if ((t == 182 || t == 263 || t == 264) && CustomData is Player)
            {
                Position += OwnerDelta();
                CustomData = null;
            }
            if ((t == 263 || t == 264) && !NoLight) Light(room, Color.r * Scale * 0.4f, Color.g * Scale * 0.4f, Color.b * Scale * 0.4f);
            if (t == 182)
            {
                Rotation += 1f;
                if (!NoLight)
                {
                    float n = Mathf.Min(1f, Scale * 0.25f);
                    Light(room, n, n * 0.2f, n * 0.1f);
                }
            }
            if (t == 261)
            {
                if (!NoLight && !NoLightEmittance)
                {
                    float n = Mathf.Min(1f, Scale * 0.3f);
                    Light(room, 0.4f * n, 0.6f * n, 0.7f * n);
                }
                if (NoGravity)
                {
                    Velocity *= 0.93f;
                    if (FadeIn == 0f) Scale += 0.0025f;
                }
                Velocity = new Vector2(Velocity.x * 0.97f, Velocity.y * 0.99f);
                Scale -= 0.0025f;
            }
            if ((t == 6 || t == 135 || t == 158 || t == 259) && CustomData is int mode)
            {
                if (mode == 1)
                {
                    Scale *= 0.98f;
                    Velocity.y *= 0.98f;
                }
                if ((mode == 0 || mode == 1) && FadeIn == 0f && solid(Position))
                {
                    Scale *= 0.9f;
                    Velocity *= 0.25f;
                }
            }

            if (t == 235) Scale -= 0.01f;
            else if (IsFire(t) || t == 229 || t == 127 || t == 187)
            {
                if (!NoGravity) Velocity.y += 0.05f;
                if (!NoLight && !NoLightEmittance)
                {
                    float n = Scale * 1.4f;
                    if (t == 29) { n = Mathf.Min(1f, n); Light(room, n * 0.1f, n * 0.4f, n); }
                    else if (t >= 59 && t <= 65) Torch(room, 1 + t - 59, Mathf.Min(0.8f, n));
                    else if (t == 75) Torch(room, 8, Mathf.Min(1f, n));
                    else if (t == 135) Torch(room, 9, Mathf.Min(1f, n));
                    else if (t == 158) Torch(room, 10, Mathf.Min(1f, n));
                    else if (t == 169) Torch(room, 11, Mathf.Min(1f, n));
                    else if (t == 242) Torch(room, 15, Mathf.Min(1f, n));
                    else if (t == 127) { n = Mathf.Min(1f, n * 1.3f); Light(room, n, n * 0.45f, n * 0.2f); }
                    else if (t == 187) { n = Mathf.Min(1f, n * 1.3f); Light(room, n * 0.2f, n * 0.45f, n); }
                    else if (t == 228) { n = Mathf.Min(1f, n); Light(room, n * 0.7f, n * 0.65f, n * 0.3f); }
                    else if (t == 229) { n = Mathf.Min(1f, n); Light(room, n * 0.3f, n * 0.65f, n * 0.7f); }
                    else { n = Mathf.Min(0.6f, n); Light(room, n, n * 0.65f, n * 0.4f); }
                }
            }
            else if (t == 14 || t == 16 || t == 31 || t == 46 || t == 124 || t == 186 || t == 188 || t == 303 || (t >= 326 && t <= 328))
            {
                Velocity *= 0.98f;
                if (t == 31)
                {
                    if (CustomData is float f) Velocity.y += f;
                    if (NoGravity)
                    {
                        Velocity *= 1.02f;
                        Scale += 0.02f;
                        Alpha += 4;
                        if (Alpha > 255) { Scale = 0.0001f; Alpha = 255; }
                    }
                }
            }
            else if (t == 32)
            {
                Scale -= 0.01f;
                Velocity.x *= 0.96f;
                if (!NoGravity) Velocity.y += 0.1f;
            }
            else if (t == 15 || t == 57 || t == 58 || t == 274 || t == 292)
            {
                Velocity *= 0.98f;
                if (!NoLightEmittance)
                {
                    float n = t != 15 ? Scale * 0.8f : Scale;
                    if (NoLight) Velocity *= 0.95f;
                    n = Mathf.Min(1f, n);
                    if (t == 15) Light(room, n * 0.45f, n * 0.55f, n);
                    else if (t == 57) Light(room, n * 0.95f, n * 0.95f, n * 0.45f);
                    else if (t == 58) Light(room, n, n * 0.55f, n * 0.75f);
                }
            }
            else if (t == 267)
            {
                Rotation += Velocity.x < 0f ? -1f : 1f;
                Velocity *= 0.98f;
                Scale += 0.02f;
                float n = Mathf.Min(1f, Scale * 0.8f);
                NoLight = false;
                if (!NoLightEmittance) Light(room, n * Color.r, n * Color.g, n * Color.b);
            }
            else if (t == 43)
            {
                Rotation += 0.1f * Scale;
                if (Alpha < 255)
                {
                    Scale += 0.09f;
                    if (Scale >= 1f) { Scale = 1f; Alpha = 255; }
                }
                else
                {
                    if (Scale < 0.8f) Scale -= 0.01f;
                    if (Scale < 0.5f) Scale -= 0.01f;
                }
            }
            else if (t == 27 || t == 45)
            {
                if (t == 27 && FadeIn >= 100f)
                {
                    Scale -= Scale >= 1.5f ? 0.01f : 0.05f;
                    if (Scale <= 0.5f) Scale -= 0.05f;
                    if (Scale <= 0.25f) Scale -= 0.05f;
                }
                Velocity *= 0.94f;
                Scale += 0.002f;
                float n = Scale;
                if (NoLight)
                {
                    n *= 0.1f;
                    Scale -= 0.06f;
                    if (Scale < 1f) Scale -= 0.06f;
                    Position += PlayerWet ? PlayerVel * 0.5f : PlayerVel;
                }
                n = Mathf.Min(1f, n);
                Light(room, n * 0.6f, n * 0.2f, n);
            }
            else if (t == 55 || t == 56 || t == 73 || t == 74)
            {
                Velocity *= 0.98f;
                if (!NoLightEmittance)
                {
                    float n = Mathf.Min(1f, Scale * 0.8f);
                    if (t == 55) Light(room, n, n, n * 0.6f);
                    else if (t == 73) Light(room, n, n * 0.35f, n * 0.5f);
                    else if (t == 74) Light(room, n * 0.35f, n, n * 0.5f);
                    else { n = Mathf.Min(1f, Scale * 1.2f); Light(room, n * 0.35f, n * 0.5f, n); }
                }
            }
            else if (t == 76)
            {
                Scale += 0.009f;
                float y = PlayerVel.y;
                if (y > 0f && FadeIn == 0f && Velocity.y < y) Velocity.y = Mathf.Lerp(Velocity.y, y, 0.04f);
                if (!NoLight && y > 0f) Position.y += y * 0.2f;
                if (FadeIn == 0f && solid(Position))
                {
                    Scale *= 0.9f;
                    Velocity *= 0.25f;
                }
            }
            else if (!NoGravity && t != 41 && t != 44 && t != 309)
            {
                if (t == 107) Velocity *= 0.9f;
                else Velocity.y += 0.1f;
            }
            if ((t == 5 || t == 273) && NoGravity) Scale -= 0.04f;
            if (t == 67 || t == 92)
            {
                float n = Mathf.Min(1f, Scale);
                if (NoLight) n *= 0.1f;
                Light(room, 0f, n * 0.8f, n);
            }
            else if (t == 107 && !NoLightEmittance)
            {
                float n = Mathf.Min(1f, Scale * 0.5f);
                Light(room, n * 0.1f, n, n * 0.4f);
            }
            if (t == 68 || t == 70)
            {
                float n = Mathf.Min(1f, Scale * 0.3f);
                if (t == 68) Light(room, n * 0.1f, n * 0.2f, n);
                else Light(room, n * 0.5f, 0f, n);
            }
            if (t == 41)
            {
                Velocity += new Vector2(Random.Range(-10, 11) * 0.01f, Random.Range(-10, 11) * 0.01f);
                Velocity = new Vector2(Mathf.Clamp(Velocity.x, -0.75f, 0.75f), Mathf.Clamp(Velocity.y, -0.75f, 0.75f));
                Scale += 0.007f;
                float n = Mathf.Min(1f, Scale * 0.7f);
                Light(room, n * 0.4f, n * 0.9f, n);
            }
            else if (t != 304) Velocity.x *= 0.99f;
            if (t != 79 && t != 268 && t != 304) Rotation += Velocity.x * 0.5f;
            if (FadeIn > 0f && FadeIn < 100f)
            {
                if (t == 235)
                {
                    Scale += 0.007f;
                    if (CustomData is Player p)
                    {
                        Vector2 d = Position - ItemUser.For(p).Center;
                        float near = 100f - d.magnitude;
                        if (near > 0f) Scale -= near * 0.0015f;
                        Velocity = (Velocity * 4f - d.normalized * ((1f - Scale) * 20f)) / 5f;
                    }
                }
                else Scale += t == 46 ? 0.1f : 0.03f;
                if (Scale > FadeIn) FadeIn = 0f;
            }
            else if (t != 304) Scale -= 0.01f;
            if (t == 226)
            {
                float n = Mathf.Min(1f, Scale);
                if (!NoLight) Light(room, n * 0.2f, n * 0.7f, n);
                if (NoGravity)
                {
                    Velocity *= 0.93f;
                    if (FadeIn == 0f) Scale += 0.0025f;
                }
                Velocity = new Vector2(Velocity.x * 0.97f, Velocity.y * 0.99f);
                if (CustomData is Color c && !NoLightEmittance) Light(room, n * c.r, n * c.g, n * c.b);
                Scale -= 0.01f;
            }
            else if (t == 278)
            {
                float n = Mathf.Min(1f, Scale);
                if (!NoLight && !NoLightEmittance) Light(room, Color.r * n, Color.g * n, Color.b * n);
                if (NoGravity)
                {
                    Velocity *= 0.93f;
                    if (FadeIn == 0f) Scale += 0.0025f;
                }
                else
                {
                    Velocity *= 0.95f;
                    Scale -= 0.0025f;
                }
                if (FadeIn == 0f && !NoGravity && solid(Position))
                {
                    Scale *= 0.9f;
                    Velocity *= 0.25f;
                }
            }
            else if (t != 304 && NoGravity)
            {
                Velocity *= 0.92f;
                if (FadeIn == 0f) Scale -= 0.04f;
            }
            return Scale >= 0.1f;
        }

        private void Torch(Room room, int torch, float amount)
        {
            Vector3 c = TerraLights.TorchColor(torch) * amount;
            Light(room, c.x, c.y, c.z);
        }

        internal bool Glows => FullBright || ((Type >= 86 && Type <= 91) && !NoLight) || Type == 92 || Type == 6 || Type == 135 || Type == 75 || Type == 158
            || Type == 169 || Type == 242 || Type == 226 || Type == 267 || Type == 15 || Type == 57 || Type == 58 || Type == 29 || Type == 41 || Type == 127
            || Type == 187 || (Type >= 59 && Type <= 65 && NoLight == false) || (Type >= 130 && Type <= 134) || Type == 228 || Type == 229 || Type == 272
            || Type == 182 || Type == 204 || Type == 235 || Type == 106 || Type == 107 || Type == 278 || Type == 261 || Type == 263 || Type == 264 || ((Type == 68 || Type == 70) && NoGravity);

        internal float Opacity
        {
            get
            {
                float a = (255 - Mathf.Clamp(Alpha, 0, 255)) / 255f;
                if (Type == 15 || Type == 20 || Type == 21 || Type == 27 || Type == 29 || Type == 35 || Type == 41 || Type == 44 || Type == 45 || Type == 57 || Type == 58) a = (a + 3f) / 4f;
                return a;
            }
        }
    }
}
