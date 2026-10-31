using System;
using System.Collections.Generic;
using System.Reflection;
using MonoMod.RuntimeDetour;
using MonoMod.RuntimeDetour.HookGen;

namespace RwTerraria.Core
{
    // 玩法模块的钩子只在泰拉会话中生效，雨世界故事模式因此不受影响：
    // Capture 期间各模块 On.X += …（OnAdd）与 IL.X += …（OnModify）都只记下不挂，会话开始时挂上、结束时摘掉；手动 Hook 用 Track 登记。
    internal static class GameplayHooks
    {
        private static readonly List<KeyValuePair<MethodBase, Delegate>> Adds = new List<KeyValuePair<MethodBase, Delegate>>();
        private static readonly List<KeyValuePair<MethodBase, Delegate>> Modifies = new List<KeyValuePair<MethodBase, Delegate>>();
        private static readonly List<Hook> Manual = new List<Hook>();
        private static bool _applied;

        internal static int Count => Adds.Count + Modifies.Count + Manual.Count;

        internal static IDisposable Capture()
        {
            HookEndpointManager.OnAdd += RecordAdd;
            HookEndpointManager.OnModify += RecordModify;
            return new Scope();
        }

        private sealed class Scope : IDisposable
        {
            public void Dispose()
            {
                HookEndpointManager.OnAdd -= RecordAdd;
                HookEndpointManager.OnModify -= RecordModify;
            }
        }

        private static bool RecordAdd(MethodBase method, Delegate hook)
        {
            Adds.Add(new KeyValuePair<MethodBase, Delegate>(method, hook));
            return false;
        }

        private static bool RecordModify(MethodBase method, Delegate hook)
        {
            Modifies.Add(new KeyValuePair<MethodBase, Delegate>(method, hook));
            return false;
        }

        /// <summary>手动 Hook 创建时已挂上，这里先摘掉，随会话挂摘。</summary>
        internal static void Track(Hook h)
        {
            if (!_applied) h.Undo();
            Manual.Add(h);
        }

        internal static void Apply()
        {
            if (_applied) return;
            _applied = true;
            foreach (var kv in Adds) HookEndpointManager.Add(kv.Key, kv.Value);
            foreach (var kv in Modifies) HookEndpointManager.Modify(kv.Key, kv.Value);
            foreach (Hook h in Manual) h.Apply();
            Log.Info($"gameplay hooks applied ({Count})");
        }

        internal static void Undo()
        {
            if (!_applied) return;
            _applied = false;
            for (int i = Adds.Count - 1; i >= 0; i--) HookEndpointManager.Remove(Adds[i].Key, Adds[i].Value);
            for (int i = Modifies.Count - 1; i >= 0; i--) HookEndpointManager.Unmodify(Modifies[i].Key, Modifies[i].Value);
            foreach (Hook h in Manual) h.Undo();
            Log.Info("gameplay hooks removed");
        }
    }
}
