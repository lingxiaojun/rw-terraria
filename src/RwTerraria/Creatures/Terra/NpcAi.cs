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

        /// <summary>身体附带的发光层（同帧同变换、不乘光照）；返回 false 不画。缺省读 ai 参数 glow / glowAdd / glowScale。</summary>
        internal virtual bool Glow(TerraCreature n, out string sprite, out Color color, out bool additive)
        {
            Dictionary<string, object> d = n.AiData;
            int id = Core.ContentDb.Int(d, "glow", -1);
            sprite = id >= 0 ? "Images/Glow_" + id : null;
            additive = Core.ContentDb.Bool(d, "glowAdd");
            float a = (255 - Mathf.Clamp(n.Alpha, 0, 255)) / 255f, k = additive ? Core.ContentDb.Float(d, "glowScale", 1f) : 1f;
            color = new Color(a * k, a * k, a * k, additive ? 1f : a);
            return sprite != null;
        }

        internal virtual void OnDeath(TerraCreature n) { }

        /// <summary>掉出房间底部时：返回 true 表示 AI 自己处理（如传送回来），不死亡。</summary>
        internal virtual bool FellOut(TerraCreature n) => false;

        /// <summary>被 Boss 框架带进玩家所在房间后调用（状态已从上一个身体拷来），AI 决定出场方式。</summary>
        internal virtual void Arrive(TerraCreature n) { }

        /// <summary>绘制排在其他生物后面（如蠕虫各节在头后面）；在贴图建立时取一次。</summary>
        internal virtual bool DrawBehind(TerraCreature n) => false;

        /// <summary>画在身体前后的附加贴图（如史莱姆王的忍者与王冠）的个数；第 i 个是否画在身体后面不随时间变。</summary>
        internal virtual int OverlayCount => 0;
        internal virtual bool OverlayBehind(int i) => false;

        /// <summary>第 i 个附加贴图本帧的样子；返回 false 不画。</summary>
        internal virtual bool Overlay(TerraCreature n, int i, out TerraOverlay o) { o = default; return false; }

        private sealed class FallOnly : NpcAi
        {
            internal override void AI(TerraCreature n) { }
        }
    }

    /// <summary>附加贴图：整张贴图 Sprite，中心 Center（泰拉 px，房间左上原点），绕中心顺时针旋转 Rotation（弧度），Scale 倍，Flip 水平翻转。</summary>
    internal struct TerraOverlay
    {
        internal string Sprite;
        internal Vector2 Center;
        internal float Rotation, Scale;
        internal bool Flip;
    }
}
