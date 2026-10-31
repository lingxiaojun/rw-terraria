using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 五块卵石对话里的演出：扫描投影、给印记失败、给业力、重力托出，以及开战前的受击替身（被玩家打中即开战）。
    internal static class FpScenes
    {

        internal static List<string> ImageFrames(string name)
        {
            var r = new List<string>();
            foreach (string f in new[] { "a", "b" })
            {
                string asset = "base/story/fp/" + name + "_" + f + ".png";
                if (Textures.Exists(asset) && Textures.Element(asset) is string el) r.Add(el);
            }
            if (r.Count == 0 && name == "scan")
            {
                List<string> scan = FpScan.Frames();
                if (scan != null) return scan;
            }
            if (r.Count == 0)
                foreach (string original in new[] { "AIimg3a", "AIimg3b" })
                    if (Textures.Element("atlas:" + original) is string el) r.Add(el);
            return r;
        }


        internal static void Fx(SSOracleBehavior b, string what)
        {
            Player p = b.player;
            Room room = b.oracle.room;
            if (what != "karma") { Log.Warn("fp fx: unknown " + what); return; }
            using (SaveFlags.Milestone()) Stages.RaiseCap(room.game, Stages.MaxCap);
            room.game.rainWorld.progression.SaveDeathPersistentDataOfCurrentState(false, false);
            foreach (RoomCamera cam in room.game.cameras)
                if (cam.hud?.karmaMeter != null) cam.hud.karmaMeter.reinforceAnimation = 0;
            room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, 0f, 1f, 1f);
            if (p == null || p.room != room) return;
            room.AddObject(new ShockWave(p.mainBodyChunk.pos, 200f, 0.3f, 20));
            for (int i = 0; i < 20; i++)
                room.AddObject(new Spark(p.mainBodyChunk.pos, Custom.RNV() * (Random.value * 30f), new Color(1f, 0.85f, 0.3f), null, 20, 60));
        }


        private const float PullStart = 40f, PullMax = 9f, EnterPx = 30f;
        private const int GiveUp = 800;

        /// <summary>离 (28,33) 最近的房间出口：雨世界把白猫丢出去的竖井。</summary>
        private static IntVector2? ExitTile(Room room)
        {
            IntVector2? best = null;
            float bestD = float.MaxValue;
            foreach (ShortcutData s in room.shortcuts)
            {
                if (s.shortCutType != ShortcutData.Type.RoomExit) continue;
                float d = s.StartTile.FloatDist(new IntVector2(28, 33));
                if (d < bestD) { bestD = d; best = s.StartTile; }
            }
            return best;
        }

        internal static void ThrowOutUpdate(SSOracleBehavior b, Player p, int t)
        {
            Room room = b.oracle.room;
            if (p == null || p.room != room || p.inShortcut || t > GiveUp)
            {
                if (t > 20) Done(b);
                return;
            }
            if (t == 1) room.PlaySound(SoundID.SS_AI_Give_The_Mark_Telekenisis, p.mainBodyChunk);
            IntVector2? exit = ExitTile(room);
            if (!exit.HasValue || t < PullStart) return;
            FpTalk.SetHand(b, true);
            Vector2 at = room.MiddleOfTile(exit.Value), d = at - p.mainBodyChunk.pos;
            if (d.magnitude < EnterPx)
            {
                if (!p.enteringShortCut.HasValue)
                {
                    p.enteringShortCut = exit.Value;
                    Log.Info($"fp: threw player into {exit.Value}");
                }
                return;
            }
            float speed = Mathf.Lerp(1f, PullMax, Mathf.InverseLerp(PullStart, PullStart + 80f, t));
            PlayerSys.PlayerHold.For(p).Push(Vector2.ClampMagnitude(d, speed), Vector2.zero);
        }

        private static void Done(SSOracleBehavior b)
        {
            FpTalk.SetHand(b, false);
            b.NewAction(SSOracleBehavior.Action.General_Idle);
            b.getToWorking = 1f;
        }


        private static Creature _sentinel;
        private static bool _struck;

        internal static bool IsSentinel(Creature c) => c != null && c == _sentinel;

        private static readonly HashSet<string> FightBranches = new HashSet<string> { "attacked", "fight_intro", "retry", "fight_resume" };

        internal static void Guard(SSOracleBehavior b)
        {
            Player p = b.player;
            FpTalk.State s = FpTalk.StateOf(b);
            if (_struck)
            {
                _struck = false;
                RemoveSentinel();
                if (b.action == FpTalk.Fight) return;
                Log.Info("fp: attacked before the fight");
                FpTalk.Say(b, "attacked", true);
                return;
            }
            bool want = p != null && p.room == b.oracle.room && !p.dead && b.playerOutOfRoomCounter == 0
                && b.action != FpTalk.Fight && !FpTalk.TrialDone(b.oracle.room.game)
                && !FightBranches.Contains(s.Branch ?? "") && !FightBranches.Contains(s.Next ?? "") && !FightBranches.Contains(s.Forced ?? "");
            if (!want) { RemoveSentinel(); return; }
            if (_sentinel == null || _sentinel.slatedForDeletetion || _sentinel.room != b.oracle.room)
            {
                RemoveSentinel();
                _sentinel = Bosses.BossProxy.Spawn(b.oracle.room, b.oracle.firstChunk.pos, 24f);
                if (_sentinel == null) return;
                Combat.CreatureHealth.For(_sentinel).SetMax(1000000);
            }
            Bosses.BossProxy.Place(_sentinel, b.oracle.bodyChunks[0].pos, b.oracle.bodyChunks[1].pos);
        }

        internal static void RemoveSentinel()
        {
            Creature c = _sentinel;
            _sentinel = null;
            if (c == null) return;
            AbstractCreature ac = c.abstractCreature;
            c.Destroy();
            ac.Room?.RemoveEntity(ac);
            ac.Destroy();
        }

        internal static void Enable()
        {
            Combat.CreatureHealth.OnPlayerStrike += (p, c, dealt) =>
            {
                if (IsSentinel(c)) _struck = true;
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                _sentinel = null;
                _struck = false;
                orig(self);
            };
        }
    }

    // 对话行 {"image": 名字, "time"}：投出扫描图，time 帧后撤掉
    internal sealed class FpImageEvent : Conversation.DialogueEvent
    {
        private readonly SSOracleBehavior _fp;
        private readonly string _name;
        private readonly int _time;
        private ProjectedImage _img;
        private Vector2 _pos, _ideal;
        private int _steady;

        internal FpImageEvent(Conversation owner, SSOracleBehavior fp, string name, int time) : base(owner, 0)
        {
            _fp = fp;
            _name = name;
            _time = time;
        }

        public override bool IsOver => age >= _time;

        private float Score(Vector2 p)
        {
            Room room = _fp.oracle.room;
            Player player = _fp.player;
            IntVector2 t = room.GetTilePosition(p);
            if (t.x < 0 || t.y < 0 || t.x >= room.TileWidth || t.y >= room.TileHeight || room.GetTile(t).Solid || player == null || player.room != room) return float.MaxValue;
            float s = Mathf.Abs(Vector2.Distance(p, player.DangerPos) - 250f);
            s -= Mathf.Min(room.aimap.getTerrainProximity(t.x, t.y), 9f) * 30f;
            s -= Vector2.Distance(p, _fp.nextPos) * 0.5f;
            foreach (Oracle.OracleArm.Joint j in _fp.oracle.arm.joints) s -= Mathf.Min(Vector2.Distance(p, j.pos), 100f) * 10f;
            if (_fp.oracle.graphicsModule is OracleGraphics g)
                for (int k = 0; k < g.umbCord.coord.GetLength(0); k += 3) s -= Mathf.Min(Vector2.Distance(p, g.umbCord.coord[k, 0]), 100f);
            return s;
        }

        private void Pick()
        {
            Room room = _fp.oracle.room;
            _steady += (int)Custom.LerpMap(Vector2.Distance(_pos, _ideal), 0f, 200f, 1f, 10f);
            var v = new Vector2(Random.value * room.PixelWidth, Random.value * room.PixelHeight);
            if (Score(v) + 40f < Score(_ideal)) { _ideal = v; _steady = 0; }
            v = _ideal + Custom.RNV() * (Random.value * 40f);
            if (Score(v) + 20f < Score(_ideal)) { _ideal = v; _steady = 0; }
            if (_steady > 300)
            {
                _pos = Vector2.Lerp(_pos, _ideal, 0.1f);
                _pos = Custom.MoveTowards(_pos, _ideal, 10f);
            }
            if (Random.value < 1f / 30f)
            {
                _ideal += Custom.RNV() * (Random.value * 30f);
                _pos += Custom.RNV() * (Random.value * 30f);
            }
        }

        public override void Activate()
        {
            base.Activate();
            Room room = _fp.oracle.room;
            using (Creatures.MonsterSprites.Use("fp_trial")) _img = new ProjectedImage(FpScenes.ImageFrames(_name), 15);
            Creatures.MonsterSprites.Bind(_img, "fp_trial");
            room.AddObject(_img);
            _ideal = _fp.oracle.firstChunk.pos + new Vector2(0f, 120f);
            for (int i = 0; i < 300; i++) Pick();
            _pos = _ideal;
            _img.pos = _img.lastPos = _pos;
            _img.alpha = _img.lastAlpha = 0f;
            room.PlaySound(SoundID.SS_AI_Image, 0f, 1f, 1f);
        }

        public override void Update()
        {
            base.Update();
            if (_img == null) return;
            Pick();
            _img.setPos = _pos;
            if (age >= _time - 1) { _img.Destroy(); _img = null; }
        }
    }

    // 对话行 {"mark": 帧数}：雨世界给印记的念力，结束时一声轰响落空，玩家身上不留印记
    internal sealed class FpMarkEvent : Conversation.DialogueEvent
    {
        private readonly SSOracleBehavior _fp;
        private readonly int _time;

        internal FpMarkEvent(Conversation owner, SSOracleBehavior fp, int time) : base(owner, 0)
        {
            _fp = fp;
            _time = time;
        }

        public override bool IsOver => age >= _time + 40;

        public override void Activate()
        {
            base.Activate();
            FpTalk.SetHand(_fp, true);
            Player p = _fp.player;
            if (p != null && p.room == _fp.oracle.room) _fp.oracle.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Telekenisis, p.mainBodyChunk);
        }

        public override void Update()
        {
            base.Update();
            Player p = _fp.player;
            if (p == null || p.room != _fp.oracle.room || age > _time) return;
            Room room = p.room;
            if (Random.value < Mathf.InverseLerp(0f, _time, age) * 0.5f)
                room.AddObject(new Spark(p.mainBodyChunk.pos + Custom.RNV() * 30f, Custom.RNV() * 4f, Color.white, null, 10, 20));
            if (age != _time) return;
            FpTalk.SetHand(_fp, false);
            room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, p.mainBodyChunk, false, 0.6f, 0.7f);
            room.AddObject(new ShockWave(p.mainBodyChunk.pos, 120f, 0.2f, 10));
            for (int i = 0; i < 12; i++)
                room.AddObject(new Spark(p.mainBodyChunk.pos, Custom.RNV() * (Random.value * 20f), new Color(0.5f, 0.5f, 0.55f), null, 15, 40));
            Log.Info("fp: mark fizzled");
        }
    }
}
