using System.Collections.Generic;
using System.Linq;
using RWCustom;
using RwTerraria.Combat;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 部族对玩家的好感和档位，以及族猫见到的玩家战绩和跑速。
    internal static class ClanFavor
    {
        internal enum Stance { Hostile, Wary, Neutral, Friendly, Allied }

        internal static readonly CreatureCommunities.CommunityID Community = new CreatureCommunities.CommunityID("SlugcatClans", true);
        private const float Bleed = 0.75f, Onlooker = 0.75f, LikeCap = 0.5f, Calm = 0.0005f, MinThreat = 2f, GiftPerMeal = 0.05f, GiftCap = 0.2f, GiftMin = -0.2f, FadeCycles = 3f;
        private static readonly float[] Tiers = { -0.5f, -0.2f, 0.3f, 0.7f }, Mids = { -0.75f, -0.3f, 0.1f, 0.5f, 0.85f };

        private sealed class Fight { internal AbstractRoom Room; internal float Sum; }
        private static readonly Dictionary<Clan, Fight> fights = new Dictionary<Clan, Fight>();
        private static readonly GameTable<AbstractCreature, Dealt> dealtBy = new GameTable<AbstractCreature, Dealt>();
        private sealed class Dealt { internal float Life; internal Player By; }
        private sealed class Offer { internal Player Giver; internal float Worth; }
        private static readonly GameTable<PhysicalObject, Offer> offered = new GameTable<PhysicalObject, Offer>();
        private static readonly Dictionary<Clan, float> gifted = new Dictionary<Clan, float>();

        internal static void Enable()
        {
            Peril.PlayerThreat = (cat, q) => Clans.CatOf(cat.abstractCreature) is Cat k && Feared(k.Clan, q) ? (Threat(k.Clan), k.Clan.Pace) : (0f, 0f);
            CreatureHealth.OnPlayerStrike += Struck;
            On.CreatureState.Die += (orig, self) =>
            {
                bool was = self.alive;
                orig(self);
                if (was && !self.alive && self.creature?.realizedCreature is Creature c) Downed(c);
            };
            On.MoreSlugcats.SlugNPCAI.SocialEvent += (orig, self, id, subject, obj, item) =>
            {
                if (id == SocialEventRecognizer.EventID.ItemOffering && Clans.CatOf(self.creature) != null && obj == self.cat)
                {
                    if (subject is Player giver && !giver.isNPC && item != null && !(item is Player)) { offered.Remove(item); offered.Add(item, new Offer { Giver = giver }); }
                    return;
                }
                orig(self, id, subject, obj, item);
            };
            On.Player.SlugcatGrab += (orig, self, obj, grasp) =>
            {
                if (!self.isNPC && obj?.grabbedBy.FirstOrDefault(g => g.grabber is Player)?.grabber is Player holder && Clans.CatOf(holder.abstractCreature) is Cat owner)
                    Witnessed(owner, self, -0.1f * Score(owner, holder, obj), true);
                orig(self, obj, grasp);
            };
        }

        internal static float Like(Clan clan, RainWorldGame game)
        {
            CreatureCommunities cc = game.session.creatureCommunities;
            float v = Custom.MinusOneToOneRangeFloatInfluence(clan.Favor, Global(cc));
            return Custom.ExponentMap(v, -1f, 1f, 1f + 0.2f * game.session.difficulty);
        }

        internal static Stance Tier(Clan clan, Player p)
        {
            float like = Liking(clan, p);
            int t = 0;
            while (t < Tiers.Length && like >= Tiers[t]) t++;
            return (Stance)t;
        }

        internal static void SetTier(Clan clan, RainWorldGame game, Stance s)
        {
            float lo = -1f, hi = 1f;
            for (int i = 0; i < 20; i++)
            {
                clan.Favor = (lo + hi) / 2f;
                if (Like(clan, game) < Mids[(int)s]) lo = clan.Favor; else hi = clan.Favor;
            }
            clan.FavorBase = clan.Favor;
            foreach (Cat c in clan.Cats)
                if (c.Living && c.Body?.state.socialMemory is SocialMemory m)
                    foreach (AbstractCreature a in game.Players) m.GetOrInitiateRelationship(a.ID).tempLike = Mathf.Min(Like(clan, game), LikeCap);
        }

        internal static bool Hostile(Clan clan, Player p) => Tier(clan, p) == Stance.Hostile;

        internal static bool Feared(Clan clan, Player p) => Tier(clan, p) <= Stance.Wary;

        internal static float Threat(Clan clan) =>
            Mathf.Max(MinThreat, clan.Feat, clan.Cats.FirstOrDefault(c => c.Body != null)?.Body.world.game is RainWorldGame game ? Roster.Of(game).Feat : 0f);

        internal static void Kidnapped(Cat pup, Player by) => Influence(pup.Clan, by?.abstractCreature.world.game, -0.1f * Onlooker * pup.Clan.Cats.Count(c => c.Living && c != pup));

        internal static void Wronged(Cat cat, Player by) { if (by != null && cat.Body?.realizedCreature is Player p) Witnessed(cat, by, -0.8f, true); }

        internal static void Snatched(Cat pup, Player by) => Witnessed(pup, by, -0.4f, true);

        internal static Player Friend(Clan clan, AbstractRoom room) =>
            room.world.game.Players.Select(a => a.realizedCreature as Player).FirstOrDefault(p => p != null && !p.dead && p.room?.abstractRoom == room && Tier(clan, p) >= Stance.Friendly);

        // 族里谁一时恼着就按谁算
        private static float Liking(Clan clan, Player p)
        {
            float like = Like(clan, p.abstractCreature.world.game);
            foreach (Cat c in clan.Cats)
                if (c.Living && c.Body?.realizedCreature != null && c.Body.state.socialMemory?.GetRelationship(p.abstractCreature.ID) is SocialMemory.Relationship r && r.tempLike < r.like) like = Mathf.Min(like, r.tempLike);
            return like;
        }

        internal static IEnumerable<PhysicalObject> Gifts(Clan clan, Room room) =>
            room.updateList.OfType<PhysicalObject>().Where(o => offered.TryGetValue(o, out Offer g) && o.room == room && o.grabbedBy.Count == 0 && Accepts(clan, g));

        private static bool Accepts(Clan clan, Offer g) => Liking(clan, g.Giver) > GiftMin;

        internal static void Chose(PhysicalObject o, float worth)
        {
            if (o != null && offered.TryGetValue(o, out Offer g)) g.Worth = Mathf.Max(0f, worth);
        }

        private static float Global(CreatureCommunities cc) => Community.Index < 1 || Community.Index - 1 >= cc.playerOpinions.GetLength(0) ? 0f : cc.playerOpinions[Community.Index - 1, 0, 0];

        private static void Influence(Clan clan, RainWorldGame game, float change)
        {
            if (game?.session?.creatureCommunities is CreatureCommunities cc)
                cc.InfluenceLikeOfPlayer(Community, -1, 0, change * Bleed, 0f, 0f);
            clan.Favor = Mathf.Clamp(Mathf.Clamp(clan.Favor + change, clan.FavorBase - 0.5f, clan.FavorBase + 0.5f), -1f, 1f);
        }

        private static void Witnessed(Cat victim, Player by, float change, bool self)
        {
            Room room = (victim.Body?.realizedCreature as Player)?.room;
            if (room == null) return;
            foreach (Cat c in victim.Clan.Cats)
            {
                if (!c.Living || !(c.Body?.realizedCreature is Player p) || p.room != room || p.dead) continue;
                Felt(c, by, c == victim && self ? change : change * Onlooker, room.game);
            }
        }

        private static void Felt(Cat c, Player by, float change, RainWorldGame game)
        {
            c.Body.state.socialMemory?.GetOrInitiateRelationship(by.abstractCreature.ID).InfluenceTempLike(change * 1.5f);
            Influence(c.Clan, game, change * 0.1f);
        }

        private static void Struck(Player p, Creature c, int dealt)
        {
            if (p == null || p.isNPC || c?.room == null || dealt <= 0) return;
            Dealt d = dealtBy.GetOrCreateValue(c.abstractCreature);
            d.Life += dealt;
            d.By = p;
            float n = dealt / (float)Mathf.Max(1, CreatureHealth.For(c).LifeMax);
            foreach (Clan clan in Clans.Present(c.room.game))
            {
                var here = clan.Cats.Where(k => k.Living && k.Body?.realizedCreature is Player q && q.room == c.room && !q.dead).ToList();
                if (here.Count == 0) continue;
                if (!fights.ContainsKey(clan)) fights[clan] = new Fight { Room = c.room.abstractRoom };
                if (Clans.CatOf(c.abstractCreature) is Cat hit) { if (hit.Clan == clan) Witnessed(hit, p, -n, true); continue; }
                if (!(c.grasps?.Select(g => g?.grabbed).OfType<Player>().FirstOrDefault(q => Clans.CatOf(q.abstractCreature)?.Clan == clan) is Player held)) continue;
                foreach (Cat k in here)
                {
                    Player q = (Player)k.Body.realizedCreature;
                    float near = q == held ? 2f : 0.1f + 0.8f + (CatHunt.Hostile(clan, c) ? 0.7f * Custom.LerpMap(Vector2.Distance(q.mainBodyChunk.pos, c.DangerPos), 120f, 320f, 1f, 0.1f) : 0f);
                    Felt(k, p, Mathf.Sqrt(q == held ? 1f : n) * near, c.room.game);
                }
            }
        }

        private static void Downed(Creature c)
        {
            if (c.room == null || !dealtBy.TryGetValue(c.abstractCreature, out Dealt d)) return;
            float share = Mathf.Clamp01(d.Life / Mathf.Max(1, CreatureHealth.For(c).LifeMax));
            float worth = Worth(c);
            Roster roster = Roster.Of(c.room.game);
            foreach (Clan clan in Clans.Present(c.room.game))
            {
                if (!fights.TryGetValue(clan, out Fight f) || f.Room != c.room.abstractRoom) continue;
                f.Sum += worth * share;
                clan.Feat = Mathf.Max(clan.Feat, f.Sum);
                roster.Feat = Mathf.Max(roster.Feat, f.Sum * Bleed);
                if (Clans.CatOf(c.abstractCreature) is Cat victim && victim.Clan == clan) Witnessed(victim, d.By, -1f, false);
            }
        }

        private static float Worth(Creature c)
        {
            if (Clans.CatOf(c.abstractCreature) is Cat cat) return cat.Adult ? 1f : 0f;
            return CatHunt.Foe(c.abstractCreature) ? CatFoe.Worth(c.Template) : 0f;
        }

        internal static void Update(RainWorldGame game)
        {
            foreach (Clan clan in Clans.Present(game))
            {
                if (fights.ContainsKey(clan) && !game.Players.Exists(a => a.Room == clan.Life.Anchor)) fights.Remove(clan);
                float like = Like(clan, game);
                foreach (Cat c in clan.Cats)
                {
                    if (!c.Living || !(c.Body?.realizedCreature is Player p) || p.room == null || c.Body.state.socialMemory == null) continue;
                    foreach (AbstractCreature a in game.Players)
                    {
                        if (!(a.realizedCreature is Player player)) continue;
                        bool met = c.Body.state.socialMemory.GetRelationship(a.ID) == null;
                        SocialMemory.Relationship r = c.Body.state.socialMemory.GetOrInitiateRelationship(a.ID);
                        r.like = Mathf.Min(like, LikeCap);
                        if (met) r.tempLike = r.like;
                        r.EvenOutTemps(Calm);
                        if (Peril.Running(player) && player.room == p.room && Mathf.Abs(player.mainBodyChunk.vel.x) > clan.Pace && p.room.VisualContact(p.firstChunk.pos, player.firstChunk.pos))
                            clan.Pace = Mathf.Abs(player.mainBodyChunk.vel.x);
                    }
                    Picked(c, p);
                }
            }
        }

        private static void Picked(Cat cat, Player p)
        {
            foreach (PhysicalObject o in p.grasps.Select(g => g?.grabbed).Concat(new PhysicalObject[] { p.spearOnBack?.spear }))
            {
                if (o == null || !offered.TryGetValue(o, out Offer g)) continue;
                offered.Remove(o);
                if (!Accepts(cat.Clan, g)) continue;
                gifted.TryGetValue(cat.Clan, out float used);
                float gain = Mathf.Min(GiftPerMeal * g.Worth / Mathf.Max(1e-4f, CatHunt.W("needValue")), GiftCap - used);
                if (gain > 0f) { gifted[cat.Clan] = used + gain; Felt(cat, g.Giver, gain / 0.1f, p.room.game); }
            }
        }

        private static float Score(Cat cat, Player p, PhysicalObject o)
        {
            float v = p.AI != null && p.AI.WantsToEatThis(o) ? CatHunt.Feed(cat, p, o) : o is global::Weapon && p.AI != null ? CatHunt.W("spearValue") * p.AI.LethalWeaponScore(o, p) : 0f;
            return v / Mathf.Max(1e-4f, CatHunt.W("spearValue"));
        }

        private static float Recover(float v, bool monk) =>
            monk ? (v < 0.25f ? Mathf.Min(0.25f, v + 0.08f) : v) : v < 0f ? Mathf.Min(0f, v + Custom.LerpMap(v, -1f, 0f, 0.01f, 0.1f)) : v;

        internal static void Settle(RainWorldGame game)
        {
            bool monk = game.StoryCharacter == SlugcatStats.Name.Yellow;
            float fade = Mathf.Pow(2f, -1f / FadeCycles);
            Roster roster = Roster.Of(game);
            roster.Feat *= fade;
            foreach (Clan clan in roster.Clans)
            {
                clan.Favor = Recover(clan.Favor, monk);
                clan.FavorBase = clan.Favor;
                clan.Feat *= fade;
                clan.Pace *= fade;
            }
            fights.Clear();
            gifted.Clear();
        }
    }
}
