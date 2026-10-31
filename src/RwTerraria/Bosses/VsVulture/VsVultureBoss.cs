using RWCustom;
using RwTerraria.Bosses.HiVulture;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.VsVulture
{
    // 管道堆场 Boss：钢鹫，一直在空中；招式间隙盘在玩家斜上方，嘴照雨世界一直开合，每次合嘴时头够得着玩家（bite.reach px）就按 bite 命中。
    // 按血量分三段（boss.json 的 phases），各段的激光、猛扑参数与招式间的空档 gap（秒）写在段里。
    [BossBehavior("vs_vulture")]
    internal sealed class VsVultureBoss : Boss
    {
        private readonly VultureHost _body = new VultureHost();
        private readonly MirosLaser _laser;
        private readonly MirosPounce _pounce;
        private int _laserCd, _pounceCd, _gap, _biteCd;
        private bool _hold;

        internal override string Move => _body.State;
        internal override CreatureBehavior Behavior => _body;

        internal VsVultureBoss()
        {
            _laser = new MirosLaser(_body);
            _pounce = new MirosPounce(_body);
            _body.Ended = Ended;
        }

        internal static void Enable()
        {
            // 雨世界钢鹫受伤即放激光、倒计时自爆：Boss 本体只按招式放
            On.Vulture.FireLaser += (orig, self) => { if (VultureHost.Of(self) == null) orig(self); };
            On.VultureGraphics.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, sLeaser, rCam, timeStacker, camPos);
                VultureHost h = VultureHost.Of(self.vulture);
                if (h == null || !self.IsMiros || h.LaserWidth <= 0f || !(sLeaser.sprites[self.LaserSprite()] is CustomFSprite s) || !s.isVisible) return;
                Widen(s, h);
            };
        }

        // 雨世界钢鹫激光只有 1 px：加粗到 LaserWidth、两端不透明；锁定时红白交替闪
        private static void Widen(CustomFSprite s, VultureHost h)
        {
            Vector2 a = (s.vertices[0] + s.vertices[1]) * 0.5f, b = (s.vertices[2] + s.vertices[3]) * 0.5f, d = (b - a).normalized, n = new Vector2(-d.y, d.x) * (h.LaserWidth * 0.5f);
            s.MoveVertice(0, a + n);
            s.MoveVertice(1, a - n);
            s.MoveVertice(2, b - n);
            s.MoveVertice(3, b + n);
            var c = new Color(1f, 0.85f, 0.1f);
            if (h.LaserFlash) c = (h.V.room.game.clock / 3) % 2 == 0 ? Color.white : new Color(1f, 0.2f, 0.15f);
            // 雨世界的全息着色器沿长度渐隐、被地形遮，整条线换成普通着色器
            if (s.shader != FShader.defaultShader) s.shader = FShader.defaultShader;
            s.alpha = 1f;
            for (int i = 0; i < 4; i++) s.verticeColors[i] = new Color(c.r, c.g, c.b, i < 2 ? 1f : 0.85f);
        }

        internal override Creature Spawn(Room room)
        {
            _body.Root = MonsterData;
            _body.Phase = () => PhaseData;
            _body.Source = Def.Id;
            _body.Noter = Note;
            Creature c = SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
            if (c != null) c.abstractCreature.saveCreature = false;
            _body.Reset();
            _body.Dest = null;
            _body.Air = true;
            if (c is Vulture v) foreach (VultureTentacle t in v.tentacles) t.SwitchMode(VultureTentacle.Mode.Fly);
            _laserCd = Ticks(1.5f);
            _pounceCd = Ticks(3f);
            MirosShard.Clear();
            return c;
        }

        internal override void Despawn()
        {
            _body.Reset();
            _body.LaserWidth = 0f;
            _body.AfterBody = null;
            MirosShard.Clear();
            base.Despawn();
        }

        internal override void Defeated() => MirosShard.Clear();

        internal override void FightUpdate(Player player)
        {
            if (!(Body is Vulture v) || v.room == null) return;
            _body.HoldModes();
            if (_laserCd > 0) _laserCd--;
            if (_pounceCd > 0) _pounceCd--;
            if (_gap > 0) _gap--;
            if (_biteCd > 0) _biteCd--;
            Bite(v, player);
            if (_body.Update(player) && v.Consious && player != null) Decide(v, player);
        }

        // 雨世界的咬要嘴在头前 20 px 处碰到身体节、还要恰好那一帧合上，太难中：合嘴瞬间头到玩家碰撞箱的距离不超过 reach 即算咬中；
        // 咬中后 cooldown 秒内不再咬（嘴照常开合），免得下一口落进玩家无敌帧里白咬
        private void Bite(Vulture v, Player p)
        {
            if (p == null || _biteCd > 0 || !v.Consious || v.laserCounter > 0 || !(v.lastJawOpen > 0.3f && v.jawOpen <= 0.16f)) return;
            Rect box = MoveBehavior.PlayerBox(p);
            Vector2 h = _body.Head.pos;
            float dx = Mathf.Max(box.xMin - h.x, 0f, h.x - box.xMax), dy = Mathf.Max(box.yMin - h.y, 0f, h.y - box.yMax);
            float reach = ContentDb.Float(ContentDb.Obj(MonsterData, "bite"), "reach", 30f);
            if (dx * dx + dy * dy > reach * reach) return;
            PlayerSys.PlayerHealth ph = PlayerSys.PlayerHealth.For(p);
            int before = ph.Immune;
            _body.HitPlayer(p, "bite", MoveBehavior.Center(p).x >= h.x ? 1 : -1);
            if (ph.Immune > before) _biteCd = Ticks(ContentDb.Float(ContentDb.Obj(MonsterData, "bite"), "cooldown", 0.9f));
        }

        /// <summary>测试用：按招式键直接出招；hold 停止自己出招（只盘旋），free 恢复。</summary>
        internal override bool ForceMove(string key, Player p)
        {
            if (key == "hold" || key == "free") { _hold = key == "hold"; return true; }
            if (key == _laser.Key) { _laser.Begin(p); return true; }
            if (key == _pounce.Key) { _pounce.Begin(p); return true; }
            return false;
        }

        private void Decide(Vulture v, Player p)
        {
            _body.Dest = Hover(v, p);
            if (_hold || _gap > 0) return;
            Vector2 c = MoveBehavior.Center(p);
            float d = Vector2.Distance(_body.Head.pos, c);
            bool sees = v.room.VisualContact(_body.Head.pos, c);
            if (_laserCd == 0 && sees && InRange(_laser.Key, d, 150f, 1600f)) { _laser.Begin(p); return; }
            if (_pounceCd == 0 && InRange(_pounce.Key, d, 120f, 700f)) _pounce.Begin(p);
        }

        // 招式参数 range：[最近, 最远]（雨世界 px）
        private bool InRange(string key, float d, float lo, float hi)
        {
            float[] r = ContentDb.Floats(ContentDb.Obj(MonsterData, key), "range");
            if (r.Length >= 2) { lo = r[0]; hi = r[1]; }
            return d >= lo && d <= hi;
        }

        // 盘在玩家斜上方（本体所在一侧）
        private Vector2 Hover(Vulture v, Player p)
        {
            Vector2 c = MoveBehavior.Center(p);
            var hover = ContentDb.Obj(MonsterData, "hover");
            int side = v.mainBodyChunk.pos.x >= c.x ? 1 : -1;
            return c + new Vector2(side * ContentDb.Float(hover, "side", 200f), ContentDb.Float(hover, "height", 160f));
        }

        private void Ended(Creatures.Moves.Move m, Creatures.Moves.Move.Result r)
        {
            float cd = ContentDb.Float(_body.Parameters(m.Key), "cooldown", 2f);
            if (m == _laser) _laserCd = Ticks(cd);
            else if (m == _pounce) _pounceCd = Ticks(cd);
            _gap = Ticks(ContentDb.Float(PhaseData, "gap", 1f));
            _body.Rest(0);
        }
    }
}
