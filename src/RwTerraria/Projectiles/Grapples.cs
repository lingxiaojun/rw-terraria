using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>钩爪发射规则：飞行中的钩子数 ≥ max(1, maxFlying - 已钩住数) 时不能再发。</summary>
    internal sealed class GrappleSpec
    {
        internal int Proj, AltProj, MaxFlying = 3, MaxOut = 999, MaxLatched = 3;
        internal float Reach = 300f, Retract = 11f, Pull = 11f, ChainStart, ChainStep, ChainStop = 25f;
        internal string Chain = "Images/Chain";
        internal bool Hold, Rope;

        private static Dictionary<int, GrappleSpec> _byProj;

        internal static GrappleSpec ForProj(int proj)
        {
            if (_byProj == null) Load();
            return _byProj.TryGetValue(proj, out GrappleSpec s) ? s : null;
        }

        internal static bool IsHook(ItemDef d) => d != null && d.Shoot > 0 && ProjDef.Get(d.Shoot)?.AiStyle == 7;

        private static void Load()
        {
            _byProj = new Dictionary<int, GrappleSpec>();
            Dictionary<string, object> d = ContentDb.Read("base/items/hooks.json");
            if (d == null) return;
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (!int.TryParse(kv.Key, out int item) || !(kv.Value is Dictionary<string, object> o)) continue;
                ItemDef def = ItemDef.Get(item);
                if (def == null || def.Shoot <= 0) continue;
                var s = new GrappleSpec
                {
                    Proj = def.Shoot,
                    Reach = ContentDb.Float(o, "reach", 300f),
                    Retract = ContentDb.Float(o, "retract", 11f),
                    Pull = ContentDb.Float(o, "pull", 11f),
                    MaxFlying = ContentDb.Int(o, "maxFlying", 3),
                    MaxOut = ContentDb.Int(o, "maxOut", 999),
                    MaxLatched = ContentDb.Int(o, "maxLatched", 3),
                    Chain = ContentDb.Str(o, "chain", "Images/Chain"),
                    ChainStart = ContentDb.Float(o, "chainStart", 0f),
                    ChainStep = ContentDb.Float(o, "chainStep", 0f),
                    ChainStop = ContentDb.Float(o, "chainStop", 25f),
                    Hold = ContentDb.Bool(o, "hold"),
                    Rope = ContentDb.Bool(o, "rope"),
                    AltProj = ContentDb.Int(o, "altProj", 0),
                };
                _byProj[s.Proj] = s;
                if (s.AltProj <= 0) continue;
                var alt = (GrappleSpec)s.MemberwiseClone();
                alt.Chain = ContentDb.Str(o, "altChain", s.Chain);
                _byProj[s.AltProj] = alt;
            }
        }
    }

    internal static class Grapples
    {
        internal static ItemDef QuickItem(PlayerInventory inv)
        {
            if (GrappleSpec.IsHook(inv.Hook?.Def)) return inv.Hook.Def;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
                if (GrappleSpec.IsHook(inv.Slots[i]?.Def)) return inv.Slots[i].Def;
            return null;
        }

        internal static bool TryShoot(ItemUser owner, ItemDef item, bool quick = false)
        {
            ProjectileHost host = ProjectileHost.For(owner.Player);
            GrappleSpec spec = GrappleSpec.ForProj(item.Shoot);
            if (spec != null && spec.Rope)
            {
                Proj first = null;
                int count = 0;
                foreach (Proj h in host.All)
                {
                    if (!h.Active || h.Def.AiStyle != 7) continue;
                    if (h.Type != item.Shoot) { h.Kill(); continue; }
                    if (h.Ai[0] == 1f) { h.Kill(); continue; }
                    if (h.Ai[0] == 0f) return false;
                    count++;
                    if (first == null || h.Serial < first.Serial) first = h;
                }
                if (count >= spec.MaxLatched)
                {
                    first.Ai[0] = 1f;
                    return true;
                }
            }
            int flying = 0, latched = 0, type = item.Shoot;
            Proj oldest = null;
            foreach (Proj p in host.All)
            {
                if (!p.Active || p.Def.AiStyle != 7) continue;
                if (!(spec?.Rope ?? false) && GrappleSpec.ForProj(p.Type)?.Rope == true) { p.Kill(); continue; }
                if (spec != null && spec.AltProj > 0 && p.Type == item.Shoot) type = spec.AltProj;
                if (p.Ai[0] == 2f) latched++; else flying++;
                if (oldest == null || p.TimeLeft < oldest.TimeLeft) oldest = p;
            }
            int maxFlying = Mathf.Max(1, (spec?.MaxFlying ?? 3) - latched);
            if (flying >= maxFlying) return false;
            if (oldest != null && latched + flying >= (spec?.MaxOut ?? 999)) oldest.Kill();
            Vector2 aim = owner.MouseWorld - owner.Center;
            aim = aim.sqrMagnitude < 1e-4f ? new Vector2(owner.Direction, 0f) : aim.normalized;
            if (quick) Audio.TerraSound.Play(item.UseSound, owner.Player.room, host.ToRoom(owner.TopLeft));
            host.Spawn(type, owner.Center, aim * item.ShootSpeed, 0, item.KnockBack, 0, item);
            return true;
        }

        internal static bool Latched(Player p, out Vector2 target, out float pull) => Latched(p, out target, out pull, out _);

        internal static bool Latched(Player p, out Vector2 target, out float pull, out bool hold)
        {
            target = Vector2.zero;
            pull = 11f;
            hold = false;
            if (!ProjectileHost.TryGet(p, out ProjectileHost host) || host.Player.room == null) return false;
            int n = 0;
            Proj first = null;
            foreach (Proj h in host.All)
            {
                if (!h.Active || h.Def.AiStyle != 7 || h.Ai[0] != 2f || h.Room != p.room) continue;
                target += h.Center;
                n++;
                if (first == null) first = h;
            }
            if (n == 0) return false;
            target /= n;
            GrappleSpec spec = GrappleSpec.ForProj(first.Type);
            pull = spec?.Pull ?? 11f;
            hold = spec != null && spec.Hold;
            return true;
        }

        internal static void ReleaseAll(Player p)
        {
            if (!ProjectileHost.TryGet(p, out ProjectileHost host)) return;
            foreach (Proj h in host.All)
                if (h.Active && h.Def.AiStyle == 7) h.Kill();
        }
    }
}
