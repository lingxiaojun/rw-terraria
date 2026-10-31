using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>宠物与照明宠物：宠物栏与照明栏里的物品在没有其增益时补上增益。</summary>
    internal static class Pets
    {
        private const int SlotFrames = 3600, BuffFrames = 18000;
        private static Dictionary<int, int> _projOf;
        private static HashSet<int> _lightProjs;

        private static bool IsPet(ProjDef d) => d != null && (d.Pet && !d.Minion || IsLightProj(d.Type));

        internal static bool IsPetProj(ProjDef d) => IsPet(d);

        private static bool IsLightProj(int type)
        {
            if (_lightProjs == null)
            {
                _lightProjs = new HashSet<int>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.BuffType > 0 && d.Shoot > 0 && EquipData.Buff(d.BuffType)?.LightPet == true) _lightProjs.Add(d.Shoot);
            }
            return _lightProjs.Contains(type);
        }

        private static bool IsPetBuff(int buff)
        {
            EquipData.BuffDef b = EquipData.Buff(buff);
            return b != null && (b.VanityPet || b.LightPet);
        }

        private static int ProjOf(int buff)
        {
            if (_projOf == null)
            {
                _projOf = new Dictionary<int, int>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.BuffType > 0 && d.Shoot > 0 && IsPet(ProjDef.Get(d.Shoot)) && IsPetBuff(d.BuffType)) _projOf[d.BuffType] = d.Shoot;
            }
            return _projOf.TryGetValue(buff, out int t) ? t : 0;
        }

        internal static void Upkeep(ProjectileHost host)
        {
            PlayerBuffs buffs = PlayerBuffs.For(host.Player);
            PlayerInventory inv = PlayerInventory.For(host.Player);
            FromSlot(host, buffs, inv.Misc[PlayerInventory.MiscPet]);
            FromSlot(host, buffs, inv.Misc[PlayerInventory.MiscLight]);

            var alive = new HashSet<int>();
            foreach (PlayerBuffs.Buff b in buffs.Active)
            {
                int proj = ProjOf(b.Type);
                if (proj == 0) continue;
                b.Time = BuffFrames;
                alive.Add(proj);
                if (Owns(host, proj)) continue;
                host.Spawn(proj, host.OwnerBody.Center, Vector2.zero, 0, 0f, 0, null);
                AutoTest.Runner.Trace($"pet {proj} summoned by buff {b.Type}");
            }
            var seen = new HashSet<int>();
            for (int i = host.All.Count - 1; i >= 0; i--)
            {
                Proj p = host.All[i];
                if (!p.Active || !IsPet(p.Def)) continue;
                if (alive.Contains(p.Type) && seen.Add(p.Type)) p.TimeLeft = 2;
                else p.Kill();
            }
        }

        private static void FromSlot(ProjectileHost host, PlayerBuffs buffs, ItemStack s)
        {
            ItemDef d = s?.Def;
            if (d == null || d.BuffType < 1 || !IsPetBuff(d.BuffType) || buffs.Has(d.BuffType)) return;
            buffs.Add(d.BuffType, SlotFrames);
            Player p = host.Player;
            if (d.UseSound != null && p.room != null) Audio.TerraSound.Play(d.UseSound, p.room, p.mainBodyChunk.pos);
        }

        private static bool Owns(ProjectileHost host, int type)
        {
            foreach (Proj p in host.All)
                if (p.Active && p.Type == type) return true;
            return false;
        }
    }
}
