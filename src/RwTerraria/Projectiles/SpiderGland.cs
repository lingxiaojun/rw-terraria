using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiType(RwItems.SpiderGland)]
    internal sealed class SpiderGland : ProjAi
    {
        private const int WebFrames = 60, BossSlowFrames = 120, ImmuneTicks = 160;

        private static readonly ConditionalWeakTable<Creature, StrongBox<int>> ImmuneUntil = new ConditionalWeakTable<Creature, StrongBox<int>>();

        internal override void AI(Proj p) => p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x);

        internal override void OnHit(Proj p, Creature c)
        {
            CreatureHealth h = CreatureHealth.For(c);
            Player by = p.Host.Player;
            if (h.IsBossPart) { h.AddBuff(CreatureBuffs.Slow, BossSlowFrames, by); return; }
            StrongBox<int> until = ImmuneUntil.GetValue(c, _ => new StrongBox<int>(int.MinValue));
            if (TerraInput.Ticks < until.Value) return;
            if (h.AddBuff(CreatureBuffs.Webbed, WebFrames, by)) until.Value = TerraInput.Ticks + ImmuneTicks;
        }
    }
}
