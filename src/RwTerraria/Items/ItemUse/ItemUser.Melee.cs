using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 近战挥动的细节：握点、粒子与光、连击加成。
    internal sealed partial class ItemUser
    {
        private bool _justStarted;
        private float _rapidAttackBonus;

        private static bool RapidAttackBonusDamage(int type) => type == 2608;

        private const int EnchantedSword = 989;

        private static readonly HashSet<int> ShootsOnUseRelease = new HashSet<int> { 198, 200, 201, 199, 203, 202 };

        private bool BlocksShot(ItemDef d) => (d.Type == EnchantedSword && !_justStarted) || (ShootsOnUseRelease.Contains(d.Type) && _control);

        private void AfterShot(ItemDef d)
        {
            if (!ShootsOnUseRelease.Contains(d.Type)) return;
            _itemTime = _itemAnimation;
            _itemAnimation = 0;
        }

        private bool CanStartMelee(ItemDef d) => (!ShootsOnUseRelease.Contains(d.Type) || _itemTime == 0) && TerraBody.Of(_p)?.Slamming != true;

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

        private TerraDust Dust(Room room, Rect r, int type, float sx, float sy, int alpha = 0, float scale = 1f, Color color = default) =>
            TileFeedback.For(room).NewDustDirect(new Vector2(r.x, r.y), (int)r.width, (int)r.height, type, sx, sy, alpha, color, scale);

        private static int R(int max) => UnityEngine.Random.Range(0, max);

        private void EmitUseVisuals(Room room, Rect r)
        {
            ItemDef d = _def;
            int t = d.Type;
            if (t == EnchantedSword && R(5) == 0)
            {
                int k = R(3);
                Dust(room, r, k == 0 ? 15 : k == 1 ? 57 : 58, _dir * 2, 0f, 150, 1.3f).Velocity *= 0.2f;
            }
            if (!d.NoUseGraphic && IsPhaseblade(t))
            {
                Color c = PhaseColor(d.Shoot) * 0.5f;
                Vector2 v = Velocity;
                WorldSys.TerraLights.Add(room, new Vector2(_pos.x + _itemLocation.x + 6f + v.x, _pos.y + _itemLocation.y - 14f), c.r, c.g, c.b);
            }
        }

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
