using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 发射：按物品与弹药定弹幕、速度、伤害、击退。
    internal sealed partial class ItemUser
    {
        private static readonly HashSet<int> OneAtATime = new HashSet<int> { 6, 52, RwItems.MirosShears };

        internal sealed class Shot
        {
            internal ItemDef Item;
            internal int Proj, Damage, BaseDamage;
            internal float KnockBack, Speed;
            internal Vector2 From, Vel;
            internal float Ai1;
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
            host.Spawn(RwItems.SpiderGland, c, Proj.SafeNormalize(_mouse - c, Vector2.zero) * 10f, 25, 2f, ItemDef.Get(RwItems.SpiderGland));
        }

        private static readonly Dictionary<int, ShotHandler> ByItem = BuildShotCases();

        private static Dictionary<int, ShotHandler> BuildShotCases()
        {
            var d = new Dictionary<int, ShotHandler>();
            foreach (int i in new[] { 1309, 4281 })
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
                    Proj a = h.Spawn(s.Proj + 1, s.From, s.Vel, s.BaseDamage, s.KnockBack, s.Item, tail.Ai[0], 1f);
                    if (a == null) return;
                    Proj b = h.Spawn(s.Proj + 2, s.From, s.Vel, s.BaseDamage, s.KnockBack, s.Item, a.Serial, 1f);
                    if (b == null) return;
                    a.LocalAi[1] = b.Serial;
                    b.LocalAi[1] = tail.Serial;
                    tail.Ai[0] = b.Serial;
                    tail.Ai[1] = 1f;
                    tail.OriginalDamage = s.BaseDamage;
                }
            };
            d[RwItems.CentiwingStaff] = dragon;
            d[RwItems.SpiderSwarmStaff] = (u, h, s) =>
            {
                for (int k = 0; k < 3; k++) Minions.SpawnOnCursor(h, s.Item, s.Proj, s.BaseDamage, s.KnockBack);
            };
            d[2551] = (u, h, s) =>
            {
                Minions.SpawnOnCursor(h, s.Item, s.Proj + u._nextSpider, s.BaseDamage, s.KnockBack);
                u._nextSpider = (u._nextSpider + 1) % 3;
            };
            foreach (int i in new[] { 5473, 5476, 5074, RwItems.KelpWhip })
                d[i] = (u, h, s) =>
                {
                    float swing = 0.6f + 0.4f * Random.value;
                    if (Random.Range(0, 3) == 0) swing *= -2.5f;
                    s.Ai1 = swing;
                    u.Fire(h, s);
                };
            AddMeleeShots(d);
            return d;
        }

        private int _nextSpider;

        private bool CanUseProjectileItem(ItemDef d)
        {
            if (d.Shoot <= 0) return true;
            if (d.FishingPole > 0 && Fishing.Fishing.Refused(_p)) return false;
            if (d.FishingPole > 0 && !Fishing.Fishing.PullBobbers(_p)) return false;
            ProjectileHost host = ProjectileHost.For(_p);
            if (OneAtATime.Contains(d.Shoot) && host.Count(d.Shoot) > 0) return false;
            if (d.Shoot == RwItems.LeviathanMaw && !Projectiles.LeviathanMaw.Spot(_p.room, TerraInput.MouseRoom(_p.room.game.cameras[0]), out _, out _)) return false;
            return true;
        }

        private bool _altUse;

        private static bool TargetsMinions(ItemDef d) => d.Shoot > 0 && (ProjDef.Get(d.Shoot)?.TargetingFeature ?? false);

        private bool AltPressed() =>
            !_control && !TerraInput.UiCapturesMouse && !PlayerStats.Of(_p).CCed && PlayerStats.Of(_p).CanUseItems && TerraInput.Pressed(TerraAction.Interact) && !RightClickTaken();

        private bool RightClickTaken()
        {
            if (UI.NpcUi.Hovered != null) return true;
            RoomCamera cam = _p.room.game.cameras[0];
            if (cam.room != _p.room) return false;
            Vector2 m = TerraInput.MouseRoom(cam);
            return RwPickup.TakesRightClick(_p, m) || Riding.TakesRightClick(_p, m) || PipeInteract.FindUsable(_p, m) != null || Stations.Hovering(_p, m) || Progression.FpOverseers.RightClickDeploys(_p, m);
        }

        private void TryLunge(ItemDef held)
        {
            TerraBody body = TerraBody.Of(_p);
            if (body == null || held?.Type != RwItems.SpiderFangDagger || _itemAnimation != 0 || !AltPressed()) return;
            PlayerStats st = PlayerStats.Of(_p);
            if (body.Lunge(_mouse - Center, Mathf.RoundToInt(held.Damage * 3 * st.MeleeDamage), held.KnockBack, st.MeleeCrit)) TerraInput.Consume(TerraAction.Interact);
        }

        private bool TrySlam(ItemDef held, bool alt)
        {
            PlayerStats st = PlayerStats.Of(_p);
            int dir = _mouse.x < Center.x ? -1 : 1;
            return TerraBody.Of(_p)?.Slam(st.WeaponDamage(held), st.WeaponKnockback(held, held.KnockBack), st.MeleeCrit, dir, alt) == true;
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
            _delaying = true;
        }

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
            if (PlayerInventory.IsCoin(d.Type)) return;
            Vector2 aim = _mouse - Center;
            aim = aim.sqrMagnitude < 1e-4f ? new Vector2(_dir, 0f) : aim.normalized;
            _dir = aim.x > 0f ? 1 : -1;
            _itemRotation = Mathf.Atan2(aim.y * _dir, aim.x * _dir);
            ProjDef pd = ProjDef.Get(d.Shoot);
            if (pd == null) return;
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
            kb = st.WeaponKnockback(d, kb);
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
            if (ammo != null && Ammo.Consumes(d, ammo.Def, st, proj, _itemAnimation, _itemAnimationMax))
            {
                Ammo.ConsumeOne(_inv, ammo);
            }
            if (d.Consumable && _inv.Held?.Type == d.Type && !(d.Ranged && Ammo.CostSaved(st)))
            {
                _inv.ConsumeHeld();
                if (_inv.Held?.Type != d.Type) _itemTime = _itemAnimation;
            }
        }

        private void Fire(ProjectileHost host, Shot s) => host.Spawn(s.Proj, s.From, s.Vel, s.Damage, s.KnockBack, s.Item, 0f, s.Ai1);
    }
}
