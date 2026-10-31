using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Developer
{
    internal sealed class PlayerPanel
    {
        private readonly TextInput _life = new TextInput { MaxLength = 5 }, _mana = new TextInput { MaxLength = 4 },
            _food = new TextInput { MaxLength = 2 }, _karma = new TextInput { MaxLength = 2 },
            _search = new TextInput { MaxLength = 48 }, _count = new TextInput { MaxLength = 5, Text = "1" };
        private readonly List<ItemDef> _items = new List<ItemDef>();
        private string _query;
        private int _scroll, _selected;

        internal void Draw(DeveloperHud h, ref float y)
        {
            Player p = h.Owner;
            PlayerHealth health = PlayerHealth.For(p);
            PlayerMana mana = PlayerMana.For(p);
            Value(h, "life", _life, health.Life, health.LifeMax2, ref y, n => health.SetLife(Mathf.Clamp(n, 1, health.LifeMax2)));
            Value(h, "mana", _mana, mana.Mana, mana.ManaMax2, ref y, n => mana.Mana = Mathf.Clamp(n, 0, mana.ManaMax2));
            Value(h, "food", _food, p.playerState.foodInStomach, p.MaxFoodInStomach, ref y, n => { p.playerState.foodInStomach = Mathf.Clamp(n, 0, p.MaxFoodInStomach); p.playerState.quarterFoodPoints = 0; });
            DeathPersistentSaveData data = Stages.Data(p.room.game);
            if (data != null) Value(h, "karma", _karma, data.karma + 1, data.karmaCap + 1, ref y, n =>
            {
                data.karma = Mathf.Clamp(n - 1, 0, data.karmaCap);
                foreach (RoomCamera cam in p.room.game.cameras) cam.hud?.karmaMeter?.UpdateGraphic();
            });
            h.Buttons(ref y, new[] { "invincible", "restoreVitals" },
                new[] { DeveloperHud.L(DeveloperModule.Invincible ? "player.godOn" : "player.godOff"), DeveloperHud.L("player.restore") },
                new Action[] { () => DeveloperModule.SetInvincible(!DeveloperModule.Invincible), () => { health.SetLife(health.LifeMax2); mana.Mana = mana.ManaMax2; } }, DeveloperModule.Invincible ? 0 : -1);
            y += 8f;
            h.Field("itemSearch", _search, DeveloperHud.L("player.search"), new Rect(h.X + 12f, y, DeveloperHud.Width - 24f, 28f));
            y += DeveloperHud.Row;
            if (_query != _search.Text)
            {
                _query = _search.Text; _items.Clear(); _scroll = 0; _selected = 0;
                Recipe.EnsureLoaded();
                foreach (ItemDef item in ItemDef.Each())
                {
                    string name = UiStrings.Name(new ItemStack(item.Type));
                    if (Recipe.Obtainable.Contains(item.Type) && (string.IsNullOrWhiteSpace(_query) || name.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0 || (item.NameKey?.IndexOf(_query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 || item.Type.ToString() == _query)) _items.Add(item);
                }
                _items.Sort((a, b) => a.Type.CompareTo(b.Type));
            }
            const int rows = 5;
            _scroll = h.Scroll(new Rect(h.X + 12f, y, DeveloperHud.Width - 24f, rows * DeveloperHud.Row), _scroll, _items.Count, rows);
            for (int i = 0; i < rows && i + _scroll < _items.Count; i++)
            {
                ItemDef item = _items[i + _scroll];
                var rect = new Rect(h.X + 12f, y, DeveloperHud.Width - 24f, 28f);
                h.Button("item" + i, UiStrings.Name(new ItemStack(item.Type)), rect, () => _selected = item.Type, _selected == item.Type, list: true, icon: true);
                FSprite sprite = h.Ui.Sprite("itemIcon" + i);
                CreatureIcon.Fit(sprite, Textures.Get(item.Texture), Textures.Size(item.Texture), new Rect(rect.x + 8f, y + 2f, 24f, 24f), 1f, Color.white);
                y += DeveloperHud.Row;
            }
            if (_items.Count == 0) h.LineLabel("noItems", DeveloperHud.L("empty"), ref y);
            if (_selected <= 0) return;
            h.Label("countLabel", DeveloperHud.L("player.count"), h.X + 12f, y + 5f);
            h.Field("itemCount", _count, "1", new Rect(h.X + 64f, y, 66f, 28f));
            h.Button("giveItem", Lang.Get("developer.player.give", "name", UiStrings.Name(new ItemStack(_selected))), new Rect(h.X + 136f, y, 272f, 28f), () =>
            {
                if (!int.TryParse(_count.Text, out int n) || n < 1 || n > 99999) { h.Message(DeveloperHud.L("player.invalid")); return; }
                int left = PlayerInventory.For(p).Add(_selected, n);
                h.Message(left == 0 ? null : DeveloperHud.L("player.full"));
            });
            y += DeveloperHud.Row;
        }

        private static void Value(DeveloperHud h, string key, TextInput input, int actual, int max, ref float y, Action<int> apply)
        {
            h.Label(key + "Value", DeveloperHud.L("player." + key), h.X + 12f, y + 5f);
            if (!h.IsFocused(input)) input.Text = actual.ToString();
            h.Field(key + "Input", input, actual.ToString(), new Rect(h.X + 242f, y, 92f, 28f), () =>
            {
                if (!int.TryParse(input.Text, out int n)) { h.Message(DeveloperHud.L("player.invalid")); return; }
                apply(n); h.Message(null);
            });
            h.Label(key + "Max", "/ " + max, h.X + 342f, y + 5f);
            y += DeveloperHud.Row;
        }
    }
}
