using RwTerraria.Items;

namespace RwTerraria.UI
{
    internal static class CoinAnim
    {
        internal struct State
        {
            internal int Frame, FadeType;
            internal float YOffset, TextScale, TextFade, FadeScale;
        }

        private struct Entry
        {
            internal int Type, Stack, Text, Jump, Spin, Active, Hold, Fade;
        }

        private static readonly float[] FadeKeys = { 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };
        private static readonly float[] TextKeys = { 1f, 1.0107f, 1.0391f, 1.0791f, 1.125f, 1.1709f, 1.2109f, 1.2393f, 1.25f, 1.2393f, 1.2109f, 1.1709f, 1.125f, 1.0791f, 1.0391f, 1.0107f, 1f };
        private static readonly float[] JumpKeys = { 0f, 0.23748f, 0.43408f, 0.59366f, 0.72007f, 0.81717f, 0.88881f, 0.93885f, 0.97115f, 0.98955f,
            0.99793f, 1f, 1f, 1f, 0.99793f, 0.98955f, 0.97115f, 0.93885f, 0.88881f, 0.81717f, 0.72007f, 0.59366f, 0.43408f, 0.23748f, 0f };
        private const int Apex = 12, TriggerStart = 9, TriggerEnd = 13, HoldTime = 12, SpinStart = 9, SpinEnd = 13, DefenderMedal = 3817;
        private const float JumpScale = 10f;
        // 两次绘制之间可能推进好几帧，阈值不能取 2
        private const int SeenFrames = 10;

        private static readonly Entry[] Inventory = new Entry[PlayerInventory.TotalSlots], Chest = new Entry[Chests.Slots], Savings = new Entry[4];

        private static bool IsCoin(int type) => type >= 71 && type <= 74;

        private static bool TryEntry(int id, out Entry[] arr, out int i)
        {
            arr = id < PlayerInventory.TotalSlots ? Inventory : InventorySlots.ChestIndex(id) >= 0 ? Chest : null;
            i = arr == Inventory ? id : InventorySlots.ChestIndex(id);
            return arr != null;
        }

        internal static void Step()
        {
            for (int i = 0; i < Inventory.Length; i++) Step(ref Inventory[i]);
            for (int i = 0; i < Chest.Length; i++) Step(ref Chest[i]);
            for (int i = 0; i < Savings.Length; i++) Step(ref Savings[i]);
        }

        internal static State Saving(int slot, int count) => Update(ref Savings[slot], 71 + slot, count);

        internal static void Force(int id, ItemStack s)
        {
            if (!TryEntry(id, out Entry[] arr, out int i)) return;
            arr[i] = new Entry { Type = s?.Type ?? 0, Stack = s?.Stack ?? 0, Active = arr[i].Active };
        }

        internal static void ForceChest(ItemStack[] items)
        {
            for (int i = 0; i < Chest.Length && i < items.Length; i++) Chest[i] = new Entry { Type = items[i]?.Type ?? 0, Stack = items[i]?.Stack ?? 0, Active = Chest[i].Active };
        }

        internal static State Of(int id, ItemStack s)
        {
            if (!TryEntry(id, out Entry[] arr, out int i)) return new State { TextScale = 1f, TextFade = -1f, FadeScale = 1f };
            return Update(ref arr[i], s?.Type ?? 0, s?.Stack ?? 0);
        }

        private static State Update(ref Entry e, int type, int stack)
        {
            if (e.Type != type || e.Active == 0)
            {
                bool reset = !(type != 0 && e.Fade == type && e.Active != 0);
                e.Fade = type == 0 && e.Active != 0 && IsCoin(e.Type) ? e.Type : 0;
                if (e.Fade != 0) reset = false;
                e.Type = type;
                if (e.Active == 0) e.Stack = stack;
                if (reset) e.Text = e.Jump = e.Hold = e.Spin = 0;
            }
            e.Active = SeenFrames;
            if (IsCoin(e.Type) || e.Type == DefenderMedal || e.Fade != 0)
            {
                if (e.Stack != stack)
                {
                    e.Stack = stack;
                    if (e.Text == 0) e.Text = TextKeys.Length - 1;
                }
                if (e.Text >= TriggerStart && e.Text <= TriggerEnd)
                {
                    e.Hold = HoldTime;
                    if (e.Jump == 0) e.Jump = JumpKeys.Length - 1;
                }
            }
            var st = new State { TextScale = TextKeys[e.Text], YOffset = JumpKeys[e.Jump] * JumpScale, Frame = e.Spin / 2, FadeType = e.Fade, FadeScale = 1f, TextFade = -1f };
            float fade = e.Text > 0 || e.Jump >= Apex || e.Jump >= FadeKeys.Length ? 1f : FadeKeys[e.Jump];
            if (e.Fade != 0) st.TextFade = st.FadeScale = fade;
            else if (e.Stack == 1 && (e.Text > 0 || e.Jump != 0)) st.TextFade = fade;
            return st;
        }

        private static void Step(ref Entry e)
        {
            if (e.Active > 0) e.Active--;
            if (e.Fade > 0 && e.Jump == 0 && e.Text == 0) e.Fade = 0;
            if (e.Text > 0) e.Text--;
            if (e.Hold > 0) e.Hold--;
            if (e.Jump > 0)
            {
                if (e.Hold > 0)
                {
                    if (e.Jump != Apex)
                    {
                        if (e.Jump < Apex) e.Jump = Apex + Apex - e.Jump;
                        e.Jump--;
                    }
                }
                else e.Jump--;
            }
            if (e.Jump >= SpinStart && e.Jump <= SpinEnd || e.Spin != 0) e.Spin = (e.Spin + 1) % 14;
        }
    }
}
