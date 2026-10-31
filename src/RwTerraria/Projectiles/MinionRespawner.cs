using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Projectiles
{
    /// <summary>死亡时记下每只由物品召出的随从（物品类型与前缀），死亡重生后在背包前 50 格找同样的物品。</summary>
    internal static class MinionRespawner
    {
        private struct Info
        {
            internal int Item, Prefix;
        }

        private static readonly List<Info> Pending = new List<Info>();
        private static RainWorldGame _diedIn;
        private static bool _armed;

        private static bool Tracked(int proj) => !Ai121StardustDragon.IsDragon(proj) || proj == Ai121StardustDragon.HeadOf(proj) + 1;

        internal static void Collect(ProjectileHost host)
        {
            var list = new List<Info>();
            foreach (Proj p in host.All)
                if (p.Active && p.Def.Minion && p.Item != null && Tracked(p.Type)) list.Add(new Info { Item = p.Item.Type, Prefix = p.Item.Prefix });
            if (list.Count == 0) return;
            Pending.Clear();
            Pending.AddRange(list);
            _diedIn = host.Player.room?.game;
            _armed = false;
            AutoTest.Runner.Trace($"minion respawner: collected {list.Count}");
        }

        internal static void Arm() => _armed = Pending.Count > 0;

        internal static void TryRestore(ProjectileHost host)
        {
            if (Pending.Count == 0) return;
            Player pl = host.Player;
            RainWorldGame game = pl.room?.game;
            if (game == null || game == _diedIn || pl.dead) return;
            if (!_armed) { Pending.Clear(); return; }
            _armed = false;
            PlayerInventory inv = PlayerInventory.For(pl);
            int n = 0;
            foreach (Info m in Pending)
            {
                ItemStack st = Find(inv, m);
                if (st == null) continue;
                ItemDef d = st.Def;
                if (d.BuffType > 0) PlayerBuffs.For(pl).Add(d.BuffType, d.BuffTime == 0 ? 3600 : d.BuffTime);
                ItemUser.For(pl).SilentlyShootItem(inv, d);
                n++;
            }
            Pending.Clear();
            AutoTest.Runner.Trace($"minion respawner: restored {n}");
        }

        private static ItemStack Find(PlayerInventory inv, Info m)
        {
            for (int i = 0; i < PlayerInventory.MainSlots; i++)
            {
                ItemStack st = inv.Slots[i];
                if (st != null && st.Stack > 0 && st.Type == m.Item && st.Prefix == m.Prefix) return st;
            }
            return null;
        }
    }
}
