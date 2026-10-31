using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>盔甲乘色与发光层，颜色为 XNA 预乘语义，已含无敌闪烁淡出；发光色透明为不画。</summary>
    internal struct ArmorFx
    {
        internal Color32 HeadColor, BodyColor, LegsColor;
        internal Texture2D HeadGlow, NeckGlow;
        internal Color32 HeadGlowColor, NeckGlowColor;

        internal static ArmorFx None => new ArmorFx { HeadColor = White, BodyColor = White, LegsColor = White };
        internal static readonly Color32 White = new Color32(255, 255, 255, 255);
    }

    /// <summary>
    /// 装备引起、与移动无关的身上视觉，按泰拉帧推进：残影与描边、套装粉尘、盔甲着色与发光层、饰品发光与粉尘、受击 / 回血粉尘、
    /// 增益减益的染色与粉尘。
    /// </summary>
    internal sealed class EquipVisuals
    {
        /// <summary>残影：Absolute 时 Pos 为房间 px 的脚底位置，否则为相对当前位置的房间 px 偏移；Alpha 为 1 − 泰拉 shadow。</summary>
        internal struct Ghost
        {
            internal Vector2 Pos;
            internal bool Absolute;
            internal float Alpha;
        }

        private const float W = TerraScale.PlayerW, H = TerraScale.PlayerH;

        internal readonly List<Ghost> Ghosts = new List<Ghost>();
        /// <summary>乘在身体与盔甲上（不含发光层、手持物品、坐骑）；BuffFullBright 时着火，身体不受光照、不乘色。</summary>
        internal Color BuffTint = Color.white;
        internal bool BuffFullBright;

        private bool _shadow, _outlines;
        private readonly Vector2[] _shadowPos = new Vector2[3];
        private int _shadowCount;
        private bool _shadowInit;
        private float _ghostFade, _ghostDir = 1f;
        private float _shadowDodgeCount;
        private float _frameAcc;

        internal void Update(global::Player p, TerraPlayerState s, ArmorLook armor, bool visible)
        {
            SetFlags(p, armor, s);
            Vector2 feet = s.Feet + new Vector2(0f, s.StepOffsetY);
            if (!_shadowInit)
            {
                for (int i = 0; i < _shadowPos.Length; i++) _shadowPos[i] = feet;
                _shadowInit = true;
            }
            PlayerStats st = PlayerStats.Of(p);
            SetBuffTint(st);
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                SocialShadow(feet);
                if (_outlines) GhostFade(0.075f);
                _shadowDodgeCount = Mathf.Clamp(_shadowDodgeCount + (st.Flag("shadowDodge") ? 1f : -1f), 0f, 30f);
                if (visible && p.room != null)
                {
                    Dust(p, armor);
                    BuffDust(p, s, st);
                }
            }
            BuildGhosts(s);
        }

        private void SetFlags(global::Player p, ArmorLook a, TerraPlayerState s)
        {
            int h = a.Head, b = a.Body, l = a.Legs;
            _shadow = _outlines = false;
            TerraBody body = TerraBody.Of(p);
            if (s.MountType == SlimeMount && body != null && body.Velocity.y != 0f && !body.SlimeDontHyperJump) _shadow = true;
            if (s.EocDash <= 0 && s.DashDelay < 0) _shadow = true;
            if ((h == 5 && b == 5 && l == 5) || (h == 7 && b == 7 && l == 7) || (h == 22 && b == 14 && l == 14)) _shadow = true;
            if (b == 17 && l == 16 && (h == 29 || h == 30 || h == 31)) _shadow = true;
            if (b == 19 && l == 18 && (h == 35 || h == 36 || h == 37)) _outlines = true;
            if (b == 24 && l == 23 && (h == 43 || h == 41 || h == 42 || h == 254)) _outlines = _shadow = true;
        }

        private void SocialShadow(Vector2 feet)
        {
            _shadowCount++;
            if (_shadowCount == 1) _shadowPos[2] = _shadowPos[1];
            else if (_shadowCount == 2) _shadowPos[1] = _shadowPos[0];
            else if (_shadowCount >= 3)
            {
                _shadowCount = 0;
                _shadowPos[0] = feet;
            }
        }

        private void GhostFade(float step)
        {
            _ghostFade += _ghostDir * step;
            if (_ghostFade < 0.1f) { _ghostDir = 1f; _ghostFade = 0.1f; }
            else if (_ghostFade > 0.9f) { _ghostDir = -1f; _ghostFade = 0.9f; }
        }

        private void BuildGhosts(TerraPlayerState s)
        {
            Ghosts.Clear();
            int eoc = Mathf.Min(s.EocDash / 4, 3);
            for (int j = 0; j < eoc; j++) Abs(_shadowPos[j], 0.5f + 0.2f * j);
            if (_outlines)
            {
                float d = _ghostFade * 5f;
                Rel(d, 0f, _ghostFade);
                Rel(-d, 0f, _ghostFade);
                Rel(0f, d, _ghostFade);
                Rel(0f, -d, _ghostFade);
            }
            if (_shadow)
                for (int n = 0; n < 3; n++) Abs(_shadowPos[n], 0.5f + 0.2f * n);
            if (_shadowDodgeCount > 0f)
            {
                Rel(_shadowDodgeCount, 0f, 0.5f + Random.Range(-10, 11) * 0.005f);
                Rel(-_shadowDodgeCount, 0f, 0.5f + Random.Range(-10, 11) * 0.005f);
            }
        }

        private void Abs(Vector2 feet, float shadow) => Ghosts.Add(new Ghost { Pos = feet, Absolute = true, Alpha = 1f - shadow });

        private void Rel(float tx, float ty, float shadow) =>
            Ghosts.Add(new Ghost { Pos = new Vector2(tx * TerraScale.Px, -ty * TerraScale.Px), Alpha = 1f - shadow });

        private static void Dust(global::Player p, ArmorLook a)
        {
            ItemUser u = ItemUser.For(p);
            TileFeedback fx = TileFeedback.For(p.room);
            Vector2 pos = u.TopLeft, vel = u.Velocity;
            Vector2 trail = pos - vel * 2f - new Vector2(0f, 2f);
            bool walking = Mathf.Abs(vel.x) + Mathf.Abs(vel.y) > 1f;
            int h = a.Head, b = a.Body, l = a.Legs;
            TerraDust d;
            if (h == 5 && b == 5 && l == 5 && Random.Range(0, 10) == 0)
                fx.NewDustDirect(pos, (int)W, (int)H, 14, 0f, 0f, 200, default, 1.2f);
            if (((h == 6 && b == 6 && l == 6) || (h == 9 && b == 9 && l == 9)) && walking)
                for (int i = 0; i < 2; i++)
                {
                    d = fx.NewDustDirect(trail, (int)W, (int)H, 6, 0f, 0f, 100, default, 2f);
                    d.NoGravity = true;
                    d.NoLight = true;
                    d.Velocity -= vel * 0.5f;
                }
            if (h == 8 && b == 8 && l == 8 && walking)
            {
                d = fx.NewDustDirect(trail, (int)W, (int)H, 40, 0f, 0f, 50, default, 1.4f);
                d.NoGravity = true;
                d.Velocity = vel * 0.25f;
            }
            bool mythril = b == 18 && l == 17 && (h == 32 || h == 33 || h == 34) && Random.Range(0, 10) == 0;
            bool hallowed = b == 24 && l == 23 && (h == 43 || h == 41 || h == 42 || h == 254) && walking && vel.y != 0f && Random.Range(0, 10) == 0;
            if (mythril || hallowed)
            {
                d = fx.NewDustDirect(trail, (int)W, (int)H, 43, 0f, 0f, 100, default, 0.3f);
                d.FadeIn = 0.8f;
                d.Velocity = Vector2.zero;
            }
        }

        private const int SlimeMount = 3;

        private void SetBuffTint(PlayerStats st)
        {
            float r = 1f, g = 1f, b = 1f;
            if (st.Flag("poisoned")) { r *= 0.65f; b *= 0.75f; }
            if (st.Flag("venom")) { g *= 0.45f; r *= 0.75f; }
            if (st.Flag("drippingSlime")) { r *= 0.8f; g *= 0.8f; }
            if (st.Flag("drippingSparkleSlime")) { r *= 0.94f; g *= 0.82f; }
            if (st.Flag("ichor")) b = 0f;
            if (st.Flag("burned")) { r = 1f; b *= 0.6f; g *= 0.7f; }
            if (st.Flag("noItems")) { g *= 0.8f; r *= 0.65f; }
            if (st.Flag("blind")) { g *= 0.65f; r *= 0.7f; }
            if (st.Flag("bleed")) { g *= 0.9f; b *= 0.9f; }
            if (st.Flag("stinky")) { r *= 0.7f; b *= 0.55f; }
            if (st.Flag("slowOgreSpit")) { r *= 0.6f; b *= 0.45f; }
            if (st.Flag("witheredArmor")) { g *= 0.5f; r *= 0.75f; }
            BuffFullBright = st.Flag("onFire") || st.Flag("onFire2") || st.Flag("onFire3") || st.Flag("onFrostBurn") || st.Flag("onFrostBurn2");
            BuffTint = BuffFullBright ? Color.white : new Color(r, g, b, 1f);
        }

        private static void BuffDust(global::Player p, TerraPlayerState s, PlayerStats st)
        {
            ItemUser u = ItemUser.For(p);
            TileFeedback fx = TileFeedback.For(p.room);
            Vector2 pos = u.TopLeft, vel = u.Velocity, big = pos - new Vector2(2f, 2f);
            TerraDust d;
            if (st.Honey && Random.Range(0, 30) == 0)
            {
                d = fx.NewDustDirect(pos, (int)W, (int)H, 152, 0f, 0f, 150);
                d.Velocity.y = 0.3f;
                d.Velocity.x *= 0.1f;
                d.Scale += 0.3f;
                d.Alpha = 100;
                d.NoGravity = true;
                d.Velocity += vel * 0.1f;
            }
            if (st.Flag("poisoned") && Random.Range(0, 50) == 0)
            {
                d = fx.NewDustDirect(pos, (int)W, (int)H, 46, 0f, 0f, 150, default, 0.2f);
                d.NoGravity = true;
                d.FadeIn = 1.9f;
            }
            if (st.Flag("venom") && Random.Range(0, 10) == 0)
            {
                d = fx.NewDustDirect(pos, (int)W, (int)H, 171, 0f, 0f, 100, default, 0.5f);
                d.NoGravity = true;
                d.FadeIn = 1.5f;
            }
            if (st.Flag("onFire") && Random.Range(0, 4) == 0) Flame(fx, big, vel, 6, 3f, 0.5f);
            if (st.Flag("onFire3") && Random.Range(0, 4) == 0) Flame(fx, big, vel, 6, 3f, 0.5f);
            if (st.Flag("dripping") && Random.Range(0, 4) != 0)
            {
                bool small = Random.Range(0, 2) == 0;
                d = fx.NewDustDirect(big, (int)W + (small ? 4 : 8), (int)H + (small ? 2 : 8), 211, 0f, 0f, 50, default, small ? 0.8f : 1.1f);
                Drip(d);
                d.NoGravity = !small;
                d.Velocity.y += small ? 0.2f : 1f;
                d.Velocity += vel;
            }
            if (st.Flag("drippingSlime") && Random.Range(0, 4) != 0 && Random.Range(0, 2) == 0)
            {
                d = fx.NewDustDirect(big, (int)W + 4, (int)H + 2, 4, 0f, 0f, 175, new Color32(0, 80, 255, 100), 1.4f);
                Drip(d);
                d.Velocity.y += 0.2f;
                d.Velocity += vel;
            }
            if (st.Flag("drippingSparkleSlime") && Random.Range(0, 4) != 0)
            {
                if (Random.Range(0, 4) == 0)
                {
                    Color c = Projectiles.MagicFx.Hsl(0.7f + 0.2f * Random.value, 1f, 0.5f);
                    c.a *= 0.5f;
                    d = fx.NewDustDirect(big, (int)W + 4, (int)H + 2, 4, 0f, 0f, 100, c, 0.65f);
                    Drip(d);
                    d.Velocity += vel * 0.7f;
                    d.FadeIn = 0.8f;
                }
                if (Random.Range(0, 30) == 0)
                {
                    d = fx.NewDustDirect(big, (int)W + 4, (int)H + 2, 43, 0f, 0f, 254, new Color32(127, 127, 127, 0), 0.45f);
                    d.NoLight = true;
                    d.Velocity.x = 0f;
                    d.Velocity *= 0.03f;
                    d.FadeIn = 0.6f;
                }
            }
            if (st.Flag("electrified") && Random.Range(0, 3) == 0) Spark(fx, big, u.Center, 226, 100);
            if (st.Flag("burned")) Flame(fx, big, vel, 6, 2f, 0.75f);
            if (st.Flag("onFrostBurn") && Random.Range(0, 4) == 0) Flame(fx, big, vel, 135, 3f, 0.5f);
            if (st.Flag("onFrostBurn2") && Random.Range(0, 4) == 0) Flame(fx, big, vel, 135, 3f, 0.5f);
            if (st.Flag("onFire2") && Random.Range(0, 4) == 0) Flame(fx, big, vel, 75, 3f, 0.5f);
            if (st.Flag("bleed") && Random.Range(0, 20) == 0)
            {
                d = fx.NewDustDirect(pos, (int)W, (int)H, 5);
                d.Velocity.y += 0.5f;
                d.Velocity *= 0.25f;
            }
            if (st.Flag("stinky") && Random.Range(0, 5) == 0)
            {
                Vector2 dir = new Vector2(Random.Range(-10, 11), Random.Range(-10, 11)).normalized;
                dir.x *= 0.66f;
                dir.y = Mathf.Abs(dir.y);
                Vector2 sp = dir * Random.Range(3, 5) * 0.25f;
                d = fx.NewDustDirect(pos, (int)W, (int)H, 188, sp.x, sp.y * 0.5f, 100, default, 1.5f);
                d.Velocity *= 0.1f;
                d.Velocity.y -= 0.5f;
            }
            if (st.Flag("slowOgreSpit") && Random.Range(0, 5) == 0)
            {
                bool slime = Random.Range(0, 2) == 0;
                d = fx.NewDustDirect(pos, (int)W, (int)H, slime ? 4 : 256, 0f, 0f, 100);
                d.Scale = 0.8f + Random.value * 0.6f;
                d.FadeIn = 0.5f;
                d.Velocity *= 0.05f;
                d.NoLight = true;
                if (slime) d.Color = new Color32(80, 170, 40, 120);
            }
            ItemDef held = ItemDef.Get(s.UseItemType);
            if (st.Flag("witheredWeapon") && s.ItemAnimation > 0 && held != null && held.Damage > 0 && Random.Range(0, 3) == 0) Spark(fx, big, u.Center, 272, 50);
        }

        private static void Flame(TileFeedback fx, Vector2 big, Vector2 vel, int type, float scale, float rise)
        {
            TerraDust d = fx.NewDustDirect(big, (int)W + 4, (int)H + 4, type, vel.x * 0.4f, vel.y * 0.4f, 100, default, scale);
            d.NoGravity = true;
            d.Velocity *= 1.8f;
            d.Velocity.y -= rise;
        }

        private static void Drip(TerraDust d)
        {
            if (Random.Range(0, 2) == 0) d.Alpha += 25;
            if (Random.Range(0, 2) == 0) d.Alpha += 25;
            d.NoLight = true;
            d.Velocity *= 0.2f;
        }

        private static void Spark(TileFeedback fx, Vector2 big, Vector2 center, int type, int alpha)
        {
            TerraDust d = fx.NewDustDirect(big, (int)W + 4, (int)H + 4, type, 0f, 0f, alpha, default, 0.5f);
            d.Velocity *= 1.6f;
            d.Velocity.y -= 1f;
            d.Position = Vector2.Lerp(d.Position, center, 0.5f);
        }

        internal static int MouseTextColor
        {
            get
            {
                int t = (int)(TerraInput.Ticks * TerraScale.FramesPerTick) % 130;
                return t < 65 ? 190 + t : 255 - (t - 65);
            }
        }

        internal ArmorFx Fx(ArmorLook a, AccessoryLook acc, float brightness, float fade)
        {
            ArmorFx fx = ArmorFx.None;
            float pulse = MouseTextColor / 255f;
            pulse *= pulse;
            switch (a.Head)
            {
                case 268: Head(ref fx, 302, Scale(ArmorFx.White, pulse)); break;
                case 285: Head(ref fx, 367, new Color32(255, 255, 255, 0)); break;
            }
            fx.HeadGlowColor = Scale(fx.HeadGlowColor, fade);
            if (acc.Neck == MagiluminescenceNeck)
            {
                fx.NeckGlow = Textures.Load("Images/Glow_310");
                fx.NeckGlowColor = Scale(new Color32(140, 140, 35, 12), 1f - brightness * fade);
            }
            return fx;
        }

        private const int MagiluminescenceNeck = 11;

        private static void Head(ref ArmorFx fx, int glow, Color32 c)
        {
            fx.HeadGlow = Textures.Load("Images/Glow_" + glow);
            fx.HeadGlowColor = c;
        }

        private static Color32 Scale(Color32 c, float k) => AccessoryLayers.Premul(c, k);

        internal static int HurtDust(global::Player p)
        {
            if (PlayerStats.Of(p).Flag("wereWolf")) return 5;
            PlayerInventory inv = PlayerInventory.For(p);
            int h = inv.Armor[0]?.Def?.HeadSlot ?? -1, b = inv.Armor[1]?.Def?.BodySlot ?? -1, l = inv.Armor[2]?.Def?.LegSlot ?? -1;
            if ((h == 75 || h == 7) && b == 7 && l == 7) return 26;
            return 5;
        }
    }
}
