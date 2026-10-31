using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 五块卵石：一次进房谈一次，玩家离房 40 tick 后重置；Fight 留给试炼 Boss，ThrowOut 用重力把玩家托进出口竖井；试炼打完后右键打开对话框。
    // 雨世界子行为切换只认它自己的动作，所以 NewAction 后手动切到 FpBehavior。
    internal static class FpTalk
    {
        internal const string Line = "fp", DebriefBranch = "debrief";

        internal static bool TrialDone(RainWorldGame game) => Story.Reached(Line, "won", game);

        internal static SSOracleBehavior.Action Talk, Fight, ThrowOut;
        internal static SSOracleBehavior.SubBehavior.SubBehavID SubId;

        internal static bool? FightGravity;

        internal sealed class State
        {
            internal bool Talked, Hand, Hold;
            internal string Forced, Branch;
            internal string Next;
        }

        private static readonly ConditionalWeakTable<SSOracleBehavior, State> States = new ConditionalWeakTable<SSOracleBehavior, State>();

        internal static State StateOf(SSOracleBehavior b) => States.GetOrCreateValue(b);

        internal static DialogueScript Script => DialogueScript.Get("fp");

        internal static bool Active(SSOracleBehavior b) =>
            b?.oracle?.room != null && b.oracle.ID == Oracle.OracleID.SS && b.oracle.room.abstractRoom.name == "SS_AI"
            && b.oracle.room.game.IsStorySession && Script.Enabled;

        internal static SSOracleBehavior Find(Room room)
        {
            if (room == null) return null;
            foreach (UpdatableAndDeletable u in room.updateList)
                if (u is Oracle o && o.oracleBehavior is SSOracleBehavior b && Active(b)) return b;
            return null;
        }

        internal static void SetTalked(SSOracleBehavior b, bool talked) => StateOf(b).Talked = talked;

        internal static float AimAngle = -1f;

        internal static void SetHand(SSOracleBehavior b, bool on) { if (b != null) StateOf(b).Hand = on; }

        internal static void StartFight(SSOracleBehavior b)
        {
            FightGravity = null;
            b.NewAction(Fight);
        }

        internal static void EndFight(SSOracleBehavior b, bool rearm)
        {
            FightGravity = null;
            if (b == null) return;
            SetHand(b, false);
            if (b.action == Fight) b.NewAction(SSOracleBehavior.Action.General_Idle);
            b.UnlockShortcuts();
            SetTalked(b, !rearm);
        }

        internal static void Say(SSOracleBehavior b, string id, bool hold)
        {
            if (b.action == Talk) b.NewAction(SSOracleBehavior.Action.General_Idle);
            State s = StateOf(b);
            s.Talked = true;
            s.Forced = id;
            s.Hold = hold;
            s.Hand = false;
            FightGravity = null;
            if (hold) b.SetNewDestination(b.oracle.firstChunk.pos);
            b.NewAction(Talk);
        }

        internal static void Enable()
        {
            Talk = new SSOracleBehavior.Action("RwTerraria_Talk", true);
            Fight = new SSOracleBehavior.Action("RwTerraria_Fight", true);
            ThrowOut = new SSOracleBehavior.Action("RwTerraria_ThrowOut", true);
            SubId = new SSOracleBehavior.SubBehavior.SubBehavID("RwTerraria", true);

            On.SSOracleBehavior.SeePlayer += (orig, self) =>
            {
                if (!Active(self)) { orig(self); return; }
                if (self.timeSinceSeenPlayer < 0) self.timeSinceSeenPlayer = 0;
                if (StateOf(self).Talked || self.action == Talk || self.action == Fight || self.action == ThrowOut) return;
                if (IteratorModule.Talking != null && IteratorModule.Talking != "fp") return;
                self.NewAction(Talk);
            };

            On.SSOracleBehavior.NewAction += (orig, self, next) =>
            {
                SSOracleBehavior.Action old = self.action;
                orig(self, next);
                if ((next != Talk && next != Fight && next != ThrowOut) || !Active(self)) return;
                SSOracleBehavior.SubBehavior sub = self.allSubBehaviors.Find(s => s.ID == SubId);
                if (sub == null)
                {
                    sub = new FpBehavior(self);
                    self.allSubBehaviors.Add(sub);
                }
                if (self.currSubBehavior == sub) return;
                sub.Activate(old, next);
                self.currSubBehavior.Deactivate();
                self.currSubBehavior = sub;
            };

            On.SSOracleBehavior.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (!Active(self)) return;
                if (self.playerOutOfRoomCounter > 40 && self.action != Talk) SetTalked(self, false);
                FpScenes.Guard(self);
            };

            On.SSOracleBehavior.HandTowardsPlayer += (orig, self) => orig(self) || (States.TryGetValue(self, out State s) && s.Hand);
            // 雨世界 HandTowardsPlayer 每帧只给手加 3 的速度，零重力里拉不直手臂：举手时直接把手速度拉向玩家
            On.OracleGraphics.Update += (orig, self) =>
            {
                orig(self);
                if (!(self.oracle?.oracleBehavior is SSOracleBehavior b) || b.player == null || !States.TryGetValue(b, out State s) || !s.Hand) return;
                GenericBodyPart h = self.hands[0];
                h.vel = Vector2.Lerp(h.vel, (b.player.mainBodyChunk.pos - h.pos).normalized * 10f, 0.5f);
            };

            UI.NpcUi.HostAt.Add(HostAt);
        }


        private const float ReachPx = 220f, ClickPx = 40f;

        private static bool Idle(SSOracleBehavior b) => b.action != Talk && b.action != Fight && b.action != ThrowOut && b.conversation == null;

        private static UI.NpcUi.ChatHost HostAt(Player p, Vector2 mouse)
        {
            SSOracleBehavior b = Find(p.room);
            if (b == null || !TrialDone(p.room.game) || !Idle(b)) return null;
            if (!Custom.DistLess(mouse, b.oracle.bodyChunks[0].pos, ClickPx) && !Custom.DistLess(mouse, b.oracle.bodyChunks[1].pos, ClickPx)) return null;
            if (!InReach(p, b)) return null;
            Dictionary<string, object> npc = ContentDb.Obj(ContentDb.Read("base/dialogue/fp.json"), "npc");
            var h = new UI.NpcUi.ChatHost { Id = "fp", Shop = ContentDb.Str(npc, "shop"), InReach = q => InReach(q, b) && Idle(b) };
            foreach (object o in ContentDb.List(npc, "lines")) h.Lines.Add(Lang.Text(o));
            return h;
        }

        private static bool InReach(Player p, SSOracleBehavior b) =>
            p.room != null && p.room == b.oracle.room && Custom.DistLess(p.mainBodyChunk.pos, b.oracle.firstChunk.pos, ReachPx);

        internal static bool Host(SSOracleBehavior b, string key, Dictionary<string, object> a)
        {
            switch (key)
            {
                case "branch": StateOf(b).Next = ContentDb.Str(a, "branch"); return true;
                case "fx": FpScenes.Fx(b, ContentDb.Str(a, "fx")); return true;
                case "oracle": break;
                default: return false;
            }
            string what = ContentDb.Str(a, "oracle", "idle");
            b.conversation = null;
            IteratorModule.Ended("fp");
            switch (what)
            {
                case "throwOut": b.NewAction(ThrowOut); break;
                case "politeThrowOut": b.NewAction(SSOracleBehavior.Action.ThrowOut_Polite_ThrowOut); break;
                default: b.NewAction(SSOracleBehavior.Action.General_Idle); b.getToWorking = 1f; break;
            }
            return true;
        }
    }

    internal sealed class FpConversation : SSOracleBehavior.PebblesConversation
    {
        internal FpConversation(SSOracleBehavior owner, SSOracleBehavior.ConversationBehavior behav)
            : base(owner, behav, ID.None, owner.dialogBox) { }

        public override void AddEvents() { }
    }

    // 对话行 {"aim": 台词 id, "delay", "after"}：举手指向玩家并说台词，delay 帧后按雨世界 KillOnSight 的方式蓄力（killFac），
    // 满了只在玩家身上冒火花、不伤人，再等 after 帧
    internal sealed class FpAimEvent : Conversation.DialogueEvent
    {
        private readonly SSOracleBehavior _fp;
        private readonly string _text;
        private readonly int _delay, _after;
        private int _done = -1;

        internal FpAimEvent(Conversation owner, SSOracleBehavior fp, string text, int delay, int after) : base(owner, 0)
        {
            _fp = fp;
            _text = text;
            _delay = delay;
            _after = after;
        }

        public override bool IsOver => _done >= 0 && age >= _done + _after;

        public override void Activate()
        {
            base.Activate();
            FpTalk.SetHand(_fp, true);
            DialogFont.Ensure(owner.dialogBox, _text);
            IteratorModule.Shown(_text);
            owner.dialogBox.NewMessage(_text, 10);
        }

        public override void Update()
        {
            base.Update();
            if (!isActivated || _done >= 0 || age < _delay) return;
            Player p = _fp.player;
            if (p == null || p.room != _fp.oracle.room) return;
            _fp.killFac += 0.025f;
            if (_fp.killFac < 1f) return;
            _fp.killFac = 0f;
            for (int k = 0; k < 20; k++)
                p.room.AddObject(new Spark(p.mainBodyChunk.pos, Custom.RNV() * (Random.value * 40f), Color.white, null, 30, 120));
            p.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, p.mainBodyChunk, false, 0.5f, 1.4f);
            if (_fp.oracle.graphicsModule is OracleGraphics g)
            {
                Vector2 body = _fp.oracle.firstChunk.pos;
                FpTalk.AimAngle = Vector2.Angle(g.hands[0].pos - body, p.mainBodyChunk.pos - body);
                Log.Info($"fp: aim hand off by {FpTalk.AimAngle:0} deg, reach {Vector2.Distance(g.hands[0].pos, body):0}");
            }
            FpTalk.SetHand(_fp, false);
            Log.Info("fp: aim fizzled");
            _done = age;
        }
    }

    internal sealed class FpBehavior : SSOracleBehavior.ConversationBehavior
    {
        private FpConversation _conv;

        internal FpBehavior(SSOracleBehavior owner) : base(owner, FpTalk.SubId, Conversation.ID.None) { }

        public override bool Gravity => action == FpTalk.ThrowOut ? false : action != FpTalk.Fight || (FpTalk.FightGravity ?? true);

        private bool Still => action == FpTalk.Fight || (action == FpTalk.Talk && FpTalk.StateOf(owner).Hold);

        public override Vector2? LookPoint => Still && player != null ? player.DangerPos : (Vector2?)null;

        public override void NewAction(SSOracleBehavior.Action oldAction, SSOracleBehavior.Action newAction)
        {
            base.NewAction(oldAction, newAction);
            if (newAction == FpTalk.Talk) _conv = null;
            else FpTalk.StateOf(owner).Hold = false;
        }

        public override void Update()
        {
            base.Update();
            if (_conv != null && _conv.slatedForDeletion)
            {
                if (owner.conversation == _conv) owner.conversation = null;
                _conv = null;
                IteratorModule.Ended("fp");
                FpTalk.SetHand(owner, false);
                FpTalk.State st = FpTalk.StateOf(owner);
                st.Branch = null;
                if (st.Next != null && action == FpTalk.Talk)
                {
                    string next = st.Next;
                    st.Next = null;
                    FpTalk.Say(owner, next, st.Hold);
                    return;
                }
                if (action == FpTalk.Talk)
                {
                    owner.NewAction(SSOracleBehavior.Action.General_Idle);
                    owner.getToWorking = 1f;
                    return;
                }
            }
            if (action == FpTalk.Fight)
            {
                owner.LockShortcuts();
                movementBehavior = SSOracleBehavior.MovementBehavior.ShowMedia;
                return;
            }
            FpTalk.State talk = FpTalk.StateOf(owner);
            if (action == FpTalk.Talk && (talk.Branch == FpTalk.DebriefBranch || talk.Forced == FpTalk.DebriefBranch)) owner.LockShortcuts();
            else owner.UnlockShortcuts();
            if (action == FpTalk.ThrowOut)
            {
                movementBehavior = SSOracleBehavior.MovementBehavior.KeepDistance;
                FpScenes.ThrowOutUpdate(owner, player, inActionCounter);
                return;
            }
            if (action != FpTalk.Talk) return;
            movementBehavior = Still ? SSOracleBehavior.MovementBehavior.ShowMedia : SSOracleBehavior.MovementBehavior.Talk;
            if (owner.playerOutOfRoomCounter > 40) { Abort(); return; }
            if (inActionCounter == 15 && _conv == null) Begin();
        }

        private void Begin()
        {
            RainWorldGame game = oracle.room.game;
            FpTalk.State s = FpTalk.StateOf(owner);
            DialogueBranch b = s.Forced != null ? FpTalk.Script.Find(s.Forced) : FpTalk.Script.Pick(game);
            s.Forced = null;
            s.Next = null;
            s.Branch = b?.Id;
            FpTalk.SetTalked(owner, true);
            if (b == null)
            {
                owner.NewAction(SSOracleBehavior.Action.General_Idle);
                return;
            }
            if (owner.conversation != null)
            {
                owner.conversation.Interrupt("...", 0);
                owner.conversation.Destroy();
            }
            _conv = new FpConversation(owner, this);
            owner.conversation = _conv;
            SSOracleBehavior o = owner;
            var ctx = new ActionContext { Game = game, Player = player, Source = "fp/" + b.Id, Host = (k, a) => FpTalk.Host(o, k, a) };
            FpConversation conv = _conv;
            DialogueScript.Fill(_conv, b, ctx, n => new SSOracleBehavior.PebblesConversation.PauseAndWaitForStillEvent(conv, this, n),
                l => ContentDb.Has(l, "aim") ? new FpAimEvent(conv, o, Lang.Text(l["aim"]), ContentDb.Int(l, "delay", 40), ContentDb.Int(l, "after", 40))
                    : ContentDb.Has(l, "image") ? new FpImageEvent(conv, o, ContentDb.Str(l, "image"), ContentDb.Int(l, "time", 300))
                    : ContentDb.Has(l, "mark") ? new FpMarkEvent(conv, o, ContentDb.Int(l, "mark", 200))
                    : (Conversation.DialogueEvent)null);
            IteratorModule.Began("fp", b.Id);
        }

        private void Abort()
        {
            if (_conv != null)
            {
                _conv.Interrupt("...", 0);
                _conv.Destroy();
                if (owner.conversation == _conv) owner.conversation = null;
                _conv = null;
            }
            IteratorModule.Ended("fp");
            FpTalk.SetHand(owner, false);
            FpTalk.State s = FpTalk.StateOf(owner);
            s.Next = s.Branch = null;
            owner.NewAction(SSOracleBehavior.Action.General_Idle);
            FpTalk.SetTalked(owner, false);
        }
    }
}
