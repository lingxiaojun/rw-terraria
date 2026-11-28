using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using RwTerraria.Items;
using Terraria;
using Terraria.IO;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 游戏启动时把 Players/RwImport 下雨世界模组导出的角色 JSON 建成角色存档。
    public class RwImport : ModSystem
    {
        public override void PostSetupContent()
        {
            if (Main.dedServ) return;
            string dir = Path.Combine(Main.PlayerPath, "RwImport");
            if (!Directory.Exists(dir)) return;
            Directory.CreateDirectory(Path.Combine(dir, "done"));
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                    // 存档名按雨世界角色 Id 定：导入到一半中断，下次看到已有就不再建第二份
                    string id = doc.RootElement.TryGetProperty("rwChar", out JsonElement rw) ? rw.GetString() : Path.GetFileNameWithoutExtension(file);
                    string plr = Path.Combine(Main.PlayerPath, "rw_" + id + ".plr");
                    if (!File.Exists(plr))
                    {
                        Player p = Build(doc.RootElement);
                        Player.SavePlayer(new PlayerFileData(plr, false) { Metadata = FileMetadata.FromCurrentSettings(FileType.Player), Player = p }, skipMapSave: true);
                        Mod.Logger.Info($"imported character '{p.name}' from {file}");
                    }
                    File.Move(file, Path.Combine(dir, "done", Path.GetFileName(file)), true);
                }
                catch (System.Exception e)
                {
                    Mod.Logger.Error($"import {file} failed", e);
                }
            }
        }

        private Player Build(JsonElement d)
        {
            var p = new Player { name = d.GetProperty("name").GetString() };
            // 1.4.4 的上限由吃过的生命水晶、生命果、魔力水晶算出
            int life = Int(d, "maxLife", 100), mana = Int(d, "maxMana", 20);
            p.ConsumedLifeCrystals = System.Math.Clamp((life - 100) / 20, 0, Player.LifeCrystalMax);
            p.ConsumedLifeFruit = System.Math.Clamp((life - 400) / 5, 0, Player.LifeFruitMax);
            p.ConsumedManaCrystals = System.Math.Clamp((mana - 20) / 20, 0, Player.ManaCrystalMax);
            if (d.TryGetProperty("look", out JsonElement look))
            {
                p.hair = Int(look, "hairStyle", 0);
                p.skinVariant = Int(look, "clothingStyle", 0);
                p.hairColor = Col(look, "hairColor", p.hairColor);
                p.eyeColor = Col(look, "eyeColor", p.eyeColor);
                p.skinColor = Col(look, "skinColor", p.skinColor);
                p.shirtColor = Col(look, "shirtColor", p.shirtColor);
                p.underShirtColor = Col(look, "underShirtColor", p.underShirtColor);
                p.pantsColor = Col(look, "pantsColor", p.pantsColor);
                p.shoeColor = Col(look, "shoeColor", p.shoeColor);
            }
            Fill(d, "inventory", p.inventory);
            Fill(d, "armor", p.armor);
            // 当前配装在 armor 里，Loadouts 里对应那套留空，与原版切换时的交换一致
            if (d.TryGetProperty("loadouts", out JsonElement loadouts))
            {
                int i = 0;
                foreach (JsonElement l in loadouts.EnumerateArray())
                {
                    if (i < p.Loadouts.Length)
                    {
                        Fill(l, "armor", p.Loadouts[i].Armor);
                        int h = Int(l, "hideAccessory", 0);
                        for (int k = 0; k < p.Loadouts[i].Hide.Length; k++) p.Loadouts[i].Hide[k] = (h & 1 << k) != 0;
                    }
                    i++;
                }
                p.CurrentLoadoutIndex = System.Math.Clamp(Int(d, "loadout", 0), 0, p.Loadouts.Length - 1);
            }
            Fill(d, "misc", p.miscEquips);
            if (d.TryGetProperty("bank", out JsonElement bank))
                foreach (JsonElement e in bank.EnumerateArray())
                    if (Make(e) is Item it) Stash(p, it, p.bank.item, p.bank2.item, p.bank3.item, p.bank4.item);
            if (d.TryGetProperty("trash", out JsonElement trash) && Make(trash) is Item t) p.trashItem = t;
            int hide = Int(d, "hideMisc", 0);
            p.hideMisc[0] = (hide & 1) != 0;
            p.hideMisc[1] = (hide & 2) != 0;
            int hideAcc = Int(d, "hideAccessory", 0);
            for (int k = 0; k < p.hideVisibleAccessory.Length; k++) p.hideVisibleAccessory[k] = (hideAcc & 1 << k) != 0;
            p.hbLocked = d.TryGetProperty("hotbarLocked", out JsonElement hb) && hb.GetBoolean();
            if (d.TryGetProperty("blockReplaceOff", out JsonElement br) && br.GetBoolean()) p.builderAccStatus[10] = 1;
            p.builderAccStatus[0] = d.TryGetProperty("rulerOn", out JsonElement ru) && ru.GetBoolean() ? 0 : 1;
            Players.EchoPlayer echo = p.GetModPlayer<Players.EchoPlayer>();
            echo.Karma = Int(d, "karma", 0);
            echo.KarmaCap = Int(d, "karmaCap", 0);
            echo.Flower = d.TryGetProperty("karmaFlower", out JsonElement kf) && kf.GetBoolean();
            echo.Echoes = Int(d, "echoes", 0);
            long coins = d.TryGetProperty("coins", out JsonElement c) ? c.GetInt64() : 0;
            foreach (int coin in new[] { 74, 73, 72, 71 })
            {
                int value = coin == 74 ? 1000000 : coin == 73 ? 10000 : coin == 72 ? 100 : 1;
                for (long n = coins / value; n > 0; n -= 999)
                {
                    Stash(p, new Item(coin, (int)System.Math.Min(n, 999)), p.inventory, p.bank.item, p.bank2.item, p.bank3.item, p.bank4.item);
                }
                coins %= value;
            }
            return p;
        }

        private void Stash(Player p, Item it, params Item[][] into)
        {
            foreach (Item[] a in into)
            {
                // 背包只放物品格和钱币格，末格是鼠标上拿着的
                int slot = System.Array.FindIndex(a, 0, a == p.inventory ? Main.InventoryItemSlotsCount + Main.InventoryCoinSlotsCount : a.Length, x => x.IsAir);
                if (slot >= 0) { a[slot] = it; return; }
            }
            Mod.Logger.Warn($"import '{p.name}': no room for {it.Name} x{it.stack}");
        }

        private void Fill(JsonElement d, string key, Item[] into)
        {
            if (!d.TryGetProperty(key, out JsonElement a)) return;
            int i = 0;
            foreach (JsonElement e in a.EnumerateArray())
            {
                if (i < into.Length && Make(e) is Item it) into[i] = it;
                i++;
            }
        }

        private Item Make(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Object) return null;
            int type = 0;
            if (e.TryGetProperty("id", out JsonElement id)) type = id.GetInt32();
            else if (e.TryGetProperty("rw", out JsonElement rw) && !RwRecipes.Find("rw:" + rw.GetString(), out type))
            {
                Mod.Logger.Warn($"import: no item {rw.GetString()} yet, skipped");
                return null;
            }
            var it = new Item(type, Int(e, "stack", 1), Int(e, "prefix", 0)) { favorited = e.TryGetProperty("fav", out JsonElement f) && f.GetBoolean() };
            switch (it.ModItem)
            {
                case DataPearl pearl:
                    pearl.Color = Col(e, "color", Color.White);
                    pearl.Variant = e.TryGetProperty("pearl", out JsonElement v) ? v.GetString() : "";
                    pearl.ApplyName();
                    break;
                case VultureMask mask:
                    mask.Variant = Int(e, "variant", 0);
                    mask.Shell = Col(e, "shell", Color.White);
                    mask.Mark = Col(e, "mark", Color.White);
                    mask.ApplyName();
                    break;
                case OverseerCarcass eye: eye.Color = Col(e, "color", eye.Color); break;
                case CentiCord cord: cord.Segments = Int(e, "segments", 0); break;
                case CentiMailBase mail: mail.Segments = Int(e, "segments", 0); break;
            }
            return it;
        }

        private static int Int(JsonElement e, string key, int fallback) => e.TryGetProperty(key, out JsonElement v) && v.TryGetInt32(out int n) ? n : fallback;

        private static Color Col(JsonElement e, string key, Color fallback)
        {
            if (!e.TryGetProperty(key, out JsonElement v) || v.GetString() is not string s || s.Length != 7 || s[0] != '#') return fallback;
            uint rgb = System.Convert.ToUInt32(s[1..], 16);
            return new Color((int)(rgb >> 16) & 255, (int)(rgb >> 8) & 255, (int)rgb & 255);
        }
    }
}
