using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 找玩家的统一入口；联机时含别人的化身。
    internal static class TerraPlayers
    {
        internal static bool IsLocal(Player p) => p != null && !p.isNPC && p.playerState.playerNumber == 0 && Online.OnlineModule.IsMine(p.abstractPhysicalObject);

        /// <summary>泰拉角色接管的玩家，不含 NPC 猫。</summary>
        internal static bool IsTerra(Creature c) => c is Player p && !p.isNPC;

        internal static Player Local(RainWorldGame game)
        {
            if (game == null) return null;
            foreach (AbstractCreature ac in game.Players)
                if (ac.realizedCreature is Player p && IsLocal(p)) return p;
            return null;
        }

        internal static Player Local(Room room) => Local(room?.game) is Player p && p.room == room ? p : null;

        internal static Player Nearest(Room room, Vector2 pos)
        {
            if (room == null) return null;
            Player best = null;
            float bestD = float.MaxValue;
            foreach (Player p in All(room.game))
            {
                if (p.room != room) continue;
                float d = Vector2.Distance(p.mainBodyChunk.pos, pos) + (p.dead || PlayerHealth.For(p).Dead || p.inShortcut ? 1e6f : 0f);
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        internal static Player Prefer(RainWorldGame game, Func<Player, bool> test) => Find(game, test) ?? Local(game);

        internal static bool Any(RainWorldGame game, Func<Player, bool> test) => Find(game, test) != null;

        private static Player Find(RainWorldGame game, Func<Player, bool> test)
        {
            if (game == null) return null;
            foreach (Player p in All(game))
                if (test(p)) return p;
            return null;
        }

        internal static IEnumerable<Player> All(RainWorldGame game)
        {
            foreach (AbstractCreature ac in game.Players)
                if (ac.realizedCreature is Player p) yield return p;
            foreach (Player p in Online.OnlineModule.RemoteAvatars(game)) yield return p;
        }
    }
}
