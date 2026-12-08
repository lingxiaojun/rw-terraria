using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Developer
{
    // 好感页：查看并改社群、族群与个体好感。
    internal sealed class AffectionPanel
    {
        private const int Rows = 3;
        private static readonly float[] Steps = { -1f, -0.1f, 0.1f, 0f, 1f };
        private static readonly string[] StepText = { "-1", "-.1", "+.1", "0", "1" };
        private int _scroll;

        private static string L(string key) => DeveloperHud.L("like." + key);

        private static CreatureCommunities.CommunityID[] Communities => new[]
        {
            CreatureCommunities.CommunityID.All, CreatureCommunities.CommunityID.Lizards, CreatureCommunities.CommunityID.Cicadas,
            CreatureCommunities.CommunityID.JetFish, CreatureCommunities.CommunityID.Scavengers, VultureSocial.Community, Tribes.ClanFavor.Community,
        };

        internal void Draw(DeveloperHud h, ref float y)
        {
            Player p = h.Owner;
            Room room = p.room;
            CreatureCommunities cc = room.game.session.creatureCommunities;
            int region = room.world.RegionNumber, player = room.game.session is StoryGameSession ? 0 : p.playerState.playerNumber;
            h.LineLabel("likeCommunities", L("communities").Replace("{region}", room.world.name), ref y);
            foreach (CreatureCommunities.CommunityID id in Communities)
                foreach (int r in id == Tribes.ClanFavor.Community ? new[] { -1 } : new[] { region, -1 })
                {
                    if (r + 1 >= cc.playerOpinions.GetLength(1)) continue;
                    CreatureCommunities.CommunityID comm = id;
                    int reg = r;
                    float v = cc.playerOpinions[comm.Index - 1, reg + 1, player];
                    string name = L("comm." + comm.value) + " · " + L(reg < 0 ? "global" : "region");
                    Row(h, ref y, "likeC" + comm.value + reg, name, v.ToString("0.00"), d => cc.SetLikeOfPlayer(comm, reg, player, Apply(v, d)));
                }
            foreach (CreatureCommunities.CommunityID id in new[] { CreatureCommunities.CommunityID.Lizards, VultureSocial.Community })
            {
                CreatureCommunities.CommunityID comm = id;
                float v = CreatureFear.Family(room.game, comm);
                Row(h, ref y, "likeF" + comm.value, L("comm." + comm.value) + " · " + L("familyFear"), v.ToString("0.00"), d => CreatureFear.SetFamily(room.game, comm, Apply(v, d)));
            }
            y += 6f;
            var list = new List<Creature>();
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && !c.dead && Kind(c) != null && Tribes.Clans.CatOf(ac) == null) list.Add(c);
            h.LineLabel("likeIndividuals", list.Count == 0 ? L("none") : L("individuals"), ref y);
            _scroll = h.Scroll(new Rect(h.X, y, DeveloperHud.Width, Rows * 2 * DeveloperHud.Row), _scroll, list.Count, Rows);
            for (int i = _scroll; i < Mathf.Min(list.Count, _scroll + Rows); i++)
            {
                Creature c = list[i];
                SocialMemory.Relationship rel = c.State.socialMemory.GetOrInitiateRelationship(p.abstractCreature.ID);
                string name = L("kind." + Kind(c)) + " " + c.abstractCreature.ID.number;
                Row(h, ref y, "likeI" + c.abstractCreature.ID.number, name, $"{rel.like:0.00} / {rel.tempLike:0.00}", d =>
                {
                    rel.like = Apply(rel.like, d);
                    rel.tempLike = Apply(rel.tempLike, d);
                });
                Row(h, ref y, "fearI" + c.abstractCreature.ID.number, "  " + L("fear"), $"{rel.fear:0.00} / {rel.tempFear:0.00}", d =>
                {
                    rel.fear = Apply(rel.fear, d);
                    rel.tempFear = Apply(rel.tempFear, d);
                });
            }
        }

        private static string Kind(Creature c) => UI.AffinityReadout.Kind(c);

        private static float Apply(float v, float step) => Mathf.Clamp(step == 0f || Mathf.Abs(step) == 1f ? step : v + step, -1f, 1f);

        private static void Row(DeveloperHud h, ref float y, string id, string name, string value, Action<float> set)
        {
            h.Label(id, name, h.X + 12f, y + 5f, width: 140f);
            h.Label(id + "v", value, h.X + 154f, y + 5f, width: 94f);
            for (int k = 0; k < Steps.Length; k++)
            {
                float d = Steps[k];
                h.Button(id + "b" + k, StepText[k], new Rect(h.X + 252f + k * 32f, y, 30f, 28f), () => set(d), scale: 0.8f);
            }
            y += DeveloperHud.Row;
        }
    }
}
