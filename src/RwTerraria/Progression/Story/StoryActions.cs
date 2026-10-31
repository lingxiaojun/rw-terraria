using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    internal sealed class ActionContext
    {
        internal RainWorldGame Game;
        internal Player Player;
        internal Func<string, Dictionary<string, object>, bool> Host;
        internal string Source = "";
    }

    // 每个动作是一个对象，第一个认得的键决定类型，可带 "when" 条件；"milestone": true 时按里程碑写（死亡不回退）并立即存盘。
    // 内置：set / clear（标记）、add + n（计数）、state + to（切换状态）、stamp（记时间戳，已记过的不改）、raiseCap（n 或 "max"）、give / take + count（物品进出背包，give 可欠着）、payOwed（补欠着的）、teleport + tile（同区域房间）。
    // 其他模块可注册自己的键。
    internal static class StoryActions
    {
        private static readonly Dictionary<string, Action<Dictionary<string, object>, ActionContext>> Handlers =
            new Dictionary<string, Action<Dictionary<string, object>, ActionContext>>();

        internal static void Register(string key, Action<Dictionary<string, object>, ActionContext> handler) => Handlers[key] = handler;

        internal static bool Known(string key) => Handlers.ContainsKey(key);

        internal static HashSet<int> GivesAnywhere()
        {
            var r = new HashSet<int>();
            string root = ContentDb.Dir;
            if (!System.IO.Directory.Exists(root)) return r;
            foreach (string f in System.IO.Directory.GetFiles(root, "*.json", System.IO.SearchOption.AllDirectories))
                CollectGives(ContentDb.Read(f.Substring(root.Length + 1).Replace('\\', '/')), r);
            return r;
        }

        private static void CollectGives(object o, HashSet<int> into)
        {
            if (o is Dictionary<string, object> d)
            {
                int give = ContentDb.Int(d, "give", 0);
                if (give > 0) into.Add(give);
                foreach (object v in d.Values) CollectGives(v, into);
            }
            else if (o is List<object> l)
                foreach (object v in l) CollectGives(v, into);
        }

        internal static void Run(List<object> actions, ActionContext ctx)
        {
            if (actions == null) return;
            foreach (object o in actions)
                if (o is Dictionary<string, object> a) Run(a, ctx);
        }

        internal static void Run(Dictionary<string, object> a, ActionContext ctx)
        {
            if (!Conditions.Check(ContentDb.Has(a, "when") ? a["when"] : null, ctx.Game)) return;
            foreach (string key in a.Keys)
            {
                if (key == "when" || key == "milestone" || key.StartsWith("_")) continue;
                try
                {
                    if (ctx.Host != null && ctx.Host(key, a)) { Log.Info($"action {ctx.Source}: {key} (host)"); return; }
                    if (!Handlers.TryGetValue(key, out var h)) continue;
                    bool milestone = ContentDb.Bool(a, "milestone");
                    Log.Info($"action {ctx.Source}: {key} {ContentDb.Str(a, key, "")}{(milestone ? " (milestone)" : "")}");
                    using (milestone ? SaveFlags.Milestone() : null) h(a, ctx);
                    if (milestone) ctx.Game?.rainWorld.progression.SaveDeathPersistentDataOfCurrentState(false, false);
                }
                catch (Exception e) { Log.Error($"action {ctx.Source}: {key}: {e}"); }
                return;
            }
            Log.Warn($"action {ctx.Source}: no known key in {{{string.Join(", ", new List<string>(a.Keys).ToArray())}}}");
        }

        internal static void Enable()
        {
            Register("set", (a, c) => Story.Set(ContentDb.Str(a, "set"), true, c.Game));
            Register("clear", (a, c) => Story.Set(ContentDb.Str(a, "clear"), false, c.Game));
            Register("add", (a, c) => Story.Add(ContentDb.Str(a, "add"), ContentDb.Int(a, "n", 1), c.Game));
            Register("raiseCap", (a, c) => Stages.RaiseCap(c.Game, Stages.ParseCap(ContentDb.Str(a, "raiseCap", "0"))));
            Register("state", (a, c) => Story.SetState(ContentDb.Str(a, "state"), ContentDb.Str(a, "to"), c.Game));
            Register("stamp", (a, c) => { if (Story.CyclesSince(ContentDb.Str(a, "stamp"), c.Game) < 0) Story.Stamp(ContentDb.Str(a, "stamp"), c.Game); });
            Register("give", (a, c) =>
            {
                if (c.Player == null) return;
                var d = new Debt { Type = ContentDb.Int(a, "give", 0), Count = ContentDb.Int(a, "count", 1), Tally = ContentDb.Str(a, "tally", null) };
                string owe = ContentDb.Str(a, "owe", null);
                int left = Items.PlayerInventory.For(c.Player).Add(d.Type, d.Count);
                if (left <= 0) { if (d.Tally != null) Story.Add(d.Tally, 1, c.Game); return; }
                d.Count = left;
                if (owe != null) SaveDebts(owe, new List<Debt>(Debts(owe, c.Game)) { d }, c.Game);
                else if (c.Player.room != null) Items.WorldItem.Spawn(c.Player.room, UI.NpcUi.PlayerBox(c.Player).center, d.Type, left);
            });
            Register("payOwed", (a, c) =>
            {
                if (c.Player == null) return;
                string who = ContentDb.Str(a, "payOwed");
                Items.PlayerInventory inv = Items.PlayerInventory.For(c.Player);
                var still = new List<Debt>();
                int paid = 0;
                foreach (Debt d in Debts(who, c.Game))
                {
                    int left = inv.Add(d.Type, d.Count);
                    if (left < d.Count) paid++;
                    if (left <= 0) { if (d.Tally != null) Story.Add(d.Tally, 1, c.Game); }
                    else still.Add(new Debt { Type = d.Type, Count = left, Tally = d.Tally });
                }
                SaveDebts(who, still, c.Game);
                Story.SetCount("paid:" + who, paid, c.Game);
            });
            Register("take", (a, c) => { if (c.Player != null) Take(Items.PlayerInventory.For(c.Player), ContentDb.Int(a, "take", 0), ContentDb.Int(a, "count", 1)); });
            Register("teleport", (a, c) =>
            {
                if (c.Player == null) return;
                int[] t = ContentDb.Ints(a, "tile");
                WorldSys.RoomWarp.Start(c.Player, ContentDb.Str(a, "teleport"),
                    r => t.Length == 2 ? r.MiddleOfTile(t[0], t[1]) : r.shortcuts.Length > 0 ? r.MiddleOfTile(r.shortcuts[0].StartTile) : (UnityEngine.Vector2?)null);
            });

            Conditions.Extra["has"] = (v, g) =>
            {
                Items.PlayerInventory inv = PlayerSys.TerraPlayers.Local(g) is Player p ? Items.PlayerInventory.For(p) : null;
                if (inv == null) return false;
                foreach (object o in v is List<object> l ? l : new List<object> { v })
                    if (!Has(inv, Convert.ToInt32(o, CultureInfo.InvariantCulture))) return false;
                return true;
            };
            Conditions.Extra["owed"] = (v, g) => Debts(Convert.ToString(v, CultureInfo.InvariantCulture), g).Count > 0;
        }

        // 存在剧情值 owed:<给予者> = 物品*数量*计数名,…（随冬眠存档，死亡与背包一起回退）

        private sealed class Debt
        {
            internal int Type, Count;
            internal string Tally;
        }

        private static List<Debt> Debts(string who, RainWorldGame game)
        {
            var r = new List<Debt>();
            string v = SaveFlags.Value(game ?? Stages.CurrentGame, "story:owed:" + who);
            if (string.IsNullOrEmpty(v)) return r;
            foreach (string e in v.Split(','))
            {
                string[] p = e.Split('*');
                r.Add(new Debt { Type = int.Parse(p[0], CultureInfo.InvariantCulture), Count = int.Parse(p[1], CultureInfo.InvariantCulture), Tally = p.Length > 2 && p[2].Length > 0 ? p[2] : null });
            }
            return r;
        }

        private static void SaveDebts(string who, List<Debt> debts, RainWorldGame game)
        {
            var parts = debts.ConvertAll(d => d.Type.ToString(CultureInfo.InvariantCulture) + "*" + d.Count.ToString(CultureInfo.InvariantCulture) + "*" + d.Tally);
            SaveFlags.SetValue(game ?? Stages.CurrentGame, "story:owed:" + who, parts.Count == 0 ? null : string.Join(",", parts.ToArray()));
            Log.Info($"story: owed by {who} = [{string.Join(",", parts.ToArray())}]");
        }

        private static bool Has(Items.PlayerInventory inv, int type) => inv.Mouse?.Type == type || inv.HasInMain(type);

        private static void Take(Items.PlayerInventory inv, int type, int count)
        {
            if (inv.Mouse?.Type == type)
            {
                int n = Math.Min(count, inv.Mouse.Stack);
                count -= n;
                if ((inv.Mouse.Stack -= n) <= 0) inv.Mouse = null;
            }
            for (int i = 0; i < Items.PlayerInventory.TotalSlots && count > 0; i++)
            {
                if (inv.Slots[i]?.Type != type) continue;
                int n = Math.Min(count, inv.Slots[i].Stack);
                count -= n;
                if ((inv.Slots[i].Stack -= n) <= 0) inv.Slots[i] = null;
            }
        }
    }
}
