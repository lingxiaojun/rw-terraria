using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>放电环：近身受伤时放电眩晕生物。</summary>
    internal sealed class DischargeRing
    {
        private const float Radius = 96f;
        private const int StunTicks = 60, CooldownTicks = 480;
        private static readonly ConditionalWeakTable<Player, DischargeRing> Table = new ConditionalWeakTable<Player, DischargeRing>();
        private int _readyAt;
        private Room _pendingRoom;

        internal static void Enable()
        {
            PlayerHealth.OnHit += OnHit;
            // 放电推迟到本帧攻击流程结束后，免得打断生物正在进行的咬击
            On.RainWorldGame.Update += (orig, game) =>
            {
                orig(game);
                if (game.GamePaused) return;
                foreach (AbstractCreature ac in game.Players)
                    if (ac.realizedCreature is Player p && Table.TryGetValue(p, out DischargeRing ring) && ring._pendingRoom != null)
                    {
                        Room room = ring._pendingRoom;
                        ring._pendingRoom = null;
                        if (p.room == room && !p.inShortcut && !PlayerHealth.For(p).Dead) Pulse(p);
                    }
            };
        }

        private static void OnHit(HitInfo hit)
        {
            Player p = hit.Player;
            if (hit.Dot || hit.Damage <= 0 || p.room == null || p.inShortcut || PlayerHealth.For(p).Dead
                || !PlayerStats.Of(p).Flag("dischargeRing")) return;
            Creature attacker = PlayerHealth.For(p).LastHurt?.Attacker;
            if (attacker == null || attacker.room != p.room) return;
            PlayerBody body = PlayerBody.For(p);
            TerraTiles tiles = new TerraTiles(FineGrid.For(p.room));
            if (!Reaches(attacker, body, tiles, out _)) return;
            DischargeRing ring = Table.GetValue(p, _ => new DischargeRing());
            int now = p.room.game.clock;
            if (now < ring._readyAt) return;
            ring._readyAt = now + CooldownTicks;
            ring._pendingRoom = p.room;
        }

        private static void Pulse(Player p)
        {
            PlayerBody body = PlayerBody.For(p);
            TerraTiles tiles = new TerraTiles(FineGrid.For(p.room));
            int affected = 0;
            var groups = new HashSet<CreatureHealth>();
            foreach (Creature target in Targeting.All(p.room, p))
            {
                CreatureHealth health = CreatureHealth.For(target);
                CreatureHealth root = health.RealLife ?? health;
                if (Targeting.IsFriendly(target) || root.DontTakeDamage || root.Boss || root.IsImmune(CreatureBuffs.Frozen)
                    || health.Boss || health.IsImmune(CreatureBuffs.Frozen) || CreatureHealth.IsCritter(target)
                    || !Reaches(target, body, tiles, out Vector2 at)) continue;
                groups.Add(root);
                p.room.AddObject(new MoreSlugcats.LightningBolt(body.ToRoom(body.Center), body.ToRoom(at), 0, 0.3f, 0.3f, 0.64f, 0.64f));
            }
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Creature target) || target.dead || target.room != p.room || target.inShortcut) continue;
                CreatureHealth health = CreatureHealth.For(target);
                if (!groups.Contains(health.RealLife ?? health)) continue;
                target.Stun(target is TerraCreature ? StunTicks : StunTicks + 9);
                if (target.stun <= 0) continue;
                if (target.grasps != null)
                    for (int i = 0; i < target.grasps.Length; i++)
                        if (target.grasps[i]?.grabbed == p) target.ReleaseGrasp(i);
                if (!(target is TerraCreature)) p.room.AddObject(new CreatureSpasmer(target, false, StunTicks));
                p.room.AddObject(new Explosion.ExplosionLight(target.mainBodyChunk.pos, 28f, 0.7f, 7, new Color(0.7f, 0.8f, 1f)));
                for (int i = 0; i < 6; i++)
                    p.room.AddObject(new Spark(target.mainBodyChunk.pos, Random.insideUnitCircle * 5f, new Color(0.8f, 0.85f, 1f), null, 8, 14));
                affected++;
            }
            Vector2 center = body.ToRoom(body.Center);
            p.room.AddObject(new Explosion.ExplosionLight(center, Radius * TerraScale.Px, 0.9f, 9, new Color(0.7f, 0.8f, 1f)));
            for (int i = 0; i < 12; i++)
            {
                Vector2 n = new Vector2(Mathf.Cos(i * Mathf.PI / 6f), Mathf.Sin(i * Mathf.PI / 6f));
                p.room.AddObject(new Spark(center + n * 5f, n * 5f, new Color(0.8f, 0.85f, 1f), null, 8, 14));
            }
            p.room.PlaySound(SoundID.Centipede_Shock, center, 0.5f, 1.3f);
            p.room.InGameNoise(new global::Noise.InGameNoise(center, 300f, p, 1f));
            AutoTest.Runner.Trace($"discharge ring: affected {affected}");
        }

        private static bool Reaches(Creature c, PlayerBody body, in TerraTiles tiles, out Vector2 point)
        {
            foreach (BodyChunk chunk in c.bodyChunks)
            {
                point = body.ToTerra(chunk.pos);
                if ((point - body.Center).sqrMagnitude <= Radius * Radius && TerraCollision.CanHit(tiles, body.Center, point)) return true;
            }
            point = default;
            return false;
        }
    }
}
