using System;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>举盾与格挡：原版只有手持中士联盾能举，紫蜥颅盾让手持没有右键用法的物品时也能举。</summary>
    internal sealed class PlayerShield
    {
        private static readonly GameTable<Player, PlayerShield> Table = new GameTable<Player, PlayerShield>();

        internal static PlayerShield For(Player p) => Table.GetValue(p, _ => new PlayerShield());

        internal const int LowerCooldown = 15, LowerAttackCooldown = 20;
        internal static int ParryDuration(Player p) => PlayerStats.Of(p).Flag("lizardSet") ? 30 : 20;
        internal static int RaisedDefense(Player p) => PlayerStats.Of(p).Flag("lizardSet") ? 25 : 20;
        internal const int StrikingMomentBuff = 198, StrikingMomentTime = 300, StrikingMomentMult = 5;

        internal bool Raised;
        internal int ParryTimeLeft;
        internal int ParryCooldown;

        internal static bool HasRaisable(Player p) => PlayerStats.Of(p).Flag("hasRaisableShield") || PlayerStats.Of(p).Flag("skullShield");

        internal void Frame(Player p)
        {
            if (ParryCooldown > 0 && --ParryCooldown == 0) ReadyEffect(p);
            if (ParryTimeLeft > 0 && ++ParryTimeLeft > ParryDuration(p)) ParryTimeLeft = 0;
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
            Thorns(p, attacker, rolled, hitDir);
            h.GiveImmuneTimeForCollisionAttack(PlayerStats.Of(p).LongInvince ? 60 : 30);
            PlayerBuffs.For(p).Add(StrikingMomentBuff, StrikingMomentTime);
            return true;
        }

        private static void Thorns(Player p, Creature attacker, int rolled, int hitDir)
        {
            if (attacker == null || attacker.dead || Targeting.IsFriendly(attacker) || Targeting.DontTakeDamage(attacker)) return;
            PlayerHits.Direct(p, attacker, Mathf.Min(1000, rolled * 2), 5f, -hitDir, false, "thorns", at: p.mainBodyChunk.pos);
        }

        internal static bool TryParryShot(Player p, float x, Vector2 vel, string what)
        {
            if (!For(p).CanParryAgainst(p, x, vel)) return false;
            return true;
        }

        internal static int StrikingMoment(Player p, int damage)
        {
            PlayerBuffs b = PlayerBuffs.For(p);
            if (!b.Has(StrikingMomentBuff)) return damage;
            b.Remove(StrikingMomentBuff);
            return damage * StrikingMomentMult;
        }
    }
}
