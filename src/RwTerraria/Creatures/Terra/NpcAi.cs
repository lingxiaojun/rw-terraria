using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Creatures
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class NpcAiStyleAttribute : Attribute
    {
        internal readonly int[] Styles;
        internal NpcAiStyleAttribute(params int[] styles) => Styles = styles;
    }

    // 泰拉身体的一种 AI 风格（无状态，状态在 TerraCreature 上），子类标 [NpcAiStyle(n)] 即登记。
    internal abstract class NpcAi
    {
        private static Dictionary<int, NpcAi> _styles;
        private static readonly NpcAi Fallback = new FallOnly();

        internal static NpcAi For(int aiStyle)
        {
            if (_styles == null)
            {
                _styles = new Dictionary<int, NpcAi>();
                foreach (Type t in Core.ModTypes.All)
                {
                    if (t.IsAbstract || !typeof(NpcAi).IsAssignableFrom(t)) continue;
                    if (!(Attribute.GetCustomAttribute(t, typeof(NpcAiStyleAttribute)) is NpcAiStyleAttribute a)) continue;
                    var ai = (NpcAi)Activator.CreateInstance(t, true);
                    foreach (int s in a.Styles)
                    {
                        if (_styles.ContainsKey(s)) Core.Log.Error($"NpcAi: aiStyle {s} registered twice ({_styles[s].GetType().Name}, {t.Name})");
                        _styles[s] = ai;
                    }
                }
            }
            return _styles.TryGetValue(aiStyle, out NpcAi r) ? r : Fallback;
        }

        internal static bool Implemented(int aiStyle)
        {
            For(aiStyle);
            return _styles.ContainsKey(aiStyle);
        }

        internal virtual void OnSpawn(TerraCreature n) { }

        internal abstract void AI(TerraCreature n);

        internal virtual void FindFrame(TerraCreature n) { }

        internal virtual bool FallThroughPlatforms(TerraCreature n) => false;

        internal virtual void OnDeath(TerraCreature n) { }

        internal virtual bool FellOut(TerraCreature n) => false;

        private sealed class FallOnly : NpcAi
        {
            internal override void AI(TerraCreature n) { }
        }
    }
}
