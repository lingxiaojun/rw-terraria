using System;
using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 近战挥动的细节：逐物品握点、挥动中的粒子与光、连击加成、每次挥动至多触发一次的命中特效。
    /// </summary>
    internal sealed partial class ItemUser
    {
        [Flags]
        internal enum SwingFx
        {
            None = 0,
            BatBat = 1,
            Volcano = 8,
            Muramasa = 16,
        }

        private SwingFx _swingFx;
        private bool _justStarted;
        private float _rapidAttackBonus;

        private static bool BetterMeleeLocation(int type) => type == 426;

        private static bool RapidAttackBonusDamage(int type) => type == 2608;

        private static readonly HashSet<int> ShootsOnFirstFrame = new HashSet<int> { 65, 723, 675, 989 };

        private static SwingFx FxOf(int type)
        {
            switch (type)
            {
                case 5097: return SwingFx.BatBat;
                case 121: return SwingFx.Volcano;
                case 155: return SwingFx.Muramasa;
                default: return SwingFx.None;
            }
        }

        internal bool TakeSwingFx(SwingFx f)
        {
            if ((_swingFx & f) == 0) return false;
            _swingFx &= ~f;
            return true;
        }

        internal bool HasSwingFx(SwingFx f) => (_swingFx & f) != 0;

        private void StartMelee(ItemDef d)
        {
            _justStarted = true;
            _swingFx = FxOf(d.Type);
        }

        private static readonly HashSet<int> ShootsOnUseRelease = new HashSet<int> { 198, 200, 201, 199, 203, 202 };

        private bool BlocksShot(ItemDef d) => (ShootsOnFirstFrame.Contains(d.Type) && !_justStarted) || (ShootsOnUseRelease.Contains(d.Type) && _control);

        private void AfterShot(ItemDef d)
        {
            if (!ShootsOnUseRelease.Contains(d.Type)) return;
            _itemTime = _itemAnimation;
            _itemAnimation = 0;
        }

        private bool CanStartMelee(ItemDef d) => !ShootsOnUseRelease.Contains(d.Type) || _itemTime == 0;

        private void TickRapidAttack()
        {
            if (_rapidAttackBonus > 0f) _rapidAttackBonus = Mathf.Max(0f, _rapidAttackBonus - 0.005f);
        }

        internal int ApplyRapidAttackBonus(int damage, int itemType, bool increase)
        {
            if (!RapidAttackBonusDamage(itemType)) return damage;
            const float cap = 0.5f, step = 0.12f;
            float bonus = Mathf.Min(_rapidAttackBonus, cap);
            if (increase) _rapidAttackBonus = Mathf.Min(_rapidAttackBonus + step, cap + step);
            return (int)(damage * (1f + bonus));
        }

        internal Vector2 SwungPoint(float spriteW, float spriteH, float t, out Vector2 outward)
        {
            float len = Mathf.Sqrt(spriteW * spriteW + spriteH * spriteH);
            float baseAngle = _dir == 1 ? Mathf.PI / 2f : 0f;
            outward = Geom.Dir(_itemRotation + 3.926991f + baseAngle);
            Vector2 p = _pos + _itemLocation + outward * len * t * PlayerStats.Of(_p).ItemScale(_def);
            if (PlayerSys.TerraPlayerState.For(_p).GravDir < 0)
            {
                p.y = 2f * (_pos.y + Core.TerraScale.PlayerH * 0.5f) - p.y;
                outward.y = -outward.y;
            }
            return p;
        }

        private static float SwingNudge(int type, int phase)
        {
            bool fish = type == 2320 || type == 2341;
            switch (phase)
            {
                case 0: return fish ? 8f : 0f;
                case 1: return fish ? 4f : 0f;
                default: return fish ? 4f : 0f;
            }
        }

        private static float SwingNudgeY(int type, int phase)
        {
            bool fish = type == 2320 || type == 2341;
            if (phase == 1) return fish ? 4f : 0f;
            return fish ? 4f : 0f;
        }

        private Rect CreatureRect(Creature c) => ProjectileHost.For(_p).CreatureRect(c);

        private bool VolcanoHits(Creature c, Rect box)
        {
            Vector2 a = SwungPoint(70f, 70f, 0f, out _), b = SwungPoint(70f, 70f, 0.9f, out _);
            bool line = Geom.LineRectDistance(CreatureRect(c), a, b) <= 16f;
            return HasSwingFx(SwingFx.Volcano) ? line : line || Overlaps(c, box);
        }

        private TerraDust Dust(Room room, Rect r, int type, float sx, float sy, int alpha = 0, float scale = 1f, Color color = default) =>
            TileFeedback.For(room).NewDustDirect(new Vector2(r.x, r.y), (int)r.width, (int)r.height, type, sx, sy, alpha, color, scale);

        private TerraDust DustPerfect(Room room, Vector2 at, int type, Vector2 vel, int alpha = 0, float scale = 1f, Color color = default) =>
            TileFeedback.For(room).NewDustPerfect(at, type, vel, alpha, color, scale);

        private static int R(int max) => UnityEngine.Random.Range(0, max);

        private void EmitUseVisuals(Room room, Rect r)
        {
            ItemDef d = _def;
            int t = d.Type;
            Vector2 v = Velocity;
            float sx = v.x * 0.2f + _dir * 3, sy = v.y * 0.2f;
            if (t == 989 && R(5) == 0)
            {
                int k = R(3);
                Dust(room, r, k == 0 ? 15 : k == 1 ? 57 : 58, _dir * 2, 0f, 150, 1.3f).Velocity *= 0.2f;
            }
            if ((t == 44 || t == 45 || t == 103 || t == 104 || t == 46) && R(15) == 0) Dust(room, r, 14, _dir * 2, 0f, 150, 1.3f);
            if (t == 273 || t == 675)
            {
                if (R(5) == 0) Dust(room, r, 14, _dir * 2, 0f, 150, 1.4f);
                TerraDust x = Dust(room, r, 27, sx, sy, 100, 1.2f);
                x.NoGravity = true;
                x.Velocity *= 0.5f;
            }
            if (t == 723 && R(2) == 0) Dust(room, r, 64, 0f, 0f, 150, 1.2f).NoGravity = true;
            if (t == 65 && R(5) == 0) Dust(room, r, 58, 0f, 0f, 150, 1.2f);
            if (t == 190) Dust(room, r, 40, sx, sy, 0, 1.2f).NoGravity = true;
            if (t == 121)
                for (int i = 0; i < 2; i++)
                {
                    Vector2 at = SwungPoint(70f, 70f, 0.2f + 0.8f * UnityEngine.Random.value, out Vector2 o);
                    DustPerfect(room, at, 6, Geom.Rotate(o, Mathf.PI / 2f * _dir * GravDir) * 4f, 100, 2.5f).NoGravity = true;
                }
            if (t == 122 || t == 217) Dust(room, r, 6, sx, sy, 100, 1.9f).NoGravity = true;
            if (t == 155)
            {
                TerraDust x = Dust(room, r, 172, sx, sy, 100, 0.9f);
                x.NoGravity = true;
                x.Velocity *= 0.1f;
            }
            if (!d.NoUseGraphic && IsPhaseblade(t))
            {
                Color c = PhaseColor(d.Shoot) * 0.5f;
                WorldSys.TerraLights.Add(room, new Vector2(_pos.x + _itemLocation.x + 6f + v.x, _pos.y + _itemLocation.y - 14f), c.r, c.g, c.b);
            }
            if (!d.Melee || d.NoMelee || d.NoUseGraphic) return;
            PlayerStats st = PlayerStats.Of(_p);
            if (st.Flag("magmaStone") && R(3) != 0)
            {
                TerraDust x = Dust(room, r, 6, sx, sy, 100, 2.5f);
                x.NoGravity = true;
                x.Velocity *= 2f;
            }
        }

        private int GravDir => PlayerSys.TerraPlayerState.For(_p).GravDir;

        internal static bool IsPhaseblade(int item) =>
            item >= 198 && item <= 203;

        private static readonly Color[] Phase =
        {
            new Color(0.1f, 0.5f, 1f), new Color(1f, 0.2f, 0.1f), new Color(0.1f, 1f, 0.2f), new Color(0.8f, 0.1f, 1f),
            new Color(0.8f, 0.9f, 1f), new Color(0.8f, 0.8f, 0f),
        };

        internal Color PhaseColor(int proj)
        {
            switch (proj)
            {
                case 1059: return Phase[0];
                case 1060: return Phase[1];
                case 1061: return Phase[2];
                case 1062: return Phase[3];
                case 1063: return Phase[4];
                case 1064: return Phase[5];
                default: return Color.white;
            }
        }
    }
}
