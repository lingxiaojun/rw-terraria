using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 定发射点之后的部分：远程、魔法武器的多发、散射、光标目标与默认发射。
    // 泰拉空间（y 向下）；泰拉此刻的 itemAnimation 为本类的 _itemAnimation - 1。
    internal sealed partial class ItemUser
    {
        private static readonly HashSet<int> ShootsEveryUse = new HashSet<int> { 190, 273, 368, 675 };

        private int VanillaAnim => _itemAnimation - 1;

        private bool ShootNow()
        {
            int t = _def.Type;
            bool fire = _itemTime == 0;
            if (ShootsEveryUse.Contains(t)) fire = _itemAnimation == _itemAnimationMax;
            return fire;
        }

        private static Vector2 Rot(Vector2 v, float a)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static Vector2 RotRandom(Vector2 v, float max) => Rot(v, Random.value * max - Random.value * max);

        private static Vector2 Norm(Vector2 v) => Proj.SafeNormalize(v, Vector2.zero);

        private static Vector2 NextUnit()
        {
            float a = Random.value * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        private static Vector2 Circular(float w, float h) => Vector2.Scale(NextUnit(), new Vector2(w, h)) * Random.value;

        internal Vector2 LimitToReach(Vector2 p)
        {
            Vector2 c = Center, d = p - c;
            float k = 1f;
            if (Mathf.Abs(d.x) > 960f) k = Mathf.Min(k, 960f / Mathf.Abs(d.x));
            if (Mathf.Abs(d.y) > 600f) k = Mathf.Min(k, 600f / Mathf.Abs(d.y));
            return c + d * k;
        }

        private Vector2 TileTarget => new Vector2(Mathf.Floor(_mouse.x / 16f), Mathf.Floor(_mouse.y / 16f));

        private void ShootVanilla(ProjectileHost host, Shot s)
        {
            ItemDef item = s.Item;
            int type = item.Type, proj = s.Proj, dmg = s.Damage;
            float kb = s.KnockBack, speed = s.Speed;
            Vector2 center = Center, pt = center;
            Proj Spawn(Vector2 at, Vector2 vel, int t, int d, float k, float a0 = 0f, float a1 = 0f, float a2 = 0f) =>
                host.Spawn(t, at, vel, d, k, 0, item, a0, a1, a2);

            Vector2 toMouse = Norm(_mouse - pt);
            if (type != 723) _dir = toMouse.x > 0f ? 1 : -1;
            if (type == 5117) pt.y = _pos.y + TerraScale.PlayerH / 3;
            if (type == 517)
            {
                pt.x += Random.Range(-3, 4) * 3.5f;
                pt.y += Random.Range(-3, 4) * 3.5f;
            }
            Vector2 dv = _mouse - pt;
            float len = dv.magnitude, k6;
            if (len < 1e-4f || float.IsNaN(len))
            {
                dv = new Vector2(_dir, 0f);
                k6 = speed;
            }
            else k6 = speed / len;
            Vector2 v = dv * k6;
            if (type == 2270) v += new Vector2(Random.Range(-50, 51) * 0.03f, Random.Range(-50, 51) * 0.03f);
            if (proj == 12 && host.CanHitLine(center, pt + v * 4f)) pt += v * 3f;
            if (proj == 728 && !host.CanHitLine(center, pt + v * 2f)) pt = center - v * 0.25f;
            if (item.UseStyle == 5)
            {
                _itemRotation = Mathf.Atan2(v.y * _dir, v.x * _dir);
            }
            if (item.UseStyle == 13) _itemRotation = Mathf.Atan2(v.y * _dir, v.x * _dir);

            if (type == 98 || type == 533) { Spawn(pt, v + Jitter(40, 0.01f), proj, dmg, kb); return; }
            // 地狱之翼弓：ai0/ai1 为蝙蝠的另一方向
            if (type == 3019)
            {
                Vector2 a = RotRandom(v, Mathf.PI / 8f), b = RotRandom(v, Mathf.PI / 16f);
                Spawn(pt, b, proj, dmg, kb, a.x, a.y);
                return;
            }
            if (type == 2270)
            {
                Vector2 a = v + Jitter(40, 0.05f);
                if (Random.Range(0, 3) == 0) a = new Vector2(a.x * (1f + Random.Range(-30, 31) * 0.02f), a.y * (1f + Random.Range(-30, 31) * 0.02f));
                Spawn(pt, a, proj, dmg, kb);
                return;
            }
            if (type == 5117)
            {
                Vector2 a = v + new Vector2(Random.Range(-15, 16) * 0.075f, Random.Range(-15, 16) * 0.075f);
                Spawn(pt, a, proj, dmg, kb, 0f, Random.Range(0, Mathf.Max(1, ProjDef.Get(item.Shoot)?.Frames ?? 1)));
                return;
            }
            if (type == 1265) { Spawn(pt, v + Jitter(30, 0.03f), proj, dmg, kb); return; }
            if (type == 534)
            {
                int n = Random.Range(4, 6);
                for (int k = 0; k < n; k++) Spawn(pt, v + Jitter(40, 0.05f), proj, dmg, kb);
                return;
            }
            if (type == 4270)
            {
                Vector2 target = LimitToReach(_mouse) + Circular(8f, 8f);
                Vector2 from = SharpTearsSpot(host, target) * 16f + new Vector2(Random.Range(0, 17), Random.Range(0, 17));
                Vector2 vel = Proj.SafeNormalize(target - from, new Vector2(0f, -1f)) * 16f;
                Spawn(from, vel, proj, dmg, kb, 0f, Random.value * 0.5f + 0.6f);
                return;
            }
            if (type == 1308)
            {
                int n = 3;
                if (Random.Range(0, 3) == 0) n++;
                for (int k = 0; k < n; k++) Spawn(pt, Widening(v, k, speed), proj, dmg, kb);
                return;
            }
            if (type == 964)
            {
                int n = Random.Range(3, 5);
                for (int k = 0; k < n; k++) Spawn(pt, v + Jitter(35, 0.04f), proj, dmg, kb);
                return;
            }
            // 雨云法杖：ai 为光标位置
            if (type == 1244)
            {
                Spawn(pt, v, proj, dmg, kb, _mouse.x, _mouse.y);
                return;
            }
            if (type == 1121)
            {
                int n = Random.Range(1, 4);
                if (Random.Range(0, 6) == 0) n++;
                if (Random.Range(0, 6) == 0) n++;
                if (Stats.Flag("strongBees") && Random.Range(0, 3) == 0) n++;
                for (int k = 0; k < n; k++)
                {
                    Vector2 bv = v + Jitter(35, 0.02f);
                    int bee = Ai036Bee.BeeType(_p, out bool big);
                    Proj b = Spawn(pt, bv, bee, Ai036Bee.BeeDamage(dmg, big), Ai036Bee.BeeKB(kb, big));
                    if (b != null) b.Magic = true;
                }
                return;
            }
            if (type == 434)
            {
                Vector2 a = v;
                if (VanillaAnim < 5) a = (a + Jitter(40, 0.01f)) * 1.1f;
                else if (VanillaAnim < 10) a = (a + Jitter(20, 0.01f)) * 1.05f;
                Spawn(pt, a, proj, dmg, kb);
                return;
            }

            DefaultShot(pt, v, proj, dmg, kb, Spawn);
        }

        private delegate Proj Spawner(Vector2 at, Vector2 vel, int t, int d, float k, float a0 = 0f, float a1 = 0f, float a2 = 0f);

        private void DefaultShot(Vector2 pt, Vector2 v, int proj, int dmg, float kb, Spawner spawn)
        {
            float ai0 = 0f, ai1 = 0f, ai2 = 0f;
            if (proj == 88) ai0 = Random.Range(3, 6);
            // 冰雪魔杖：目标格
            if (proj == 80)
            {
                ai0 = TileTarget.x;
                ai1 = TileTarget.y;
            }
            if (proj == 22) ai2 = Random.Range(0, 20000);
            spawn(pt, v, proj, dmg, kb, ai0, ai1, ai2);
        }

        private static Vector2 Jitter(int n, float k) => new Vector2(Random.Range(-n, n + 1) * k, Random.Range(-n, n + 1) * k);

        private static Vector2 Widening(Vector2 v, int k, float speed)
        {
            float f = 0.05f * k;
            Vector2 a = v + new Vector2(Random.Range(-35, 36) * f, Random.Range(-35, 36) * f);
            return Norm(a) * speed;
        }

        private Vector2 SharpTearsSpot(ProjectileHost host, Vector2 target)
        {
            Vector2 c = Center, d = target - c;
            float max = d.magnitude, hit = max;
            for (float t = 0f; t < max; t += 4f)
                if (host.SolidAt(c + Norm(d) * t)) { hit = t; break; }
            target = c + Norm(d) * hit;
            int px = Mathf.FloorToInt(target.x / 16f), py = Mathf.FloorToInt(target.y / 16f);
            var open = new List<Vector2>();
            var closed = new List<Vector2>();
            for (int i = px - 6; i <= px + 6; i++)
                for (int j = py - 16; j <= py + 16; j++)
                {
                    if (!Solid(i, j) || Vector2.Distance(target, new Vector2(i * 16 + 8, j * 16 + 8)) > 200f) continue;
                    bool o = (i > px && !Solid(i - 1, j)) || (i < px && !Solid(i + 1, j)) || (j > py && !Solid(i, j - 1)) || (j < py && !Solid(i, j + 1));
                    (o ? open : closed).Add(new Vector2(i, j));
                }
            if (open.Count == 0 && closed.Count == 0)
                open.Add(new Vector2(Mathf.Floor(c.x / 16f) + Random.Range(-2f, 2f), Mathf.Floor(c.y / 16f) + Random.Range(-2f, 2f)));
            List<Vector2> pick = open.Count > 0 ? open : closed;
            Vector2 r = pick[Random.Range(0, pick.Count)];
            return new Vector2(Mathf.Floor(r.x), Mathf.Floor(r.y));
        }

        private bool Solid(int i, int j) => _t.Solid(i, j);
    }
}
