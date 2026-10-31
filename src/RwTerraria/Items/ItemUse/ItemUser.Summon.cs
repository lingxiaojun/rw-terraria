using RwTerraria.Bosses;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // Boss 召唤物品：能召唤时才开始使用，用出即消耗并召唤。
    internal sealed partial class ItemUser
    {
        private float _summonHintAt = -10f;

        private bool CanSummon(ItemDef d)
        {
            if (!BossDirector.IsSummonItem(d.Type) || BossDirector.CanSummon(_p, d.Type)) return true;
            // 禁区或条件不满足才提示（Boss 已在场时默默用不出）；按住时每帧都会再判，提示限频
            string hint = BossDirector.SummonRefusal(_p, d.Type);
            if (hint != null && Time.unscaledTime - _summonHintAt > 3f)
            {
                _summonHintAt = Time.unscaledTime;
                UI.TerraChat.Add(Core.Lang.Get(hint), new Color(0.8f, 0.8f, 0.8f));
            }
            return false;
        }

        private void SummonSound(int item)
        {
            Vector2 at = ToRoom(Center);
            switch (item)
            {
                case 1133: Audio.TerraSound.Play(Audio.TerraSoundID.ItemN(173), _p.room, at); break;
                case 560:
                    Audio.TerraSound.Play(Audio.TerraSoundID.Roar, _p.room, at, 0);
                    break;
            }
        }

        private bool UseSummon(PlayerInventory inv)
        {
            if (!BossDirector.IsSummonItem(_def.Type)) return false;
            _itemTime = _def.UseTime;
            if (BossDirector.Summon(_p, _def.Type))
            {
                inv.ConsumeHeld();
                SummonSound(_def.Type);
            }
            AutoTest.Runner.Trace($"summon item {_def.Type} used in {_p.room?.abstractRoom.name}");
            return true;
        }
    }
}
