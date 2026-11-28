using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Core
{
    internal enum TerraAction
    {
        Left, Right, Up, Down, Jump,
        UseItem, Interact, Inventory, Grapple,
        Throw,
        SmartSelect,
        SmartCursor,
        QuickHeal, QuickMana, QuickBuff, QuickMount,
        EchoStance,
        EchoBlink,
        EchoStill,
        Map, MapStyle, MapZoomIn, MapZoomOut, MapAlphaUp, MapAlphaDown,
        Hotbar1, Hotbar2, Hotbar3, Hotbar4, Hotbar5, Hotbar6, Hotbar7, Hotbar8, Hotbar9, Hotbar10,
        QuickMove,
        QuickTrash,
        Favorite,
        Developer,
    }

    // 按 Unity 帧采样、按游戏 tick 消费，不漏按也不重复。
    internal static class TerraInput
    {
        internal static readonly Dictionary<TerraAction, KeyCode[]> Bindings = DefaultBindings();

        internal static int IdleTicks { get; private set; }

        /// <summary>本值不变说明本 tick 的 Pressed 已被看过（玩家不更新时 Pressed 会停留）。</summary>
        internal static int Ticks { get; private set; }

        internal static bool UiCapturesMouse;

        internal static bool Suspended;
        internal static bool Frozen => WorldSys.RoomWarp.Busy || WorldSys.RegionWarp.Busy || PlayerSys.TerraDeath.Downed;
        internal static bool KeyboardCaptured => Items.Signs.IsOpen || UI.TerraHud.Typing || (Developer.DeveloperModule.Hud?.Typing ?? false);

        private static bool Blocked(TerraAction a) =>
            UI.FullMap.IsOpen ? UI.FullMap.Block.Contains(a)
            : UI.TerraHud.FancyOpen ? UI.BestiaryView.Block.Contains(a)
            : a == TerraAction.Inventory && PlayerSys.EchoPowers.Lingering(UI.TerraHud.Current?.Player);

        internal static HashSet<TerraAction> HeldOverride;

        private static readonly int Count = Enum.GetValues(typeof(TerraAction)).Length;
        private static readonly bool[] Held = new bool[Count], LastHeld = new bool[Count], PressedLatch = new bool[Count];
        private static readonly bool[] TickHeld = new bool[Count], TickPressed = new bool[Count], Gate = new bool[Count], Consumed = new bool[Count];

        internal static Dictionary<TerraAction, KeyCode[]> DefaultBindings()
        {
            var b = new Dictionary<TerraAction, KeyCode[]>
            {
                [TerraAction.Developer] = new[] { KeyCode.F8 },
                [TerraAction.Left] = new[] { KeyCode.A },
                [TerraAction.Right] = new[] { KeyCode.D },
                [TerraAction.Up] = new[] { KeyCode.W },
                [TerraAction.Down] = new[] { KeyCode.S },
                [TerraAction.Jump] = new[] { KeyCode.Space },
                [TerraAction.UseItem] = new[] { KeyCode.Mouse0 },
                [TerraAction.Interact] = new[] { KeyCode.Mouse1 },
                [TerraAction.Inventory] = new[] { KeyCode.Escape },
                [TerraAction.Grapple] = new[] { KeyCode.E },
                [TerraAction.Throw] = new[] { KeyCode.T },
                [TerraAction.SmartSelect] = new[] { KeyCode.LeftShift },
                [TerraAction.SmartCursor] = new[] { KeyCode.LeftControl },
                [TerraAction.QuickHeal] = new[] { KeyCode.H },
                [TerraAction.QuickMana] = new[] { KeyCode.J },
                [TerraAction.QuickBuff] = new[] { KeyCode.B },
                [TerraAction.QuickMount] = new[] { KeyCode.R },
                [TerraAction.EchoStance] = new[] { KeyCode.F },
                [TerraAction.EchoBlink] = new[] { KeyCode.Q },
                [TerraAction.EchoStill] = new[] { KeyCode.G },
                [TerraAction.Map] = new[] { KeyCode.M },
                [TerraAction.MapStyle] = new[] { KeyCode.Tab },
                [TerraAction.MapZoomIn] = new[] { KeyCode.KeypadPlus },
                [TerraAction.MapZoomOut] = new[] { KeyCode.KeypadMinus },
                [TerraAction.MapAlphaUp] = new[] { KeyCode.PageUp },
                [TerraAction.MapAlphaDown] = new[] { KeyCode.PageDown },
                [TerraAction.QuickMove] = new[] { KeyCode.LeftShift, KeyCode.RightShift },
                [TerraAction.QuickTrash] = new[] { KeyCode.LeftControl, KeyCode.RightControl },
                [TerraAction.Favorite] = new[] { KeyCode.LeftAlt },
            };
            for (int i = 0; i < 10; i++)
                b[TerraAction.Hotbar1 + i] = new[] { i == 9 ? KeyCode.Alpha0 : KeyCode.Alpha1 + i };
            return b;
        }

        /// <summary>只有同组的动作会同时生效，所以同组里一个键只给一个动作。</summary>
        internal static int Group(TerraAction a)
        {
            switch (a)
            {
                case TerraAction.QuickMove:
                case TerraAction.QuickTrash:
                case TerraAction.Favorite: return 2;
                default: return 0;
            }
        }

        internal static TerraAction? Holder(KeyCode key, TerraAction except)
        {
            foreach (KeyValuePair<TerraAction, KeyCode[]> kv in Bindings)
                if (kv.Key != except && Group(kv.Key) == Group(except) && Array.IndexOf(kv.Value, key) >= 0) return kv.Key;
            return null;
        }

        private static readonly KeyCode[] Spare = { KeyCode.G, KeyCode.C, KeyCode.V, KeyCode.X, KeyCode.Z, KeyCode.F, KeyCode.Q, KeyCode.N, KeyCode.Y, KeyCode.U };

        internal static void SettleNew(HashSet<TerraAction> saved)
        {
            foreach (TerraAction a in (TerraAction[])Enum.GetValues(typeof(TerraAction)))
            {
                if (saved.Contains(a) || Array.TrueForAll(Bindings[a], k => Holder(k, a) == null)) continue;
                KeyCode free = Array.Find(Spare, k => Holder(k, a) == null);
                Core.Log.Info($"input: default key of {a} is taken, using {free}");
                Bindings[a] = free == KeyCode.None ? new KeyCode[0] : new[] { free };
            }
        }

        internal static void Poll()
        {
            for (int a = 0; a < Count; a++)
            {
                KeyCode[] keys = Bindings[(TerraAction)a];
                bool h = HeldOverride != null ? HeldOverride.Contains((TerraAction)a) : AnyKey(keys);
                // 冻结时仍要读的键：开发者面板、界面点击、取消传送
                bool navigationUi = (TerraAction)a == TerraAction.Developer || (TerraAction)a == TerraAction.UseItem || (TerraAction)a == TerraAction.Inventory;
                bool off = Suspended || Frozen && !navigationUi || (KeyboardCaptured && (TerraAction)a != TerraAction.Developer && !HasMouse(keys));
                if (off || Gate[a])
                {
                    Gate[a] = off || h;
                    PressedLatch[a] = false;
                    h = false;
                }
                if (h && !LastHeld[a]) PressedLatch[a] = true;
                LastHeld[a] = Held[a] = h;
            }
        }

        internal static HashSet<KeyCode> RawOverride;

        internal static bool RawKey(KeyCode k) => RawOverride != null ? RawOverride.Contains(k) : Input.GetKey(k);

        internal static void BeginTick()
        {
            // 测试替身按 tick 设置，一帧多 tick 时也要逐 tick 读到
            if (HeldOverride != null) Poll();
            bool any = false;
            Ticks++;
            for (int a = 0; a < Count; a++)
            {
                TickHeld[a] = Held[a];
                TickPressed[a] = PressedLatch[a];
                Consumed[a] = TickHeld[a] && (Consumed[a] || Blocked((TerraAction)a));
                PressedLatch[a] = false;
                if (a != (int)TerraAction.Map) any |= TickHeld[a] || TickPressed[a];
            }
            IdleTicks = any ? 0 : IdleTicks + 1;
        }

        internal static bool IsHeld(TerraAction a) => (!Frozen || a == TerraAction.Developer) && TickHeld[(int)a] && !Consumed[(int)a] && !Blocked(a);
        internal static bool Pressed(TerraAction a) => (!Frozen || a == TerraAction.Developer) && TickPressed[(int)a] && !Consumed[(int)a] && !Blocked(a);

        internal static void Consume(TerraAction a) => Consumed[(int)a] = true;
        internal static bool HeldRaw(TerraAction a) => TickHeld[(int)a];
        internal static bool PressedRaw(TerraAction a) => TickPressed[(int)a];

        internal static Vector2? MouseScreenOverride;

        internal static Vector2 MouseScreen => MouseScreenOverride ?? (Vector2)Futile.mousePosition;

        internal static Vector2 MouseRoom(RoomCamera cam) => TerraScale.ScreenToRoom(cam, MouseScreen);

        internal static bool IsMouse(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;

        private static bool HasMouse(KeyCode[] keys)
        {
            foreach (KeyCode k in keys) if (IsMouse(k)) return true;
            return false;
        }

        private static bool AnyKey(KeyCode[] keys)
        {
            foreach (KeyCode k in keys)
                if (RawKey(k)) return true;
            return false;
        }
    }
}
