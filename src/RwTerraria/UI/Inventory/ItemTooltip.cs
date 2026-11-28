using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal struct TipLine
    {
        internal string Text;
        internal Color? Color;

        internal TipLine(string text, Color? color = null)
        {
            Text = text;
            Color = color;
        }
    }

    internal static class ItemTooltip
    {
        private static readonly Color Bad = new Color32(190, 120, 120, 255), Good = new Color32(120, 190, 120, 255);
        private static readonly Color SetUnworn = new Color32(130, 130, 130, 190), SetIncomplete = new Color32(130, 130, 130, 255);
        private static readonly Color LimeGreen = new Color32(50, 205, 50, 255);

        private static readonly System.Text.RegularExpressions.Regex Trigger = new System.Text.RegularExpressions.Regex(@"\{InputTrigger_(\w+)\}");

        internal static string InputNames(string s) => Trigger.Replace(s, m =>
        {
            TerraAction a;
            switch (m.Groups[1].Value)
            {
                case "UseOrAttack": a = TerraAction.UseItem; break;
                case "Grapple": a = TerraAction.Grapple; break;
                case "SmartCursor": a = TerraAction.SmartCursor; break;
                case "SmartSelect": a = TerraAction.SmartSelect; break;
                case "InteractWithTile": case "InteractWithTileUI": case "ToggleOrOpen": a = TerraAction.Interact; break;
                default:
                    if (!Enum.TryParse(m.Groups[1].Value, out a)) return m.Groups[1].Value;
                    break;
            }
            KeyCode[] keys = TerraInput.Bindings[a];
            return keys.Length == 0 ? "" : PauseMenuView.KeyName(keys[0]);
        });

        private static string Tip(int i) => TerraLang.Get("LegacyTooltip." + i);

        private static string Format(string key, params object[] args)
        {
            string f = TerraLang.Get(key);
            for (int i = 0; i < args.Length; i++) f = f.Replace("{" + i + "}", Convert.ToString(args[i]));
            return f;
        }

        internal static List<TipLine> Lines(ItemStack s, string nameOverride, Player p, bool worn, bool shop = false, bool social = false)
        {
            var l = new List<TipLine> { new TipLine(nameOverride ?? (UiStrings.Name(s) + (s.Stack > 1 ? " (" + s.Stack + ")" : ""))) };
            ItemDef d = s.Def;
            if (d == null) return l;
            PlayerStats st = p != null ? PlayerStats.Of(p) : null;
            bool coin = s.Type >= 71 && s.Type <= 74;
            if (s.Favorited)
            {
                l.Add(new TipLine(Tip(56)));
                l.Add(new TipLine(Tip(57)));
            }
            if (social && !d.Vanity) l.Add(new TipLine(Tip(61)));
            if (d.Damage > 0 && (!d.NotAmmo || d.UseStyle != 0) && !coin)
            {
                int dmg = (int)((st?.DamageMultiplier(d) ?? 1f) * d.Damage + 5E-06f);
                l.Add(new TipLine(dmg + Tip(d.Melee ? 2 : d.Ranged ? 3 : d.Magic ? 4 : d.Summon ? 53 : 55)));
                if (d.Melee || d.Ranged || d.Magic)
                {
                    int heldCrit = p != null ? PlayerInventory.For(p).Held?.Def?.Crit ?? 0 : 0;
                    int crit = (st?.WeaponCrit(d) ?? 4) - heldCrit + d.Crit;
                    l.Add(new TipLine(crit + Tip(5)));
                }
                if (d.UseStyle != 0 && (!d.Summon || (d.Shoot > 0 && (VanillaDataSys.ProjDef.Get(d.Shoot)?.Whip ?? false))))
                {
                    int a = d.UseAnimation;
                    l.Add(new TipLine(Tip(a <= 8 ? 6 : a <= 20 ? 7 : a <= 25 ? 8 : a <= 30 ? 9 : a <= 35 ? 10 : a <= 45 ? 11 : a <= 55 ? 12 : 13)));
                }
                float kbMul = 1f + (d.Melee && st != null && st.KbGlove ? 1f : 0f) + (st != null && st.Flag("kbBuff") ? 0.5f : 0f);
                float kb = d.KnockBack * kbMul + (d.Summon ? st?.MinionKB ?? 0f : 0f);
                l.Add(new TipLine(Tip(kb == 0f ? 14 : kb <= 1.5f ? 15 : kb <= 3f ? 16 : kb <= 4f ? 17 : kb <= 6f ? 18 : kb <= 7f ? 19 : kb <= 9f ? 20 : kb <= 11f ? 21 : 22)));
            }
            if (d.FishingPole > 0)
            {
                l.Add(new TipLine(Format("GameUI.PrecentFishingPower", d.FishingPole)));
                l.Add(new TipLine(TerraLang.Get("GameUI.BaitRequired")));
            }
            if (d.Bait > 0) l.Add(new TipLine(Format("GameUI.BaitPower", d.Bait)));
            if (d.HeadSlot > 0 || d.BodySlot > 0 || d.LegSlot > 0 || d.Accessory || Projectiles.GrappleSpec.IsHook(d) || d.MountType != -1 || PlayerInventory.MiscSlotFor(d) >= 0) l.Add(new TipLine(Tip(23)));
            if (d.TileWand > 0) l.Add(new TipLine(Tip(52) + UiStrings.Name(new ItemStack(d.TileWand))));
            if (d.QuestItem) l.Add(new TipLine(TerraLang.Interface(65)));
            if (d.Vanity) l.Add(new TipLine(Tip(24)));
            if (d.Defense > 0) l.Add(new TipLine(d.Defense + Tip(25)));
            if (d.Pick > 0) l.Add(new TipLine(d.Pick + Tip(26)));
            if (d.Axe > 0) l.Add(new TipLine(d.Axe * 5 + Tip(27)));
            if (d.Hammer > 0) l.Add(new TipLine(d.Hammer + Tip(28)));
            if (d.TileBoost != 0) l.Add(new TipLine((d.TileBoost > 0 ? "+" : "") + d.TileBoost + Tip(54)));
            if (d.HealLife > 0) l.Add(new TipLine(Format("CommonItemTooltip.RestoresLife", d.HealLife)));
            if (d.HealMana > 0) l.Add(new TipLine(Format("CommonItemTooltip.RestoresMana", d.HealMana)));
            if (d.Mana > 0 && !(PlayerStats.IsSpaceGun(d.Type) && st != null && st.SpaceGun))
                l.Add(new TipLine(Format("CommonItemTooltip.UsesMana", (int)(d.Mana * (st?.ManaCost ?? 1f)))));
            if (d.CreateWall > 0 || d.CreateTile > -1) { if (d.Consumable) l.Add(new TipLine(Tip(33))); }
            else if (d.Ammo > 0 && !d.NotAmmo) l.Add(new TipLine(Tip(34)));
            else if (d.Consumable) l.Add(new TipLine(Tip(35)));
            if (d.Material) l.Add(new TipLine(Tip(36)));
            string variant = UiStrings.Variant(s);
            if (d.Rw != null)
                foreach (string tipKey in variant.Length > 0 ? new[] { d.Rw.NameKey + ".tip", d.Rw.NameKey + variant + ".tip" } : new[] { d.Rw.NameKey + ".tip" })
                    if (Core.Lang.Has(tipKey))
                        foreach (string line in Core.Lang.Get(tipKey).Split('\n'))
                            if (line.Length > 0) l.Add(new TipLine(InputNames(line)));
            string centi = Combat.CentiArmor.Describe(p, s);
            if (centi != null) foreach (string line in centi.Split('\n')) l.Add(new TipLine(line));
            if (CritterItems.Is(s.Type) && s.Type != CritterItems.Corpse && CritterItems.Kind(s.Data) == CritterItems.Dead) l.Add(new TipLine(Core.Lang.Get("item.critterDead")));
            if (CritterItems.Is(s.Type)) l.Add(new TipLine(Core.Lang.Get("item.spoils")));
            string vanillaName = d.Reskin > 0 ? ItemDef.Get(d.Reskin)?.NameKey : d.Rw == null ? d.NameKey : null;
            string key = "ItemTooltip." + vanillaName;
            if (vanillaName != null && TerraLang.Has(key))
                foreach (string line in TerraLang.Get(key).Split('\n'))
                    if (line.Length > 0) l.Add(new TipLine(InputNames(line)));
            if (d.BuffTime > 0)
                l.Add(new TipLine(d.BuffTime / 60 < 60
                    ? Format("CommonItemTooltip.SecondDuration", Math.Round(d.BuffTime / 60.0))
                    : Format("CommonItemTooltip.MinuteDuration", Math.Round(d.BuffTime / 60 / 60.0))));
            foreach (KeyValuePair<string, bool> pl in Prefixes.TooltipLines(d)) l.Add(new TipLine(pl.Key, pl.Value ? Good : Bad));
            AddSetLine(l, s.Type, p, worn);
            if (d.Expert) l.Add(new TipLine(TerraLang.Get("GameUI.Expert")));
            if (d.Rare == -13) l.Add(new TipLine(TerraLang.Get("GameUI.Master")));
            if (shop) AddPriceLine(l, s);
            return l;
        }

        private static void AddSetLine(List<TipLine> l, int type, Player p, bool worn)
        {
            List<ArmorSet> sets = ArmorSet.Containing(type);
            if (sets == null || sets.Count == 0) return;
            if (!worn || p == null)
            {
                l.Add(new TipLine(SetText("UI.ItemSetBonusGeneral", sets[0], 0, 0), SetUnworn));
                return;
            }
            PlayerInventory inv = PlayerInventory.For(p);
            int h = inv.Armor[0]?.Type ?? 0, b = inv.Armor[1]?.Type ?? 0, g = inv.Armor[2]?.Type ?? 0;
            ArmorSet best = null;
            int needed = 0, found = 0;
            foreach (ArmorSet set in sets)
            {
                int n = set.Needed, f = set.Found(h, b, g);
                if (best == null || needed < n || (needed == n && found < f)) { best = set; needed = n; found = f; }
            }
            l.Add(new TipLine(SetText("UI.ItemSetBonusEquipped", best, found, needed), found == needed ? LimeGreen : SetIncomplete));
        }

        // 套装说明里的 {0} 为方向键（下）
        private static string SetText(string key, ArmorSet set, int found, int needed) =>
            TerraLang.Get(key).Replace("{Description}", (set.TextKey.StartsWith("item.") ? Lang.Get(set.TextKey) : TerraLang.Get(set.TextKey)).Replace("{0}", TerraLang.Get("Key.DOWN"))).Replace("{Numerator}", found.ToString()).Replace("{Denominator}", needed.ToString());

        private static void AddPriceLine(List<TipLine> l, ItemStack s)
        {
            ItemDef d = s.Def;
            if (d.Value < 0 || (s.Type >= 71 && s.Type <= 74)) return;
            if (d.Value == 0) { l.Add(new TipLine(Tip(51), new Color32(120, 120, 120, 255))); return; }
            long v = UI.NpcUi.Shop?.SellValue(s) ?? Math.Max(1, d.Value / 5) * (long)s.Stack;
            long plat = v / 1000000, gold = v / 10000 % 100, silver = v / 100 % 100, copper = v % 100;
            string text = "";
            if (plat > 0) text += plat + " " + TerraLang.Interface(15) + " ";
            if (gold > 0) text += gold + " " + TerraLang.Interface(16) + " ";
            if (silver > 0) text += silver + " " + TerraLang.Interface(17) + " ";
            if (copper > 0) text += copper + " " + TerraLang.Interface(18) + " ";
            Color c = plat > 0 ? new Color32(220, 220, 198, 255) : gold > 0 ? new Color32(224, 201, 92, 255) : silver > 0 ? new Color32(181, 192, 193, 255) : new Color32(246, 138, 96, 255);
            l.Add(new TipLine(Tip(49) + " " + text, c));
        }
    }
}
