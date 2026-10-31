using RwTerraria.Creatures;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>生物发射的敌对弹幕：借目标玩家的弹幕宿主运行，只伤玩家。</summary>
    internal static class HostileShots
    {
        internal static Proj Fire(Player target, Creature from, string key, int type, Vector2 center, Vector2 velocity, int damage, float ai0 = 0f, float ai1 = 0f)
        {
            if (target?.room == null) return null;
            if (!PlayerSys.TerraPlayers.IsLocal(target)) target = PlayerSys.TerraPlayers.Local(target.room);
            if (target == null) return null;
            int dmg = from != null ? Mathf.RoundToInt(damage * Combat.MonsterDefs.DamageGrowth(from)) : damage;
            Proj p = ProjectileHost.For(target).Spawn(type, center, velocity, dmg * WorldOptions.HostileDamageScale, 0f, 0, null, ai0, ai1);
            if (p == null) return null;
            p.Friendly = false;
            p.Hostile = true;
            p.HostileSource = key + " " + Monsters.Of(from);
            p.HostileOwner = from?.abstractCreature;
            return p;
        }
    }

    /// <summary>毒刺（蜂王）：1/3 中毒 10 秒，否则专家以上中毒 1~5 秒。</summary>
    [ProjTypes(719)]
    internal sealed class Stinger : ProjType
    {
        private const int Poisoned = 20;

        internal override void OnHitPlayer(Proj p, Player pl)
        {
            PlayerSys.PlayerBuffs b = PlayerSys.PlayerBuffs.For(pl);
            if (Random.Range(0, 3) == 0) b.Add(Poisoned, 600);
            else if (WorldOptions.Difficulty != Difficulty.Classic) b.Add(Poisoned, Random.Range(60, 300));
        }
    }
}
