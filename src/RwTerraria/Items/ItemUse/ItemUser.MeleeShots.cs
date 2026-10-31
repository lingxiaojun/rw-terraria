using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>近战武器的专属发射：剑的斩痕与刀气、天降星、光剑投掷、蓝月与太阳怒成对出手。</summary>
    internal sealed partial class ItemUser
    {
        private static void AddMeleeShots(Dictionary<int, ShotHandler> d)
        {
            OneAtATime.UnionWith(new[] { 1059, 1060, 1061, 1062, 1063, 1064 });
            d[46] = (u, h, s) => u.LightsBaneSlash(h, s);
            d[190] = (u, h, s) => u.BladeOfGrassLeaf(h, s);
            d[273] = (u, h, s) =>
            {
                u.Swing(h, s, 972, s.Damage, u.ItemAnimationMax);
                u.Wave(h, s, s.Proj, s.Damage, s.Vel, 0.1f, 30f);
            };
            d[368] = (u, h, s) => u.Swing(h, s, s.Proj, s.Damage, u.ItemAnimationMax);
            d[675] = (u, h, s) =>
            {
                u.Swing(h, s, 972, s.Damage, u.ItemAnimationMax);
                u.Wave(h, s, s.Proj, s.Damage / 2, s.Vel, 1f, 32f);
            };
            d[65] = (u, h, s) => u.Starfury(h, s);
            foreach (int item in new[] { 198, 199, 200, 201, 202, 203 })
                d[item] = (u, h, s) =>
                {
                    s.KnockBack *= 1.25f;
                    s.Damage = (int)(s.Damage * 1.25);
                    u.Fire(h, s, s.Vel);
                };
            d[163] = (u, h, s) => u.PairedFlail(h, s, 220);
            d[220] = (u, h, s) => u.PairedFlail(h, s, 163);
        }

        private Vector2 Directions => new Vector2(_dir, GravDir);

        private Creature ZenithTarget(Vector2 at, float maxDist) => Seek.Nearest(ProjectileHost.For(_p), _p.room, at, maxDist, out _);

        // 1.4 宽刀挥砍弹幕：ai0 为挥动方向，ai1 为持续帧数，ai2 为物品缩放
        private void Swing(ProjectileHost h, Shot s, int type, int damage, float frames)
        {
            float scale = PlayerStats.Of(_p).ItemScale(s.Item);
            h.Spawn(type, Center, new Vector2(_dir, 0f), damage, s.KnockBack, 0, s.Item, _dir * GravDir, frames, scale);
        }

        private void Wave(ProjectileHost h, Shot s, int type, int damage, Vector2 vel, float dirScale, float fadeIn)
        {
            float scale = PlayerStats.Of(_p).ItemScale(s.Item);
            h.Spawn(type, Center, vel, damage, s.KnockBack, 0, s.Item, _dir * GravDir * dirScale, fadeIn, scale);
        }

        private void LightsBaneSlash(ProjectileHost h, Shot s)
        {
            Vector2 v = Geom.Rotate(Proj.SafeNormalize(new Vector2(_dir, GravDir * 4f), Vector2.up), Mathf.PI * 2f * Geom.RandDir() * 0.05f);
            Vector2 at = Center + Vector2.Scale(new Vector2(70f, -40f), Directions) + v * -10f;
            Creature c = ZenithTarget(at, 50f);
            if (c != null)
            {
                Rect r = h.CreatureRect(c);
                at = r.center + Geom.RandomCircular(r.width / 2f, r.height / 2f);
            }
            else at += Geom.RandomCircular(20f, 20f);
            float big = 1f;
            int damage = s.Damage;
            if (Random.Range(0, 100) < PlayerStats.Of(_p).MeleeCrit)
            {
                big = 2f;
                damage *= 2;
            }
            h.Spawn(s.Proj, at, v * 0.001f, (int)(damage * 0.5), s.KnockBack, 0, s.Item, big);
        }

        private void BladeOfGrassLeaf(ProjectileHost h, Shot s)
        {
            Vector2 aim = Center + Vector2.Scale(new Vector2(70f, -40f), Directions);
            Creature c = ZenithTarget(aim, 150f);
            if (c != null) aim = Geom.RandomInRect(h.CreatureRect(c));
            else aim += Geom.RandomCircular(20f, 20f);
            Vector2 from = Center + Vector2.Scale(new Vector2(Geom.RandDir() * Core.TerraScale.PlayerW / 2f, Core.TerraScale.PlayerH / 2f), Directions);
            Vector2 to = aim - from;
            float total = (Mathf.PI + Mathf.PI * 2f * Random.value * 1.5f) * (-_dir * GravDir);
            const int maxSteps = 60;
            float turn = total / maxSteps;
            const float speed = 16f;
            float dist = to.magnitude;
            if (Mathf.Abs(turn) >= 0.17f) turn *= 0.7f;
            Vector2 step = Vector2.right * speed, path = step;
            int n = 0;
            while (path.magnitude < dist && n < maxSteps)
            {
                n++;
                path += step;
                step = Geom.Rotate(step, turn);
            }
            Vector2 vel = Geom.Rotate(Proj.SafeNormalize(to, Vector2.up), -Geom.Angle(path) - turn) * speed;
            if (n == maxSteps) vel = new Vector2(_dir, 0f) * speed;
            if (c == null)
            {
                from.y -= GravDir * 24f;
                vel = Geom.Rotate(vel, _dir * GravDir * Mathf.PI * 2f * 0.14f);
            }
            h.Spawn(s.Proj, from, vel, (int)(s.Damage * 0.25), s.KnockBack, 0, s.Item, turn, n);
        }

        private static float SkyY(ProjectileHost h, float y) => Mathf.Max(y, h.RoomBounds.yMin + 20f);

        // 星从上方随机处落向光标；ai1 为光标处向上越过实心后的高度
        private void Starfury(ProjectileHost h, Shot s)
        {
            int side = _mouse.x < _pos.x ? 1 : _mouse.x <= _pos.x + Core.TerraScale.PlayerW && Random.Range(0, 2) == 0 ? 1 : -1;
            var from = new Vector2(_pos.x + Core.TerraScale.PlayerW * 0.5f + Random.Range(0, 201) * side + (_mouse.x - _pos.x), SkyY(h, Center.y - 600f));
            Vector2 to = _mouse - from;
            Vector2 vel = to.sqrMagnitude < 1e-4f ? new Vector2(_dir, 0f) * s.Item.ShootSpeed : to.normalized * (s.Vel.magnitude);
            Vector2 floor = _mouse, back = Proj.SafeNormalize(from - _mouse, Vector2.down);
            for (int k = 0; k < 200 && floor.y > from.y && h.SolidAt(floor); k++) floor += back * 16f;
            h.Spawn(s.Proj, from, vel, (int)(s.Damage * 1.5f), 0f, 0, s.Item, 0f, floor.y);
        }

        private void PairedFlail(ProjectileHost h, Shot s, int other)
        {
            ItemStack pair = null;
            for (int i = 0; i < PlayerInventory.MainSlots && pair == null; i++)
                if (_inv.Slots[i]?.Type == other) pair = _inv.Slots[i];
            if (pair != null)
            {
                s.Ai2 = 1f;
                ItemDef od = pair.Def;
                PlayerStats st = PlayerStats.Of(_p);
                h.Spawn(od.Shoot, s.From, -s.Vel, st.WeaponDamage(od), st.WeaponKnockback(od, od.KnockBack), 0, od, s.Ai0, s.Ai1, 1f);
            }
            Fire(h, s, s.Vel);
        }
    }
}
