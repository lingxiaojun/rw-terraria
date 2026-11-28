using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed partial class TerraHud
    {
        private const float ChestScale = 0.755f;
        private const int ChestButtons = 7, RenameButton = 5, CancelButton = 6;
        private static readonly int[] ChestButtonText = { 29, 30, 31, 82, 122, 61, 63 };
        private static readonly Color FavoriteColor = new Color(1f, 231f / 255f, 69f / 255f);

        private readonly float[] _chestButtonScale = { 0.75f, 0.75f, 0.75f, 0.75f, 0.75f, 0.75f, 0.75f };
        private readonly TextView[] _chestButtonText = new TextView[ChestButtons];
        private TextView _chestName;
        private int _chestButton = -1;
        private TextInput _rename;
        internal static bool Renaming => Current?._rename != null;
        internal static bool Typing => Renaming || (Current?._craft.Window.Searching ?? false);

        private bool ChestHovered(Vector2 m) => Inv.Open && ChestShown && (Ui.In(m, 73f, 258f, 560f * ChestScale, 224f * ChestScale) || _chestButton >= 0);

        private void DrawChest(bool show, Vector2 m, int frames)
        {
            if (_chestName == null)
            {
                _chestName = new TextView(_text, TerraFontId.MouseText);
                for (int i = 0; i < ChestButtons; i++) _chestButtonText[i] = new TextView(_text, TerraFontId.MouseText);
            }
            int was = _chestButton;
            _chestButton = -1;
            if (!show)
            {
                EndRename(false);
                _chestName.Hide();
                for (int i = 0; i < ChestButtons; i++) { _chestButtonText[i].Hide(); _chestButtonScale[i] = 0.75f; }
                return;
            }
            if (_rename != null)
            {
                _rename.Update();
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) SubmitRename();
                else if (Input.GetKeyDown(KeyCode.Escape)) EndRename(true);
            }
            float pulse = 1f - (255f - _mouseText) / 255f * 0.5f;
            var text = new Color(pulse, pulse, pulse);
            _chestName.Show(_rename != null ? _rename.Display(Time.realtimeSinceStartup) : Chests.DisplayName(Chests.Open), 504f, 258f, 1f, text);
            for (int id = 0; id < ChestButtons; id++)
            {
                TextView t = _chestButtonText[id];
                if (id == CancelButton && _rename == null || id == RenameButton && Chests.IsBank(Chests.Open.Tile)) { t.Hide(); _chestButtonScale[id] = 0.75f; continue; }
                string label = TerraLang.Interface(id == RenameButton && _rename != null ? 47 : ChestButtonText[id]);
                float s = _chestButtonScale[id], y = 298f + id * 26f;
                Vector2 size = t.Measure(label, 1f) * s;
                bool hover = was == id ? Ui.In(m, 496f, y - 12f, size.x + 16f, 24f) : Ui.In(m, 506f, y - 12f, size.x, 24f);
                if (hover && was != id) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                if (hover) _chestButton = id;
                _chestButtonScale[id] = Mathf.Clamp(s + (hover ? 0.05f : -0.05f) * frames, 0.75f, 1f);
                t.Show(label, 506f, y - size.y / 2f, s, hover ? FavoriteColor : new Color(text.r * 0.97f, text.g * 0.97f, text.b * 0.97f));
            }
        }

        private void ChestClicked(int id)
        {
            switch (id)
            {
                case 0: Chests.LootAll(_player); break;
                case 1: Chests.DepositAll(_player); break;
                case 2: Chests.QuickStack(_player); break;
                case 3: Chests.Restock(_player); break;
                case 4: Chests.Sort(_player); break;
                case RenameButton:
                    if (_rename != null) { SubmitRename(); break; }
                    _rename = new TextInput { Text = Chests.DisplayName(Chests.Open), MaxLength = Chests.MaxNameLength };
                    break;
                case CancelButton: EndRename(true); break;
            }
        }

        private void SubmitRename()
        {
            Chests.Rename(_rename.Text);
            EndRename(true);
        }

        private void EndRename(bool sound)
        {
            if (_rename == null) return;
            _rename = null;
            TextInput.Release();
            if (sound) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }
    }
}
