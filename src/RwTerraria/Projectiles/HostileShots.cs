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
            Proj p = ProjectileHost.For(target).Spawn(type, center, velocity, damage * WorldOptions.HostileDamageScale, 0f, null, ai0, ai1);
            if (p == null) return null;
            p.Friendly = false;
            p.Hostile = true;
            p.HostileSource = key + " " + Monsters.Of(from);
            p.HostileOwner = from?.abstractCreature;
            return p;
        }
    }
}
