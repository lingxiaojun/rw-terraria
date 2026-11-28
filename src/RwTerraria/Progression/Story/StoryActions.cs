using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    internal sealed class ActionContext
    {
        internal RainWorldGame Game;
        internal Player Player;
        internal int Spilled;
        internal Func<string, Dictionary<string, object>, bool> Host;
        internal string Source = "";
    }

    // 剧情动作：每个对象的第一个认得的键决定类型；"milestone": true 时按里程碑写（死亡不回退）并立即存盘。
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
            Register("state", (a, c) => Story.SetState(ContentDb.Str(a, "state"), ContentDb.Str(a, "to"), c.Game));
            Register("give", (a, c) =>
            {
                if (c.Player == null) return;
                int type = ContentDb.Int(a, "give", 0), count = ContentDb.Int(a, "count", 1);
                int left = Items.PlayerInventory.For(c.Player).Add(type, count);
                Items.PopupText.Item(c.Player.room, c.Player.mainBodyChunk.pos, new Items.ItemStack(type, count - left), count - left);
                c.Spilled += left;
                if (left > 0 && c.Player.room != null) Items.WorldItem.Spawn(c.Player.room, UI.NpcUi.PlayerBox(c.Player).center, type, left);
                string tally = ContentDb.Str(a, "tally", null);
                if (tally != null) Story.Add(tally, 1, c.Game);
            });
            Register("take", (a, c) => { if (c.Player != null) Take(Items.PlayerInventory.For(c.Player), ContentDb.Int(a, "take", 0), ContentDb.Int(a, "count", 1)); });

            Conditions.Extra["has"] = (v, g) =>
            {
                Items.PlayerInventory inv = PlayerSys.TerraPlayers.Local(g) is Player p ? Items.PlayerInventory.For(p) : null;
                if (inv == null) return false;
                foreach (object o in v is List<object> l ? l : new List<object> { v })
                    if (!Has(inv, Convert.ToInt32(o, CultureInfo.InvariantCulture))) return false;
                return true;
            };
            Conditions.Extra["owned"] = (v, g) =>
            {
                foreach (object o in v is List<object> l ? l : new List<object> { v })
                    if (Owned(g, Convert.ToInt32(o, CultureInfo.InvariantCulture)) == 0) return false;
                return true;
            };
            Conditions.Extra["ownedUnder"] = (v, g) =>
            {
                foreach (object o in (List<object>)v)
                    if (o is List<object> pair && Owned(g, Convert.ToInt32(pair[0], CultureInfo.InvariantCulture)) >= Convert.ToInt32(pair[1], CultureInfo.InvariantCulture)) return false;
                return true;
            };
        }

        private static int Owned(RainWorldGame game, int type)
        {
            int Count(IEnumerable<Items.ItemStack> stacks) => stacks.Where(s => s != null && s.Type == type && s.Stack > 0).Sum(s => s.Stack);
            int n = 0;
            if (PlayerSys.TerraPlayers.Local(game) is Player p)
            {
                Items.PlayerInventory inv = Items.PlayerInventory.For(p);
                n += Count(new[] { inv.Mouse }) + Count(inv.Slots) + Count(inv.Armor) + Count(inv.Accessories) + Count(inv.VanityArmor)
                    + Count(inv.VanityAccessories) + Count(inv.Misc) + Count(inv.Bank) + Count(inv.Safe);
                foreach (Items.PlayerInventory.Outfit o in inv.Outfits) n += Count(o.All);
            }
            var live = new HashSet<string>();
            foreach (AbstractRoom ar in game.world?.abstractRooms ?? new AbstractRoom[0])
            {
                if (ar == null) continue;
                n += ar.entities.Concat(ar.entitiesInDens).Count(e => e is AbstractPhysicalObject a && !a.slatedForDeletion && Items.RwItems.For(a)?.Type == type);
                Room r = ar.realizedRoom;
                if (r == null) continue;
                live.Add(ar.name);
                n += Count(Items.WorldItem.Live.Where(w => w.room == r && !w.slatedForDeletetion).Select(w => w.Stack));
                if (Items.FurnitureGrid.TryGet(WorldSys.FineGrid.For(r), out Items.FurnitureGrid f)) n += f.Objects.Where(o => o.Items != null).Sum(o => Count(o.Items));
            }
            foreach (WorldSys.RoomRecord rec in WorldSys.RoomStore.For(game)?.Records ?? Enumerable.Empty<WorldSys.RoomRecord>())
                if (!live.Contains(rec.Name))
                    n += rec.Drops.Where(d => d.Type == type).Sum(d => d.Stack) + rec.Furnitures.Sum(fu => Count(Items.Chests.Decode(fu.Chest, out _)));
            return n;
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
