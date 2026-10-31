using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Core
{
    internal enum TerraAction
    {
        Left, Right, Up, Down, Jump,
        UseItem, Interact, Inventory, Grapple,
        /// <summary>丢出手上的物品。</summary>
        Throw,
        /// <summary>按住时按光标下的方块临时换成合适的工具。</summary>
        SmartSelect,
        SmartCursor,
        QuickHeal, QuickMana, QuickBuff, QuickMount,
        Map, MapStyle, MapZoomIn, MapZoomOut, MapAlphaUp, MapAlphaDown,
        Hotbar1, Hotbar2, Hotbar3, Hotbar4, Hotbar5, Hotbar6, Hotbar7, Hotbar8, Hotbar9, Hotbar10,
        /// <summary>移到向导/重铸栏、卸下装备；商店里一次买 10 件。</summary>
        QuickMove,
        /// <summary>丢进垃圾桶，商店开着时卖出。</summary>
        QuickTrash,
        /// <summary>按住点击背包物品切换收藏。</summary>
        Favorite,
        Developer,
    }

    // 按 Unity 帧采样、按游戏 tick 消费，40Hz tick 不漏按下也不重复。
    internal static class TerraInput
    {
        /// <summary>每个动作可绑多个键；鼠标键用 KeyCode.Mouse0/1。</summary>
        internal static readonly Dictionary<TerraAction, KeyCode[]> Bindings = DefaultBindings();

        /// <summary>连续没有任何动作（Map 除外）的 tick 数，驱动泰拉的"没碰输入"计数。</summary>
        internal static int IdleTicks { get; private set; }

        /// <summary>本值不变说明本 tick 的 Pressed 已被看过（玩家不更新时 Pressed 会停留）。</summary>
        internal static int Ticks { get; private set; }

        /// <summary>光标在界面元素上：世界内不使用物品。</summary>
        internal static bool UiCapturesMouse;

        /// <summary>所有动作读作未按；恢复后仍按着的键要先松开才算数。</summary>
        internal static bool Suspended;
        /// <summary>跨区域传送期间冻结；与暂停菜单的 Suspended 分开，互不复位。</summary>
        internal static bool Frozen;
        /// <summary>界面文字输入框有焦点：只绑键盘键的动作读作未按，鼠标动作照常；恢复后仍按着的键要先松开。</summary>
        internal static bool KeyboardCaptured;

        /// <summary>这些动作在世界里读作未按；界面用 HeldRaw / PressedRaw 读真实值。</summary>
        internal static HashSet<TerraAction> Blocked;

        /// <summary>非 null 时代替真实键鼠，集合内的动作视为按住。</summary>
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
                [TerraAction.Map] = new[] { KeyCode.M },
                [TerraAction.MapStyle] = new[] { KeyCode.Tab },
                [TerraAction.MapZoomIn] = new[] { KeyCode.KeypadPlus },
                [TerraAction.MapZoomOut] = new[] { KeyCode.KeypadMinus },
                [TerraAction.MapAlphaUp] = new[] { KeyCode.PageUp },
                [TerraAction.MapAlphaDown] = new[] { KeyCode.PageDown },
                // 泰拉的点击修饰键不是触发器，直接看左右 Shift / Ctrl 与 FavoriteKey
                [TerraAction.QuickMove] = new[] { KeyCode.LeftShift, KeyCode.RightShift },
                [TerraAction.QuickTrash] = new[] { KeyCode.LeftControl, KeyCode.RightControl },
                [TerraAction.Favorite] = new[] { KeyCode.LeftAlt },
            };
            for (int i = 0; i < 10; i++)
                b[TerraAction.Hotbar1 + i] = new[] { i == 9 ? KeyCode.Alpha0 : KeyCode.Alpha1 + i };
            return b;
        }

        internal static void Poll()
        {
            for (int a = 0; a < Count; a++)
            {
                KeyCode[] keys = Bindings[(TerraAction)a];
                bool h = HeldOverride != null ? HeldOverride.Contains((TerraAction)a) : AnyKey(keys);
                // Navigation freezes gameplay; its panel shortcut and cancel click remain usable.
                bool navigationUi = (TerraAction)a == TerraAction.Developer || (TerraAction)a == TerraAction.UseItem;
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

        /// <summary>非 null 时代替真实键盘（RawKey），集合内的键视为按住；测试驱动按原始键读的菜单用。</summary>
        internal static HashSet<KeyCode> RawOverride;

        internal static bool RawKey(KeyCode k) => RawOverride != null ? RawOverride.Contains(k) : Input.GetKey(k);

        /// <summary>每个游戏 tick 开始时一次，之后本 tick 内结果不变。</summary>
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
                Consumed[a] &= TickHeld[a];
                PressedLatch[a] = false;
                if (a != (int)TerraAction.Map) any |= TickHeld[a] || TickPressed[a];
            }
            IdleTicks = any ? 0 : IdleTicks + 1;
        }

        internal static bool IsHeld(TerraAction a) => (!Frozen || a == TerraAction.Developer) && TickHeld[(int)a] && !Consumed[(int)a] && !(Blocked?.Contains(a) ?? false);
        internal static bool Pressed(TerraAction a) => (!Frozen || a == TerraAction.Developer) && TickPressed[(int)a] && !Consumed[(int)a] && !(Blocked?.Contains(a) ?? false);

        /// <summary>这次按下已被某个用途（界面按钮、召唤物品右键）用掉，松开前 Pressed / IsHeld 读作未按。</summary>
        internal static void Consume(TerraAction a) => Consumed[(int)a] = true;
        internal static bool HeldRaw(TerraAction a) => TickHeld[(int)a];
        internal static bool PressedRaw(TerraAction a) => TickPressed[(int)a];

        internal static Vector2? MouseScreenOverride;

        internal static Vector2 MouseScreen => MouseScreenOverride ?? (Vector2)Futile.mousePosition;

        internal static Vector2 MouseRoom(RoomCamera cam, float timeStacker = 1f) => TerraScale.ScreenToRoom(cam, MouseScreen, timeStacker);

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
