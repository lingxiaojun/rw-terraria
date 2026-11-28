using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Creatures.Moves
{
    // 招式：预兆 → 出招 → 收招，每段是宿主上的一个具名状态；数值取 Root[Key] 叠加当前战斗阶段的 Phase[Key]。
    internal abstract class Move
    {
        internal enum Result { Done, Stunned, Cancelled }

        protected readonly MoveBehavior Host;
        internal readonly string Key;

        protected Move(MoveBehavior host, string key)
        {
            Host = host;
            Key = key;
        }

        protected Lizard Liz => Host.Liz;
        protected int T => Host.T;
        protected int Len => Host.Len;
        protected string State => Host.State;

        internal abstract void Begin(Creature p);

        internal abstract void Tick(Creature p);

        internal virtual bool AiDriven => false;

        internal virtual void SteerAI(LizardAI ai) { }

        protected void Enter(string state, int len) => Host.Enter(this, state, len);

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
