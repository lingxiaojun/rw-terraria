using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 近战判定：挥动与刺击的碰撞箱，对生物的命中与伤害结算。
    internal sealed partial class ItemUser
    {
        private Rect MeleeHitbox()
        {
            Rect r = UprightMeleeHitbox();
            if (TerraPlayerState.For(_p).GravDir < 0) r.y = 2f * (_pos.y + TerraScale.PlayerH * 0.5f) - r.yMax;
            return r;
        }

        private Rect UprightMeleeHitbox()
        {
            Vector2 size = TextureSize;
            float frac = (float)_itemAnimation / _itemAnimationMax;
            float scale = PlayerStats.Of(_p).ItemScale(_def);
            int w = (int)(size.x * scale), h = (int)(size.y * scale);
            int x = (int)(_pos.x + _itemLocation.x), y = (int)(_pos.y + _itemLocation.y);
            if (_dir == -1) x -= w;
            y -= h;
            if (frac < 0.333f)
            {
                if (_dir == -1) x -= (int)(w * 1.4 - w);
                w = (int)(w * 1.4);
                y += (int)(h * 0.5);
                h = (int)(h * 1.1);
            }
            else if (frac >= 0.666f)
            {
                if (_dir == 1) x -= (int)(w * 1.2);
                w *= 2;
                y -= (int)(h * 1.4 - h);
                h = (int)(h * 1.4);
            }
            return new Rect(x, y, w, h);
        }

        private void MeleeHit(Room room)
        {
            Rect box = MeleeHitbox();
            WorldSys.Cobwebs.Cut(room, box);
            if (_attackCD > 0) return;
            if (box.width <= 0f) return;
            foreach (Creature c in Targets(room, Projectiles.Targeting.AimedFriends(_p)))
            {
                if (_meleeCooldown.ContainsKey(c) || !Overlaps(c, box)) continue;
                if (CreatureHealth.TryGet(c, out CreatureHealth ch) && ch.Immune > 0) continue;
                if (!room.VisualContact(_p.mainBodyChunk.pos, c.mainBodyChunk.pos)) continue;
                PlayerStats st = PlayerStats.Of(_p);
                PlayerHits.Melee(_p, c, _def, st.WeaponDamage(_def), st.SwingKnockback(_def.KnockBack), _dir, box);
                _meleeCooldown[c] = _itemAnimation;
                _attackCD = Mathf.Max(1, (int)(0.33f * _itemAnimationMax));
                return;
            }
        }

        internal static IEnumerable<Creature> Targets(Room room, ICollection<Creature> aimed = null) => Projectiles.Targeting.Hittable(room, aimed);

        private bool Overlaps(Creature c, Rect box) => Overlaps(c, box, _roomH);

        /// <summary>sweep 为碰撞箱这一步的位移：判定从上一步位置扫到 box 的整段，快弹不会穿过细身体。</summary>
        internal static bool Overlaps(Creature c, Rect box, float roomH, Vector2 sweep = default)
        {
            if (OverlapsBody(c, box, roomH, sweep)) return LongLegs.Touched(c, -1);
            int tentacle = LongLegs.TentacleAt(c, box, roomH, sweep);
            return tentacle >= 0 && LongLegs.Touched(c, tentacle);
        }

        internal static bool OverlapsBody(Creature c, Rect box, float roomH, Vector2 sweep = default)
        {
            foreach (var (pos, rad) in Creatures.MonsterBody.HitCircles(c))
                if (Touches(box, TerraScale.ToTerra(pos, roomH), rad, sweep)) return true;
            return false;
        }

        // 箱子从 box − sweep 扫到 box，等价于圆心从 center 扫到 center + sweep 而箱子不动
        internal static bool Touches(Rect box, Vector2 center, float roomRad, Vector2 sweep) =>
            Projectiles.Geom.LineHits(box, center, center + sweep, 2f * roomRad / TerraScale.Px);

        internal static void Strike(Player owner, Creature c, int damage, float knockBack, int hitDir, string what, int critChance = 4, float mult = 1f, bool deflected = false, ItemDef weapon = null, Vector2? at = null)
        {
            int dmg = CreatureHealth.Roll(damage, critChance, out bool crit);
            if (owner == null) CreatureHealth.For(c).Strike(dmg, knockBack, hitDir, crit, null, mult, deflected);
            else PlayerHits.Direct(owner, c, dmg, knockBack, hitDir, crit, what, mult, deflected, weapon, at);
        }
    }
}
