using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 发射：先按物品与弹药定弹幕、速度、伤害、击退；召唤物与鞭子走登记表，其余走物品分支（见 ShootCases）。
    /// </summary>
    internal sealed partial class ItemUser
    {
        private static readonly HashSet<int> OneAtATime = new HashSet<int> { 6, 19, 33, 52, 383, 866, RwItems.MirosShears, RwItems.GreaterMirosShears };
        private static readonly Dictionary<int, int> MaxOut = new Dictionary<int, int> { [272] = 10 };

        /// <summary>一次发射的参数；From 为发射点（泰拉 px），Vel 为朝光标、已乘速度的速度。</summary>
        internal sealed class Shot
        {
            internal ItemDef Item;
            internal int Proj, Damage, BaseDamage;
            internal float KnockBack, Speed;
            internal Vector2 From, Vel;
            internal float Ai0, Ai1, Ai2;
        }

        private delegate void ShotHandler(ItemUser u, ProjectileHost host, Shot s);

        private void BoneGlove()
        {
            PlayerStats st = PlayerStats.Of(_p);
            bool web = st.Flag("spiderGland");
            if (_boneGloveTimer != 0 || !web) return;
            _boneGloveTimer = 60;
            Vector2 c = Center;
            ProjectileHost host = ProjectileHost.For(_p);
            host.Spawn(RwItems.SpiderGland, c, Proj.SafeNormalize(_mouse - c, Vector2.zero) * 10f, 25, 2f, 0, ItemDef.Get(RwItems.SpiderGland));
        }

        private static readonly Dictionary<int, ShotHandler> ByItem = BuildShotCases();

        private static Dictionary<int, ShotHandler> BuildShotCases()
        {
            var d = new Dictionary<int, ShotHandler>();
            foreach (int i in new[] { 1309, 2364, 2365, 4269, 4273, 4281, 4758, 5069, 5114 })
                d[i] = (u, h, s) => Minions.SpawnOnCursor(h, s.Item, s.Proj, s.BaseDamage, s.KnockBack);
            ShotHandler dragon = (u, h, s) =>
            {
                Proj head = null, tail = null;
                foreach (Proj p in h.All)
                {
                    if (!p.Active) continue;
                    if (head == null && p.Type == s.Proj) head = p;
                    if (tail == null && p.Type == s.Proj + 3) tail = p;
                }
                if (head == null && tail == null)
                {
                    Proj prev = null;
                    for (int k = 0; k < 4; k++)
                    {
                        Proj p = Minions.SpawnOnCursor(h, s.Item, s.Proj + k, s.BaseDamage, s.KnockBack);
                        if (p == null) return;
                        if (prev != null)
                        {
                            p.Ai[0] = prev.Serial;
                            if (prev.Type != s.Proj) prev.LocalAi[1] = p.Serial;
                        }
                        prev = p;
                    }
                }
                else if (head != null && tail != null)
                {
                    Proj a = h.Spawn(s.Proj + 1, s.From, s.Vel, s.BaseDamage, s.KnockBack, 0, s.Item, tail.Ai[0], 1f);
                    if (a == null) return;
                    Proj b = h.Spawn(s.Proj + 2, s.From, s.Vel, s.BaseDamage, s.KnockBack, 0, s.Item, a.Serial, 1f);
                    if (b == null) return;
                    a.LocalAi[1] = b.Serial;
                    b.LocalAi[1] = tail.Serial;
                    tail.Ai[0] = b.Serial;
                    tail.Ai[1] = 1f;
                    tail.OriginalDamage = s.BaseDamage;
                }
            };
            d[RwItems.CentiwingStaff] = dragon;
            d[2551] = (u, h, s) =>
            {
                Minions.SpawnOnCursor(h, s.Item, s.Proj + u._nextSpider, s.BaseDamage, s.KnockBack);
                u._nextSpider = (u._nextSpider + 1) % 3;
            };
            // 哨兵从落点上方 24 px 以 15 下落；ai0 为首发延迟
            foreach (int i in new[] { 2366, 5119, 5463 })
            {
                int item = i;
                d[i] = (u, h, s) =>
                {
                    Vector2 at = Minions.PickSentryLandingSpot(h, s.Item);
                    Vector2 vel = new Vector2(0f, 15f);
                    if (item == 5463) { at.y = h.Owner.MouseWorld.y; vel = Vector2.zero; }
                    s.Ai0 = item == 5119 ? 90f : 0f;
                    s.From = at;
                    Proj p = u.Fire(h, s, vel);
                    if (p != null) p.OriginalDamage = s.BaseDamage;
                };
            }
            // 鞭子：ai1 为甩动幅度，三分之一概率反向放大
            foreach (int i in new[] { 5688, 4672, 5473, 5474, 5476, 5074, 4912, 4913, 4678, 4679 })
                d[i] = (u, h, s) =>
                {
                    float swing = 0.6f + 0.4f * Random.value;
                    if (Random.Range(0, 3) == 0) swing *= -2.5f;
                    s.Ai1 = swing;
                    u.Fire(h, s, s.Vel);
                };
            AddMeleeShots(d);
            return d;
        }

        private int _nextSpider;

        private bool CanUseProjectileItem(ItemDef d)
        {
            if (d.Shoot <= 0) return true;
            if ((d.Shoot == 15 || d.Shoot == 34) && PlayerStats.Of(_p).Wet) return false;
            if (d.FishingPole > 0 && Fishing.Fishing.Refused(_p)) return false;
            if (d.FishingPole > 0 && !Fishing.Fishing.PullBobbers(_p)) return false;
            ProjectileHost host = ProjectileHost.For(_p);
            if (OneAtATime.Contains(d.Shoot) && host.Count(d.Shoot) > 0) return false;
            if (MaxOut.TryGetValue(d.Shoot, out int max) && host.Count(d.Shoot) >= max) return false;
            if (d.Shoot == RwItems.Blowgun && Projectiles.Blowgun.Loaded(_p) == 0) return false;
            return true;
        }

        private bool _altUse;

        private static bool TargetsMinions(ItemDef d) => d.Shoot > 0 && (ProjDef.Get(d.Shoot)?.TargetingFeature ?? false);

        /// <summary>左键没按、光标不在界面上时新按下的右键算物品的右键用法；光标下有右键交互目标则让给交互。</summary>
        private bool AltPressed() =>
            !_control && !TerraInput.UiCapturesMouse && !PlayerStats.Of(_p).CCed && TerraInput.Pressed(TerraAction.Interact) && !RightClickTaken();

        private bool RightClickTaken()
        {
            if (UI.NpcUi.Hovered != null) return true;
            RoomCamera cam = _p.room.game.cameras[0];
            if (cam.room != _p.room) return false;
            Vector2 m = TerraInput.MouseRoom(cam);
            return RwPickup.Find(_p, m) != null || PipeInteract.FindUsable(_p, m) != null || Stations.Hovering(_p, m) || Progression.FpOverseers.RightClickDeploys(_p, m);
        }

        private bool TryMinionAltUse(ItemDef held)
        {
            if (held == null || _itemAnimation != 0 || held.UseStyle == 0 || !TargetsMinions(held) || !AltPressed()) return false;
            TerraInput.Consume(TerraAction.Interact);
            Start(held);
            _altUse = true;
            _itemTime = held.UseTime;
            Minions.AimAtCursor(ProjectileHost.For(_p));
            return true;
        }

        private void ApplyReuseDelay()
        {
            _itemAnimation = _itemTime = _itemAnimationMax = _reuseDelay;
            _reuseDelay = 0;
        }

        /// <summary>不起手、不耗魔、无音效，光标视为玩家中心（随从重召用）。</summary>
        internal void SilentlyShootItem(PlayerInventory inv, ItemDef d)
        {
            ItemDef def = _def;
            PlayerInventory was = _inv;
            Vector2 mouse = _mouse;
            int time = _itemTime, dir = _dir;
            float rot = _itemRotation;
            _def = d;
            _inv = inv;
            _mouse = Center;
            Shoot();
            _def = def;
            _inv = was;
            _mouse = mouse;
            _itemTime = time;
            _dir = dir;
            _itemRotation = rot;
        }

        private void Shoot()
        {
            ItemDef d = _def;
            Vector2 aim = _mouse - Center;
            aim = aim.sqrMagnitude < 1e-4f ? new Vector2(_dir, 0f) : aim.normalized;
            if (d.Type != 723) _dir = aim.x > 0f ? 1 : -1;
            _itemRotation = Mathf.Atan2(aim.y * _dir, aim.x * _dir);
            ProjDef pd = ProjDef.Get(d.Shoot);
            if (pd == null || pd.AiStyle == 161)
            {
                ShootStab(aim);
                return;
            }
            _itemTime = d.UseTime;
            if (pd.AiStyle == 7)
            {
                Grapples.TryShoot(this, d);
                return;
            }
            PlayerStats st = PlayerStats.Of(_p);
            int proj = d.Shoot, damage = st.WeaponDamage(d);
            float speed = d.ShootSpeed, kb = d.KnockBack;
            if (d.Melee && !pd.NoMeleeSpeedScaling) speed /= st.MeleeSpeed;
            ItemStack ammo = null;
            if (d.UseAmmo > 0)
            {
                ammo = Ammo.Find(_inv, d.UseAmmo);
                if (ammo == null) return;
                Ammo.Pick(d, ammo.Def, st, ref proj, ref speed, ref damage, ref kb);
            }
            if (d.Type == 1265 && proj == 14) proj = 242;
            kb = st.WeaponKnockback(d, kb);
            if (proj == 1 && d.Type == 120) proj = 2;
            if (d.Type == 682) proj = 117;
            if (d.Type == 5117) proj = 968;
            if (ProjDef.Get(proj) == null) return;
            var shot = new Shot { Item = d, Proj = proj, Damage = damage, BaseDamage = d.Damage, KnockBack = kb, Speed = speed };
            ProjectileHost host = ProjectileHost.For(_p);
            ProjDef shotDef = ProjDef.Get(proj);
            if (ByItem.TryGetValue(d.Type, out ShotHandler handler) || shotDef.Minion || shotDef.Sentry)
            {
                shot.From = Center;
                Vector2 v = _mouse - shot.From;
                shot.Vel = (v.sqrMagnitude < 1e-4f ? new Vector2(_dir, 0f) : v.normalized) * speed;
                if (d.UseStyle == 5 || d.UseStyle == 13) _itemRotation = Mathf.Atan2(shot.Vel.y * _dir, shot.Vel.x * _dir);
                if (handler != null) handler(this, host, shot);
                else Minions.SpawnOnCursor(host, d, proj, d.Damage, kb);
            }
            else ShootVanilla(host, shot);
            if (ammo != null && Ammo.Consumes(d, ammo.Def, st, _itemAnimation - 1, _itemAnimationMax))
            {
                Ammo.ConsumeOne(_inv, ammo);
                AutoTest.Runner.Trace($"ammo {ammo.Type} used, {Ammo.Count(_inv, d.UseAmmo)} left");
            }
            if (d.Consumable && _inv.Held?.Type == d.Type)
            {
                bool use = !(d.Ranged && ((st.Flag("ammoCost80") && Random.Range(0, 5) == 0) || (st.Flag("ammoCost75") && Random.Range(0, 4) == 0)));
                if (use)
                {
                    _inv.ConsumeHeld();
                    if (_inv.Held?.Type != d.Type) _itemTime = _itemAnimation;
                }
            }
        }

        private Proj Fire(ProjectileHost host, Shot s, Vector2 vel)
        {
            return host.Spawn(s.Proj, s.From, vel, s.Damage, s.KnockBack, 0, s.Item, s.Ai0, s.Ai1, s.Ai2);
        }

        private void ShootStab(Vector2 aim)
        {
            _stabType = _def.Shoot;
            _stabDef = _def;
            _stabVel = aim * _def.ShootSpeed;
            _stabAi = 0f;
            _itemTime = _def.UseTime;
        }
    }
}
