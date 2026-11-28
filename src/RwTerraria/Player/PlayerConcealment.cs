using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 拟态披膜：站定后角色淡出并躲过雨世界视觉检测；穿齐蜥鳞套时隐身中的第一击 3 倍伤害。
    internal sealed class PlayerConcealment
    {
        private const int FadeFrames = 18, AmbushFrames = 60, AmbushMult = 3;

        private static int WaitFrames(Player p) => PlayerStats.Of(p).Flag("lizardSet") ? 30 : 60;
        private static readonly GameTable<Player, PlayerConcealment> Table = new GameTable<Player, PlayerConcealment>();
        private int _stillFrames;
        private int _lastTick = -1, _ambushUntil = -1;
        private Room _room;
        private readonly System.Collections.Generic.HashSet<ArtificialIntelligence> _witnesses = new System.Collections.Generic.HashSet<ArtificialIntelligence>();

        internal static void Enable()
        {
            On.ArtificialIntelligence.VisualContact_BodyChunk += (orig, self, chunk) =>
                !(chunk.owner is Player p && (EchoPowers.Lingering(p) || Hidden(p) && !Table.GetValue(p, _ => new PlayerConcealment())._witnesses.Contains(self))) && orig(self, chunk);
            CreatureHealth.OnPlayerStrike += (p, c, damage) => { if (damage > 0) Reveal(p); };
            PlayerHealth.OnHit += hit =>
            {
                if (hit.Damage <= 0) return;
                Reveal(hit.Player);
                if (Table.TryGetValue(hit.Player, out PlayerConcealment state)) state._ambushUntil = -1;
            };
        }

        private static bool Eligible(Player p)
        {
            TerraBody body = TerraBody.Of(p);
            return body != null && !p.dead && p.room != null && !p.inShortcut && !p.enteringShortCut.HasValue
                && PlayerStats.Of(p).Flag("mimicMembrane") && !body.Crawling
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
            int wait = WaitFrames(p);
            state._stillFrames = Eligible(p) ? Mathf.Min(wait, state._stillFrames + 1) : 0;
            if (state._stillFrames < wait) state._witnesses.Clear();
            else if (PlayerStats.Of(p).Flag("lizardSet")) state._ambushUntil = TerraInput.Ticks + AmbushFrames;
            if (state._stillFrames == wait - 1)
            {
                foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
                    if (ac.abstractAI?.RealAI is ArtificialIntelligence ai && ai.VisualContact(p.mainBodyChunk)) state._witnesses.Add(ai);
            }
        }

        internal static int Ambush(Player p, int damage)
        {
            if (!Table.TryGetValue(p, out PlayerConcealment state) || TerraInput.Ticks > state._ambushUntil) return damage;
            state._ambushUntil = -1;
            return damage * AmbushMult;
        }

        internal static void Reveal(Player p)
        {
            if (Table.TryGetValue(p, out PlayerConcealment state)) state._stillFrames = 0;
        }

        internal static bool Hidden(Player p) => Table.TryGetValue(p, out PlayerConcealment state)
            && state._room == p.room && state._lastTick >= TerraInput.Ticks - 1 && state._stillFrames >= WaitFrames(p) && Eligible(p);

        internal static float Opacity(Player p)
        {
            if (!Table.TryGetValue(p, out PlayerConcealment state) || state._room != p.room
                || state._lastTick < TerraInput.Ticks - 1 || !Eligible(p)) return 1f;
            int wait = WaitFrames(p);
            return Mathf.Lerp(1f, 0.08f, Mathf.InverseLerp(wait - Mathf.Min(FadeFrames, wait / 2), wait, state._stillFrames));
        }
    }
}
