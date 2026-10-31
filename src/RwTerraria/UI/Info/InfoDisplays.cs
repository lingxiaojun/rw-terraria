using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>Icon 为 InfoIcon 编号；Element 非空时画该雨世界元素。</summary>
    internal struct InfoLine
    {
        internal int Icon;
        internal string Element, Text, Tip;
        internal Color Color;
        internal bool Toggle;
    }

    // 信息饰品在背包或饰品栏里即生效。雨世界对应：手表 = 时钟、雨落在 7:30 PM。业力一行常驻。
    internal static class InfoDisplays
    {
        internal const int Watch = 0, Radar = 5, Tally = 6;
        private static readonly int[] Order = { Watch, Radar, Tally };
        private static readonly Dictionary<string, int> Names = new Dictionary<string, int>
        {
            ["watch1"] = Watch, ["watch2"] = Watch, ["watch3"] = Watch, ["radar"] = Radar, ["tally"] = Tally,
        };
        private const float RadarRange = 2000f * TerraScale.Px;
        internal static readonly Color Grey = new Color(100 / 255f, 100 / 255f, 100 / 255f);

        private static Dictionary<int, List<string>> _items;

        private static int _counter, _enemies;
        private static string _lastHit;

        internal static void Enable()
        {
            CreatureHealth.OnStruck += (c, dmg, crit) => _lastHit = Creatures.Monsters.Of(c);
        }

        private static void Load()
        {
            if (_items != null) return;
            _items = new Dictionary<int, List<string>>();
            Dictionary<string, object> items = ContentDb.Obj(ContentDb.Read("base/items/info.json"), "items");
            if (items != null)
                foreach (var kv in items)
                    if (int.TryParse(kv.Key, out int id)) _items[id] = new List<string>(ContentDb.Strs(items, kv.Key));
        }

        private static HashSet<int> Gather(Player p, out int watch)
        {
            Load();
            int w = 0;
            var on = new HashSet<int>();
            PlayerInventory inv = PlayerInventory.For(p);
            void Add(ItemStack s)
            {
                if (s == null || s.Stack <= 0 || !_items.TryGetValue(s.Type, out List<string> l)) return;
                foreach (string n in l)
                {
                    if (!Names.TryGetValue(n, out int d)) continue;
                    on.Add(d);
                    if (d == Watch) w = Mathf.Max(w, n[n.Length - 1] - '0');
                }
            }
            foreach (ItemStack s in inv.Slots) Add(s);
            foreach (ItemStack s in inv.Accessories) Add(s);
            Add(inv.Mouse);
            watch = w;
            return on;
        }

        internal static void Tick(Player p)
        {
            if (p.room == null) return;
            HashSet<int> on = Gather(p, out _);
            if (on.Count == 0) return;
            if (--_counter > 0) return;
            _counter = 10;
            if (on.Contains(Radar)) _enemies = CountEnemies(p, p.mainBodyChunk.pos);
        }

        private static int CountEnemies(Player p, Vector2 at)
        {
            int n = 0;
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
            {
                Creature c = ac.realizedCreature;
                if (c == null || c == p || c.dead || c.room != p.room || c is Player || CreatureHealth.IsCritter(c)) continue;
                if (CreatureHealth.For(c).LifeMax <= 5 || (c.mainBodyChunk.pos - at).magnitude >= RadarRange) continue;
                n++;
            }
            return n;
        }

        private static string G(string key, params object[] args)
        {
            string s = TerraLang.Get("GameUI." + key);
            for (int i = 0; i < args.Length; i++) s = s.Replace("{" + i + "}", System.Convert.ToString(args[i]));
            return s;
        }

        private static string Tip(int icon)
        {
            switch (icon)
            {
                case Watch: return TerraLang.Interface(95);
                case Radar: return TerraLang.Interface(100);
                case Tally: return TerraLang.Interface(101);
                default: return null;
            }
        }

        internal static InfoLine KarmaLine(Player p)
        {
            int cap = p.KarmaCap, k = Mathf.Min(p.Karma, cap);
            return new InfoLine
            {
                Icon = -1, Element = HUD.KarmaMeter.KarmaSymbolSprite(true, new RWCustom.IntVector2(k, cap)), Tip = Lang.Get("info.karma.tip"), Color = Color.white,
                Text = Lang.Get(p.KarmaIsReinforced ? "info.karma.lineReinforced" : "info.karma.line", "karma", k + 1, "cap", cap + 1),
            };
        }

        internal static List<InfoLine> Lines(Player p, bool showHidden)
        {
            var lines = new List<InfoLine>();
            if (p.room == null) return lines;
            HashSet<int> on = Gather(p, out int watch);
            foreach (int d in Order)
            {
                if (!on.Contains(d) || (!showHidden && TerraSettings.HiddenInfo.Contains(d))) continue;
                var l = new InfoLine { Icon = d, Tip = Tip(d), Color = Color.white, Toggle = true };
                l.Text = Text(p, d, watch, ref l.Color);
                lines.Add(l);
            }
            return lines;
        }

        private static string Text(Player p, int d, int watch, ref Color color)
        {
            RainWorldGame game = p.room.game;
            switch (d)
            {
                case Watch: return Clock(p.abstractCreature.world.rainCycle, watch);
                case Radar:
                    if (_enemies == 0) { color = Grey; return G("NoEnemiesNearby"); }
                    return _enemies == 1 ? G("OneEnemyNearby") : G("EnemiesNearby", _enemies);
                case Tally:
                    if (_lastHit == null) { color = Grey; return G("NoKillCount"); }
                    return CreatureNames.Get(_lastHit) + ": " + Story.Count("kills:" + _lastHit, game);
                default: return null;
            }
        }

        // 钟速：1 小时 = 现实 1 分钟 = 雨循环 2400 帧；雨落固定在 7:30 PM，循环越短开局越晚；前置雨期间雨循环还没开始计时，按剩余前置时间往前推
        private static string Clock(RainCycle rc, int watch)
        {
            int left = rc.TimeUntilRain + (ModManager.PrecycleModule ? Mathf.Max(0, rc.preTimer) : 0);
            double h = 19.5 - left / 2400.0;
            h = (h % 24.0 + 24.0) % 24.0;
            string ampm = h >= 12.0 ? G("TimePastMorning") : G("TimeAtMorning");
            int hour = (int)h, min = (int)((h - hour) * 60.0);
            string mm = watch <= 1 ? "00" : watch == 2 ? (min < 30 ? "00" : "30") : min.ToString("00");
            if (hour > 12) hour -= 12;
            if (hour == 0) hour = 12;
            return hour + ":" + mm + " " + ampm;
        }
    }
}
