using System;
using System.Collections.Generic;
using System.Linq;
using MoreSlugcats;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Tribes
{
    // 跨周期的变化：冬眠时结算长大、补员、除名，灭族后分出新族。
    internal static class ClanCycle
    {
        internal static void Settle(Clan clan, int cycles, int now)
        {
            var random = new Random(clan.Id * Clans.SeedSalt + now);
            float[] size = ContentDb.Floats(Roster.Cfg, "size");
            float[] pups = ContentDb.Floats(Roster.Cfg, "pups");
            int minAdults = ContentDb.Int(Roster.Cfg, "minAdults", 2);
            clan.Cats.RemoveAll(c => !c.Alive);
            for (int i = 0; i < cycles; i++)
            {
                int lacking = minAdults - clan.Cats.Count(c => c.Adult);
                foreach (Cat cat in clan.Cats.Where(c => !c.Adult).OrderByDescending(c => c.Dominance).Take(lacking).ToList()) cat.GrowUp();
                int count = clan.Cats.Count;
                int pupCount = clan.Cats.Count(c => !c.Adult);
                float chance = (count < size[0] ? ContentDb.Float(Roster.Cfg, "refillChance", 0.5f) : ((count < size[1] && pupCount < pups[1] && count - pupCount >= minAdults) ? ContentDb.Float(Roster.Cfg, "birthChance", 0.25f) : 0f));
                if (random.NextDouble() >= chance) continue;
                var pup = new Cat { Clan = clan, Seed = random.Next(100000000, int.MaxValue), Class = MoreSlugcatsEnums.SlugcatStatsName.Slugpup.value };
                clan.Cats.Add(pup);
            }
        }

        internal static void Split(Roster roster, int now)
        {
            if (roster.ExtinctAt < 0) return;
            int target = ContentDb.Int(Roster.Cfg, "count", 3);
            if (roster.Clans.Count >= target)
            {
                roster.ExtinctAt = -1;
                return;
            }
            if (now - roster.ExtinctAt < ContentDb.Int(Roster.Cfg, "splitCycles", 10)) return;
            Clan donor = roster.Clans.Where(c => c.Cats.Count(m => m.Adult && m.Alive) >= 2).OrderByDescending(c => c.Cats.Count(m => m.Adult && m.Alive)).FirstOrDefault();
            if (donor == null) return;
            Cat founder = donor.Cats.Where(c => c.Adult && c.Alive).OrderByDescending(c => c.Dominance).First();
            Clan clan = roster.AddClan(new Random(donor.Id * Clans.SeedSalt + now), donor.Region);
            donor.Cats.Remove(founder);
            founder.Clan = clan;
            founder.Body = null;
            clan.Cats[0] = founder;
            roster.ExtinctAt = roster.Clans.Count >= target ? -1 : now;
        }

        private static void Starve(Cat cat, RainWorldGame game)
        {
            if (!cat.Alive) return;
            RWCustom.IntVector2 meter = SlugcatStats.SlugcatFoodMeter(new SlugcatStats.Name(cat.Class));
            ProcessManager.MenuSetup.StoryGameInitCondition start = game.manager.menuSetup.startGameCondition;
            if (start == ProcessManager.MenuSetup.StoryGameInitCondition.FastTravel || start == ProcessManager.MenuSetup.StoryGameInitCondition.StartWithFastTravel || game.GetStorySession.saveState.skipNextCycleFoodDrain)
            {
                cat.Food = meter.y;
                cat.Malnourished = false;
                return;
            }
            cat.Food -= cat.Malnourished ? meter.x : meter.y;
            if (cat.Food >= 0) { cat.Malnourished = false; return; }
            if (cat.Malnourished) { cat.Alive = false; Log.Info($"clan {cat.Clan.Id}: cat {cat.Seed} died, 饿死"); }
            cat.Food = 0;
            cat.Malnourished = true;
        }

        internal static void Hibernate(RainWorldGame game)
        {
            Roster roster = Roster.Of(game);
            int now = Stages.Cycle(game);
            AbstractCreature sleeper = game.Players[0];
            foreach (Clan clan in Clans.Present(game))
            {
                AbstractRoom camp = clan.Life.Camp;
                foreach (Cat pup in clan.Cats.Where(c => !c.Adult && c.Living && c.Body?.Room.shelter == true && c.Body.Room != camp).ToList())
                    Clans.Kidnap(pup, sleeper.realizedCreature as Player);
                foreach (Cat cat in clan.Cats.Where(c => c.Body != null))
                {
                    Clans.Keep(cat);
                    if (cat.Alive && cat.Body.Room?.shelter != true)
                    {
                        if (cat.Body.realizedCreature == null && camp?.shelter == true) cat.Room = camp.name;
                        else { cat.Alive = false; Log.Info($"clan {cat.Clan.Id}: cat {cat.Seed} died, 雨里没进避难所"); }
                    }
                    Starve(cat, game);
                }
                Clans.Report(roster, clan, camp?.name);
                if (!roster.Clans.Contains(clan)) continue;
                Settle(clan, 1, now);
                if (clan.Extinct) { roster.Remove(clan, now); continue; }
                clan.LastSeen = now + 1;
            }
            foreach (Clan clan in roster.Clans.FindAll(c => !c.Present(game.world))) Clans.Report(roster, clan, null);
            Split(roster, now);
            roster.Save(game);
        }
    }
}
