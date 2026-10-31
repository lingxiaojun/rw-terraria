using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Creatures.Moves
{
    // 招式：预兆 → 出招 → 收招，每段是宿主上的一个具名状态（Move 名即状态名）。
    // 数值统一取 Root[Key] 叠加当前战斗阶段的 Phase[Key]（px、px/tick、秒），速度另乘 Phase.speed。
    // 招式自己判断取消（目标够不着、被挡），经 End 回报结果，由驱动方决定接下来做什么。
    internal abstract class Move
    {
        internal enum Stage { Telegraph, Active, Recovery }

        /// <summary>Done：正常收招；Stunned：被打断进入眩晕后结束；Cancelled：没出成，可稍后重试。</summary>
        internal enum Result { Done, Stunned, Cancelled }

        protected readonly MoveBehavior Host;
        internal readonly string Key;

        internal Stage Current { get; private set; }

        protected Move(MoveBehavior host, string key)
        {
            Host = host;
            Key = key;
            host.Add(this);
        }

        protected Lizard Liz => Host.Liz;
        protected int T => Host.T;
        protected int Len => Host.Len;
        protected string State => Host.State;

        internal abstract void Begin(Player p);

        internal abstract void Tick(Player p);

        internal virtual void Track(Player p) { }

        /// <summary>当前状态交给雨世界 AI 移动（跑向某处），不暂停雨世界行动。</summary>
        internal virtual bool AiDriven => false;

        internal virtual void SteerAI(LizardAI ai) { }

        protected void Enter(string state, Stage stage, int len)
        {
            Current = stage;
            Host.Enter(this, state, len);
        }

        protected void End(Result r) => Host.End(this, r);

        protected void Cancel(string why)
        {
            Note(why);
            End(Result.Cancelled);
        }

        protected void Note(string msg) => Host.Note(msg);

        protected Dictionary<string, object> Parameters => Host.Parameters(Key);

        protected float Num(string key, float def) => ContentDb.Float(Parameters, key, def);

        protected int Seconds(string key, float def) => Ticks(Num(key, def));

        internal static int Ticks(float seconds) => UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(seconds * 40f));
    }
}
