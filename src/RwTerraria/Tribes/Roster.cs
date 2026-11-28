using System;
using System.Collections.Generic;
using System.Linq;
using MoreSlugcats;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.WorldSys;

namespace RwTerraria.Tribes
{
    internal sealed class Cat
    {
        internal Clan Clan;
        internal int Seed;
        internal string Class;
        internal bool Adult, Alive = true, Chief, Malnourished;
        internal string Room;
        internal int Age;
        internal int Food;
        internal AbstractCreature Body;
        internal CatMind Mind = new CatMind();

        internal bool Living => Body != null ? Body.state.alive : Alive;

        internal int Stomach => (Body?.state as PlayerState)?.foodInStomach ?? Food;

        internal int Need => ((Body?.state as PlayerNPCState)?.Malnourished ?? Malnourished) ? Meter.x : Meter.y;

        private RWCustom.IntVector2 Meter
        {
            get
            {
                lock (Meters)
                {
                    if (!Meters.TryGetValue(Class, out RWCustom.IntVector2 m)) Meters[Class] = m = SlugcatStats.SlugcatFoodMeter(new SlugcatStats.Name(Class));
                    return m;
                }
            }
        }
        // 每查一次都新建 Name 会大量分配，按猫种缓存
        private static readonly Dictionary<string, RWCustom.IntVector2> Meters = new Dictionary<string, RWCustom.IntVector2>();

        internal bool Hungry => Living && Stomach < Need;
        internal int Full => Meter.x;

        internal float Dominance => new AbstractCreature.Personality(Clans.IdOf(this)).dominance;

        internal void GrowUp()
        {
            Adult = true;
            Class = SlugcatStats.Name.White.value;
        }
    }

    internal sealed class Clan
    {
        internal int Id, LastSeen = -1;
        internal string Region, Room = "", MemoryText = "";
        internal float Favor, FavorBase, Feat, Pace;
        internal readonly List<Cat> Cats = new List<Cat>();
        internal readonly ClanLife Life;

        internal Clan() { Life = new ClanLife(this); }

        internal Cat Lead => Cats.Find(c => c.Chief && c.Living);

        internal Cat Succeed()
        {
            if (Lead != null) return Lead;
            List<Cat> living = Cats.FindAll(c => c.Living);
            if (living.Count == 0) return null;
            AbstractRoom most = living.GroupBy(c => c.Body?.Room).OrderByDescending(g => g.Count()).First().Key;
            Cat next = living.OrderByDescending(c => c.Adult).ThenByDescending(c => c.Body?.Room == most).ThenByDescending(c => c.Dominance).First();
            Cat old = Cats.Find(c => c.Chief);
            foreach (Cat c in Cats) c.Chief = c == next;
            Clans.ChiefChanged(this, next, old);
            return next;
        }

        internal bool Present(World world) => Cats.Exists(c => c.Body?.world == world);
    }

    // 部族名册：存档键 clans 是猫的唯一数据，只随冬眠写盘，死亡或中途退出自然回滚。
    internal sealed class Roster
    {
        private const string Key = "clans";
        private const int Adult = 1, Alive = 2, Chief = 4, Malnourished = 8;
        private static readonly GameTable<SaveState, Roster> Rosters = new GameTable<SaveState, Roster>();

        internal int Following = -1;
        internal int ExtinctAt = -1;
        internal float Feat;
        internal readonly List<Clan> Clans = new List<Clan>();
        private int _nextId;
        private string _written;

        internal static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "clans");

        internal static Roster Of(RainWorldGame game)
        {
            // 没开 MSC 时没有部族（住在 OE），也不写存档
            if (!ModManager.MSC) return new Roster();
            SaveState save = game.GetStorySession.saveState;
            string text = SaveFlags.Value(game, Key);
            if (Rosters.TryGetValue(save, out Roster r) && r._written == text) return r;
            Rosters.Remove(save);
            r = text != null ? Parse(text) : Generate(game);
            r._written = text;
            Rosters.Add(save, r);
            if (text == null) r.Save(game);
            return r;
        }

        internal void Remove(Clan clan, int cycle)
        {
            Clans.Remove(clan);
            if (ExtinctAt < 0) ExtinctAt = cycle;
            if (Following == clan.Id) Following = -1;
        }

        private static Roster Generate(RainWorldGame game)
        {
            var r = new Roster();
            var rng = new Random(WorldGen.Hash(WorldGen.Seed(game), Key));
            for (int n = ContentDb.Int(Cfg, "count", 3); n > 0; n--) r.AddClan(rng, ContentDb.Str(Cfg, "region"));
            return r;
        }

        internal Clan AddClan(Random rng, string region)
        {
            int Between(string key)
            {
                float[] range = ContentDb.Floats(Cfg, key);
                return rng.Next((int)range[0], (int)range[1] + 1);
            }
            var clan = new Clan { Id = _nextId++, Region = region };
            Cat Add(string cls, bool adult)
            {
                var cat = new Cat { Clan = clan, Seed = rng.Next(100000000, int.MaxValue), Class = cls, Adult = adult };
                clan.Cats.Add(cat);
                return cat;
            }
            Add(MoreSlugcatsEnums.SlugcatStatsName.Gourmand.value, true).Chief = true;
            int rest = Between("size") - 1, pups = Between("pups");
            for (int i = 0; i < rest - pups; i++) Add(SlugcatStats.Name.White.value, true);
            for (int i = 0; i < pups; i++) Add(MoreSlugcatsEnums.SlugcatStatsName.Slugpup.value, false).Age = rng.Next(ContentDb.Int(Cfg, "growMin", 3));
            Clans.Add(clan);
            return clan;
        }

        internal static void Reset(RainWorldGame game) => SaveFlags.SetValue(game, Key, null);

        internal void Save(RainWorldGame game)
        {
            if (!ModManager.MSC) return;
            string F(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            string text = $"{Following};{_nextId};{ExtinctAt};{F(Feat)}";
            foreach (Clan c in Clans)
            {
                IEnumerable<string> cats = c.Cats.Select(m => $"{m.Seed}:{m.Class}:{(m.Adult ? Adult : 0) | (m.Alive ? Alive : 0) | (m.Chief ? Chief : 0) | (m.Malnourished ? Malnourished : 0)}:{m.Age}:{m.Food}:{m.Room}");
                text += $"|{c.Id},{c.Region},{c.Room},{c.LastSeen},{string.Join(";", cats.ToArray())},{F(c.Favor)},{F(c.FavorBase)},{F(c.Feat)},{c.MemoryText},{F(c.Pace)}";
            }
            SaveFlags.SetValue(game, Key, _written = text);
        }

        private static Roster Parse(string text)
        {
            var r = new Roster();
            string[] parts = text.Split('|'), head = parts[0].Split(';');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int.TryParse(head[0], out r.Following);
            int.TryParse(head[1], out r._nextId);
            int.TryParse(head[2], out r.ExtinctAt);
            float.TryParse(head[3], System.Globalization.NumberStyles.Float, inv, out r.Feat);
            foreach (string part in parts.Skip(1))
            {
                string[] f = part.Split(',');
                var clan = new Clan { Id = int.Parse(f[0]), Region = f[1], Room = f[2], LastSeen = int.Parse(f[3]) };
                foreach (string m in f[4].Split(';'))
                {
                    string[] p = m.Split(':');
                    int flags = int.Parse(p[2]);
                    bool stale = p[1] == "Yellow" || p[1] == MoreSlugcatsEnums.SlugcatStatsName.Gourmand.value && (flags & Chief) == 0;
                    clan.Cats.Add(new Cat { Clan = clan, Seed = int.Parse(p[0]), Class = stale ? SlugcatStats.Name.White.value : p[1], Adult = (flags & Adult) != 0, Alive = (flags & Alive) != 0, Chief = (flags & Chief) != 0, Malnourished = (flags & Malnourished) != 0, Age = int.Parse(p[3]), Food = int.Parse(p[4]), Room = p.Length > 5 && p[5].Length > 0 ? p[5] : null });
                }
                float.TryParse(f[5], System.Globalization.NumberStyles.Float, inv, out clan.Favor);
                float.TryParse(f[6], System.Globalization.NumberStyles.Float, inv, out clan.FavorBase);
                float.TryParse(f[7], System.Globalization.NumberStyles.Float, inv, out clan.Feat);
                clan.MemoryText = f[8];
                if (f.Length > 9) float.TryParse(f[9], System.Globalization.NumberStyles.Float, inv, out clan.Pace);
                r.Clans.Add(clan);
            }
            return r;
        }
    }
}
