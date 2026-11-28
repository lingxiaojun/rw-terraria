using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Common;
using Terraria;
using Terraria.GameContent;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.UI.Chat;

namespace RwTerraria.Players
{
    // 业力与回响的界面和特效。
    public class KarmaInfo : InfoDisplay
    {
        private static readonly string[] Icons =
        {
            "smallKarma0@18", "smallKarma1@18", "smallKarma2@18", "smallKarma3@18", "smallKarma4@18",
            "smallKarma5-5@18", "smallKarma5-6@18", "smallKarma5-7@18", "smallKarma5-8@18", "smallKarma5-9@18",
            "smallKarma6-6@18", "smallKarma6-7@18", "smallKarma6-8@18", "smallKarma6-9@18",
            "smallKarma7-7@18", "smallKarma7-8@18", "smallKarma7-9@18", "smallKarma8-8@18", "smallKarma8-9@18", "smallKarma9-9@18",
        };

        public static string Symbol(int k, int cap)
        {
            if (k < 5) return "smallKarma" + System.Math.Max(0, k);
            k = System.Math.Min(k, 9);
            return $"smallKarma{k}-{System.Math.Clamp(cap, k, 9)}";
        }

        public override string Texture => "RwTerraria/RwSprites/" + Icon(Main.gameMenu ? null : Main.LocalPlayer.GetModPlayer<EchoPlayer>());

        private static string Icon(EchoPlayer e) => e == null ? Icons[0] : Icons.First(s => s.StartsWith(Symbol(System.Math.Min(e.Karma, e.KarmaCap), e.KarmaCap) + "@"));

        public override LocalizedText DisplayName => Language.GetText("Mods.RwTerraria.ui.info.karma.tip");

        public override bool Active() => Main.LocalPlayer.GetModPlayer<EchoPlayer>().KarmaCap > 0;

        public override string DisplayValue(ref Color displayColor, ref Color displayShadowColor) => Line(Main.LocalPlayer.GetModPlayer<EchoPlayer>());

        internal static string Line(EchoPlayer e) => Language.GetTextValueWith(e.Flower ? "Mods.RwTerraria.ui.info.karma.lineReinforced" : "Mods.RwTerraria.ui.info.karma.line",
            new { karma = System.Math.Min(e.Karma, e.KarmaCap) + 1, cap = e.KarmaCap + 1 });
    }

    public class EchoHud : ModSystem
    {
        private const float Scale = 0.85f;

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int at = layers.FindIndex(l => l.Name == "Vanilla: Inventory");
            if (at >= 0) layers.Insert(at + 1, new LegacyGameInterfaceLayer("RwTerraria: Echoes", () => { Draw(); return true; }, InterfaceScaleType.UI));
            at = layers.FindIndex(l => l.Name == "Vanilla: Inventory");
            if (at >= 0) layers.Insert(at, new LegacyGameInterfaceLayer("RwTerraria: Soul Hint", () => { Hint(); return true; }, InterfaceScaleType.UI));
        }

        private static void Hint()
        {
            if (!Main.LocalPlayer.GetModPlayer<EchoPlayer>().Lingering) return;
            ChatManager.DrawColorCodedStringWithShadow(Main.spriteBatch, FontAssets.MouseText.Value, EchoPlayer.SoulHint, new Vector2(88f, Main.screenHeight - 60f), EchoPlayer.Gold, 0f, Vector2.Zero, Vector2.One);
        }

        private static void Draw()
        {
            if (!Main.playerInventory || Main.EquipPage != 0) return;
            EchoPlayer e = Main.LocalPlayer.GetModPlayer<EchoPlayer>();
            if (e.Echoes <= 0) return;
            Vector2 def = AccessorySlotLoader.DefenseIconPosition;
            Texture2D shield = TextureAssets.Extra[Terraria.ID.ExtrasID.DefenseShield].Value, icon = ModContent.Request<Texture2D>("RwTerraria/Assets/echo_count").Value;
            var center = new Vector2(def.X - 10 - 47 - 47 - 14, def.Y + TextureAssets.InventoryBack.Height() * 0.5f - shield.Height * Scale / 2f - 22f * Scale);
            Main.spriteBatch.Draw(icon, center, null, Color.White, 0f, icon.Size() / 2f, Scale, SpriteEffects.None, 0f);
            string n = e.Echoes.ToString();
            Vector2 size = FontAssets.MouseText.Value.MeasureString(n);
            ChatManager.DrawColorCodedStringWithShadow(Main.spriteBatch, FontAssets.MouseText.Value, n, center - size * 0.5f * Scale + new Vector2(0f, 2f * Scale), Color.White, 0f, Vector2.Zero, new Vector2(Scale));
            if (!Utils.CenteredRectangle(center, icon.Size() * Scale).Contains(Main.MouseScreen.ToPoint())) return;
            Main.LocalPlayer.mouseInterface = true;
            Main.hoverItemName = Tooltip(e);
        }

        private static string Tooltip(EchoPlayer e)
        {
            var lines = new List<string> { Language.GetTextValueWith("Mods.RwTerraria.ui.echo.seen", new { n = e.Echoes }) };
            void Line(string power, int needs, ModKeybind key = null)
            {
                if (e.Echoes >= EchoPlayer.Needs(power + "Echoes", needs))
                    lines.Add(Language.GetTextValueWith("Mods.RwTerraria.ui.echo." + power, new { key = EchoPlayer.KeyName(key) }));
            }
            Line("blink", 1, EchoKeys.Blink);
            Line("stance", 2, EchoKeys.Stance);
            Line("offer", 3);
            Line("still", 4, EchoKeys.Still);
            Line("revive", 5);
            Line("ascend", 6);
            return string.Join("\n", lines);
        }
    }

    internal sealed class FxEchoPulse : Fx
    {
        private const int Life = 32, Swap = 14;
        private readonly float _size;
        private readonly string _before, _after;
        private int _age;
        public override int Layer => 3;

        public FxEchoPulse(Vector2 at, float size, string before, string after)
        {
            Pos = LastPos = at;
            _size = size;
            _before = before;
            _after = after;
        }

        public override void Update()
        {
            if (++_age >= Life) Dead = true;
        }

        public override void Draw(float t)
        {
            float k0 = MathHelper.Clamp((_age + t) / Life, 0f, 1f);
            float d = 16f * _size * MathHelper.Lerp(0.6f, 1.6f, (float)System.Math.Sqrt(k0)) * P;
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, Pos, new Vector2(d), 0f, EchoPlayer.Gold * (0.7f * (1f - k0) * (1f - k0)));
            if (_before == null) return;
            bool swapped = _age >= Swap;
            float k = swapped ? (float)(_age - Swap) / (Life - Swap) : (float)_age / Swap;
            Texture2D glyph = RwMesh.Sprite(swapped ? _after : _before);
            float scale = swapped ? 1f : MathHelper.Lerp(1f, 0.6f, k), alpha = swapped ? 1f - k * k : 1f - k;
            Vector2 at = Pos - new Vector2(0f, (swapped ? 52f : MathHelper.Lerp(52f, 30f, k * k)) * P);
            FxDraw.Quad(glyph, BlendState.NonPremultiplied, at, glyph.Size() * scale * P, 0f, EchoPlayer.Gold * alpha);
        }
    }

    internal sealed class FxStance : Fx
    {
        private const int Pips = 10;
        private readonly EchoPlayer _e;
        private readonly float _full;
        private float _fade, _lastFade, _left = 1f;
        public override int Layer => 3;

        public FxStance(EchoPlayer e)
        {
            _e = e;
            int i = e.Player.FindBuffIndex(ModContent.BuffType<Buffs.StancePower>());
            _full = i >= 0 ? e.Player.buffTime[i] : 1f;
        }

        public override void Update()
        {
            bool on = _e.Stance && _e.Player.active;
            _lastFade = _fade;
            _fade = MathHelper.Clamp(_fade + (on ? 0.1f : -0.1f), 0f, 1f);
            int i = _e.Player.FindBuffIndex(ModContent.BuffType<Buffs.StancePower>());
            if (on) _left = MathHelper.Clamp((i >= 0 ? _e.Player.buffTime[i] : 0) / _full, 0f, 1f);
            if (!on && _fade <= 0f) Dead = true;
        }

        public override void Draw(float t)
        {
            float fade = MathHelper.Lerp(_lastFade, _fade, t);
            if (fade <= 0f) return;
            Vector2 body = _e.Player.Center;
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, body, new Vector2(16f * 4f * P), 0f, EchoPlayer.Gold * (0.1f * fade));
            Vector2 ring = body - new Vector2(0f, 46f * P);
            Texture2D pip = RwMesh.Sprite("WormEye");
            float lit = _left * Pips;
            for (int i = 0; i < Pips; i++)
            {
                float s = MathHelper.Clamp(lit - i, 0f, 1f);
                if (s <= 0f) continue;
                float a = MathHelper.ToRadians(i * 360f / Pips);
                FxDraw.Quad(pip, BlendState.NonPremultiplied, ring + new Vector2((float)System.Math.Sin(a), -(float)System.Math.Cos(a)) * 15f * P, pip.Size() * s * P, 0f, EchoPlayer.Gold * fade);
            }
            if (_e.Aiming)
            {
                Texture2D eye = RwMesh.Sprite("guardEye");
                FxDraw.Quad(eye, BlendState.NonPremultiplied, _e.Aim, eye.Size() * P, 0f, EchoPlayer.Gold * fade);
            }
            float charge = MathHelper.Lerp(_e.LastCharge, _e.Charge, t);
            if (charge <= 0f) return;
            float scale = MathHelper.Lerp(50f, EchoPlayer.Radius / P / 8f, (float)System.Math.Sqrt(charge));
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, _e.Aim, new Vector2(16f * scale * P), 0f, EchoPlayer.Gold * (float)System.Math.Pow(charge, 3));
        }
    }

    public class EchoDraw : ModSystem
    {
        private const int Size = 240;
        private static readonly Vector2[] RimOffsets = { new(2f, 0f), new(-2f, 0f), new(0f, 2f), new(0f, -2f) };
        private static readonly BlendState AlphaOnly = new()
        {
            ColorWriteChannels = ColorWriteChannels.Alpha,
            AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.InverseSourceAlpha,
        };
        private static readonly Dictionary<int, RenderTarget2D> Masks = new();
        private static Texture2D _ghost;

        public override void Load()
        {
            if (Main.dedServ) return;
            Main.OnPreDraw += RenderMasks;
            On_Main.DrawPlayers_AfterProjectiles += (orig, self) =>
            {
                Draw(false);
                orig(self);
                Draw(true);
            };
        }

        public override void Unload()
        {
            Main.OnPreDraw -= RenderMasks;
            Main.QueueMainThreadAction(() =>
            {
                foreach (RenderTarget2D rt in Masks.Values) rt.Dispose();
                Masks.Clear();
                _ghost?.Dispose();
                _ghost = null;
            });
        }

        private static bool NeedsMask(EchoPlayer e) => e.Rim > 0f || e.Trails.Count > 0;

        private static void RenderMasks(GameTime _)
        {
            if (Main.gameMenu) return;
            GraphicsDevice g = Main.graphics.GraphicsDevice;
            foreach (Player p in Main.ActivePlayers)
            {
                EchoPlayer e = p.GetModPlayer<EchoPlayer>();
                if (p.dead || !NeedsMask(e)) continue;
                if (!Masks.TryGetValue(p.whoAmI, out RenderTarget2D rt) || rt.IsDisposed) Masks[p.whoAmI] = rt = new RenderTarget2D(g, Size, Size);
                g.SetRenderTarget(rt);
                g.Clear(new Color(255, 255, 255, 0));
                Main.spriteBatch.Begin(SpriteSortMode.Immediate, AlphaOnly, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null,
                    Matrix.CreateTranslation(new Vector3(-(p.Center - Main.screenPosition) + new Vector2(Size / 2f), 0f)));
                Main.PlayerRenderer.DrawPlayer(Main.Camera, p, p.position, p.fullRotation, p.fullRotationOrigin, 0f, 1f);
                Main.spriteBatch.End();
                g.SetRenderTarget(null);
            }
        }

        private static void Draw(bool front)
        {
            if (Main.gameMenu) return;
            bool begun = false;
            foreach (Player p in Main.ActivePlayers)
            {
                if (p.dead) continue;
                EchoPlayer e = p.GetModPlayer<EchoPlayer>();
                float soul = MathHelper.Lerp(e.LastSoul, e.Soul, 1f), rim = MathHelper.Lerp(e.LastRim, e.Rim, 1f);
                bool mask = !front && NeedsMask(e) && Masks.ContainsKey(p.whoAmI);
                if (!mask && !(front && soul > 0f)) continue;
                if (!begun)
                {
                    Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.PointClamp, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
                    begun = true;
                }
                if (front) Ghost(p, soul);
                else
                {
                    Texture2D m = Masks[p.whoAmI];
                    var half = new Vector2(Size / 2f);
                    foreach (EchoPlayer.Trail t in e.Trails)
                        Main.spriteBatch.Draw(m, t.Center - Main.screenPosition - half, null, Tint(t.Alpha), 0f, Vector2.Zero, 1f, t.Dir != p.direction ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
                    if (rim > 0f)
                        foreach (Vector2 o in RimOffsets)
                            Main.spriteBatch.Draw(m, p.Center - Main.screenPosition - half + o * 1.6f, null, Tint(rim), 0f, Vector2.Zero, 1f, SpriteEffects.None, 0f);
                }
            }
            if (begun) Main.spriteBatch.End();
        }

        private static Color Tint(float alpha) => EchoPlayer.Gold with { A = (byte)(MathHelper.Clamp(alpha, 0f, 1f) * 255f) };

        private static void Ghost(Player p, float soul)
        {
            if (_ghost == null)
            {
                Texture2D src = TextureAssets.Ghost.Value;
                var px = new Color[src.Width * src.Height];
                src.GetData(px);
                for (int i = 0; i < px.Length; i++) px[i] = new Color(255, 255, 255, px[i].A);
                _ghost = new Texture2D(Main.graphics.GraphicsDevice, src.Width, src.Height);
                _ghost.SetData(px);
            }
            int h = _ghost.Height / 4, frame = (int)(p.GetModPlayer<EchoPlayer>().SoulFrames / 7.5f) % 4;
            Main.spriteBatch.Draw(_ghost, p.Center - Main.screenPosition, new Rectangle(0, frame * h, _ghost.Width, h), Tint(0.5f * soul), 0f, new Vector2(_ghost.Width, h) / 2f, 1f,
                p.direction < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
        }
    }
}
