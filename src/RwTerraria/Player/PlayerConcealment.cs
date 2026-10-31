using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 拟态披膜的站定状态同时驱动角色淡出与雨世界视觉检测；已有追踪记忆、声音和碰撞照常处理。
    internal sealed class PlayerConcealment
    {
        private const int WaitFrames = 90, FadeFrames = 18;
        private static readonly ConditionalWeakTable<Player, PlayerConcealment> Table = new ConditionalWeakTable<Player, PlayerConcealment>();
        private int _stillFrames;
        private int _lastTick = -1;
        private Room _room;

        internal static void Enable()
        {
            On.ArtificialIntelligence.VisualContact_BodyChunk += (orig, self, chunk) =>
                !(chunk.owner is Player p && Hidden(p)) && orig(self, chunk);
            CreatureHealth.OnPlayerStrike += (p, c, damage) => { if (damage > 0) Reveal(p); };
            PlayerHealth.OnHit += hit => { if (hit.Damage > 0) Reveal(hit.Player); };
        }

        private static bool Eligible(Player p)
        {
            TerraBody body = TerraBody.Of(p);
            return body != null && !p.dead && p.room != null && !p.inShortcut && !p.enteringShortCut.HasValue
                && PlayerStats.Of(p).Flag("mimicMembrane") && PlayerMount.For(p).Def == null
                && p.grabbedBy.Count == 0 && TerraPlayerState.For(p).Grounded && body.Velocity.sqrMagnitude < 0.01f
                && !ItemUser.For(p).Attacking
                && !TerraInput.IsHeld(TerraAction.Left) && !TerraInput.IsHeld(TerraAction.Right) && !TerraInput.IsHeld(TerraAction.Jump);
        }

        internal static void Tick(Player p)
        {
            PlayerConcealment state = Table.GetValue(p, _ => new PlayerConcealment());
            if (state._room != p.room || state._lastTick < TerraInput.Ticks - 1) state._stillFrames = 0;
            state._room = p.room;
            state._lastTick = TerraInput.Ticks;
            state._stillFrames = Eligible(p) ? Mathf.Min(WaitFrames, state._stillFrames + 1) : 0;
        }

        internal static void Reveal(Player p)
        {
            if (Table.TryGetValue(p, out PlayerConcealment state)) state._stillFrames = 0;
        }

        internal static bool Hidden(Player p) => Table.TryGetValue(p, out PlayerConcealment state)
            && state._room == p.room && state._lastTick >= TerraInput.Ticks - 1 && state._stillFrames >= WaitFrames && Eligible(p);

        internal static float Opacity(Player p)
        {
            if (!Table.TryGetValue(p, out PlayerConcealment state) || state._room != p.room
                || state._lastTick < TerraInput.Ticks - 1 || !Eligible(p)) return 1f;
            return Mathf.Lerp(1f, 0.08f, Mathf.InverseLerp(WaitFrames - FadeFrames, WaitFrames, state._stillFrames));
        }
    }
}
