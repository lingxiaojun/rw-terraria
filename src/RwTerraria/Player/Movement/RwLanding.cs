using System.Runtime.CompilerServices;
using RwTerraria.Core;

namespace RwTerraria.PlayerSys
{
    // 按雨世界规则结算的下落：不算泰拉摔落伤害，落差换成蛞蝓猫同高度落下的撞击速度，超过致死速度就死，否则无伤。
    // 泰拉下落有终端速度，所以按落差（取最高点）重算而不比较本体速度。落水、抓绳、滑墙即结束且不结算。
    // 出管道与新玩家的第一次下落走这条规则。
    internal static class RwLanding
    {
        internal const float LethalSpeed = 60f;
        private const float SlugGravity = 0.9f, SlugAirFriction = 0.999f;

        private sealed class State
        {
            internal bool Active;
            internal float TopY;
        }

        private static readonly ConditionalWeakTable<Player, State> Table = new ConditionalWeakTable<Player, State>();

        internal static void Enable()
        {
            On.Player.ctor += (orig, self, abstractCreature, world) =>
            {
                orig(self, abstractCreature, world);
                Begin(self, float.MinValue);
            };
        }

        /// <summary>feetY 为脚底房间 y（向上），未知时传 float.MinValue。</summary>
        internal static void Begin(Player p, float feetY)
        {
            State s = Table.GetValue(p, _ => new State());
            s.Active = true;
            s.TopY = feetY;
        }

        internal static bool Active(Player p) => Table.TryGetValue(p, out State s) && s.Active;

        internal static void Cancel(Player p)
        {
            if (Table.TryGetValue(p, out State s)) s.Active = false;
        }

        internal static void Track(Player p, float feetY)
        {
            if (Table.TryGetValue(p, out State s) && s.Active && feetY > s.TopY) s.TopY = feetY;
        }

        internal static bool Land(Player p, float feetY)
        {
            if (!Table.TryGetValue(p, out State s) || !s.Active) return false;
            s.Active = false;
            float g = SlugGravity * (p.room?.gravity ?? 1f);
            float speed = ImpactSpeed(s.TopY - feetY, g);
            if (speed <= LethalSpeed) return false;
            Log.Info($"vanilla landing: drop {s.TopY - feetY:0} px, impact {speed:0.0} > {LethalSpeed}: lethal");
            PlayerHealth.For(p).Hit(new Hurt { Source = "FallVanilla", Damage = 99999, Vary = false, IgnoreImmune = true, Dodgeable = false, Retaliate = false });
            return true;
        }

        internal static float ImpactSpeed(float drop, float gravity)
        {
            if (drop <= 0f || gravity <= 0f) return 0f;
            float v = 0f, d = 0f;
            for (int i = 0; i < 100000 && d < drop; i++)
            {
                v = (v + gravity) * SlugAirFriction;
                d += v;
            }
            return v;
        }
    }
}
