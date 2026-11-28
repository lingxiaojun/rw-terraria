using System.Collections.Generic;

namespace RwTerraria.Items
{
    // 近战武器的专属发射：光剑投掷。
    internal sealed partial class ItemUser
    {
        private static void AddMeleeShots(Dictionary<int, ShotHandler> d)
        {
            OneAtATime.UnionWith(new[] { 1059, 1060, 1061, 1062, 1063, 1064 });
            foreach (int item in new[] { 198, 199, 200, 201, 202, 203 })
                d[item] = (u, h, s) =>
                {
                    s.KnockBack *= 1.25f;
                    s.Damage = (int)(s.Damage * 1.25);
                    u.Fire(h, s);
                };
        }
    }
}
