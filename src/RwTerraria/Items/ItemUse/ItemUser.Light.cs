using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 玩家身上的光：手持火把（按火把颜色，水下熄灭，水下火把除外，偶尔冒火把粉尘）、头盔灯、光芒增益、发光饰品。
    internal sealed partial class ItemUser
    {
        private const int ShineBuff = 11;

        private Vector2 HeldTorchLocation(ItemDef d) => new Vector2(TerraScale.PlayerW * 0.5f + (Core.Textures.Size(d.Texture).x * 0.5f + 2f) * _dir, 24f);

        private bool HoldsTorch(ItemDef d, out int torch)
        {
            torch = d == null ? -1 : TerraLights.TorchOfItem(d.Type);
            return torch >= 0 && !_p.room.PointSubmerged(ToRoom(Center));
        }

        private void EmitLights(Room room)
        {
            ItemDef held = PlayerMount.For(_p).Def?.DontHoldItems == true ? null : _inv?.Held?.Def;
            if (HoldsTorch(held, out int torch))
            {
                Vector2 loc = _pos + (_itemAnimation > 0 && _def != null ? _itemLocation : HeldTorchLocation(held));
                Vector2 v = Velocity;
                if (Random.Range(0, _itemAnimation > 0 ? 7 : 30) == 0)
                {
                    TerraDust d = TileFeedback.For(room).NewDustDirect(loc + new Vector2(_dir == -1 ? -16f : 6f, -14f), 4, 4, TorchDust(torch), 0f, 0f, 100);
                    if (Random.Range(0, 3) != 0) d.NoGravity = true;
                    d.Velocity *= 0.3f;
                    d.Velocity.y -= 1.5f;
                }
                TerraLights.AddTorch(room, loc + new Vector2(12f * _dir + v.x, -14f + v.y), torch);
            }
            ArmorLights(room);
            if (PlayerBuffs.For(_p).Has(ShineBuff)) TerraLights.Add(room, Center, 0.8f, 0.95f, 1f);
            AccessoryLights(room);
        }

        private void AccessoryLights(Room room)
        {
            if (_inv == null) return;
            for (int i = 0; i < _inv.Accessories.Length; i++)
            {
                int type = _inv.Accessories[i]?.Type ?? 0;
                if (type != 5107 || !PlayerStats.AccessorySlotUsable(_p, i)) continue;
                TerraLights.Add(room, Center, 0.9f, 0.8f, 0.5f);
                TerraLights.Add(room, Center + Velocity * 6f, 0.9f, 0.8f, 0.5f);
                TerraLights.Add(room, _pos + new Vector2(0f, TerraScale.PlayerH * 0.5f), 0.9f, 0.8f, 0.5f);
                TerraLights.Add(room, _pos + new Vector2(TerraScale.PlayerW, TerraScale.PlayerH * 0.5f), 0.9f, 0.8f, 0.5f);
            }
        }

        private static readonly int[] TorchDusts = { 6, 59, 60, 61, 62, 63, 64, 65, 75, 135, 158, 169, 156, 234, 66, 242, 293, 294, 295, 296, 297, 298, 307, 310 };

        private static int TorchDust(int torch) => torch >= 0 && torch < TorchDusts.Length ? TorchDusts[torch] : 6;

        private void ArmorLights(Room room)
        {
            Vector3 h = Vector3.zero;
            switch (_inv?.Armor[0]?.Def?.HeadSlot ?? -1)
            {
                case 11: h = new Vector3(0.92f, 0.8f, 0.65f); break;
                case 285: h = new Vector3(1f, 0.88f, 0.73f); break;
            }
            if (h != Vector3.zero) TerraLights.Add(room, _pos + new Vector2(TerraScale.PlayerW * 0.5f + 8 * _dir, 2f), h.x, h.y, h.z);
        }
    }
}
