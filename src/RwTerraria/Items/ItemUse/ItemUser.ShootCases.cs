using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 定发射点之后的部分：远程、魔法武器的散射与默认发射。
    internal sealed partial class ItemUser
    {
        internal Vector2 LimitToReach(Vector2 p)
        {
            Vector2 c = Center, d = p - c;
            float k = 1f;
            if (Mathf.Abs(d.x) > 960f) k = Mathf.Min(k, 960f / Mathf.Abs(d.x));
            if (Mathf.Abs(d.y) > 600f) k = Mathf.Min(k, 600f / Mathf.Abs(d.y));
            return c + d * k;
        }

        private void ShootVanilla(ProjectileHost host, Shot s)
        {
            ItemDef item = s.Item;
            Vector2 pt = Center;
            void Spawn(Vector2 vel) => host.Spawn(s.Proj, pt, vel, s.Damage, s.KnockBack, item);

            Vector2 toMouse = Proj.SafeNormalize(_mouse - pt, Vector2.zero);
            _dir = toMouse.x > 0f ? 1 : -1;
            Vector2 dv = _mouse - pt;
            float len = dv.magnitude, k6;
            if (len < 1e-4f || float.IsNaN(len))
            {
                dv = new Vector2(_dir, 0f);
                k6 = s.Speed;
            }
            else k6 = s.Speed / len;
            Vector2 v = dv * k6;
            if (s.Proj == 802 || s.Proj == 842)
                v = Geom.Rotate(Proj.SafeNormalize(v, Vector2.zero), Mathf.PI / 4f * (Random.value - 0.5f)) * (v.magnitude - Random.Range(-1f, 1f) * 0.7f);
            if (item.UseStyle == 5 || item.UseStyle == 13) _itemRotation = Mathf.Atan2(v.y * _dir, v.x * _dir);

            if (item.Type == 98) { Spawn(v + Jitter(40, 0.01f)); return; }
            if (item.Type == 964)
            {
                int n = Random.Range(3, 5);
                for (int k = 0; k < n; k++) Spawn(v + Jitter(35, 0.04f));
                return;
            }
            Spawn(v);
        }

        private static Vector2 Jitter(int n, float k) => new Vector2(Random.Range(-n, n + 1) * k, Random.Range(-n, n + 1) * k);
    }
}
