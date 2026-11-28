using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    internal sealed class DialogueBranch
    {
        internal string Who, Id;
        internal bool Manual;
        /// <summary>经由谁传话（如 overseer），null 为当面。</summary>
        internal string Via;
        internal object When, Resume;
        internal List<object> Lines, Then;
    }

    // 台词的 {名字} 由 Vars 代入；wait、linger 单位为帧。
    internal sealed class DialogueScript
    {
        internal static readonly Dictionary<string, System.Func<RainWorldGame, string>> Vars = new Dictionary<string, System.Func<RainWorldGame, string>>();

        private static string Say(object text, RainWorldGame game)
        {
            string s = Lang.Text(text);
            foreach (KeyValuePair<string, System.Func<RainWorldGame, string>> v in Vars)
                if (s.Contains("{" + v.Key + "}")) s = s.Replace("{" + v.Key + "}", v.Value(game));
            return s;
        }

        private static readonly Dictionary<string, DialogueScript> Cache = new Dictionary<string, DialogueScript>();

        internal string Who;
        internal bool Enabled;
        internal object Spill;
        internal readonly List<DialogueBranch> Branches = new List<DialogueBranch>();

        internal static DialogueScript Get(string who)
        {
            if (Cache.TryGetValue(who, out DialogueScript s)) return s;
            Dictionary<string, object> d = ContentDb.Read("dialogue/" + who + ".json");
            s = new DialogueScript { Who = who, Enabled = d != null && ContentDb.Bool(d, "enabled", true), Spill = d != null && ContentDb.Has(d, "spill") ? d["spill"] : null };
            foreach (object o in ContentDb.List(d, "branches"))
            {
                if (!(o is Dictionary<string, object> b)) continue;
                s.Branches.Add(new DialogueBranch
                {
                    Who = who,
                    Id = ContentDb.Str(b, "id", "branch" + s.Branches.Count),
                    Manual = ContentDb.Bool(b, "manual"),
                    Via = ContentDb.Str(b, "via", null),
                    When = ContentDb.Has(b, "when") ? b["when"] : null,
                    Resume = ContentDb.Has(b, "resume") ? b["resume"] : null,
                    Lines = ContentDb.List(b, "lines"),
                    Then = ContentDb.List(b, "then"),
                });
            }
            Log.Info($"dialogue {who}: {(s.Enabled ? "enabled" : "disabled")}, {s.Branches.Count} branches");
            return Cache[who] = s;
        }

        internal DialogueBranch Pick(RainWorldGame game, string via = null)
        {
            foreach (DialogueBranch b in Branches)
                if (!b.Manual && b.Via == via && Conditions.Check(b.When, game)) return b;
            return null;
        }

        internal DialogueBranch Find(string id) => Branches.Find(b => b.Id == id);

        /// <summary>custom 先于内置项处理，返回 null 表示不认得；say 与 do 的 when 轮到该行时才判断。</summary>
        internal static void Fill(Conversation conv, DialogueBranch b, ActionContext ctx, System.Func<Dictionary<string, object>, Conversation.DialogueEvent> custom = null)
        {
            foreach (object o in b.Lines)
            {
                if (o is string str) { conv.events.Add(new DialogueText(conv, 0, Lang.Text(str), 0)); continue; }
                if (!(o is Dictionary<string, object> l)) continue;
                object when = ContentDb.Has(l, "when") ? l["when"] : null;
                if (ContentDb.Has(l, "say")) conv.events.Add(new DialogueText(conv, ContentDb.Int(l, "wait", 0), Say(l["say"], ctx.Game), ContentDb.Int(l, "linger", 0), when, ctx.Game));
                else if (ContentDb.Has(l, "do")) conv.events.Add(new DialogueAction(conv, ContentDb.List(l, "do"), ctx, when, Get(b.Who).Spill));
                else if (!Conditions.Check(when, ctx.Game)) continue;
                else if (custom?.Invoke(l) is Conversation.DialogueEvent ev) conv.events.Add(ev);
                else if (ContentDb.Has(l, "wait")) conv.events.Add(new Conversation.WaitEvent(conv, ContentDb.Int(l, "wait", 0)));
            }
            if (b.Then.Count > 0) conv.events.Add(new DialogueAction(conv, b.Then, ctx, null, Get(b.Who).Spill));
        }
    }

    internal sealed class DialogueText : Conversation.TextEvent
    {
        private readonly object _when;
        private readonly RainWorldGame _game;
        private bool _skipped;

        internal DialogueText(Conversation owner, int wait, string text, int linger, object when = null, RainWorldGame game = null) : base(owner, wait, text, linger)
        {
            _when = when;
            _game = game;
        }

        public override bool IsOver => _skipped || base.IsOver;

        public override void Activate()
        {
            if (!Conditions.Check(_when, _game)) { _skipped = isActivated = true; return; }
            DialogFont.Ensure(owner.dialogBox, text);
            IteratorModule.Shown(text);
            base.Activate();
        }
    }

    internal sealed class DialogueAction : Conversation.DialogueEvent
    {
        private readonly List<object> _actions;
        private readonly ActionContext _ctx;

        private readonly object _when, _spill;

        internal DialogueAction(Conversation owner, List<object> actions, ActionContext ctx, object when = null, object spill = null) : base(owner, 0)
        {
            _actions = actions;
            _ctx = ctx;
            _when = when;
            _spill = spill;
        }

        /// <summary>events[0] 是正在进行的这一项。</summary>
        public override void Activate()
        {
            base.Activate();
            _ctx.Spilled = 0;
            if (Conditions.Check(_when, _ctx.Game)) StoryActions.Run(_actions, _ctx);
            if (_ctx.Spilled > 0) owner.events.Insert(1, new DialogueText(owner, 0, _spill != null ? Lang.Text(_spill) : Lang.Get("dialogue.spill"), 40));
        }
    }
}
