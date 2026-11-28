using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 玩家身上的光：头盔灯、黄蜥触角、光芒增益。
    internal sealed partial class ItemUser
    {
        private const int ShineBuff = 11, MiningHelmetSlot = 11;

        private void EmitLights(Room room)
        {
            if (_inv?.Held?.Type == BuildingItems.GelLantern) TerraLights.Add(room, Center + new Vector2(_dir * 10f, -5f), 1f, .75f, .42f);
            if (_inv?.Armor[0]?.Def?.HeadSlot == MiningHelmetSlot) TerraLights.Add(room, _pos + new Vector2(TerraScale.PlayerW * 0.5f + 8 * _dir, 2f), 0.92f, 0.8f, 0.65f);
            if (PlayerStats.Of(_p).Flag("lizardAntennae")) AntennaLight(room);
            if (PlayerBuffs.For(_p).Has(ShineBuff)) TerraLights.Add(room, Center, 0.8f, 0.95f, 1f);
        }

        private void AntennaLight(Room room)
        {
            Vector2 head = _pos + new Vector2(TerraScale.PlayerW * 0.5f, -4f);
            if (!PlayerStats.Of(_p).Flag("lizardSet"))
            {
                TerraLights.Add(room, head, 0.55f, 0.46f, 0.22f);
                return;
            }
            TerraLights.Add(room, head, 0.92f, 0.77f, 0.37f);
            TerraPlayerState s = TerraPlayerState.For(_p);
            if (s.HunterA != Vector2.zero)
                TerraLights.Add(room, head + new Vector2(s.HunterA.x, -s.HunterA.y) * 4f * TerraTiles.Tile, 0.6f * s.HunterHeat, 0.5f * s.HunterHeat, 0.25f * s.HunterHeat);
        }
    }
}
