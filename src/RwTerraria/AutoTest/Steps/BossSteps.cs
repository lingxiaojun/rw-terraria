using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Combat;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    internal static class BossSteps
    {
        private static string DenInfo(Boss b)
        {
            if (b == null || b.Def.Den < 0 || Runner.Game?.world == null) return "";
            AbstractRoom ar = Runner.Game.world.GetAbstractRoom(b.Def.Room);
            if (ar == null) return "";
            var seen = new List<string>();
            foreach (AbstractWorldEntity e in ar.entitiesInDens)
                if (e is AbstractCreature c && c.pos.abstractNode == b.Def.Den) seen.Add(c.creatureTemplate.type.value);
            return $", den {b.Def.Den} [{string.Join(", ", seen.ToArray())}]";
        }

        internal static void Register()
        {
            // bossState：记录状态与血量；expect 断言状态
            Steps.Register("bossState", a =>
            {
                Boss b = BossDirector.Get(a.Str("boss", ""));
                string state = b?.State.ToString() ?? "missing";
                CreatureHealth h = b?.Health;
                bool defeated = BossDirector.Defeated(Runner.Game, a.Str("boss", ""));
                Runner.Write($"bossState {a.Str("boss", "")}: {state}, body {(b?.Body == null ? "none" : b.Body.Template.type.value)}{(b?.Body?.room != null ? " in " + b.Body.room.abstractRoom.name : "")}, life {h?.Life}/{h?.LifeMax}, phase {b?.Phase}, move {b?.Move}{(b?.Body?.room != null ? " at " + b.Body.room.GetTilePosition(b.Body.mainBodyChunk.pos) + " screen " + (b.Body.mainBodyChunk.pos - b.Body.room.game.cameras[0].pos) : "")}, bar {(BossDirector.Showing == b && b != null)}, arena locked {(b?.Room != null && WorldSys.FineGrid.For(b.Room).Locked)}, defeated {defeated}, minions {b?.Minions.Count}{DenInfo(b)}");
                if (a.Has("expect") && a.Str("expect", "") != state) Runner.Fail($"boss {a.Str("boss", "")} is {state}, expected {a.Str("expect", "")}");
                if (a.Has("defeated") && a.Bool("defeated") != defeated) Runner.Fail($"boss {a.Str("boss", "")} defeated {defeated}");
                if (a.Has("room") && b?.Body?.room?.abstractRoom.name != a.Str("room", "")) Runner.Fail($"boss {a.Str("boss", "")} body in {b?.Body?.room?.abstractRoom.name}, expected {a.Str("room", "")}");
                return () => true;
            });

            // bossWait：等到状态 expect，timeout tick 超时失败
            Steps.Register("bossWait", a =>
            {
                string id = a.Str("boss", ""), want = a.Str("expect", "");
                int t = 0, timeout = a.Int("timeout", 200);
                return () =>
                {
                    Boss b = BossDirector.Get(id);
                    if (b?.State.ToString() == want)
                    {
                        Runner.Write($"bossWait {id}: {want} after {t} ticks{(b.Body != null ? $", body at {b.Body.room?.GetTilePosition(b.Body.mainBodyChunk.pos)}" : "")}");
                        return true;
                    }
                    if (++t < timeout) return false;
                    Runner.Fail($"bossWait {id}: not {want} within {timeout} ticks (now {b?.State})");
                    return true;
                };
            });

            // bossMove move：让 Boss 直接出这一招（行为类支持时），记录当前状态
            Steps.Register("bossMove", a =>
            {
                Boss b = BossDirector.Get(a.Str("boss", ""));
                bool ok = b != null && b.ForceMove(a.Str("move", ""), Runner.Player);
                Runner.Write($"bossMove {a.Str("boss", "")} {a.Str("move", "")}: {(ok ? b.Move : "unsupported")}");
                if (!ok) Runner.Fail("bossMove: not supported");
                return () => true;
            });

            // bossMoveSeen move：等到当前招式状态以 move 开头，timeout tick 超时失败
            Steps.Register("bossMoveSeen", a =>
            {
                string id = a.Str("boss", ""), want = a.Str("move", "");
                int t = 0, timeout = a.Int("timeout", 400);
                return () =>
                {
                    string m = BossDirector.Get(id)?.Move ?? "";
                    if (m.StartsWith(want))
                    {
                        Runner.Write($"bossMoveSeen {id}: {m} after {t} ticks");
                        return true;
                    }
                    if (++t < timeout) return false;
                    Runner.Fail($"bossMoveSeen {id}: no {want} within {timeout} ticks (now {m})");
                    return true;
                };
            });

            // queenBrood [spiders big]：数蛛女王的活随从（小蜘蛛、狼蛛 + 吐刺蜘蛛），断言数量
            Steps.Register("queenBrood", a =>
            {
                Boss b = BossDirector.Get("spider_queen");
                int small = 0, wolf = 0, spitter = 0;
                if (b != null)
                    foreach (AbstractCreature ac in b.Minions)
                    {
                        if (ac.slatedForDeletion || (ac.state?.dead ?? false)) continue;
                        if (ac.creatureTemplate.type == CreatureTemplate.Type.Spider) small++;
                        else if (ac.creatureTemplate.type == CreatureTemplate.Type.SpitterSpider) spitter++;
                        else if (ac.creatureTemplate.type == CreatureTemplate.Type.BigSpider) wolf++;
                    }
                Runner.Write($"queenBrood: {small} Spider, {wolf} BigSpider, {spitter} SpitterSpider");
                if (a.Has("spiders") && small != a.Int("spiders", 0)) Runner.Fail($"queenBrood: {small} Spider, expected {a.Int("spiders", 0)}");
                if (a.Has("big") && wolf + spitter != a.Int("big", 0)) Runner.Fail($"queenBrood: {wolf + spitter} big spiders, expected {a.Int("big", 0)}");
                return () => true;
            });

            // queenFill toSpiders toBig [tile]：在 tile 补生成（或杀掉多出的）蛛女王小蜘蛛与大蜘蛛随从，使活着的分别为 toSpiders、toBig 只
            Steps.Register("queenFill", a =>
            {
                if (!(BossDirector.Get("spider_queen") is Bosses.SpiderQueen.SpiderQueenBoss q) || q.Body?.room == null) { Runner.Fail("queenFill: no queen"); return () => true; }
                Room room = q.Body.room;
                q.Count(false, out int small, out int big);
                RWCustom.IntVector2 t = a.Has("tile") ? a.Tile("tile") : room.GetTilePosition(q.Body.mainBodyChunk.pos);
                void Add(string id, int n)
                {
                    for (int i = 0; i < n; i++)
                    {
                        AbstractCreature ac = Creatures.Monsters.Create(id, room.world, room.GetWorldCoordinate(t), room.game.GetNewID());
                        if (ac == null) continue;
                        room.abstractRoom.AddEntity(ac);
                        ac.RealizeInRoom();
                        q.Minions.Add(ac);
                    }
                }
                Add("Spider", a.Int("toSpiders", 0) - small);
                Add("BigSpider", a.Int("toBig", 0) - big);
                int killSmall = small - a.Int("toSpiders", 0), killBig = big - a.Int("toBig", 0);
                foreach (AbstractCreature ac in q.Minions.ToArray())
                {
                    if (!(ac.realizedCreature is Creature c) || c.dead || Creatures.Monsters.Of(ac) == Bosses.SpiderQueen.SpiderEgg.Monster) continue;
                    bool isSmall = ac.creatureTemplate.type == CreatureTemplate.Type.Spider;
                    if (isSmall ? killSmall-- <= 0 : killBig-- <= 0) continue;
                    c.Destroy();
                    room.abstractRoom.RemoveEntity(ac);
                    ac.Destroy();
                    q.Minions.Remove(ac);
                }
                q.Count(false, out small, out big);
                Runner.Write($"queenFill: now {small} Spider, {big} big spiders");
                return () => true;
            });

            // bossDamage：对本体打一次泰拉伤害
            Steps.Register("bossDamage", a =>
            {
                Boss b = BossDirector.Get(a.Str("boss", ""));
                if (b?.Health == null) Runner.Fail("bossDamage: no boss body");
                else
                {
                    // uncapped：去掉每秒伤害上限，快速打完
                    if (a.Bool("uncapped")) b.Health.DpsCap = 0;
                    Runner.Write($"bossDamage: dealt {b.Health.Strike(a.Int("damage", 100), 0f, 1, false)}");
                }
                return () => true;
            });

            // karma：记录业力与上限（1 起算）；cap / karma 断言
            Steps.Register("karma", a =>
            {
                DeathPersistentSaveData d = Stages.Data(Runner.Game);
                int cap = (d?.karmaCap ?? -1) + 1, karma = (d?.karma ?? -1) + 1;
                Runner.Write($"karma {karma}/{cap}{(d?.reinforcedKarma ?? false ? " reinforced" : "")}, tier {Stages.Tier(Runner.Game)}");
                if (a.Has("cap") && a.Int("cap", 0) != cap) Runner.Fail($"karma cap {cap}, expected {a.Int("cap", 0)}");
                if (a.Has("karma") && a.Int("karma", 0) != karma) Runner.Fail($"karma {karma}, expected {a.Int("karma", 0)}");
                if (a.Has("reinforced") && a.Bool("reinforced") != (d?.reinforcedKarma ?? false)) Runner.Fail($"karma reinforced {d?.reinforcedKarma}, expected {a.Bool("reinforced")}");
                return () => true;
            });

            // advanceCycles：存档周期数加 n
            Steps.Register("advanceCycles", a =>
            {
                if (Runner.Game.session is StoryGameSession s) s.saveState.cycleNumber += a.Int("n", 1);
                Runner.Write($"advanceCycles: cycle now {Stages.Cycle(Runner.Game)}");
                return () => true;
            });

        }
    }
}
