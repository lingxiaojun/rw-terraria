using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 晶塔与回忆药水传送载入期间在屏幕中央报目的地、进度与取消键，免得像卡住。
    internal sealed class PylonTravelHud : HUD.HudPart
    {
        private static readonly Color Gold = new Color(1f, 0.94f, 0.08f);
        private readonly FContainer _root = new FContainer();
        private readonly FNode _status, _hint;

        internal PylonTravelHud(HUD.HUD hud) : base(hud)
        {
            _status = TerraText.Make("", TerraFontId.MouseText, 1f, Color.white, false);
            _hint = TerraText.Make("", TerraFontId.MouseText, 1f, Color.white, false);
            _root.AddChild(_status);
            _root.AddChild(_hint);
            _root.isVisible = false;
        }

        public override void Draw(float timeStacker)
        {
            TerraHud.Attach(_root, h => h.Overlay);
            string status = hud.rainWorld.processManager.currentMainLoop is RainWorldGame game ? Pylons.TravelStatus(game) : null;
            _root.isVisible = status != null;
            if (status == null) return;
            Place(_status, status, 1f, 0f, Color.white);
            string hint = Pylons.TravelCancelHint;
            _hint.isVisible = hint != null;
            if (hint != null) Place(_hint, hint, 0.85f, 30f, Gold);
        }

        private static void Place(FNode n, string text, float scale, float dy, Color c)
        {
            TerraText.Set(n, text, c);
            Vector2 size = TerraText.Measure(text, TerraFontId.MouseText, scale);
            n.scale = scale;
            n.x = Mathf.Round(Ui.W / 2f - size.x / 2f);
            n.y = Mathf.Round(Ui.H / 2f + 80f - dy - size.y);
        }

        public override void ClearSprites() => _root.RemoveFromContainer();
    }
}
