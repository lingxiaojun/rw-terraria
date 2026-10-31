using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>
    /// 死亡文字中线在屏幕中心上 60px，倒计时（0.7 倍）再下 70px；颜色近似泰拉预乘色：(0.9, 0.5, 0.5)，不透明度 0.9 × immuneAlpha。
    /// </summary>
    internal sealed class DeathHud : HUD.HudPart
    {
        private readonly FContainer _root = new FContainer();
        private readonly FNode _title, _count;

        internal DeathHud(HUD.HUD hud) : base(hud)
        {
            _title = TerraText.Make("", TerraFontId.DeathText, 1f, Color.white, false);
            _count = TerraText.Make("", TerraFontId.DeathText, 1f, Color.white, false);
            _root.AddChild(_title);
            _root.AddChild(_count);
            _root.isVisible = false;
        }

        internal static string Title => TerraLang.Interface(38);

        internal static string Countdown(int seconds) => TerraLang.Get("Game.RespawnInSuffix").Replace("{0}", seconds.ToString());

        public override void Draw(float timeStacker)
        {
            TerraHud.Attach(_root, h => h.Overlay);
            TerraDeath.State s = TerraDeath.Current;
            _root.isVisible = s != null && s.Game == hud.rainWorld.processManager.currentMainLoop;
            if (!_root.isVisible) return;
            float k = s.ImmuneAlpha / 255f;
            var c = new Color(1f, 0.5f / 0.9f, 0.5f / 0.9f, 0.9f * k);
            Place(_title, Title, 1f, -60f, c);
            Place(_count, Countdown(s.SecondsLeft), 0.7f, 10f, c);
        }

        private static void Place(FNode n, string text, float scale, float dy, Color c)
        {
            TerraText.Set(n, text, c);
            Vector2 size = TerraText.Measure(text, TerraFontId.DeathText, scale);
            n.scale = scale;
            n.x = Mathf.Round(Ui.W / 2f - size.x / 2f);
            n.y = Mathf.Round(Ui.H / 2f - dy - size.y);
        }

        public override void ClearSprites() => _root.RemoveFromContainer();
    }
}
