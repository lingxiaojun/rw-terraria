using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace RwTerraria.Items
{
    // 哨子：泰拉里没有跟随的朋友，只放哨声；背包里右键换吹法。
    public abstract class WhistleItem(float pitch) : RwItem
    {
        protected abstract int Next { get; }

        public override bool? UseItem(Player player)
        {
            SoundEngine.PlaySound(new SoundStyle("RwTerraria/Assets/Sounds/whistle") { Pitch = pitch }, player.Center);
            return true;
        }

        public override void Load()
        {
            if (this is Whistle) On_ItemSlot.RightClick_ItemArray_int_int += (orig, inv, context, slot) =>
            {
                if (context == 0 && inv[slot].ModItem is WhistleItem w && Main.mouseRight && Main.mouseRightRelease && Main.LocalPlayer.itemAnimation == 0)
                {
                    inv[slot].ChangeItemType(w.Next);
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    Main.stackSplit = 30;
                    Main.mouseRightRelease = false;
                }
                else orig(inv, context, slot);
            };
        }

        public override bool CanRightClick() => true;
    }

    public class Whistle() : WhistleItem(0f)
    {
        protected override int Next => ModContent.ItemType<WhistleGather>();
    }

    public class WhistleGather() : WhistleItem(0.3f)
    {
        protected override int Next => ModContent.ItemType<WhistleDismiss>();
    }

    public class WhistleDismiss() : WhistleItem(-0.3f)
    {
        protected override int Next => ModContent.ItemType<Whistle>();
    }
}
