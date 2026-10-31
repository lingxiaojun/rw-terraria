using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>格累计伤害，≥100 破坏；未打破的格随命中次数衰减。</summary>
    internal sealed class TileDamage
    {
        internal sealed class Entry
        {
            internal int X, Y, Damage, TimeToLive, CrackStyle;
            internal bool Beam;
        }

        private static readonly ConditionalWeakTable<FineGrid, TileDamage> Table = new ConditionalWeakTable<FineGrid, TileDamage>();
        internal static TileDamage For(FineGrid g) => Table.GetValue(g, x => new TileDamage());

        internal readonly List<Entry> Entries = new List<Entry>();
        private int _lastCrack = -1;

        /// <summary>返回累计值。x,y 为小格（Beam 时为 RW 格）坐标。</summary>
        internal int Add(int x, int y, bool beam, int amount)
        {
            Entry e = Entries.Find(o => o.X == x && o.Y == y && o.Beam == beam);
            if (e == null)
            {
                int style;
                do style = Random.Range(0, 4); while (style == _lastCrack);
                _lastCrack = style;
                Entries.Add(e = new Entry { X = x, Y = y, Beam = beam, CrackStyle = style });
            }
            e.Damage += amount;
            e.TimeToLive = 60;
            return e.Damage;
        }

        internal void Clear(int x, int y, bool beam) => Entries.RemoveAll(o => o.X == x && o.Y == y && o.Beam == beam);

        internal void Prune()
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                Entry e = Entries[i];
                if (e.TimeToLive <= 1) { Entries.RemoveAt(i); continue; }
                e.TimeToLive--;
                e.Damage -= e.TimeToLive < 12 ? 10 : e.TimeToLive < 24 ? 7 : e.TimeToLive < 36 ? 5 : e.TimeToLive < 48 ? 2 : 0;
                if (e.Damage < 0) Entries.RemoveAt(i);
            }
        }
    }
}
