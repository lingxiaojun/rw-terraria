using RwTerraria.Items;

namespace RwTerraria.PlayerSys
{
    // 哨子三种吹法（跟随、集合、解散），背包里右键换。
    internal static class Whistles
    {
        private static readonly int[] Modes = { RwItems.Whistle, RwItems.WhistleGather, RwItems.WhistleDismiss };
        private static readonly float[] Pitch = { 0f, 0.3f, -0.3f };

        internal static bool Is(int type) => System.Array.IndexOf(Modes, type) >= 0;

        internal static void Cycle(ItemStack s) => s.Type = Modes[(System.Array.IndexOf(Modes, s.Type) + 1) % Modes.Length];

        internal static void Blow(Player p, int type)
        {
            if (type == RwItems.WhistleDismiss) Followers.Dismiss(p);
            else Followers.Call(p, type == RwItems.WhistleGather);
            Audio.SoundInstance s = Audio.TerraSound.PlayFile("sounds/whistle.wav", p.room, p.mainBodyChunk.pos, 0.6f);
            if (s != null) s.Pitch = Pitch[System.Array.IndexOf(Modes, type)];
        }
    }
}
