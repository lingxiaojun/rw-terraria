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

    internal static class NpcUi
    {
        internal static TownNpc Talk;
        internal static TownNpc Hovered;
        internal static TalkMode Mode;
        internal static string ChatText = "";
        internal static NpcShop Shop;
        internal static Happiness.Mood Mood = Happiness.Neutral;
        internal static ItemStack GuideItem, ReforgeItem;
        internal static bool HousingPage;
        internal static bool HousingShown => HousingPage && !TerraHud.CarryingEquip;
        /// <summary>"?" 为房屋查询，其余为住户 id；null 没拿。</summary>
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

        internal static bool ShopOpen => Talk != null && Mode == TalkMode.Shop;

        internal static void RefreshShop(RainWorldGame game)
        {
            if (ShopOpen && Shop != null) Shop.Refresh(Talk.Def.Shop, game);
        }

        /// <summary>不是城镇 NPC 的对话对象（如五块卵石）。</summary>
        internal sealed class ChatHost
        {
            internal string Id;
            internal List<string> Lines = new List<string>();
            internal System.Func<Player, bool> InReach;
            internal List<KeyValuePair<string, string>> Buttons;
            internal System.Action<string, Player> OnPress;
        }

        internal static ChatHost Host;

        internal static readonly List<System.Func<Player, Vector2, ChatHost>> HostAt = new List<System.Func<Player, Vector2, ChatHost>>();

        internal static bool Chatting => (Talk != null || Host != null) && Mode == TalkMode.Chat;

        internal static List<string> ChatButtons()
        {
            if (Talk != null) return Buttons(Talk);
            var ids = new List<string>();
            if (Host?.Buttons != null) foreach (KeyValuePair<string, string> b in Host.Buttons) ids.Add(b.Key);
            else ids.Add("close");
            return ids;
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
            var reach = new Rect(lx * TerraTiles.Tile, ly * TerraTiles.Tile, hx * TerraTiles.Tile + 15f - lx * TerraTiles.Tile, hy * TerraTiles.Tile + 15f - ly * TerraTiles.Tile);
            return reach.Overlaps(new Rect(n.Pos.x, n.Pos.y, TownNpc.W, TownNpc.H));
        }

        internal static List<string> Buttons(TownNpc n)
        {
            var b = new List<string>();
            foreach (string id in new[] { "shop", "close", "help", "craft", "reforge" })
                if (id == "close" || n.Def.Has(id)) b.Add(id);
            b.Add(n.R.Homeless ? "home" : "happiness");
            return b;
        }

        internal static string ButtonText(string id)
        {
            switch (id)
            {
                case "shop": return TerraLang.Interface(28);
                case "close": return TerraLang.Interface(52);
                case "help": return TerraLang.Interface(51);
                case "craft": return TerraLang.Interface(25);
                case "reforge": return TerraLang.Interface(19);
                case "happiness": return TerraLang.Get("UI.NPCCheckHappiness").Trim();
                case "home": return TerraLang.Get("UI.NPCHousing");
                default:
                    if (Host?.Buttons != null) foreach (KeyValuePair<string, string> b in Host.Buttons) if (b.Key == id) return b.Value;
                    return id;
            }
        }

        internal static void Open(TownNpc n, Player p)
        {
            ReturnSlots(p);
            if (Talk != null) Talk.Talking = false;
            Host = null;
            Talk = n;
            Mode = TalkMode.Chat;
            Mood = Happiness.Of(n);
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
            if (Talk == null) return;
            ReturnSlots(p);
            Talk.Talking = false;
            Talk = null;
            Mode = TalkMode.None;
            ChatText = "";
            Shop = null;
            if (sound) TerraSound.PlayUi(TerraSoundID.MenuClose);
        }

        internal static void ReturnSlots(Player p)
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
            if (Talk == null)
            {
                if (Host == null) return;
                if (id == "close" || Host.OnPress == null) Close(p, true);
                else Host.OnPress(id, p);
                return;
            }
            PlayerInventory inv = PlayerInventory.For(p);
            if (id != "close") TerraSound.PlayUi(TerraSoundID.MenuTick);
            switch (id)
            {
                case "close": Close(p, true); break;
                case "shop":
                    Mode = TalkMode.Shop;
                    Shop = new NpcShop(Talk.Def, p.room.game) { Adjust = Mood.Adjust };
                    ChatText = "";
                    inv.Open = true;
                    break;
                case "craft":
                    Mode = TalkMode.Craft;
                    ChatText = "";
                    inv.Open = true;
                    if (Core.TerraSettings.CraftingModern) CraftingWindow.Open(true);
                    break;
                case "reforge":
                    Mode = TalkMode.Reforge;
                    ChatText = "";
                    inv.Open = true;
                    break;
                case "help":
                    if (Talk.Def.Help.Count > 0) ChatText = NpcLines.Help(Talk.Def, p.room?.game, ref _helpIndex);
                    break;
                case "happiness":
                    ChatText = Mood.Report;
                    break;
                case "home":
                    ChatText = TerraLang.Get("TownNPCMood_" + Talk.Def.NameKey + ".NoHome") + "\n\n" + TerraLang.Get("HousingText.HousingRequirements");
                    break;
            }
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


        internal static int ReforgeCost(Player p) => ReforgeItem == null ? 0 : Prefixes.ReforgeCost(ReforgeItem, Mood.Adjust);

        private static float _reforgeReadyAt;

        internal static bool DoReforge(Player p)
        {
            if (ReforgeItem == null || !Prefixes.CanHave(ReforgeItem.Base) || Time.time < _reforgeReadyAt) return false;
            if (!Coins.Spend(PlayerInventory.For(p), ReforgeCost(p))) return false;
            Prefixes.Reforge(ReforgeItem, out bool best);
            TerraSound.PlayUi(best ? TerraSoundID.BestReforge : TerraSoundID.ItemN(37));
            if (best) _reforgeReadyAt = Time.time + 1f;
            PopupText.Message(p.room, p.mainBodyChunk.pos, UiStrings.Name(ReforgeItem), UiStrings.RareColor(ReforgeItem.Def?.ShownRare ?? 0));
            return true;
        }

        internal static void Reset(RainWorldGame game)
        {
            ReturnSlots(PlayerSys.TerraPlayers.Local(game));
            Talk = null;
            Host = null;
            Mode = TalkMode.None;
            Shop = null;
            Mood = Happiness.Neutral;
            GuideItem = ReforgeItem = null;
            MouseNpc = null;
            Query = null;
            HousingPage = false;
        }
    }
}
