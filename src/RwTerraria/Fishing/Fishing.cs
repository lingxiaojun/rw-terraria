using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;
using Random = System.Random;

namespace RwTerraria.Fishing
{
    internal struct FishingConditions
    {
        internal int PolePower, BaitPower, BaitType, BaitSlot, Final;
    }

    /// <summary>钓鱼：水池检测与掷鱼。</summary>
    internal static class Fishing
    {
        private const int MinWater = 75, WaterNeeded = 300;
        internal const int BigWater = 1000;
        private const float SkyAtmo = 0.5f;

        internal static Random Rng = new Random();

        internal static FishingConditions Conditions(Player p)
        {
            var c = new FishingConditions { BaitSlot = -1 };
            PlayerInventory inv = PlayerInventory.For(p);
            ItemDef held = inv.Held?.Def;
            if (held != null && held.FishingPole > 0) c.PolePower = held.FishingPole;
            else
                for (int i = 0; i < PlayerInventory.TotalSlots; i++)
                {
                    ItemDef d = inv.Slots[i]?.Def;
                    if (d != null && d.FishingPole > c.PolePower) c.PolePower = d.FishingPole;
                }
            c.BaitSlot = FindBait(inv);
            if (c.BaitSlot >= 0) { c.BaitPower = inv.Slots[c.BaitSlot].Def.Bait; c.BaitType = inv.Slots[c.BaitSlot].Type; }
            if (c.BaitPower == 0 || c.PolePower == 0) return c;
            c.Final = (int)((c.BaitPower + c.PolePower + PlayerStats.Of(p).FishingSkill) * PowerMultiplier(p.room?.game));
            return c;
        }

        internal static int FindBait(PlayerInventory inv)
        {
            for (int i = 54; i < 58; i++) if (inv.Slots[i]?.Def?.Bait > 0) return i;
            for (int i = 0; i < PlayerInventory.MainSlots; i++) if (inv.Slots[i]?.Def?.Bait > 0) return i;
            return -1;
        }

        internal static float PowerMultiplier(RainWorldGame game)
        {
            float m = 1f;
            RainCycle rc = game?.world?.rainCycle;
            if (rc == null) return m;
            if (rc.TimeUntilRain <= 0) m *= 1.2f;
            float t = Mathf.Clamp01(rc.CycleProgression);
            if (t < 0.1f || t > 0.9f) m *= 1.3f;
            if (t > 0.3f && t < 0.7f) m *= 0.8f;
            switch (Stages.Cycle(game) % 8)
            {
                case 0: m *= 1.1f; break;
                case 1: case 7: m *= 1.05f; break;
                case 3: case 5: m *= 0.95f; break;
                case 4: m *= 0.9f; break;
            }
            return m;
        }

        private static readonly ConditionalWeakTable<Room, int[]> WaterCache = new ConditionalWeakTable<Room, int[]>();

        internal static int WaterTiles(Room room)
        {
            if (room == null || !room.water) return 0;
            int level = (int)room.floatWaterLevel;
            int[] c = WaterCache.GetValue(room, r => new[] { int.MinValue, 0 });
            if (c[0] == level) return c[1];
            FineGrid g = FineGrid.For(room);
            int n = 0;
            for (int sy = 0; sy < g.Height && sy * 10f + 5f < room.floatWaterLevel; sy++)
                for (int sx = 0; sx < g.Width; sx++)
                    if (!g.Solid(sx, sy)) n++;
            c[0] = level;
            c[1] = n;
            return n;
        }

        internal static void Check(Proj b)
        {
            Player p = b.Host.Player;
            Room room = b.Room;
            ItemUser u = b.Owner;
            if (room.PointSubmerged(p.mainBodyChunk.pos) && b.Center.y < u.Center.y) return;
            int tiles = WaterTiles(room);
            if (tiles < MinWater) return;
            FishingConditions fc = Conditions(p);
            if (fc.Final == 0) return;
            int fl = fc.Final;
            FishArea area = FishingData.AreaOf(room);
            if (area.NoFishing || Progression.Aftermath.Closed(room.game)) return;
            int needed = (int)(WaterNeeded * (area.Height == 0 ? SkyAtmo : 1f));
            if (tiles < needed) fl = (int)(fl * (float)tiles / needed);
            fl = Math.Max(1, fl);
            bool junk = area.JunkOnly || (Rng.Next(50) > fl && Rng.Next(50) > fl && tiles < needed);
            var roll = Roll(fl);
            HashSet<string> flags = Flags(p, area, tiles, junk, roll.crate);
            if (Rng.Next(100) > (fl + 75) / 2) return;
            int item = Pick(flags, roll);
            Log.Info($"fishing: power {fl}, water {tiles}, height {area.Height}, zones [{string.Join(",", new List<string>(area.Zones).ToArray())}] -> {item}");
            if (item <= 0) return;
            b.Ai[1] = Rng.Next(-240, -90) - fl;
            b.LocalAi[1] = item;
            b.LocalAi[2] = fc.BaitType;
        }

        internal struct Rolls { internal bool common, uncommon, rare, veryRare, legendary, crate; }

        internal static Rolls Roll(int fl)
        {
            return new Rolls
            {
                common = Rng.Next(Math.Max(2, 150 / fl)) == 0,
                uncommon = Rng.Next(Math.Max(3, 300 / fl)) == 0,
                rare = Rng.Next(Math.Max(4, 1050 / fl)) == 0,
                veryRare = Rng.Next(Math.Max(5, 2250 / fl)) == 0,
                legendary = Rng.Next(Math.Max(6, 4500 / fl)) == 0,
                crate = Rng.Next(100) < 10,
            };
        }

        internal static HashSet<string> Flags(Player p, FishArea area, int tiles, bool junk, bool crate)
        {
            HashSet<string> z = area.Zones;
            bool snowOverJungle = !(z.Contains("snow") && z.Contains("jungle")) || Rng.Next(2) != 0;
            return AreaFlags(area, FishingData.Modes(Stages.Tier(p.room?.game)), junk, crate, tiles, snowOverJungle);
        }

        internal static HashSet<string> AreaFlags(FishArea area, string[] modes, bool junk, bool crate, int tiles, bool snowOverJungle)
        {
            var f = new HashSet<string> { "didNotUseCombatBook" };
            HashSet<string> z = area.Zones;
            foreach (string m in modes) f.Add(m);
            if (junk) f.Add("junk");
            if (crate) f.Add("crate");
            bool corrupt = z.Contains("corruption");
            bool jungle = z.Contains("jungle"), snow = z.Contains("snow"), dungeon = z.Contains("dungeon");
            if (snow && jungle && !snowOverJungle) snow = false;
            bool desert = z.Contains("desert") && !dungeon;
            if (corrupt) f.Add("corruption");
            if (jungle) f.Add("jungle");
            if (snow) f.Add("snow");
            if (desert) f.Add("desert");
            if (dungeon) f.Add("dungeon");
            if (z.Contains("beach") || z.Contains("ocean")) f.Add("beach");
            if (z.Contains("glowshroom")) f.Add("glowingMushrooms");
            if (z.Contains("desert")) f.Add("trueDesert");
            if (z.Contains("snow")) f.Add("trueSnow");
            int h = area.Height;
            f.Add("height" + h);
            if (h == 1 || h == 2) f.Add("height1And2");
            if (h > 1) f.Add("heightAbove1");
            if (h >= 1) f.Add("heightAboveAnd1");
            if (h < 2) f.Add("heightUnder2");
            if (h > 2) f.Add("heightAbove2");
            if (z.Contains("ocean") && h <= 1 && tiles > BigWater) f.Add("ocean");
            if (tiles > BigWater) f.Add("water1000");
            return f;
        }

        internal static int Pick(HashSet<string> flags, Rolls r)
        {
            foreach (FishRule rule in FishingData.Rules)
            {
                bool ok = true;
                foreach (string w in rule.When) if (!flags.Contains(w)) { ok = false; break; }
                if (!ok) continue;
                if (Rng.Next(rule.Den) >= rule.Num) continue;
                if (!Matches(rule.Rarity, r)) continue;
                return rule.Stop || rule.Items.Length == 0 ? 0 : rule.Items[Rng.Next(rule.Items.Length)];
            }
            return 0;
        }

        private static bool Matches(FishRarity k, Rolls r)
        {
            switch (k)
            {
                case FishRarity.Common: return r.common;
                case FishRarity.Uncommon: return r.uncommon;
                case FishRarity.Rare: return r.rare;
                case FishRarity.VeryRare: return r.veryRare;
                case FishRarity.Legendary: return r.legendary;
                case FishRarity.Bomb: return !r.legendary && !r.veryRare && r.uncommon;
                case FishRarity.UncommonOrCommon: return r.uncommon || r.common;
                default: return true;
            }
        }

        internal static bool Refused(Player p)
        {
            if (p.room == null || !FishingData.AreaOf(p.room).NoFishing) return false;
            if (_refuseTick != Core.TerraInput.Ticks - 1)
                PopupText.Message(p.room, ProjectileHost.For(p).ToRoom(PlayerSys.PlayerBody.For(p).Center) + new Vector2(0f, 20f), Lang.Get("msg.fishing.refused"), Color.white);
            _refuseTick = Core.TerraInput.Ticks;
            return true;
        }

        private static int _refuseTick = -10;

        internal static bool PullBobbers(Player p)
        {
            bool none = true;
            foreach (Proj b in ProjectileHost.For(p).All)
            {
                if (!b.Active || b.Def.AiStyle != 61) continue;
                none = false;
                if (b.Ai[0] != 0f) continue;
                b.Ai[0] = 1f;
                if (Ai061Bobber.IsWet(b) && b.Velocity.y > -10f) b.Velocity.y = -10f;
                if (b.Ai[1] < 0f && b.LocalAi[1] != 0f && ConsumeBait(p, b)) Pull(p, b);
            }
            return none;
        }

        private static bool ConsumeBait(Player p, Proj b)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            int type = (int)b.LocalAi[2], slot = -1;
            for (int i = 54; i < 58 && slot < 0; i++) if (inv.Slots[i] != null && inv.Slots[i].Type == type) slot = i;
            for (int i = 0; i < PlayerInventory.MainSlots && slot < 0; i++) if (inv.Slots[i] != null && inv.Slots[i].Type == type) slot = i;
            if (slot < 0) return false;
            ItemStack bait = inv.Slots[slot];
            float d = Mathf.Max(1f, 1f + bait.Def.Bait / 6f) + (PlayerStats.Of(p).AccTackleBox ? 1f : 0f);
            bool use = (float)Rng.NextDouble() * d < 1f;
            if (b.LocalAi[1] > 0f && (ItemDef.Get((int)b.LocalAi[1])?.Rare ?? 0) < 0) use = false;
            if (use && --bait.Stack <= 0) inv.Slots[slot] = null;
            Log.Info($"fishing: bait {type} {(use ? "used" : "kept")}");
            return true;
        }

        private static void Pull(Player p, Proj b)
        {
            if (Rng.Next(7) == 0 && !PlayerStats.Of(p).AccFishingLine)
            {
                b.Ai[0] = 2f;
                Log.Info("fishing: line broke");
            }
            else b.Ai[1] = b.LocalAi[1];
        }

        internal static void Give(Player p, int item)
        {
            int fl = Conditions(p).Final, stack = 1;
            if (item == 3196)
            {
                int min = (fl / 20 + 3) / 2, max = (fl / 10 + 6) / 2;
                foreach (int n in new[] { 50, 100, 150, 200 }) if (Rng.Next(n) < fl) max++;
                stack = Rng.Next(min, max + 1);
            }
            ItemStack s = ItemStack.Rolled(item, Math.Max(1, stack));
            GiveStack(p, s);
            Log.Info($"fishing: caught {item} ({ItemDef.Get(item)?.NameKey}) x{s.Stack}");
        }

        internal static void GiveStack(Player p, ItemStack s)
        {
            int left = PlayerInventory.For(p).Add(s);
            if (left < s.Stack) Audio.TerraSound.PlayUi(UI.InventorySlots.GetItemSound(s));
            ItemUser u = ItemUser.For(p);
            if (left < s.Stack) PopupText.Item(p.room, ProjectileHost.For(p).ToRoom(u.Center), s, s.Stack - left);
            if (left > 0) WorldItem.Spawn(p.room, u.Center, s.Copy(left));
        }
    }
}
