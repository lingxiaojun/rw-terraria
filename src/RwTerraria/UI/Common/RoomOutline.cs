using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>房间里一块矩形的闪烁描边（鼠标指着可拾取物、管道口、通风口时），画在 HUD 层。</summary>
    internal sealed class RoomOutline
    {
        private FSprite[] _s;

        internal void Draw(RoomCamera cam, Rect? room, float timeStacker)
        {
            if (_s == null || _s[0].container == null)
            {
                _s = new FSprite[4];
                for (int i = 0; i < 4; i++)
                {
                    _s[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f };
                    cam.ReturnFContainer("HUD").AddChild(_s[i]);
                }
            }
            Vector2 lo = Vector2.zero, size = Vector2.zero;
            if (room.HasValue)
            {
                lo = Round(TerraScale.RoomToScreen(cam, room.Value.min, timeStacker));
                size = Round(TerraScale.RoomToScreen(cam, room.Value.max, timeStacker)) - lo;
            }
            Color col = Color.Lerp(new Color(1f, 0.85f, 0.3f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 6f));
            for (int i = 0; i < 4; i++)
            {
                FSprite s = _s[i];
                s.isVisible = room.HasValue;
                s.color = col;
                s.x = lo.x + (i == 3 ? size.x - 1f : 0f);
                s.y = lo.y + (i == 1 ? size.y - 1f : 0f);
                s.scaleX = i < 2 ? size.x : 1f;
                s.scaleY = i < 2 ? 1f : size.y;
            }
        }

        private static Vector2 Round(Vector2 v) => new Vector2(Mathf.Round(v.x), Mathf.Round(v.y));
    }
}
