using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.UI;
using UnityEngine;

namespace RwTerraria.Developer
{
    internal sealed class MonsterPanel
    {
        private readonly TextInput _search = new TextInput { MaxLength = 48 };
        private readonly List<MonsterCatalog.Entry> _filtered = new List<MonsterCatalog.Entry>();
        private string _key;
        private int _scroll;
        private bool _boss, _clear;
        internal MonsterCatalog.Entry Armed { get; private set; }
        internal bool Selecting { get; private set; }
        internal bool Active => Armed != null || Selecting;
        internal void Cancel() { Armed = null; Selecting = false; _clear = false; }

        internal void Draw(DeveloperHud h, ref float y)
        {
            h.Field("monsterSearch", _search, DeveloperHud.L("monsters.search"), new Rect(h.X + 12f, y, DeveloperHud.Width - 24f, 28f));
            y += DeveloperHud.Row;
            h.Buttons(ref y, new[] { "ordinary", "bosses" }, new[] { DeveloperHud.L("monsters.ordinary"), "Boss" },
                new Action[] { () => { _boss = false; Cancel(); }, () => { _boss = true; Cancel(); } }, _boss ? 1 : 0);
            string key = (_boss ? "b" : "m") + _search.Text;
            if (key != _key)
            {
                _key = key; _scroll = 0; _filtered.Clear();
                foreach (MonsterCatalog.Entry entry in MonsterCatalog.All)
                    if ((entry.Boss != null) == _boss && MonsterCatalog.Matches(entry, _search.Text)) _filtered.Add(entry);
            }
            const int rows = 7;
            var list = new Rect(h.X + 12f, y, DeveloperHud.Width - 24f, rows * DeveloperHud.Row);
            _scroll = h.Scroll(list, _scroll, _filtered.Count, rows);
            for (int i = 0; i < rows && i + _scroll < _filtered.Count; i++)
            {
                MonsterCatalog.Entry entry = _filtered[i + _scroll];
                string unavailable = entry.Unavailable(h.Owner.room.game);
                string label = Core.Lang.Get(entry.Boss != null ? "developer.monsters.travelBoss" : "developer.monsters.place", "name", entry.Name);
                if (unavailable != null) label = entry.Name + " · " + Lang.Get("availability." + unavailable);
                h.Button("monster" + i, label, new Rect(list.x, y, list.width, 28f), () =>
                {
                    if (entry.Boss != null) { Cancel(); h.Message(DeveloperSpawns.Boss(h.Owner, entry)); }
                    else { Cancel(); Armed = entry; }
                }, Armed == entry, list: true, enabled: unavailable == null, icon: true);
                FSprite sprite = h.Ui.Sprite("monsterIcon" + i), tint = h.Ui.Sprite("monsterTint" + i);
                CreatureIcon.Draw(sprite, tint, entry.Id, Combat.MonsterDefs.Get(entry.Id)?.Body, new Rect(list.x + 8f, y + 2f, 24f, 24f));
                sprite.alpha = tint.alpha = unavailable == null ? 1f : 0.4f;
                y += DeveloperHud.Row;
            }
            if (_filtered.Count == 0) h.LineLabel("noMonsters", DeveloperHud.L("empty"), ref y);
            y += 8f;
            h.Buttons(ref y, new[] { "selectMonster", "clearMenu" },
                new[] { DeveloperHud.L(Selecting ? "monsters.cancelSelect" : "monsters.select"), DeveloperHud.L("monsters.clear") + " ▾" },
                new Action[] { () => { bool selecting = !Selecting; Cancel(); Selecting = selecting; }, () => { bool clear = !_clear; Cancel(); _clear = clear; } }, Selecting ? 0 : _clear ? 1 : -1);
            if (_clear)
                h.Buttons(ref y, new[] { "clearSpawned", "clearRoom" },
                    new[] { DeveloperHud.L("monsters.clearSpawned"), DeveloperHud.L("monsters.clearRoom") },
                    new Action[] { () => { DeveloperSpawns.Clear(h.Owner.room, true); _clear = false; }, () => { DeveloperSpawns.Clear(h.Owner.room, false); _clear = false; } });
            if (DeveloperSpawns.Selected?.realizedCreature?.room == h.Owner.room)
            {
                h.Label("selected", Combat.CreatureNames.Get(Monsters.Of(DeveloperSpawns.Selected)), h.X + 12f, y + 5f, width: 260f);
                h.Button("deleteSelected", DeveloperHud.L("monsters.remove"), new Rect(h.X + 286f, y, 122f, 28f), DeveloperSpawns.RemoveSelected);
                y += DeveloperHud.Row;
            }
        }

        internal void Hints(out string ghost, out string hint)
        {
            ghost = Armed?.Name;
            hint = Armed != null ? DeveloperHud.L(Armed.FixedSpot ? "monsters.denHint" : "monsters.placeHint") : Selecting ? DeveloperHud.L("monsters.selectHint") : null;
        }

        internal void ClickWorld(DeveloperHud h)
        {
            Vector2 position = TerraInput.MouseRoom(h.Owner.room.game.cameras[0]);
            if (Armed != null) h.Message(DeveloperSpawns.Place(h.Owner, Armed, position));
            else if (Selecting) { DeveloperSpawns.Select(h.Owner.room, position); Selecting = false; }
        }

        internal void DrawSelection(DeveloperHud h, float timeStacker)
        {
            Creature c = DeveloperSpawns.Selected?.realizedCreature;
            if (c?.room == null || c.room != h.Owner.room) return;
            RoomCamera camera = c.room.game.cameras[0];
            float zoom = TerraScale.Zoom(camera);
            float left = float.MaxValue, right = float.MinValue, top = float.MaxValue, bottom = float.MinValue;
            foreach (BodyChunk chunk in c.bodyChunks)
            {
                Vector2 pos = TerraScale.RoomToScreen(camera, Vector2.Lerp(chunk.lastPos, chunk.pos, timeStacker));
                float r = chunk.rad * zoom + 4f;
                left = Mathf.Min(left, pos.x - r); right = Mathf.Max(right, pos.x + r);
                top = Mathf.Min(top, UI.Ui.H - pos.y - r); bottom = Mathf.Max(bottom, UI.Ui.H - pos.y + r);
            }
            h.Fill("selectTop", new Rect(left, top, right - left, 2f), DeveloperHud.Accent);
            h.Fill("selectBottom", new Rect(left, bottom, right - left, 2f), DeveloperHud.Accent);
            h.Fill("selectLeft", new Rect(left, top, 2f, bottom - top), DeveloperHud.Accent);
            h.Fill("selectRight", new Rect(right, top, 2f, bottom - top), DeveloperHud.Accent);
        }
    }
}
