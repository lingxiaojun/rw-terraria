using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal static class TerraChat
    {
        internal const int ShowCount = 10;
        internal const float ShowFrames = 600f;
        private const int MaxMessages = 100;

        internal sealed class Line
        {
            internal string Text;
            internal Color Color;
            internal float Left;
        }

        internal static readonly List<Line> Lines = new List<Line>();

        internal static Line Add(string text, Color color)
        {
            Line line = new Line { Text = text, Color = color, Left = ShowFrames };
            Lines.Insert(0, line);
            if (Lines.Count > MaxMessages) Lines.RemoveAt(Lines.Count - 1);
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            Log.Info("chat: " + text);
            return line;
        }

        internal static void Enable()
        {
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (self.owner is Player) self.AddPart(new ChatHud(self));
            };
            On.Menu.MainMenu.ctor += (orig, self, manager, showRegionSpecificBkg) =>
            {
                orig(self, manager, showRegionSpecificBkg);
                Lines.Clear();
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (self.GamePaused) return;
                foreach (Line l in Lines) if (l.Left > 0f) l.Left -= TerraScale.FramesPerTick;
            };
        }

        private sealed class ChatHud : HUD.HudPart
        {
            private readonly FContainer _root = new FContainer();
            private readonly TextView[] _rows = new TextView[ShowCount];

            internal ChatHud(HUD.HUD hud) : base(hud)
            {
                for (int i = 0; i < ShowCount; i++) _rows[i] = new TextView(_root, TerraFontId.MouseText);
            }

            public override void Draw(float timeStacker)
            {
                TerraHud.Attach(_root, h => FullMap.IsOpen ? h.Modal : h.Overlay);
                if (FullMap.IsOpen) _root.MoveToFront();
                bool shown = true;
                for (int i = 0; i < ShowCount; i++)
                {
                    shown &= i < Lines.Count && Lines[i].Left > 0f;
                    if (!shown) { _rows[i].Hide(); continue; }
                    _rows[i].Show(Lines[i].Text, 88f, Ui.H - 58f - i * 22f, 1f, Lines[i].Color);
                }
            }

            public override void ClearSprites() => _root.RemoveFromContainer();
        }
    }
}
