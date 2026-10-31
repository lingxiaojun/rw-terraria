using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>玩家一侧的命中触发、受击前后的反伤与闪避。</summary>
    internal sealed class PlayerCombat
    {
        private static readonly ConditionalWeakTable<Player, PlayerCombat> Table = new ConditionalWeakTable<Player, PlayerCombat>();

        internal static PlayerCombat For(Player p) => Table.GetValue(p, _ => new PlayerCombat());

        private float _frameAcc;

        internal int ShadowDodgeTimer, TitaniumStormCooldown, PetalTimer;

        internal const int PlateMax = 3, PlateDelay = 540, PlateRegrow = 120;
        internal int Plates = PlateMax, PlateRest;

        internal void Tick(Player p)
        {
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                if (ShadowDodgeTimer > 0) ShadowDodgeTimer--;
                if (TitaniumStormCooldown > 0) TitaniumStormCooldown--;
                if (PetalTimer > 0) PetalTimer--;
                if (Plates < PlateMax && ++PlateRest >= PlateDelay + PlateRegrow)
                {
                    Plates++;
                    PlateRest = PlateDelay;
                }
            }
            TerraPlayerState.For(p).CentiPlates = PlayerStats.Of(p).Flag("centiPlates") ? Plates : 0;
        }

        private static Proj Spawn(Player p, int type, Vector2 center, Vector2 vel, int damage, float kb, float ai0 = 0f, float ai1 = 0f)
        {
            ProjDef def = ProjDef.Get(type);
            if (def == null || !ProjAi.Implemented(def.AiStyle) || p.room == null) return null;
            return ProjectileHost.For(p).Spawn(type, center, vel, damage, kb, 0, null, ai0, ai1);
        }

        internal static void OnHitCreature(Player p, Creature victim)
        {
            PlayerCombat pc = For(p);
            PlayerStats st = PlayerStats.Of(p);
            PlayerBuffs buffs = PlayerBuffs.For(p);
            ItemUser u = ItemUser.For(p);
            if (st.Flag("onHitTitaniumStorm") && pc.TitaniumStormCooldown <= 0)
            {
                pc.TitaniumStormCooldown = 10;
                buffs.Add(306, 600);
                if (ProjectileHost.For(p).Count(908) < 7) Spawn(p, 908, u.Center, Vector2.zero, 50, 15f);
            }
            if (st.Flag("onHitDodge") && pc.ShadowDodgeTimer == 0) buffs.Add(59, 1800);
            if (st.Flag("onHitRegen")) buffs.Add(58, 300);
            if (st.Flag("onHitPetal") && pc.PetalTimer == 0)
            {
                pc.PetalTimer = 20;
                ProjectileHost host = ProjectileHost.For(p);
                Vector2 target = host.CreatureCenter(victim);
                float half = 683f;
                var from = new Vector2(u.Center.x - u.Direction * half, u.Center.y + Random.Range(-384f, 384f));
                Rect b = host.RoomBounds;
                from = new Vector2(Mathf.Clamp(from.x, b.xMin + 1f, b.xMax - 1f), Mathf.Clamp(from.y, b.yMin + 1f, b.yMax - 1f));
                Vector2 d = target - from + new Vector2(Random.Range(-50, 51) * 0.1f, Random.Range(-50, 51) * 0.1f);
                Spawn(p, 221, from, d.normalized * 24f, 36, 0f);
            }
        }

        internal static void Thorns(Player p, Creature attacker, int rolled, int hitDir)
        {
            if (attacker == null || attacker.dead || Targeting.IsFriendly(attacker) || Targeting.DontTakeDamage(attacker)) return;
            PlayerHits.Direct(p, attacker, Mathf.Min(1000, rolled * 2), 5f, -hitDir, false, "thorns");
        }

        internal static bool TryDodge(Player p, PlayerHealth h)
        {
            PlayerStats st = PlayerStats.Of(p);
            PlayerBuffs buffs = PlayerBuffs.For(p);
            if (st.Flag("blackBelt") && Random.Range(0, 10) == 0)
            {
                DodgeImmune(p, h, st);
                Dust(p, 31, 100, 2f);
                NinjaSmoke(p);
                Log("ninja dodge");
                return true;
            }
            if (st.Flag("shadowDodge"))
            {
                DodgeImmune(p, h, st);
                buffs.Remove(59);
                For(p).ShadowDodgeTimer = 1800;
                Log("shadow dodge");
                return true;
            }
            PlayerCombat pc = For(p);
            if (st.Flag("centiPlates") && pc.Plates > 0)
            {
                DodgeImmune(p, h, st);
                pc.Plates--;
                ShedPlate(p);
                Log($"centiwing plate, {pc.Plates} left");
                return true;
            }
            return false;
        }

        private static void ShedPlate(Player p)
        {
            if (p.room == null) return;
            Vector2 at = p.mainBodyChunk.pos;
            p.room.PlaySound(SoundID.Red_Centipede_Shield_Falloff, at);
            for (int i = 0; i < 2; i++)
                p.room.AddObject(new CentipedeShell(at, RWCustom.Custom.RNV() * Random.Range(3f, 7f), Random.Range(0.28f, 0.38f), 0.5f, 1.2f, 1.1f));
        }

        private static void DodgeImmune(Player p, PlayerHealth h, PlayerStats st)
        {
            int ticks = Mathf.RoundToInt((st.LongInvince ? 120 : 80) / TerraScale.FramesPerTick);
            h.Immune = Mathf.Max(h.Immune, ticks);
            p.cantBeGrabbedCounter = Mathf.Max(p.cantBeGrabbedCounter, ticks);
        }

        private static void NinjaSmoke(Player p)
        {
            if (p.room == null) return;
            Vector2 at = PlayerSys.PlayerBody.For(p).Center - new Vector2(24f, 24f);
            TerraGore gore = TerraGore.For(p.room);
            for (int i = 0; i < 5; i++)
            {
                float dx = i == 0 ? 0f : i % 2 == 1 ? 1f : -1f, dy = i == 0 ? 0f : i <= 2 ? 1f : -1f;
                TerraGore.Smoke g = gore.NewGore(at, Vector2.zero, Random.Range(61, 64), 1.5f);
                g.Velocity = new Vector2(dx * 1.5f + Random.Range(-50, 51) * 0.01f, dy * 1.5f + Random.Range(-50, 51) * 0.01f) * 0.4f;
            }
        }

        private static void Dust(Player p, int type, int n, float scale)
        {
            if (p.room == null) return;
            ItemUser u = ItemUser.For(p);
            TileFeedback fx = TileFeedback.For(p.room);
            for (int i = 0; i < n; i++)
            {
                TerraDust d = fx.NewDustDirect(u.TopLeft, (int)TerraScale.PlayerW, (int)TerraScale.PlayerH, type, 0f, 0f, 100, default, scale);
                d.Position += new Vector2(Random.Range(-20, 21), Random.Range(-20, 21));
                d.Velocity *= 0.4f;
                d.Scale *= 1f + Random.Range(0, 40) * 0.01f;
                if (Random.Range(0, 2) == 0)
                {
                    d.Scale *= 1f + Random.Range(0, 40) * 0.01f;
                    d.NoGravity = true;
                }
            }
        }

        private static void Log(string what) => AutoTest.Runner.Trace("player " + what);

        internal static void Retaliate(Player p)
        {
            PlayerStats st = PlayerStats.Of(p);
            if (p.room == null) return;
            ItemUser u = ItemUser.For(p);
            ProjectileHost host = ProjectileHost.For(p);
            if (st.Flag("starCloakItem"))
            {
                int type = 726;
                if (st.Flag("starCloakItem_starVeilOverrideItem")) type = 725;
                if (st.Flag("starCloakItem_beeCloakOverrideItem")) type = 724;
                if (st.Flag("starCloakItem_manaCloakOverrideItem")) type = 723;
                int damage = st.Master ? 225 : st.Expert ? 150 : 75;
                Vector2 top = u.TopLeft;
                for (int i = 0; i < 3; i++)
                {
                    var from = new Vector2(top.x + Random.Range(-400, 400), Mathf.Max(host.RoomBounds.yMin + 20f, top.y - Random.Range(500, 800)));
                    Vector2 d = u.Center - from + new Vector2(Random.Range(-100, 101), 0f);
                    Spawn(p, type, from, d.normalized * 23f, damage, 5f, 0f, top.y);
                }
            }
            if (st.Flag("honeyCombItem"))
            {
                bool strong = st.Flag("strongBees");
                int n = 1;
                if (Random.Range(0, 3) == 0) n++;
                if (Random.Range(0, 3) == 0) n++;
                if (strong && Random.Range(0, 3) == 0) n++;
                float baseDmg = strong ? 18f : 13f;
                if (st.Master) baseDmg *= 2f;
                else if (st.Expert) baseDmg *= 1.5f;
                for (int i = 0; i < n; i++)
                {
                    bool big = strong && Random.Range(0, 2) == 0;
                    int dmgBee = (int)baseDmg + (big ? Random.Range(1, 4) : Random.Range(0, 2));
                    Spawn(p, big ? 566 : 181, u.TopLeft, new Vector2(Random.Range(-35, 36) * 0.02f, Random.Range(-35, 36) * 0.02f), dmgBee, big ? 0.5f : 0f);
                }
                PlayerBuffs.For(p).Add(48, 300);
            }
        }
    }
}
