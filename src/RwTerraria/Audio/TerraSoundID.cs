using System.Collections.Generic;

namespace RwTerraria.Audio
{
    internal static class TerraSoundID
    {
        internal const int Dig = 0;
        internal const int PlayerHit = 1;
        internal const int Item = 2;
        internal const int NPCHit = 3;
        internal const int NPCKilled = 4;
        internal const int PlayerKilled = 5;
        internal const int Grass = 6;
        internal const int Grab = 7;
        internal const int DoorOpen = 8;
        internal const int DoorClosed = 9;
        internal const int MenuOpen = 10;
        internal const int MenuClose = 11;
        internal const int MenuTick = 12;
        internal const int DoubleJump = 16;
        internal const int Run = 17;
        internal const int Coins = 18;
        internal const int Splash = 19;
        internal const int FemaleHit = 20;
        internal const int Tink = 21;
        internal const int Unlock = 22;
        internal const int Drown = 23;
        internal const int Chat = 24;
        internal const int MaxMana = 25;
        internal const int Zombie = 29;
        internal const int CoinPickup = 38;
        internal const int Trackable = 42;

        internal const int ItemSoundCount = 200, NPCHitCount = 59, NPCDeathCount = 69;

        private static TerraSoundStyle[] _item, _npcDeath;

        internal static TerraSoundStyle ItemN(int n) => Styles(ref _item, ItemSoundCount, Item, n, i => i == 179 ? new TerraSoundStyle(Item, i).WithVolume(0.6f) : null);
        internal static TerraSoundStyle NPCDeathN(int n) => Styles(ref _npcDeath, NPCDeathCount, NPCKilled, n, null);

        private static TerraSoundStyle Styles(ref TerraSoundStyle[] arr, int count, int type, int n, System.Func<int, TerraSoundStyle> special)
        {
            if (arr == null)
            {
                arr = new TerraSoundStyle[count];
                for (int i = 1; i < count; i++) arr[i] = special?.Invoke(i) ?? new TerraSoundStyle(type, i);
            }
            return n > 0 && n < count ? arr[n] : null;
        }

        private static readonly List<string> TrackablePaths = new List<string>();
        private static readonly Dictionary<string, int> TrackableIndexOf = new Dictionary<string, int>();

        internal static readonly TerraSoundStyle BestReforge = CreateTrackable("best_reforge").WithPitchVariance(0.1f);
        internal static readonly TerraSoundStyle TrashItem = CreateTrackable("trash_item", 2).WithVolume(0.55f).WithPitchVariance(0.25f);
        internal static readonly TerraSoundStyle DefaultPlayerHurt = CreateTrackable("player_hit_default").WithVolume(0.9f).WithPitchVariance(0.2f);
        internal static readonly TerraSoundStyle BombFuse = CreateTrackable("fuse").WithVolume(0.2f);

        internal static int TrackableLegacySoundCount => TrackablePaths.Count;

        internal static string GetTrackableLegacySoundPath(int id) => TrackablePaths[id];

        /// <summary>first 为首个变体的文件名，多变体时形如 name_0。</summary>
        internal static int TrackableIndex(string first, int variations)
        {
            if (TrackableIndexOf.TryGetValue(first, out int k)) return k;
            return Register(variations == 1 ? first : first.Remove(first.Length - 2), variations);
        }

        private static TerraSoundStyle CreateTrackable(string name, int variations = 1) =>
            new TerraSoundStyle(Trackable, Register(name, variations), variations);

        private static int Register(string name, int variations)
        {
            int at = TrackablePaths.Count;
            for (int i = 0; i < variations; i++)
            {
                string path = variations == 1 ? name : name + "_" + i;
                TrackableIndexOf[path] = TrackablePaths.Count;
                TrackablePaths.Add(path);
            }
            return at;
        }
    }
}
