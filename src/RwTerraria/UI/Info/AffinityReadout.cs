using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Tribes;
using UnityEngine;

namespace RwTerraria.UI
{
    // 好感读数仪：光标指着生物时列出它及其族群对玩家的好感。
    internal static class AffinityReadout
    {
        private const float Reach = 6f;
        private static readonly string[] TierKeys = { "hostile", "wary", "neutral", "friendly", "close" };
        private static readonly Color[] TierColors =
        {
            new Color(1f, 0.35f, 0.3f), new Color(1f, 0.7f, 0.3f), new Color(0.8f, 0.8f, 0.8f), new Color(0.55f, 1f, 0.45f), new Color(0.4f, 0.9f, 1f),
        };

        // 雨鹿谁都能骑，没有个体好感。
        internal static string Kind(Creature c) => c is Lizard ? "lizard" : c is Cicada ? "cicada" : c is JetFish ? "jetfish" : c is Scavenger ? "scav"
            : c is Vulture v && VultureSocial.Member(v) ? "vulture" : c is Player np && np.isNPC ? "slugcat" : null;

        internal static List<TipLine> Lines(Player p, Vector2 mouse)
        {
            Creature c = At(p, mouse);
            if (c == null) return null;
            var lines = new List<TipLine> { new TipLine(Combat.CreatureNames.Of(c) ?? c.Template.name) };
            if (Clans.CatOf(c.abstractCreature) is Cat cat)
            {
                ClanFavor.Stance s = ClanFavor.Tier(cat.Clan, p);
                lines.Add(new TipLine(Lang.Get("info.affinity.clan", "tier", Lang.Get("info.affinity." + TierKeys[(int)s])), TierColors[(int)s]));
                return lines;
            }
            bool boss = Bosses.BossDirector.Readout(c, p, out float bossComm, out float bossLike);
            float like = boss ? bossLike : Individual(c, p);
            int t = Tier(like, boss ? Bosses.BossDirector.FriendLine : Riding.Threshold);
            string duty = Followers.Duty(c, p);
            string mine = Lang.Get("info.affinity.self", "tier", Lang.Get("info.affinity." + TierKeys[t]), "value", like.ToString("+0.00;-0.00;0.00"));
            if (duty != null) mine += " · " + Lang.Get("info.affinity.duty." + duty);
            lines.Add(new TipLine(mine, TierColors[t]));
            CreatureCommunities.CommunityID comm = c.Template.communityID;
            if (comm != null && comm.Index > 0)
            {
                float v = boss ? bossComm : p.room.game.session.creatureCommunities.LikeOfPlayer(comm, p.room.world.RegionNumber, p.playerState.playerNumber);
                int ct = Tier(v, boss ? Bosses.BossDirector.FriendLine : Riding.Threshold);
                lines.Add(new TipLine(Lang.Get("info.affinity.community", "kind", Lang.Get("info.affinity.kind." + Kind(c)), "tier", Lang.Get("info.affinity." + TierKeys[ct]),
                    "value", v.ToString("+0.00;-0.00;0.00")), TierColors[ct]));
            }
            return lines;
        }

        private static float Individual(Creature c, Player p)
        {
            if (Riding.Like(c, p) is float v) return v;
            // 拾荒者的好感在 0～1，换到 -1～1
            if (c is Scavenger s && s.AI?.relationshipTracker.relationships.Find(r => r.trackerRep.representedCreature == p.abstractCreature) is RelationshipTracker.DynamicRelationship dr)
                return s.AI.LikeOfPlayer(dr) * 2f - 1f;
            return Riding.CommunityLike(c.abstractCreature, p);
        }

        private static int Tier(float like, float friend)
        {
            float[] tiers = { -0.5f, -0.1f, friend, (1f + friend) / 2f };
            int t = 0;
            while (t < tiers.Length && like >= tiers[t]) t++;
            return t;
        }

        private static Creature At(Player p, Vector2 mouse)
        {
            Creature best = null;
            float bestD = float.MaxValue;
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Creature c) || c == p || c.dead || c.room != p.room || Kind(c) == null) continue;
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    float d = Vector2.Distance(ch.pos, mouse) - ch.rad;
                    if (d < Reach && d < bestD) { bestD = d; best = c; }
                }
            }
            return best;
        }
    }
}
