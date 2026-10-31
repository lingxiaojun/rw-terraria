using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 遮挡（headcovered，吸脑怪贴头的减益 163）：遮挡度每帧以 0.3 趋近 0.95（解除后以同速退回 0），
    // 画面除玩家周围一圈（Extra_49 的镂空圆，中心在玩家中心上方 10 px）外盖黑；画在 HUD 之下。
    internal static class Obstruction
    {
        private const string Hole = "Images/Extra_49";
        private static float _amount;
        private static FSprite[] _sides;
        private static FSprite _hole;

        internal static void Enable()
        {
            On.RoomCamera.DrawUpdate += (orig, self, timeStacker, timeSpeed) =>
            {
                orig(self, timeStacker, timeSpeed);
                if (self.cameraNumber == 0) Draw(self, timeStacker);
            };
        }

        private static void Draw(RoomCamera cam, float timeStacker)
        {
            Player p = TerraPlayers.Local(cam.room);
            bool on = p != null && TerraBody.Of(p) != null && PlayerStats.Of(p).Flag("headcovered");
            _amount = Mathf.MoveTowards(_amount, on ? 0.95f : 0f, 0.3f * Time.deltaTime * 60f);
            if (_amount <= 0f || p?.room != cam.room)
            {
                Show(false);
                return;
            }
            string hole = Textures.Element(Hole);
            if (_hole == null || _hole.container == null || hole != null && _hole.element.name != hole)
            {
                FContainer c = cam.ReturnFContainer("Bloom");
                _sides = new FSprite[4];
                for (int i = 0; i < 4; i++)
                {
                    _sides[i] = new FSprite("pixel") { color = Color.black, anchorX = 0f, anchorY = 0f };
                    c.AddChild(_sides[i]);
                }
                _hole = new FSprite(hole ?? "pixel") { color = Color.black };
                c.AddChild(_hole);
            }
            ItemUser u = ItemUser.For(p);
            float zoom = TerraScale.Zoom(cam), size = (hole != null ? Textures.Size(Hole).x : 400f) * TerraScale.Px * zoom;
            Vector2 mid = TerraScale.RoomToScreen(cam, TerraScale.ToRoom(u.Body.center - new Vector2(0f, 10f), u.RoomH), timeStacker);
            float h = size + 10f * TerraScale.Px * zoom;
            Rect r = new Rect(mid.x - size / 2f, mid.y - h / 2f, size, h);
            Vector2 s = cam.sSize;
            Set(_sides[0], 0f, r.yMax - 1f, s.x, Mathf.Max(0f, s.y - r.yMax + 1f));
            Set(_sides[1], 0f, 0f, s.x, Mathf.Max(0f, r.yMin + 1f));
            Set(_sides[2], 0f, r.yMin, Mathf.Max(0f, r.xMin + 1f), r.height);
            Set(_sides[3], r.xMax - 1f, r.yMin, Mathf.Max(0f, s.x - r.xMax + 1f), r.height);
            _hole.SetPosition(r.center);
            _hole.scaleX = r.width / _hole.element.sourceSize.x;
            _hole.scaleY = r.height / _hole.element.sourceSize.y;
            _hole.alpha = _amount;
            Show(true);
            foreach (FSprite f in _sides) f.MoveToFront();
            _hole.MoveToFront();
        }

        private static void Set(FSprite f, float x, float y, float w, float h)
        {
            f.SetPosition(x, y);
            f.scaleX = w;
            f.scaleY = h;
            f.alpha = _amount;
        }

        private static void Show(bool on)
        {
            if (_hole != null) _hole.isVisible = on;
            if (_sides != null) foreach (FSprite f in _sides) f.isVisible = on;
        }
    }
}
