using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Combat;
using RwTerraria.Creatures;
using RwTerraria.PlayerSys;
using RWCustom;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 致死雨的测试步骤：强制下雨，观察生物与玩家在雨中每秒掉的血。
    internal static class RainSteps
    {
        private static Creature Target(StepArgs a)
        {
            if (a.Has("boss")) return BossDirector.Get(a.Str("boss", ""))?.Body;
            string name = a.Str("creature", "");
            foreach (AbstractCreature ac in Runner.Room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && !(c is Player) && !c.dead && Monsters.Is(ac, name)) return c;
            return null;
        }

        private static void Move(Creature c, Vector2 to)
        {
            Vector2 d = to - c.mainBodyChunk.pos;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                ch.HardSetPosition(ch.pos + d);
                ch.vel = Vector2.zero;
            }
        }

        internal static void Register()
        {
            // rain [intensity]：雨周期推到结束后并保持全局雨强（缺省 1，满额致死雨）
            Steps.Register("rain", a =>
            {
                RainCycle rc = Runner.Room.world.rainCycle;
                GlobalRain g = Runner.Game.globalRain;
                rc.timer = Mathf.Max(rc.timer, rc.cycleLength + 10);
                rc.deathRainHasHit = true;
                if (g.deathRain == null) g.InitDeathRain();
                g.deathRain.deathRainMode = GlobalRain.DeathRain.DeathRainMode.Mayhem;
                g.Intensity = a.Float("intensity", 1f);
                Runner.Write($"rain: intensity {g.Intensity:0.##}, outside push {g.OutsidePushAround:0.##}, room {Runner.Room.abstractRoom.name} danger {Runner.Room.roomSettings.DangerType}, roomRain {Runner.Room.roomRain != null}");
                return () => true;
            });

        }
    }
}
