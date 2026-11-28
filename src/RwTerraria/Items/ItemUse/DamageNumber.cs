using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>战斗飘字，速度单位为泰拉像素/帧（y 向下）。</summary>
    internal sealed class DamageNumber : CosmeticSprite
    {
        internal static readonly Color DamagedFriendly = new Color32(255, 80, 90, 255), DamagedHostile = new Color32(255, 160, 80, 255), DamagedCrit = new Color32(255, 100, 30, 255),
            HealLife = new Color32(100, 255, 100, 255), HealMana = new Color32(100, 100, 255, 255), LifeRegen = new Color32(255, 60, 70, 255), LifeRegenNegative = new Color32(255, 140, 40, 255);

        private readonly string _text;
        private readonly bool _crit, _dot;
        private readonly Color _color;
        private Vector2 _tv;
        private int _life;
        private float _frameAcc, _rot, _scale, _alpha = 1f, _alphaDir = -1f;

        internal DamageNumber(Vector2 roomPos, int amount, bool crit)
            : this(roomPos + new Vector2(Random.Range(-8f, 8f), Random.Range(-4f, 4f)), amount.ToString(), crit ? DamagedCrit : DamagedHostile, crit, false) { }

        internal static void OnPlayer(Player p, string text, Color color, bool dot = false)
        {
            if (p.room == null) return;
            PlayerSys.TerraBody body = PlayerSys.TerraBody.Of(p);
            Vector2 at = p.mainBodyChunk.pos;
            if (body != null)
            {
                Rect b = body.Box;
                at = Projectiles.ProjectileHost.For(p).ToRoom(new Vector2(b.center.x + Random.Range(-b.width / 2f, b.width / 2f), b.y + b.height * 0.25f + Random.Range(-b.height / 2f, b.height / 2f)));
            }
            p.room.AddObject(new DamageNumber(at, text, color, false, dot));
        }

        internal static DamageNumber Dot(Vector2 roomPos, int amount) => new DamageNumber(roomPos, amount.ToString(), LifeRegenNegative, false, true);

        internal DamageNumber(Vector2 roomPos, string text, Color color, bool crit = false, bool dot = false)
        {
            _text = text;
            _color = color;
            _crit = crit;
            _dot = dot;
            pos = lastPos = roomPos;
            _life = dot ? 40 : crit ? 120 : 60;
            _tv = new Vector2(crit ? Random.Range(-25, 26) * 0.05f : 0f, dot ? -4f : crit ? -14f : -7f);
            if (crit) _rot = (_tv.x < 0f ? -1f : 1f) * _life / 2 * 0.002f;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            lastPos = pos;
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                _alpha += _alphaDir * 0.05f;
                if (_alpha <= 0.6f) _alphaDir = 1f;
                if (_alpha >= 1f) { _alpha = 1f; _alphaDir = -1f; }
                if (_dot) _tv.y += 0.15f;
                else _tv.y *= _crit ? 0.92f * 0.92f : 0.92f;
                _tv.x *= 0.93f;
                pos += new Vector2(_tv.x, -_tv.y) * TerraScale.Px;
                if (--_life <= 0)
                {
                    _life = 0;
                    _scale -= 0.1f;
                    if (_scale < 0.1f) { Destroy(); return; }
                    if (_crit)
                    {
                        _alphaDir = -1f;
                        _scale += 0.07f;
                    }
                    continue;
                }
                if (_crit) _rot += _tv.x < 0f ? 0.001f : -0.001f;
                _scale = _dot ? Mathf.Min(0.8f, _scale + 0.5f) : Mathf.Min(1f, _scale + 0.1f);
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[0];
            TerraFontId font = _crit ? TerraFontId.CombatCrit : TerraFontId.CombatText;
            Stack<FContainer> pool = Pool[_crit ? 1 : 0];
            FContainer c;
            FNode n;
            if (pool.Count > 0) TerraText.Set(n = (c = pool.Pop()).GetChildAt(0), _text, _color);
            else (c = new FContainer()).AddChild(n = TerraText.Make(_text, font, 1f, _color));
            sLeaser.containers = new[] { c };
            Vector2 size = TerraText.Measure(_text, font, 1f);
            n.x = -size.x * 0.5f;
            n.y = -size.y * 0.5f;
            rCam.ReturnFContainer("HUD").AddChild(c);
        }

        // 每次伤害都新建几十个描边字形精灵太费，消失的飘字把容器连同字形留给下一个复用
        private static readonly Stack<FContainer>[] Pool = { new Stack<FContainer>(), new Stack<FContainer>() };

        private void Remove(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            bool live = !sLeaser.deleteMeNextFrame;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            if (live && sLeaser.deleteMeNextFrame) Pool[_crit ? 1 : 0].Push(sLeaser.containers[0]);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner) { }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { Remove(sLeaser, rCam, timeStacker, camPos); return; }
            FContainer c = sLeaser.containers[0];
            c.isVisible = !UI.TerraHud.HideUI;
            Vector2 p = TerraScale.ToScreen(rCam, Vector2.Lerp(lastPos, pos, timeStacker) - camPos);
            c.x = p.x;
            c.y = p.y;
            c.scale = _scale;
            c.rotation = _rot * Mathf.Rad2Deg;
            c.alpha = _alpha;
            Remove(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
