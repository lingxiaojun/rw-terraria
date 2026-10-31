using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 物品拾取飘字：同名物品合并计数，钱币合并为总额，重叠时互相顶开。
    internal sealed class PopupText : CosmeticSprite
    {
        private const int ActiveTime = 60;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Room, List<PopupText>> Rooms = new System.Runtime.CompilerServices.ConditionalWeakTable<Room, List<PopupText>>();

        private string _name;
        private long _stack, _coins;
        private bool _noStack;
        private Color _color;
        private Vector2 _tv;
        private int _life;
        private float _frameAcc, _scale, _alpha = 1f, _alphaDir = -1f;
        private string _display, _drawn;
        private Vector2 _size;

        private List<PopupText> Active => Rooms.GetOrCreateValue(room);

        private void Refresh()
        {
            _display = _coins > 0 ? Npcs.Coins.Text(_coins) : _stack > 1 ? _name + " (" + _stack + ")" : _name;
            _size = TerraText.Measure(_display, TerraFontId.MouseText, 1f);
        }

        internal static void Item(Room room, Vector2 roomPos, ItemStack s, int stack)
        {
            if (room == null || stack <= 0) return;
            string name = UI.UiStrings.Name(s);
            long coins = PlayerInventory.IsCoin(s.Type) ? Npcs.Coins.Value(s.Type) * stack : 0;
            List<PopupText> active = Rooms.GetOrCreateValue(room);
            PopupText t = active.Find(o => !o._noStack && (coins > 0 ? o._coins > 0 : o._name == name));
            if (t == null)
            {
                t = new PopupText { _name = name };
                room.AddObject(t);
                active.Add(t);
            }
            if (coins > 0) t._coins += coins;
            else t._stack += stack;
            t._life = Mathf.Max(t._life, ActiveTime);
            t._color = UI.UiStrings.RareColor(s.Def?.Rare ?? 0);
            if (t._coins > 0) t.CoinLook();
            t.Restart(roomPos);
        }

        internal static void Message(Room room, Vector2 roomPos, string text, Color color)
        {
            if (room == null) return;
            var t = new PopupText { _name = text, _noStack = true, _color = color, _life = ActiveTime };
            room.AddObject(t);
            Rooms.GetOrCreateValue(room).Add(t);
            t.Restart(roomPos);
        }

        private void CoinLook()
        {
            if (_coins >= 1000000) { _life = Mathf.Max(_life, 300); _color = new Color32(220, 220, 198, 255); }
            else if (_coins >= 10000) { _life = Mathf.Max(_life, 240); _color = new Color32(224, 201, 92, 255); }
            else if (_coins >= 100) { _life = Mathf.Max(_life, 180); _color = new Color32(181, 192, 193, 255); }
            else { _life = Mathf.Max(_life, 120); _color = new Color32(246, 138, 96, 255); }
        }

        private void Restart(Vector2 roomPos)
        {
            Refresh();
            pos = lastPos = roomPos;
            _scale = 0f;
            _tv = new Vector2(0f, -7f);
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            lastPos = pos;
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                _alpha += _alphaDir * 0.01f;
                if (_alpha <= 0.7f) { _alpha = 0.7f; _alphaDir = 1f; }
                if (_alpha >= 1f) { _alpha = 1f; _alphaDir = -1f; }
                bool pushed = false;
                Rect me = Box();
                foreach (PopupText o in Active)
                {
                    if (o == this || !me.Overlaps(o.Box()) || pos.y < o.pos.y) continue;
                    pushed = true;
                    o._life = _life = ActiveTime + 15 * Mathf.Min(3, Active.Count);
                }
                if (!pushed) _tv.y *= _scale >= 1f ? 0.86f * 0.4f : 0.86f;
                else if (_tv.y > -6f) _tv.y -= 0.2f;
                else _tv.y *= 0.86f;
                _tv.x *= 0.93f;
                pos += new Vector2(_tv.x, -_tv.y) * TerraScale.Px;
                if (--_life <= 0)
                {
                    _life = 0;
                    _scale -= 0.03f;
                    if (_scale < 0.1f) { Destroy(); return; }
                }
                else _scale = Mathf.Min(1f, _scale + 0.1f);
            }
        }

        private Rect Box()
        {
            Vector2 size = _size * _scale / TerraScale.Zoom(room.game.cameras[0]);
            size.y *= 0.8f;
            return new Rect(pos - size / 2f, size);
        }

        public override void Destroy()
        {
            if (room != null) Active.Remove(this);
            base.Destroy();
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[0];
            sLeaser.containers = new[] { new FContainer() };
            rCam.ReturnFContainer("HUD").AddChild(sLeaser.containers[0]);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner) { }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            FContainer c = sLeaser.containers[0];
            // 镜头离开又回来时容器是新的，要重建文字
            if (_display != _drawn || c.GetChildCount() == 0)
            {
                c.RemoveAllChildren();
                FNode n = TerraText.Make(_display, TerraFontId.MouseText, 1f, _color);
                n.x = -_size.x * 0.5f;
                n.y = -_size.y * 0.5f;
                c.AddChild(n);
                _drawn = _display;
            }
            Vector2 p = TerraScale.ToScreen(rCam, Vector2.Lerp(lastPos, pos, timeStacker) - camPos);
            c.x = p.x;
            c.y = p.y;
            c.scale = _scale;
            c.alpha = _scale * _alpha;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
