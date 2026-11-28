using System;
using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>召唤物品的增益与随从共存亡：有随从时保持，没有随从即移除，增益被取消则随从消失。</summary>
    internal static class Minions
    {
        private const int BuffFrames = 18000;
        private static Dictionary<int, int> _buffOf;

        internal static int BuffOf(int projType)
        {
            if (_buffOf == null)
            {
                _buffOf = new Dictionary<int, int>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.BuffType > 0 && d.Shoot > 0 && ProjDef.Get(d.Shoot)?.Minion == true) _buffOf[d.Shoot] = d.BuffType;
                for (int t = 1; t <= 3; t++) _buffOf[Items.RwItems.CentiwingMinion + t] = Items.RwItems.CentiwingStaff;
            }
            return _buffOf.TryGetValue(projType, out int b) ? b : 0;
        }

        internal static void OnUseStart(ProjectileHost host, ItemDef item)
        {
            ProjDef def = item.Shoot > 0 ? ProjDef.Get(item.Shoot) : null;
            if (def == null || !def.Minion) return;
            FreeUpMinions(host, item);
            if (item.BuffType > 0) PlayerBuffs.For(host.Player).Add(item.BuffType, Mathf.Max(1, item.BuffTime));
        }

        private static void FreeUpMinions(ProjectileHost host, ItemDef item)
        {
            if (ProjDef.Get(item.Shoot)?.Sacrificable == true)
            {
                var list = new List<Proj>();
                float used = 0f;
                foreach (Proj p in host.All)
                {
                    if (!p.Active || !p.Def.Minion) continue;
                    int k = 0;
                    while (k < list.Count && list[k].Def.MinionSlots <= p.Def.MinionSlots) k++;
                    list.Insert(k, p);
                    used += p.Def.MinionSlots;
                }
                Proj nearTail = null;
                foreach (Proj p in list)
                    if (Ai121StardustDragon.IsBody(p.Type) && Ai121StardustDragon.IsTail(host.BySerial((int)p.LocalAi[1])?.Type ?? 0)) nearTail = p;
                list.RemoveAll(p => Ai121StardustDragon.IsBody(p.Type));
                if (nearTail != null)
                {
                    list.Add(nearTail);
                    Proj ahead = host.BySerial((int)nearTail.Ai[0]);
                    if (ahead != null) list.Add(ahead);
                }
                const float need = 1f;
                float freed = 0f;
                int max = PlayerStats.Of(host.Player).MaxMinions;
                foreach (Proj p in list)
                {
                    if (!(used - freed > max - need)) break;
                    if (Ai121StardustDragon.IsHead(p.Type) || Ai121StardustDragon.IsTail(p.Type)) continue;
                    freed += p.Def.MinionSlots;
                    Ai121StardustDragon.Unlink(p);
                    p.Kill();
                }
                return;
            }
            foreach (Proj p in host.All)
                if (p.Active && p.Type == item.Shoot) p.Kill();
        }

        internal static Proj SpawnOnCursor(ProjectileHost host, ItemDef item, int type, int originalDamage, float knockBack, Vector2 offset = default, Vector2 velocity = default)
        {
            Vector2 at = ClampToRoom(host, host.Owner.LimitToReach(host.Owner.MouseWorld + offset));
            Proj p = host.Spawn(type, at, velocity, originalDamage, knockBack, item);
            if (p != null) p.OriginalDamage = originalDamage;
            return p;
        }

        private static Vector2 ClampToRoom(ProjectileHost host, Vector2 at)
        {
            Rect b = host.RoomBounds;
            return new Vector2(Mathf.Clamp(at.x, 0f, b.xMax - 200f), Mathf.Clamp(at.y, 0f, b.yMax - 200f));
        }

        internal static void Upkeep(ProjectileHost host)
        {
            PlayerBuffs buffs = PlayerBuffs.For(host.Player);
            int max = PlayerStats.Of(host.Player).MaxMinions;
            float used = 0f;
            int pos = 0;
            foreach (Proj p in host.All)
            {
                if (!p.Active || !p.Def.Minion) continue;
                int buff = BuffOf(p.Type);
                if (buff > 0 && !buffs.Has(buff)) { p.Kill(); continue; }
                p.MinionPos = pos;
                if (!Ai121StardustDragon.IsHead(p.Type) && !Ai121StardustDragon.IsTail(p.Type))
                {
                    if (used + p.Def.MinionSlots > max)
                    {
                        Ai121StardustDragon.Unlink(p);
                        p.Kill();
                        continue;
                    }
                    used += p.Def.MinionSlots;
                    pos++;
                }
                if (buff > 0)
                {
                    buffs.Add(buff, BuffFrames);
                    p.TimeLeft = Mathf.Max(2, p.MaxUpdates + 1);
                }
            }
            foreach (KeyValuePair<int, int> kv in _buffOf ?? new Dictionary<int, int>())
                if (buffs.Has(kv.Value) && !AnyWithBuff(host, kv.Value)) buffs.Remove(kv.Value);
        }

        private static bool AnyWithBuff(ProjectileHost host, int buff)
        {
            foreach (Proj p in host.All)
                if (p.Active && p.Def.Minion && BuffOf(p.Type) == buff) return true;
            return false;
        }

        internal static void Relocate(ProjectileHost host, Proj p, Room room)
        {
            p.Room = room;
            p.Center = host.OwnerBody.Center + new Vector2(0f, -30f);
            p.Velocity = Vector2.zero;
            p.LocalImmune.Clear();
            for (int i = 0; i < p.OldPos.Length; i++) p.OldPos[i] = p.Position;
        }

        internal static Vector2 Center(ProjectileHost host, Creature c) => host.CreatureRect(c).center;

        internal static Creature FindTarget(Proj p, float range, bool needLine = false, bool respectOwnerTarget = true, Func<Creature, Creature, bool> eliminate = null)
        {
            ProjectileHost host = p.Host;
            if (respectOwnerTarget && host.Chaseable(host.MinionTarget) && IsInRangeOfMeOrMyOwner(p, host.MinionTarget, range, out _, out _, out _)) return host.MinionTarget;
            Creature best = null;
            float limit = range, bestMe = range, bestOwner = range;
            foreach (Creature c in Items.ItemUser.Targets(p.Room))
            {
                if (!host.Chaseable(c) || !IsInRangeOfMeOrMyOwner(p, c, limit, out float dm, out float dp, out _)) continue;
                if (needLine && !CanHitWithOwnBody(p, c)) continue;
                if (eliminate != null && !eliminate(c, best)) continue;
                best = c;
                if (dm < bestMe) bestMe = dm;
                if (dp < bestOwner) bestOwner = dp;
                limit = Mathf.Max(bestMe, bestOwner);
            }
            return best;
        }

        internal static bool IsInRangeOfMeOrMyOwner(Proj p, Creature c, float max, out float me, out float owner, out bool closerIsMe)
        {
            Vector2 tc = Center(p.Host, c);
            me = Vector2.Distance(tc, p.Center);
            if (me < max && !CanHitWithOwnBody(p, c)) me = float.PositiveInfinity;
            owner = Vector2.Distance(tc, p.Host.OwnerBody.Center);
            if (owner < max && !CanHitWithMeleeWeapon(p, c)) owner = float.PositiveInfinity;
            closerIsMe = me < owner;
            return closerIsMe ? me <= max : owner <= max;
        }

        internal const float OwnerHitCheckDistance = 1000f;

        internal static bool CanHitWithOwnBody(Proj p, Creature c)
        {
            ProjectileHost host = p.Host;
            Rect r = host.CreatureRect(c);
            Vector2 tc = r.center;
            if (Vector2.Distance(p.Center, tc) > OwnerHitCheckDistance) return false;
            Vector2 front = p.Center + new Vector2(p.Direction * p.Width / 2f, 0f), up = p.Center + new Vector2(p.Direction * p.Width / 2f, -p.Height / 3f);
            return host.CanHitLine(p.Center, tc)
                || host.CanHitLine(up, tc + new Vector2(0f, -r.height / 3f))
                || host.CanHitLine(up, tc)
                || host.CanHitLine(front, tc + new Vector2(0f, r.height / 3f));
        }

        internal static bool CanHitWithMeleeWeapon(Proj p, Creature c)
        {
            ProjectileHost host = p.Host;
            Rect r = host.CreatureRect(c);
            Vector2 tc = r.center;
            if (Vector2.Distance(p.Center, tc) > OwnerHitCheckDistance) return false;
            var o = host.Owner;
            Vector2 oc = o.Center;
            float halfW = Core.TerraScale.PlayerW / 2f;
            Vector2 up = oc + new Vector2(o.Direction * halfW, -Core.TerraScale.PlayerH / 3f), front = oc + new Vector2(o.Direction * halfW, 0f);
            return host.CanHitLine(oc, tc)
                || host.CanHitLine(up, tc + new Vector2(0f, -r.height / 3f))
                || host.CanHitLine(up, tc)
                || host.CanHitLine(front, tc + new Vector2(0f, r.height / 3f));
        }

        internal static void GroupIndex(Proj p, out int index, out int total, Func<Proj, bool> counts = null)
        {
            index = total = 0;
            bool before = true;
            foreach (Proj o in p.Host.All)
            {
                if (o == p) before = false;
                if (!o.Active || o.Type != p.Type || (counts != null && !counts(o))) continue;
                if (before && o != p) index++;
                total++;
            }
        }

        internal static void AimAtCursor(ProjectileHost host)
        {
            Vector2 mouse = host.Owner.MouseWorld;
            Creature best = null;
            float bestD = float.MaxValue;
            foreach (Creature c in Items.ItemUser.Targets(host.Player.room))
            {
                if (!Targeting.CanBeChasedBy(c, host.Player.room, true)) continue;
                Rect r = host.CreatureRect(c);
                float d = Vector2.Distance(mouse, new Vector2(Mathf.Clamp(mouse.x, r.xMin, r.xMax), Mathf.Clamp(mouse.y, r.yMin, r.yMax)));
                if (d < bestD) { bestD = d; best = c; }
            }
            host.MinionTarget = host.MinionTarget == best ? null : best;
        }
    }
}
