using System.Collections.Generic;
using RwTerraria.Audio;

namespace RwTerraria.VanillaDataSys
{
    internal sealed class VanillaNpc
    {
        internal int NetId;
        internal TerraSoundStyle HitSound, DeathSound;

        private static Dictionary<int, VanillaNpc> _all;

        internal static VanillaNpc Get(int netId)
        {
            if (_all == null) Load();
            return _all.TryGetValue(netId, out VanillaNpc d) ? d : null;
        }

        private static void Load()
        {
            _all = new Dictionary<int, VanillaNpc>();
            List<object> rows = VanillaData.List("npcs");
            if (rows == null) return;
            foreach (object o in rows)
            {
                var r = (Dictionary<string, object>)o;
                var d = new VanillaNpc { NetId = VanillaData.Int(r, "id") };
                if (r.TryGetValue("hitSound", out object h)) d.HitSound = TerraSoundStyle.Parse(h);
                if (r.TryGetValue("deathSound", out object k)) d.DeathSound = TerraSoundStyle.Parse(k);
                _all[d.NetId] = d;
            }
        }
    }
}
