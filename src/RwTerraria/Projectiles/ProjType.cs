using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class ProjTypesAttribute : Attribute
    {
        internal readonly int[] Types;
        internal ProjTypesAttribute(params int[] types) => Types = types;
    }

    /// <summary>按弹幕 type 的专属规则，叠在 aiStyle 行为之上。</summary>
    internal abstract class ProjType
    {
        private static Dictionary<int, ProjType> _types;

        internal static ProjType For(int type)
        {
            if (_types == null)
            {
                _types = new Dictionary<int, ProjType>();
                foreach (Type t in Core.ModTypes.All)
                {
                    if (t.IsAbstract || !typeof(ProjType).IsAssignableFrom(t)) continue;
                    var a = (ProjTypesAttribute)Attribute.GetCustomAttribute(t, typeof(ProjTypesAttribute));
                    if (a == null) continue;
                    var r = (ProjType)Activator.CreateInstance(t, true);
                    foreach (int s in a.Types) _types[s] = r;
                }
            }
            return _types.TryGetValue(type, out ProjType v) ? v : null;
        }

        internal virtual void PostAI(Proj p) { }

        internal virtual bool? OnTileCollide(Proj p, Vector2 lastVelocity) => null;

        internal virtual void OnHitPlayer(Proj p, Player pl) { }

        internal virtual bool Draw(Proj p, ProjDraw g) => false;

        internal virtual bool OnKill(Proj p) => false;
    }
}
