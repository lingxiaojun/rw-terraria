using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal struct InfoLine
    {
        internal int Icon;
        internal string Element, Text, Tip;
        internal Color Color;
        internal bool Toggle;
    }

    // 信息饰品读数；手表按雨循环折算时钟。
    internal static class InfoDisplays
    {
        internal const int Watch = 0, Radar = 5, Affinity = 6, Stopwatch = 9, Lifeform = 11, Dps = 12;
        private static readonly int[] Order = { Watch, Lifeform, Radar, Affinity, Dps, Stopwatch };
        private static readonly Dictionary<string, int> Names = new Dictionary<string, int>
        {
            ["watch1"] = Watch, ["watch2"] = Watch, ["watch3"] = Watch, ["radar"] = Radar, ["affinity"] = Affinity, ["stopwatch"] = Stopwatch, ["dps"] = Dps, ["lifeform"] = Lifeform,
        };
        private const float RadarRange = 2000f * TerraScale.Px;
        internal static readonly Color Grey = new Color(100 / 255f, 100 / 255f, 100 / 255f);

        private static Dictionary<int, List<string>> _items;
        private static HashSet<string> _rare;
        private static Creature _rareCreature;
        private const float LifeformRange = 1300f * TerraScale.Px;

        private static int _counter, _enemies;
        private static readonly float[] SpeedSlice = new float[60];
        private static float _speed;
        private static bool _dpsStarted;
        private static float _dpsStart, _dpsEnd, _dpsLastHit;
        private static int _dpsDamage;

        internal static void Enable() => CreatureHealth.OnPlayerStrike += (p, c, dealt) =>
        {
            if (!PlayerSys.TerraPlayers.IsLocal(p) || dealt <= 0 || !Gather(p, out _).Contains(Dps)) return;
            float now = Time.realtimeSinceStartup;
            if (!_dpsStarted) { _dpsStarted = true; _dpsStart = now; _dpsDamage = 0; }
            _dpsDamage += dealt;
            _dpsEnd = _dpsLastHit = now;
        };

        private static int GetDps()
        {
            if (_dpsStarted && Time.realtimeSinceStartup - _dpsLastHit >= 3f) _dpsStarted = false;
            if (!_dpsStarted) return 0;
            float t = _dpsEnd - _dpsStart;
            if (t >= 3f)
            {
                _dpsStart = Time.realtimeSinceStartup - 1f;
                _dpsDamage = (int)(_dpsDamage / t);
                t = _dpsEnd - _dpsStart;
            }
            return (int)(_dpsDamage / Mathf.Max(1f, t));
        }

        private static void SampleSpeed(Player p)
        {
            float v = PlayerSys.PlayerBody.For(p).Velocity.magnitude;
            int n = Mathf.Min((int)(1f + v * 6f), SpeedSlice.Length);
            float sum = 0f;
            for (int i = n - 1; i > 0; i--) SpeedSlice[i] = SpeedSlice[i - 1];
            SpeedSlice[0] = v;
            for (int i = 0; i < SpeedSlice.Length; i++)
            {
                if (i < n) sum += SpeedSlice[i];
                else SpeedSlice[i] = sum / n;
            }
            _speed = sum / n * 216000f / 42240f;
            if (PlayerSys.TerraBody.Of(p)?.WetSlowed ?? false) _speed /= 2f;
        }

        private static void Load()
        {
            if (_items != null) return;
            _items = new Dictionary<int, List<string>>();
            Dictionary<string, object> info = ContentDb.Read("items/info.json");
            _rare = new HashSet<string>(ContentDb.Strs(info, "rare"));
            Dictionary<string, object> items = ContentDb.Obj(info, "items");
            if (items != null)
                foreach (var kv in items)
                    if (int.TryParse(kv.Key, out int id)) _items[id] = new List<string>(ContentDb.Strs(items, kv.Key));
        }

        // 每帧多处要查，复用同一个集合；调用方只在当场读
        private static readonly HashSet<int> Gathered = new HashSet<int>();

        private static HashSet<int> Gather(Player p, out int watch)
        {
            Load();
            int w = 0;
            HashSet<int> on = Gathered;
            on.Clear();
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

        internal static bool Shows(Player p, int display) => Gather(p, out _).Contains(display) && !TerraSettings.HiddenInfo.Contains(display);

        internal static void Tick(Player p)
        {
            if (p.room == null) return;
            HashSet<int> on = Gather(p, out _);
            if (!on.Contains(Dps)) _dpsStarted = false;
            if (on.Count == 0) return;
            if (--_counter > 0) return;
            _counter = 10;
            if (on.Contains(Radar)) _enemies = CountEnemies(p, p.mainBodyChunk.pos);
            if (on.Contains(Lifeform)) _rareCreature = FirstRare(p);
        }

        private static Creature FirstRare(Player p)
        {
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && Rare(p, c) && (c.mainBodyChunk.pos - p.mainBodyChunk.pos).magnitude < LifeformRange) return c;
            return null;
        }

        private static bool Rare(Player p, Creature c) => c != null && !c.dead && c.room == p.room && _rare.Contains(Creatures.Monsters.Of(c));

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
                case Affinity: return Lang.Get("info.affinity.tip");
                case Stopwatch: return TerraLang.Interface(103);
                case Lifeform: return TerraLang.Interface(105);
                case Dps: return TerraLang.Interface(106);
                default: return null;
            }
        }

        private static InfoLine _karma;
        private static (int, int, bool, string) _karmaKey;

        // 每帧都画，业力或语言不变就沿用上次的行
        internal static InfoLine KarmaLine(Player p)
        {
            int cap = p.KarmaCap, k = Mathf.Min(p.Karma, cap);
            var key = (k, cap, p.KarmaIsReinforced, Lang.Current);
            if (key.Equals(_karmaKey) && _karma.Text != null) return _karma;
            _karmaKey = key;
            return _karma = new InfoLine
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
            if (PlayerSys.PlayerStats.Of(p).Flag("lizardAntennae") && PlayerSys.PlayerStats.Of(p).Flag("lizardSet"))
            {
                int n = PlayerSys.TerraPlayerState.For(p).Hunters;
                lines.Add(new InfoLine { Icon = -1, Element = "Kill_Yellow_Lizard", Tip = Lang.Get("info.hunters.tip"), Color = n == 0 ? Grey : Color.white,
                    Text = Lang.Get("info.hunters.line", "n", n) });
            }
            return lines;
        }

        private static string Text(Player p, int d, int watch, ref Color color)
        {
            switch (d)
            {
                case Watch: return Clock(p.abstractCreature.world.rainCycle, watch);
                case Radar:
                    if (_enemies == 0) { color = Grey; return G("NoEnemiesNearby"); }
                    return _enemies == 1 ? G("OneEnemyNearby") : G("EnemiesNearby", _enemies);
                case Affinity: return Lang.Get("info.affinity.line");
                case Stopwatch:
                    SampleSpeed(p);
                    return G("Speed", Mathf.Round(_speed));
                case Lifeform:
                    if (!Rare(p, _rareCreature)) { color = Grey; return G("NoRareCreatures"); }
                    return CreatureNames.Of(_rareCreature);
                case Dps:
                    int dps = GetDps();
                    if (dps == 0) { color = Grey; return G("NoDPS"); }
                    return G("DPS", dps);
                default: return null;
            }
        }

        private static string Clock(RainCycle rc, int watch)
        {
            int left = rc.TimeUntilRain + (ModManager.PrecycleModule ? Mathf.Max(0, rc.preTimer) : 0);
            double h = System.Math.Min(19.5 - left / 2400.0, 28.0 + 29.0 / 60.0);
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
