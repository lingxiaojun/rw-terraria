using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class AiStyleAttribute : Attribute
    {
        internal readonly int[] Styles;
        internal AiStyleAttribute(params int[] styles) => Styles = styles;
    }

    /// <summary>只给这些弹幕类型用的行为，优先于同 aiStyle 的通用行为。</summary>
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class AiTypeAttribute : Attribute
    {
        internal readonly int[] Types;
        internal AiTypeAttribute(params int[] types) => Types = types;
    }

    /// <summary>一种 aiStyle 的行为，无状态（状态都在 Proj 上）。</summary>
    internal abstract class ProjAi
    {
        private static Dictionary<int, ProjAi> _styles, _types;
        private static readonly ProjAi Fallback = new GenericAi();

        internal static ProjAi For(int aiStyle, int type = -1)
        {
            if (_styles == null)
            {
                _styles = new Dictionary<int, ProjAi>();
                _types = new Dictionary<int, ProjAi>();
                foreach (Type t in Core.ModTypes.All)
                {
                    if (t.IsAbstract || !typeof(ProjAi).IsAssignableFrom(t)) continue;
                    var a = (AiStyleAttribute)Attribute.GetCustomAttribute(t, typeof(AiStyleAttribute));
                    var ty = (AiTypeAttribute)Attribute.GetCustomAttribute(t, typeof(AiTypeAttribute));
                    if (a == null && ty == null) continue;
                    var ai = (ProjAi)Activator.CreateInstance(t, true);
                    if (a != null) foreach (int s in a.Styles) _styles[s] = ai;
                    if (ty != null) foreach (int s in ty.Types) _types[s] = ai;
                }
            }
            if (_types.TryGetValue(type, out ProjAi byType)) return byType;
            return _styles.TryGetValue(aiStyle, out ProjAi r) ? r : Fallback;
        }

        /// <summary>离手后不靠主人：主人钻管期间原地停住，出来还在同一房间就接着飞；其余弹幕进管时收走。</summary>
        internal virtual bool Independent => false;

        internal virtual void OnSpawn(Proj p) { }

        internal virtual void AI(Proj p) { }

        internal virtual void AfterMove(Proj p) { }


        internal virtual bool OnTileCollide(Proj p, Vector2 lastVelocity) => true;

        internal virtual bool FallThrough(Proj p) => true;

        internal void CollisionSize(Proj p, out int w, out int h)
        {
            int t = p.Type, ai = p.Def.AiStyle;
            w = p.Width;
            h = p.Height;
            if (ai == 29 || t == 28) { w -= 8; h -= 8; }
            else if (t == 3) w = h = 6;
            else if (t == 6 || t == 52 || Ai003Boomerang.IsPhaseblade(t)) w = h = 10;
            else if (ai == 27) { w -= 12; h -= 12; }
        }

        internal virtual bool Anchored(Proj p) => false;

        internal virtual bool CanDamage(Proj p) => true;

        internal virtual Rect DamageHitbox(Proj p) => p.Box;

        internal virtual bool? AutoDirection => null;

        internal virtual bool? Colliding(Proj p, Creature c, Rect box) => null;

        internal virtual bool? CollidingPlayer(Proj p, Rect body) => null;

        internal virtual void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection) { }

        internal virtual bool ForceCrit(Proj p, Creature c) => false;

        internal virtual void OnHit(Proj p, Creature c) { }

        internal virtual void OnKill(Proj p) { }

        internal virtual void Draw(Proj p, ProjDraw g) => g.Generic(p);

        private sealed class GenericAi : ProjAi { }
    }
}
