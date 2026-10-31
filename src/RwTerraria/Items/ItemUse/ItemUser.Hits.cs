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
        // 重力反转时绕碰撞箱中线上下翻，与画面一致
        private Rect MeleeHitbox()
        {
            Rect r = UprightMeleeHitbox();
            if (TerraPlayerState.For(_p).GravDir < 0) r.y = 2f * (_pos.y + TerraScale.PlayerH * 0.5f) - r.yMax;
            return r;
        }

        private Rect UprightMeleeHitbox()
        {
            Vector2 size = TextureSize - Vector2.one * HitboxShrink(_def.Type);
            float frac = (float)_itemAnimation / _itemAnimationMax;
            float scale = PlayerStats.Of(_p).ItemScale(_def);
            int w = (int)(size.x * scale), h = (int)(size.y * scale);
            int x = (int)(_pos.x + _itemLocation.x), y = (int)(_pos.y + _itemLocation.y);
            if (_dir == -1) x -= w;
            y -= h;
            if (_def.UseStyle == 3) return frac > 0.666f ? new Rect(0f, 0f, 0f, 0f) : StabHitbox(new Rect(x, y, w, h));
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

        private static int HitboxShrink(int type)
        {
            switch (type)
            {
                case 5095: return 10;
                case 5097: return 8;
                default: return 0;
            }
        }

        private Rect StabHitbox(Rect r)
        {
            int x = (int)r.x, y = (int)r.y, w = (int)r.width, h = (int)r.height;
            if (_dir == -1) x -= (int)(w * 1.4 - w);
            w = (int)(w * 1.4);
            y += (int)(h * 0.6);
            h = (int)(h * 0.6);
            return new Rect(x, y, w, h);
        }

        private void MeleeHit(Room room)
        {
            Rect box = MeleeHitbox();
            // 打蜂巢与蛛网不看攻击冷却
            WorldSys.Hives.Hit(room, box, _roomH);
            WorldSys.Cobwebs.Cut(room, box);
            Bosses.MoonLord.Rift.Hit(room, box, _roomH);
            Bosses.SsRot.RotBoss.Hit(room, box, _roomH);
            if (_attackCD > 0) return;
            if (box.width <= 0f) return;
            foreach (Creature c in Targets(room))
            {
                if (_meleeCooldown.ContainsKey(c) || !(_def.Type == 121 ? VolcanoHits(c, box) : Overlaps(c, box))) continue;
                if (CreatureHealth.TryGet(c, out CreatureHealth ch) && ch.Immune > 0) continue;
                if (!room.VisualContact(_p.mainBodyChunk.pos, c.mainBodyChunk.pos)) continue;
                PlayerStats st = PlayerStats.Of(_p);
                PlayerHits.Melee(_p, c, _def, st.WeaponDamage(_def), st.SwingKnockback(_def.KnockBack), _dir, box);
                _meleeCooldown[c] = _itemAnimation;
                _attackCD = Mathf.Max(1, (int)(0.33f * _itemAnimationMax));
                return;
            }
        }

        internal static IEnumerable<Creature> Targets(Room room) => Projectiles.Targeting.Hostiles(room);

        private bool Overlaps(Creature c, Rect box) => Overlaps(c, box, _roomH);

        internal static bool Overlaps(Creature c, Rect box, float roomH)
        {
            if (OverlapsBody(c, box, roomH)) return LongLegs.Touched(c, -1);
            int tentacle = LongLegs.TentacleAt(c, box, roomH);
            return tentacle >= 0 && LongLegs.Touched(c, tentacle);
        }

        internal static bool OverlapsBody(Creature c, Rect box, float roomH)
        {
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 tc = TerraScale.ToTerra(ch.pos, roomH);
                float r = Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px;
                float nx = Mathf.Clamp(tc.x, box.xMin, box.xMax), ny = Mathf.Clamp(tc.y, box.yMin, box.yMax);
                if ((tc - new Vector2(nx, ny)).sqrMagnitude <= r * r) return true;
            }
            return false;
        }

        private static void Strike(Creature c, ItemDef d, int hitDir, Player p, Rect box)
        {
            PlayerStats st = PlayerStats.Of(p);
            PlayerHits.Melee(p, c, d, st.WeaponDamage(d), st.WeaponKnockback(d, d.KnockBack), hitDir, box);
        }

        internal static void Strike(Player owner, Creature c, int damage, float knockBack, int hitDir, string what, int critChance = 4, float mult = 1f, bool deflected = false)
        {
            int dmg = CreatureHealth.Roll(damage, critChance, out bool crit);
            if (owner == null) CreatureHealth.For(c).Strike(dmg, knockBack, hitDir, crit, null, mult, deflected);
            else PlayerHits.Direct(owner, c, dmg, knockBack, hitDir, crit, what, mult, deflected);
        }

        private void StabUpdate(Room room)
        {
            _stabAi += 1f;
            if (_stabAi >= 16f) { _stabType = 0; return; }
            Vector2 center = Center + _stabVel * (_stabAi - 1f);
            Vector2 end = center + _stabVel * 6f;
            foreach (Creature c in Targets(room))
            {
                CreatureHealth ch = CreatureHealth.For(c);
                if (ch.Immune > 0) continue;
                if (!SegmentHits(c, center, end, 5f)) continue;
                if (!room.VisualContact(_p.mainBodyChunk.pos, c.mainBodyChunk.pos)) continue;
                Strike(c, _stabDef, _stabVel.x < 0f ? -1 : 1, _p, new Rect(Vector2.Min(center, end), new Vector2(Mathf.Abs(end.x - center.x), Mathf.Abs(end.y - center.y))));
                ch.Immune = 10;
            }
        }

        private bool SegmentHits(Creature c, Vector2 a, Vector2 b, float halfWidth)
        {
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 p = ToTerra(ch.pos), ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                float r = Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px + halfWidth;
                if ((a + ab * t - p).sqrMagnitude <= r * r) return true;
            }
            return false;
        }
    }
}
