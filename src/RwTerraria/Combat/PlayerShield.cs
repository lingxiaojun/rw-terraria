using System;
using System.Runtime.CompilerServices;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>举盾：按住右键举盾，防御加成、移速降低。</summary>
    internal sealed class PlayerShield
    {
        private static readonly ConditionalWeakTable<Player, PlayerShield> Table = new ConditionalWeakTable<Player, PlayerShield>();

        internal static PlayerShield For(Player p) => Table.GetValue(p, _ => new PlayerShield());

        internal const int ParryDuration = 20, LowerCooldown = 15, LowerAttackCooldown = 20, RaisedDefense = 20;
        internal const int StrikingMomentBuff = 198, StrikingMomentTime = 300, StrikingMomentMult = 5;
        private const int BouncingShield = 4760, BouncingShieldProj = 866;

        internal bool Raised;
        internal int ParryTimeLeft;
        internal int ParryCooldown;

        internal static bool IsShieldWeapon(int type) => type == BouncingShield;

        internal static bool HasRaisable(Player p) => PlayerStats.Of(p).Flag("hasRaisableShield") || BouncingShieldInHand(p);

        internal static bool BouncingShieldInHand(Player p) =>
            PlayerInventory.For(p).Held?.Type == BouncingShield && ProjectileHost.For(p).Count(BouncingShieldProj) < 1;

        internal void Frame(Player p)
        {
            if (ParryCooldown > 0 && --ParryCooldown == 0) ReadyEffect(p);
            if (ParryTimeLeft > 0 && ++ParryTimeLeft > ParryDuration) ParryTimeLeft = 0;
        }

        private static void ReadyEffect(Player p)
        {
            Room room = p.room;
            if (room == null) return;
            PlayerSound.AtCenter(p, Audio.TerraSoundID.MaxMana);
            ItemUser u = ItemUser.For(p);
            int dir = TerraPlayerState.For(p).Direction;
            TileFeedback fx = TileFeedback.For(room);
            for (int i = 0; i < 10; i++)
            {
                TerraDust d = fx.NewDustDirect(u.Center + new Vector2(dir * 6 + (dir == -1 ? -10 : 0), -14f), 10, 16, 45, 0f, 0f, 255,
                    new Color32(255, 100, 0, 127), UnityEngine.Random.Range(10, 16) * 0.1f);
                d.NoLight = true;
                d.NoGravity = true;
                d.Velocity *= 0.5f;
            }
        }

        internal bool CanParryAgainst(Player p, float enemyX, Vector2 enemyVel) =>
            ParryTimeLeft > 0 && Math.Sign(enemyX - PlayerSys.PlayerBody.For(p).Center.x) == TerraPlayerState.For(p).Direction
            && enemyVel != Vector2.zero && PlayerHealth.For(p).Immune <= 0;

        internal static bool TryParryContact(Player p, PlayerHealth h, Creature attacker, int rolled, int hitDir)
        {
            if (!For(p).CanParryAgainst(p, ProjectileHost.For(p).CreatureCenter(attacker).x, attacker.mainBodyChunk.vel)) return false;
            PlayerCombat.Thorns(p, attacker, rolled, hitDir);
            h.GiveImmuneTimeForCollisionAttack(PlayerStats.Of(p).LongInvince ? 60 : 30);
            PlayerBuffs.For(p).Add(StrikingMomentBuff, StrikingMomentTime);
            AutoTest.Runner.Trace($"player parried {Creatures.Monsters.Of(attacker)}");
            return true;
        }

        internal static bool TryParryShot(Player p, float x, Vector2 vel, string what)
        {
            if (!For(p).CanParryAgainst(p, x, vel)) return false;
            AutoTest.Runner.Trace($"player parried {what}");
            return true;
        }

        internal static int StrikingMoment(Player p, int damage)
        {
            PlayerBuffs b = PlayerBuffs.For(p);
            if (!b.Has(StrikingMomentBuff)) return damage;
            b.Remove(StrikingMomentBuff);
            return damage * StrikingMomentMult;
        }

        internal static bool AppliesToProj(int type) => type != 181 && type != 566;
    }
}
