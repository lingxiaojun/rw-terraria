using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>近战武器挥中后的专属特效。</summary>
    internal static class MeleeProcs
    {
        internal static void Register()
        {
            PlayerHits.ItemProcs[121] = Volcano;
            PlayerHits.ItemProcs[5097] = BatBat;
            PlayerHits.ItemProcs[1123] = BeeKeeper;
            PlayerHits.ItemProcs[155] = Muramasa;
        }

        private static ProjectileHost Host(PlayerHits.Hit h) => ProjectileHost.For(h.Player);

        private static bool Rewarding(PlayerHits.Hit h) => Host(h).Chaseable(h.Target);

        private static void Volcano(PlayerHits.Hit h)
        {
            if (!Rewarding(h) || !ItemUser.For(h.Player).TakeSwingFx(ItemUser.SwingFx.Volcano)) return;
            int grav = PlayerSys.TerraPlayerState.For(h.Player).GravDir;
            Host(h).Spawn(978, Host(h).CreatureCenter(h.Target), new Vector2(0f, -1f * grav), (int)(h.Damage * 0.75f), h.KnockBack, 0, h.Item, 0f, 2f);
        }

        private static void BatBat(PlayerHits.Hit h)
        {
            PlayerHealth life = PlayerHealth.For(h.Player);
            if (life.Life >= life.LifeMax2 || !Rewarding(h) || !ItemUser.For(h.Player).TakeSwingFx(ItemUser.SwingFx.BatBat)) return;
            life.Heal(1);
        }

        internal static void SpawnBee(Player pl, Vector2 at, Vector2 vel, int damage, float kb, ItemDef from, bool melee)
        {
            bool strong = PlayerStats.Of(pl).Flag("strongBees") && Random.Range(0, 2) == 0;
            int type = strong ? 566 : 181;
            damage += strong ? Random.Range(1, 4) : Random.Range(0, 2);
            if (strong) kb = 0.5f + kb * 1.1f;
            Proj p = ProjectileHost.For(pl).Spawn(type, at, vel, damage, kb, 0, from);
            if (p != null && melee) p.Melee = true;
        }

        private static void BeeKeeper(PlayerHits.Hit h)
        {
            int n = Random.Range(1, 4);
            if (PlayerStats.Of(h.Player).Flag("strongBees") && Random.Range(0, 3) == 0) n++;
            for (int i = 0; i < n; i++)
            {
                float vx = (h.Direction * 2 + Random.Range(-35, 36) * 0.02f) * 0.2f, vy = Random.Range(-35, 36) * 0.02f * 0.2f;
                SpawnBee(h.Player, h.ItemRect.center, new Vector2(vx, vy), h.Rolled / 3, 0f, h.Item, true);
            }
        }

        private static void Muramasa(PlayerHits.Hit h)
        {
            if (!ItemUser.For(h.Player).TakeSwingFx(ItemUser.SwingFx.Muramasa)) return;
            ProjectileHost host = Host(h);
            Rect hb = Geom.Inflate(host.CreatureRect(h.Target), 30f, 16f);
            hb.y -= 8f;
            Vector2 from = Geom.RandomInRect(hb), center = hb.center;
            int grav = PlayerSys.TerraPlayerState.For(h.Player).GravDir;
            Vector2 spin = Proj.SafeNormalize(center - from, new Vector2(h.Direction, grav)) * 8f;
            float turn = (Random.Range(0, 2) * 2 - 1) * (Mathf.PI / 5f + Mathf.PI * 4f / 5f * Random.value) * 0.5f;
            spin = Geom.Rotate(spin, Mathf.PI / 4f);
            const int steps = 15, total = 30;
            Vector2 at = center;
            for (int k = 0; k < steps; k++)
            {
                at -= spin;
                spin = Geom.Rotate(spin, -turn / total);
            }
            Vector2 cv = h.Target.mainBodyChunk.vel;
            at += new Vector2(cv.x, -cv.y) / Core.TerraScale.Px / Core.TerraScale.FramesPerTick * 5f;
            host.Spawn(977, at, spin, (int)(h.Rolled * 0.5f), 0f, 0, h.Item, turn);
        }
    }
}
