using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal enum TalkMode { None, Chat, Shop, Craft, Reforge }

    /// <summary>与 NPC 交互的状态和动作；界面在 NpcHud。</summary>
    internal static class NpcUi
    {
        internal static TownNpc Talk;
        /// <summary>光标下够得着、可对话的城镇 NPC（每 tick 由界面更新）；右键优先对话，召唤物品与管道让位。</summary>
        internal static TownNpc Hovered;
        internal static TalkMode Mode;
        internal static string ChatText = "";
        internal static NpcShop Shop;
        internal static ItemStack GuideItem, ReforgeItem;
        internal static bool HousingPage;
        /// <summary>鼠标拿着的房屋图标："?" 为房屋查询，其余为住户 id；null 没拿。</summary>
        internal static string MouseNpc;

        internal sealed class QueryResult
        {
            internal Room Room;
            internal int X, Y;
            internal bool Ok;
            internal readonly List<Vector2Int> Cells = new List<Vector2Int>();
            internal float Time;
        }

        internal static QueryResult Query;

        private static int _helpIndex;

        /// <summary>不属于 NPC 的商店：没有对话对象，关物品栏或离开房间即关。</summary>
        internal static string StandaloneShop;
        internal static Room StandaloneRoom;

        internal static bool ShopOpen => (Talk != null || StandaloneShop != null) && Mode == TalkMode.Shop;

        internal static void RefreshShop(RainWorldGame game)
        {
            if (!ShopOpen || Shop == null) return;
            List<ShopEntry> entries = Talk != null ? NpcDefs.ShopAt(Talk.Def.Id, Progression.Stages.Tier(game))
                : NpcDefs.Shop(StandaloneShop, Progression.Stages.Tier(game));
            if (entries != null) Shop.Refresh(entries, game);
        }

        /// <summary>不是城镇 NPC 的对话对象（如五块卵石）：台词、商店按钮打开的独立商店、是否仍在交互范围。</summary>
        internal sealed class ChatHost
        {
            internal string Id, Shop;
            internal List<string> Lines = new List<string>();
            internal System.Func<Player, bool> InReach;
        }

        internal static ChatHost Host;

        internal static readonly List<System.Func<Player, Vector2, ChatHost>> HostAt = new List<System.Func<Player, Vector2, ChatHost>>();

        internal static bool Chatting => (Talk != null || Host != null) && Mode == TalkMode.Chat;

        internal static List<string> ChatButtons()
        {
            if (Talk != null) return Buttons(Talk.Def);
            var b = new List<string>();
            if (Host?.Shop != null) b.Add("shop");
            b.Add("close");
            return b;
        }

        internal static void OpenHost(ChatHost h, Player p)
        {
            Close(p, false);
            Host = h;
            Mode = TalkMode.Chat;
            ChatText = h.Lines.Count == 0 ? "..." : h.Lines[Random.Range(0, h.Lines.Count)];
            PlayerInventory.For(p).Open = false;
            TerraSound.PlayUi(TerraSoundID.Chat);
            Log.Info($"npc chat host '{h.Id}' opened");
        }

        internal static bool OpenShop(string id, Player p)
        {
            List<ShopEntry> entries = p?.room == null ? null : NpcDefs.Shop(id, Progression.Stages.Tier(p.room.game));
            if (entries == null || p?.room == null) { Log.Warn($"npc shop '{id}' not found"); return false; }
            Close(p, false);
            Shop = new NpcShop(entries, p.room.game) { Buyer = p };
            StandaloneShop = id;
            StandaloneRoom = p.room;
            Mode = TalkMode.Shop;
            PlayerInventory.For(p).Open = true;
            TerraSound.PlayUi(TerraSoundID.MenuTick);
            int n = 0;
            foreach (ItemStack s in Shop.Items) if (s != null) n++;
            Log.Info($"npc shop '{id}' opened, {n} items");
            return true;
        }

        internal static Rect PlayerBox(Player p)
        {
            Vector2 pos = new TerraTiles(FineGrid.For(p.room)).ToTerra(TerraPlayerState.For(p).Feet, 20, 42);
            return new Rect(pos.x, pos.y, TerraScale.PlayerW, TerraScale.PlayerH);
        }

        internal static bool InReach(TownNpc n, Player p)
        {
            if (n == null || n.slatedForDeletetion || n.room != p.room) return false;
            Rect b = PlayerBox(p);
            Items.Stations.Region(p, b.position, 0, out int lx, out int hx, out int ly, out int hy);
            var reach = new Rect(lx * 16f, ly * 16f, hx * 16f + 15f - lx * 16f, hy * 16f + 15f - ly * 16f);
            return reach.Overlaps(new Rect(n.Pos.x, n.Pos.y, TownNpc.W, TownNpc.H));
        }

        internal static List<string> Buttons(NpcDef d)
        {
            var b = new List<string>();
            foreach (string id in new[] { "shop", "heal", "close", "help", "craft", "reforge" })
                if (id == "close" || d.Has(id)) b.Add(id);
            return b;
        }

        internal static string ButtonText(string id)
        {
            switch (id)
            {
                case "shop": return TerraLang.Interface(28);
                case "heal": return TerraLang.Interface(54);
                case "close": return TerraLang.Interface(52);
                case "help": return TerraLang.Interface(51);
                case "craft": return TerraLang.Interface(25);
                case "reforge": return TerraLang.Interface(19);
                default: return id;
            }
        }

        internal static void Open(TownNpc n, Player p)
        {
            ReturnSlots(p);
            if (Talk != null) Talk.Talking = false;
            Host = null;
            Talk = n;
            Mode = TalkMode.Chat;
            ChatText = NpcLines.Chat(n.Def, p.room?.game);
            PlayerInventory.For(p).Open = false;
            TerraSound.PlayUi(TerraSoundID.Chat);
        }

        internal static void Close(Player p, bool sound)
        {
            if (Host != null)
            {
                Host = null;
                if (Mode == TalkMode.Chat) Mode = TalkMode.None;
                ChatText = "";
                if (sound) TerraSound.PlayUi(TerraSoundID.MenuClose);
            }
            if (StandaloneShop != null)
            {
                StandaloneShop = null;
                StandaloneRoom = null;
                Shop = null;
                Mode = TalkMode.None;
                if (sound) TerraSound.PlayUi(TerraSoundID.MenuClose);
            }
            if (Talk == null) return;
            ReturnSlots(p);
            Talk.Talking = false;
            Talk = null;
            Mode = TalkMode.None;
            ChatText = "";
            Shop = null;
            if (sound) TerraSound.PlayUi(TerraSoundID.MenuClose);
        }

        private static void ReturnSlots(Player p)
        {
            foreach (ItemStack s in new[] { GuideItem, ReforgeItem })
            {
                if (s == null || p?.room == null) continue;
                int left = PlayerInventory.For(p).Add(s);
                if (left < s.Stack) TerraSound.PlayUi(InventorySlots.GetItemSound(s));
                if (left > 0) Items.WorldItem.Spawn(p.room, PlayerBox(p).center, s.Copy(left));
            }
            GuideItem = ReforgeItem = null;
        }


        internal static void Press(string id, Player p)
        {
            if (Talk == null && Host != null)
            {
                if (id == "shop" && Host.Shop != null) OpenShop(Host.Shop, p);
                else Close(p, true);
                return;
            }
            if (Talk == null) return;
            PlayerInventory inv = PlayerInventory.For(p);
            if (id != "close") TerraSound.PlayUi(TerraSoundID.MenuTick);
            switch (id)
            {
                case "close": Close(p, true); break;
                case "shop":
                    Mode = TalkMode.Shop;
                    Shop = new NpcShop(Talk.Def, p.room.game) { Buyer = p };
                    ChatText = "";
                    inv.Open = true;
                    break;
                case "craft":
                    Mode = TalkMode.Craft;
                    ChatText = "";
                    inv.Open = true;
                    break;
                case "reforge":
                    Mode = TalkMode.Reforge;
                    ChatText = "";
                    inv.Open = true;
                    break;
                case "help":
                    if (Talk.Def.Help.Count > 0) ChatText = NpcLines.Help(Talk.Def, p.room?.game, ref _helpIndex);
                    break;
                case "heal":
                    ChatText = Heal(p);
                    break;
            }
        }


        private static readonly HashSet<int> NurseKeeps = new HashSet<int> { 28, 34, 87, 89, 21, 86, 199, 332, 333, 334, 165, 146, 48, 158, 157, 350, 215, 147, 321, 43 };

        private static bool NurseRemoves(int buff) => EquipData.Buff(buff)?.Debuff == true && !NurseKeeps.Contains(buff);

        internal static int HealCost(Player p)
        {
            PlayerHealth h = PlayerHealth.For(p);
            int n = Mathf.Max(0, h.LifeMax2 - h.Life);
            foreach (PlayerBuffs.Buff b in PlayerBuffs.For(p).Active)
                if (b.Time > 60f && NurseRemoves(b.Type)) n += 100;
            int tier = Stages.Tier(p.room.game);
            int[] mult = Core.ContentDb.Ints(NpcDefs.Get("nurse")?.Raw, "healMultiplier");
            if (mult.Length == 0) mult = new[] { 1, 3, 10, 25, 25 };
            int m = tier >= Stages.MaxStage ? 60 : mult[Mathf.Clamp(tier - 1, 0, mult.Length - 1)];
            n *= m;
            if (WorldOptions.Of(p.room.game).Difficulty != Difficulty.Classic) n *= 2;
            return n;
        }

        internal static string Heal(Player p)
        {
            int cost = HealCost(p);
            if (cost <= 0) return TerraLang.Get("LegacyDialog." + Random.Range(56, 58));
            if (!Coins.Spend(PlayerInventory.For(p), cost)) return TerraLang.Get("LegacyDialog." + Random.Range(52, 55));
            PlayerHealth h = PlayerHealth.For(p);
            float f = (float)h.Life / Mathf.Max(1, h.LifeMax2);
            h.Heal(h.LifeMax2 - h.Life);
            PlayerBuffs.For(p).Active.RemoveAll(b => b.Time > 0f && NurseRemoves(b.Type));
            TerraSound.PlayUi(TerraSoundID.ItemN(4));
            return TerraLang.Get("LegacyDialog." + (f < 0.25f ? 227 : f < 0.5f ? 228 : f < 0.75f ? 229 : 230));
        }


        internal static bool QueryAt(Player p, int i, int j)
        {
            NpcWorld w = NpcWorld.For(p.room.game);
            var said = new List<string>();
            bool ok = Housing.Check(FineGrid.For(p.room), i, j, null, w?.Occupants(p.room.abstractRoom.name), said);
            Query = new QueryResult { Room = p.room, X = i, Y = j, Ok = ok, Time = UnityEngine.Time.unscaledTime };
            Query.Cells.AddRange(Housing.Cells);
            TerraChat.Add(ok ? TerraLang.Interface(39) : said.Count > 0 ? said[0] : TerraLang.Interface(40), new Color32(255, 240, 20, 255));
            if (ok) NpcWorld.RecordHouses(p.room);
            return ok;
        }

        internal static bool AssignAt(Player p, string id, int i, int j)
        {
            NpcWorld w = NpcWorld.For(p.room.game);
            Resident r = w?.Get(id);
            if (r == null || !r.Alive) return false;
            string room = p.room.abstractRoom.name;
            var said = new List<string>();
            if (!Housing.Check(FineGrid.For(p.room), i, j, id, w.Occupants(room, id), said))
            {
                TerraChat.Add(said.Count > 0 ? said[0] : TerraLang.Interface(40), new Color32(255, 240, 20, 255));
                return false;
            }
            int hx = Housing.BestX, hy = Housing.BestY;
            if (r.Room == room && w.Live.TryGetValue(r, out TownNpc live) && !live.slatedForDeletetion)
            {
                r.HomeX = hx;
                r.HomeY = hy;
                live.Rebound();
            }
            else w.Revive(r, room, hx, hy);
            NpcWorld.RecordHouses(p.room);
            TerraSound.PlayUi(TerraSoundID.MenuTick);
            Log.Info($"npc {id} assigned to {room} home ({hx},{hy})");
            return true;
        }

        internal static void KickOut(NpcWorld w, Resident r)
        {
            r.HomeX = r.HomeY = -1;
            if (w.Live.TryGetValue(r, out TownNpc n)) n.Rebound();
            Log.Info($"npc {r.Id} kicked out");
        }


        internal static int ReforgeCost(Player p) => ReforgeItem == null ? 0 : Mathf.Max(1, Prefixes.ReforgeCost(ReforgeItem));

        internal static bool DoReforge(Player p)
        {
            if (ReforgeItem == null || !Prefixes.CanHave(ReforgeItem.Base)) return false;
            if (!Coins.Spend(PlayerInventory.For(p), ReforgeCost(p))) return false;
            Prefixes.Reforge(ReforgeItem, out bool best);
            TerraSound.PlayUi(best ? TerraSoundID.BestReforge : TerraSoundID.ItemN(37));
            return true;
        }

        internal static void Reset()
        {
            Talk = null;
            Host = null;
            Mode = TalkMode.None;
            Shop = null;
            StandaloneShop = null;
            StandaloneRoom = null;
            GuideItem = ReforgeItem = null;
            MouseNpc = null;
            Query = null;
            HousingPage = false;
        }
    }
}
