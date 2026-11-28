using System;
using System.Collections.Generic;
using System.Reflection;
using MoreSlugcats;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.Bosses.FpTrial
{
    [BossBehavior("fp_trial")]
    internal sealed class FpTrialBoss : Boss
    {
        private enum Stage { Activate, Transition, Gap, Attack }

        private static Dictionary<string, Type> _patterns;
        private static FpTrialBoss _current;

        private static string Forced;

        private SSOracleBehavior _fp;
        private FpPattern _pattern;
        private Stage _stage;
        private int _timer, _phaseSeen, _cycle;
        private string _last;

        /// <summary>雨世界代码常重设 UnityEngine.Random 的种子，选招与落点不能用它。</summary>
        internal static readonly System.Random Rng = new System.Random();
        private bool _fresh;
        private LightningMachine _bolt;
        private float _gather;

        internal StShell St { get; private set; }
        internal FpMarbles Marbles { get; private set; }

        internal override string Move => _stage == Stage.Attack ? _pattern?.Name : _stage.ToString().ToLowerInvariant();

        internal Oracle Oracle => _fp?.oracle;

        internal static StShell ShellOf(Oracle o) => _current != null && _current.Oracle == o && _current.St != null ? _current.St : null;

        internal override Creature Spawn(Room room)
        {
            _fp = FpTalk.Find(room);
            if (_fp == null) { Log.Error("boss fp_trial: no Five Pebbles in " + room.abstractRoom.name); return null; }
            Creature c = BossProxy.Spawn(room, _fp.oracle.firstChunk.pos, ContentDb.Float(ContentDb.Obj(Def.Raw, "vulnerable"), "radius", 24f));
            if (c == null) return null;
            _current = this;
            St = new StShell(this, _fp.oracle);
            Marbles = new FpMarbles(this, ContentDb.Obj(Def.Raw, "pearls"));
            Marbles.Claim(_fp.oracle);
            _gather = 0f;
            FpTalk.StartFight(_fp);
            FpTalk.FightGravity = false;
            _pattern = null;
            _last = null;
            _phaseSeen = 0;
            _cycle = 0;
            _fresh = true;
            _stage = _quick ? Stage.Transition : Stage.Activate;
            _quick = false;
            _timer = 0;
            MoveTo(St.B.midPoint);
            room.PlaySound(SoundID.SS_AI_Give_The_Mark_Telekenisis, 0f, 1f, 0.8f);
            return c;
        }

        internal override void FightUpdate(Player player)
        {
            if (Body == null || _fp == null) return;
            BossProxy.Place(Body, _fp.oracle.bodyChunks[0].pos, _fp.oracle.bodyChunks[1].pos);
            if (_fp.action != FpTalk.Fight) FpTalk.StartFight(_fp);
            FpTalk.FightGravity = false;
            St.Player = player;
            if (Phase != _phaseSeen) BeginTransition();
            FpTalk.SetHand(_fp, _stage == Stage.Attack && _pattern != null && _pattern.Aims);
            if (_stage != Stage.Activate) _gather = 1f;
            Marbles.Update(player, _gather);
            switch (_stage)
            {
                case Stage.Activate: Activate(); break;
                case Stage.Transition:
                    if (++_timer >= Ticks(ContentDb.Float(Def.Raw, "transition", 2f))) StartPattern();
                    break;
                case Stage.Gap:
                    if (--_timer <= 0) StartPattern();
                    break;
                case Stage.Attack:
                    _pattern.Tick(player);
                    _pattern.T++;
                    if (_pattern.Len > 0 && _pattern.T >= _pattern.Len) EndPattern();
                    break;
            }
        }

        private void Activate()
        {
            Room room = _fp.oracle.room;
            Vector2 pos = _fp.oracle.firstChunk.pos;
            int len = Ticks(ContentDb.Float(Def.Raw, "activate", 5f));
            if (_timer++ == 0)
            {
                _bolt = new LightningMachine(pos, pos, pos + new Vector2(0f, 10f), 0f, false, true, 0.3f, 1f, 1f) { volume = 0.8f, impactType = 3 };
                room.AddObject(_bolt);
            }
            float k = (float)_timer / (len * 0.75f);
            _bolt.pos = pos;
            _bolt.startPoint = new Vector2(Mathf.Lerp(pos.x, 150f, k * 2f - 2f), pos.y);
            _bolt.endPoint = new Vector2(Mathf.Lerp(pos.x, 150f, k * 2f - 2f), pos.y + 10f);
            _bolt.chance = Mathf.Lerp(0f, 0.7f, k);
            _gather = Mathf.Clamp01(k);
            room.game.cameras[0].ScreenMovement(null, Vector2.zero, Mathf.Lerp(0f, 2f, k));
            if (_timer < len) return;
            RemoveBolt();
            Note("activated");
            StartPattern();
        }

        private void BeginTransition()
        {
            _phaseSeen = Phase;
            EndPattern(false);
            ClearShots();
            RemoveBolt();
            Marbles.RecallAll();
            Room room = _fp.oracle.room;
            room.AddObject(new ShockWave(_fp.oracle.firstChunk.pos, 500f, 0.4f, 30));
            room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, 0f, 1f, 0.7f + UnityEngine.Random.value * 0.25f);
            MoveTo(St.B.midPoint);
            _stage = Stage.Transition;
            _timer = 0;
            _last = null;
            _cycle = 0;
            _fresh = true;
            Note($"phase {Phase} ({ContentDb.Str(PhaseData, "name", "")}), life {Health?.Life}/{Health?.LifeMax}");
        }

        private bool _soulLoss, _quick;

        internal override void BeginRetreat()
        {
            _soulLoss = true;
            RetreatTicks = 0;
            EndPattern(false);
            ClearShots();
            RemoveBolt();
            Marbles?.RecallAll();
            FpTalk.SetHand(_fp, false);
            if (St != null) MoveTo(St.B.midPoint);
        }

        // 收招、召回弹珠、飘回中央；这期间玩家复活就接着打
        internal override bool Retreat()
        {
            if (Body == null || _fp == null) return true;
            BossProxy.Place(Body, _fp.oracle.bodyChunks[0].pos, _fp.oracle.bodyChunks[1].pos);
            FpTalk.FightGravity = false;
            Marbles?.Update(null, _gather);
            return ++RetreatTicks >= Ticks(ContentDb.Float(Def.Raw, "retreatSeconds", 3f));
        }

        internal override void Rejoin()
        {
            _soulLoss = false;
            _stage = Stage.Gap;
            _timer = Ticks(1f);
        }

        internal override void IdleUpdate(Player player)
        {
            if (!_soulLoss) return;
            SSOracleBehavior fp = FpTalk.Find(player.room);
            if (fp == null || fp.action == FpTalk.Fight || FpTalk.TrialDone(player.room.game)) return;
            _soulLoss = false;
            _quick = true;
            FpTalk.Say(fp, Story.Add("fp_soul", 1, player.room.game) == 1 ? "soul_first" : "soul_again", true);
        }

        internal override void Despawn()
        {
            Stop();
            Room room = _fp?.oracle.room;
            FpTalk.EndFight(_fp, PlayerSys.TerraPlayers.Any(room?.game, p => !p.dead && p.room == room));
            base.Despawn();
        }

        internal override void Defeated()
        {
            Stop();
            base.Despawn();
            if (_fp == null) return;
            _fp.oracle.room.PlaySound(SoundID.SS_AI_Exit_Work_Mode, 0f, 1f, 1f);
            FpTalk.Say(_fp, ContentDb.Str(Def.Raw, "defeatBranch", "debrief"), true);
        }

        private void Stop()
        {
            EndPattern(false);
            ClearShots();
            RemoveBolt();
            Marbles?.Release();
            FpTalk.SetHand(_fp, false);
            if (_current == this) _current = null;
        }

        private void RemoveBolt()
        {
            _bolt?.Destroy();
            _bolt = null;
        }

        private void ClearShots()
        {
            Room room = _fp?.oracle.room;
            if (room == null || St == null) return;
            foreach (UpdatableAndDeletable u in new List<UpdatableAndDeletable>(room.updateList))
            {
                if (!St.Owns(u)) continue;
                if (u is STOracleBehavior.KarmicBomb k) k.karmaSymbol?.Destroy();
                u.Destroy();
            }
        }

        internal void MoveTo(Vector2 at) => _fp?.SetNewDestination(at);

        internal void Force(string name)
        {
            EndPattern(false);
            Forced = name;
            StartPattern();
        }

        internal override void TesterRestart(RainWorldGame game)
        {
            Story.SetState(FpTalk.Line, "fought", game);
            SSOracleBehavior fp = FpTalk.Find(Room);
            if (fp != null && fp.action != FpTalk.Fight) FpTalk.Say(fp, "fight_resume", false);
        }

        internal override bool ForceMove(string key, Player player)
        {
            if (_fp == null || _stage == Stage.Activate || PatternType(key) == null) return false;
            Force(key);
            return true;
        }

        private void StartPattern()
        {
            var names = new List<string>(ContentDb.Strs(PhaseData, "patterns"));
            if (names.Count == 0) { _stage = Stage.Gap; _timer = Ticks(1f); return; }
            string name;
            string first = ContentDb.Str(PhaseData, "first");
            if (Forced != null) { name = Forced; Forced = null; }
            else if (_fresh && !string.IsNullOrEmpty(first)) name = first;
            else if (ContentDb.Str(PhaseData, "order", "random") == "cycle" || names.Count == 1) name = names[_cycle++ % names.Count];
            else name = PickOther(names, _last);
            Type t = PatternType(name);
            if (t == null) { Log.Warn($"boss fp_trial: unknown pattern '{name}'"); _stage = Stage.Gap; _timer = Ticks(1f); return; }
            _pattern = (FpPattern)Activator.CreateInstance(t, true);
            _pattern.Init(this, name, ContentDb.Obj(ContentDb.Obj(Def.Raw, "patterns"), name));
            _last = name;
            _fresh = false;
            _stage = Stage.Attack;
            Note("pattern " + name);
            _pattern.Start();
        }

        internal static string PickOther(List<string> names, string last)
        {
            List<string> pick = names.FindAll(n => n != last);
            return pick[Rng.Next(pick.Count)];
        }

        private void EndPattern(bool gap = true)
        {
            if (_pattern == null) return;
            _pattern = null;
            Marbles?.DropHeld();
            if (!gap) return;
            _stage = Stage.Gap;
            _timer = Ticks(ContentDb.Float(PhaseData, "gap", 1f));
        }

        private static Type PatternType(string name)
        {
            if (_patterns == null)
            {
                _patterns = new Dictionary<string, Type>();
                foreach (Type t in Core.ModTypes.All)
                    if (t.GetCustomAttribute<FpPatternAttribute>() is FpPatternAttribute a) _patterns[a.Name] = t;
            }
            return _patterns.TryGetValue(name, out Type r) ? r : null;
        }
    }
}
