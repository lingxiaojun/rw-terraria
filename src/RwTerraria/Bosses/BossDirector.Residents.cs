using System;
using System.Collections.Generic;
using System.Text;
using RwTerraria.Combat;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;

namespace RwTerraria.Bosses
{
    // 常驻型 Boss：本体随场地房间加载就在家，卸载时收起并记下社交记忆与血量。
    internal static partial class BossDirector
    {
        private const float FitRad = 9.5f;
        internal const float FriendLine = 0.7f;
        private const int MaxHold = 400;

        private static string MemKey(Boss b) => "bossMem:" + b.Def.Id;

        private static void StepResident(Boss b, Player player)
        {
            RainWorldGame game = player.abstractCreature.world.game;
            Room room = player.room;
            bool here = room != null && room.abstractRoom.name == b.Def.Room;
            if (b.State == BossState.Idle && (player.dead || here && PlayerSys.EchoPowers.Lingering(player))) return;
            bool inside = here && !player.inShortcut && !player.dead && !PlayerSys.EchoPowers.Lingering(player);
            if (b.State == BossState.Idle)
            {
                b.Holding = b.HoldTicks < MaxHold;
                if (b.Holding && ++b.HoldTicks == MaxHold) b.Note("gave up holding players at the door");
                Room home = inside ? room : b.CalledBy != null ? CalledRoom(b, game) : game.world.GetAbstractRoom(b.Def.Room)?.realizedRoom;
                if (home == null || !home.readyForAI) { if (home == null) b.HoldTicks = 0; return; }
                if (b.CalledBy == null && Adopt(b, home)) { b.Holding = false; b.HoldTicks = 0; return; }
                b.Room = home;
                Creature body = b.Spawn(home);
                if (body == null) { b.CalledBy = null; return; }
                b.Body = body;
                b.Provoked = false;
                Recall(b, body);
                b.State = BossState.Present;
                b.Holding = false;
                b.HoldTicks = 0;
                b.Guarded = b.CalledBy == null && Hostile(b, player);
                if (b.Guarded) BossArena.ClearRoom(home, b);
                b.Note($"present{(b.CalledBy != null ? " (called)" : "")}{(b.Guarded ? ", room cleared" : "")}");
                if (b.CalledBy != null) Followers.Add(b.CalledBy, body.abstractCreature);
                b.CalledBy = null;
                return;
            }
            // 跟着玩家穿过没加载的房间时本体会抽象化，到了再实体化成新对象。
            AbstractCreature ac = b.Body?.abstractCreature;
            if (ac != null && ac.realizedCreature != b.Body)
            {
                if (ac.realizedCreature == null)
                {
                    if (Followers.Leader(b.Body) == null) Leave(b, "abstracted");
                    return;
                }
                b.Body = ac.realizedCreature;
            }
            Creature c = b.Body;
            if (c == null || c.slatedForDeletetion)
            {
                b.Body = null;
                b.State = BossState.Idle;
                return;
            }
            if (c.dead)
            {
                SaveFlags.SetValue(game, "bossCycle:" + b.Def.Id, Stages.Cycle(game).ToString());
                SaveFlags.SetValue(game, MemKey(b), null);
                Creatures.CreatureBehaviors.Detach(c);
                b.Body = null;
                b.State = BossState.Defeated;
                b.Note("died while present");
                return;
            }
            bool kept = Followers.Leader(c) != null;
            if (!kept && (b.Room == null || b.Room.abstractRoom.realizedRoom != b.Room)) { Leave(b, "room unloaded"); return; }
            // 放大的身体节比一格宽，跟着玩家时只缩碰撞，好钻一格通道。
            if (kept)
            {
                foreach (BodyChunk ch in c.bodyChunks) ch.rad = UnityEngine.Mathf.Min(ch.rad, FitRad);
                b.FriendUpdate(Followers.Foe(c), Riding.RiderOf(c) != null);
            }
            if (inside && !kept && Hostile(b, player) && !c.inShortcut && c.room != b.Room) { Leave(b, "away from home"); return; }
            if (inside && Hostile(b, player) && !c.inShortcut && c.room == b.Room && c.mainBodyChunk.pos.y > b.Room.PixelHeight - 40f)
            {
                c.abstractCreature.abstractAI?.SetDestination(player.abstractCreature.pos);
                foreach (BodyChunk ch in c.bodyChunks) ch.vel.y = UnityEngine.Mathf.Max(ch.vel.y - 1.5f, -18f);
            }
            if (!inside || !Hostile(b, player) || c.inShortcut || c.room != b.Room || c.mainBodyChunk.pos.y > b.Room.PixelHeight - 40f) return;
            BossArena.ClearRoom(b.Room, b);
            b.Phase = 0;
            Setup(b, c, CreatureHealth.For(c).Life);
            BossArena.Lock(b, true);
            AdvancePhase(b);
            StartFight(b, (b.Provoked ? "provoked, " : "hostile resident, ") + LikeParts(b, player));
        }

        private static void Calm(Boss b)
        {
            BossArena.Lock(b, false);
            Creatures.CreatureBehaviors.Detach(b.Body);
            CreatureHealth h = CreatureHealth.For(b.Body);
            h.Boss = false;
            h.LifeFloor = 0;
            RemoveMinions(b);
            b.State = BossState.Present;
            b.Guarded = false;
            b.Provoked = false;
            b.Note("calmed down");
        }

        internal static bool Fighting(Creature c) => c != null && Bosses.Exists(b => b.Body == c && b.State == BossState.Fight);

        private static void Leave(Boss b, string why)
        {
            Remember(b);
            b.Despawn();
            b.State = BossState.Idle;
            b.Guarded = false;
            b.Room = null;
            b.Note($"left ({why})");
        }

        private static void Remember(Boss b)
        {
            if (!b.Def.Resident || b.Body == null || b.Body.dead) return;
            RainWorldGame game = b.Body.abstractCreature.world.game;
            string mem = Convert.ToBase64String(Encoding.UTF8.GetBytes(b.Body.State.socialMemory?.ToString() ?? ""));
            SaveFlags.SetValue(game, MemKey(b), mem + "|" + CreatureHealth.For(b.Body).Life + "|" + Stages.Cycle(game));
        }

        // 本体不进世界存档，跨周期回血与社交记忆衰减在这里补
        private static void Recall(Boss b, Creature body)
        {
            RainWorldGame game = body.abstractCreature.world.game;
            SocialMemory mem = Memory(b, game, out int life, out int at);
            if (mem != null) body.State.socialMemory = mem;
            if (life <= 0 || !(body.State is HealthState hs)) return;
            CreatureHealth h = CreatureHealth.For(body);
            hs.health = Math.Min(1f, life / (float)Math.Max(1, h.LifeMax));
            for (int n = Math.Min(at < 0 ? 0 : Stages.Cycle(game) - at, 100); n > 0; n--) body.State.CycleTick();
            h.Life = Math.Max(1, Math.Min(h.LifeMax, (int)Math.Ceiling(hs.health * h.LifeMax)));
        }

        private static SocialMemory Memory(Boss b, RainWorldGame game, out int life, out int cycle)
        {
            life = 0;
            cycle = -1;
            string[] v = (SaveFlags.Value(game, MemKey(b)) ?? "").Split('|');
            if (v.Length < 2) return null;
            int.TryParse(v[1], out life);
            if (v.Length > 2 && !int.TryParse(v[2], out cycle)) cycle = -1;
            string mem = Encoding.UTF8.GetString(Convert.FromBase64String(v[0]));
            return mem.Length > 0 ? SocialMemory.FromString(mem) : null;
        }

        private static void DropKinFavor(Boss b, Player player, RainWorldGame game)
        {
            if (Kin(b)) game.session.creatureCommunities.InfluenceLikeOfPlayer(Template(b).communityID, game.world.RegionNumber, player.playerState.playerNumber, -0.15f, 1f, 0f);
        }

        private static CreatureTemplate Template(Boss b) => b.Def.MonsterDef?.Body?.Template is CreatureTemplate.Type t ? StaticWorld.GetCreatureTemplate(t) : null;

        private static bool Kin(Boss b)
        {
            CreatureTemplate t = Template(b);
            return t != null && (t.TopAncestor().type == CreatureTemplate.Type.LizardTemplate || t.type == CreatureTemplate.Type.Vulture || t.type == CreatureTemplate.Type.KingVulture);
        }

        private static float Comm(Boss b, Player p)
        {
            RainWorldGame game = p.abstractCreature.world.game;
            return game.session.creatureCommunities.LikeOfPlayer(Template(b).communityID, game.world.RegionNumber, p.playerState.playerNumber);
        }

        internal static float Like(Boss b, Player p)
        {
            if (b.Body?.room != null && Riding.Like(b.Body, p) is float v) return v;
            RainWorldGame game = p.abstractCreature.world.game;
            SocialMemory mem = b.Body != null ? b.Body.State.socialMemory : Memory(b, game, out _, out _);
            return Riding.CommunityLike(game.world, Template(b).communityID, p, mem?.GetTempLike(p.abstractCreature.ID) ?? 0f);
        }

        internal static bool Friendly(Boss b, Player p) => Kin(b) && Like(b, p) >= FriendLine;

        private static bool Hostile(Boss b, Player p) => !Friendly(b, p) && (!Kin(b) || b.Provoked || Like(b, p) < Riding.Threshold);

        private static bool Standoff(Boss b, Player p) => b.Def.Resident && b.State == BossState.Present && b.Body != null && Followers.Leader(b.Body) == null && !Friendly(b, p) && !Hostile(b, p);

        internal static bool Peaceful(Creature c, Player p)
        {
            Boss b = Bosses.Find(x => x.Body == c);
            return b != null && b.Def.Resident && b.State == BossState.Present && !Hostile(b, p);
        }

        internal static bool Readout(Creature c, Player p, out float comm, out float like)
        {
            comm = like = 0f;
            Boss b = Bosses.Find(x => x.Body == c);
            if (b == null || !Kin(b)) return false;
            comm = Comm(b, p);
            like = Like(b, p);
            return true;
        }

        internal static Boss Of(AbstractCreature ac)
        {
            foreach (Boss b in Bosses)
                if (b.Body != null && b.Body.abstractCreature == ac) return b;
            return null;
        }

        private static string LikeParts(Boss b, Player p)
        {
            if (!Kin(b)) return "no community";
            return $"{Template(b).communityID} {Comm(b, p):0.00}, like {Like(b, p):0.00}";
        }

        private static Room CalledRoom(Boss b, RainWorldGame game)
        {
            AbstractRoom ar = game.world.GetAbstractRoom(b.Def.Room);
            if (ar == null) return null;
            if (ar.realizedRoom == null) game.world.ActivateRoom(ar);
            return ar.realizedRoom;
        }

        internal static int Call(Player p, List<AbstractRoom> rooms, bool sky, int room, out bool flyer)
        {
            RainWorldGame game = p.abstractCreature.world.game;
            int called = 0;
            flyer = false;
            foreach (Boss b in Bosses)
            {
                if (called >= room) break;
                CreatureTemplate.Type t = b.Def.MonsterDef?.Body?.Template;
                bool vulture = t == CreatureTemplate.Type.Vulture || t == CreatureTemplate.Type.KingVulture;
                if (b.CalledBy == p)
                {
                    called++;
                    flyer |= vulture;
                    continue;
                }
                if (!b.Def.Resident || b.State != BossState.Idle || b.CalledBy != null || Down(game, b.Def) || !b.Def.InRegion(game.world.region?.name) || !Friendly(b, p)) continue;
                if (!(vulture && sky) && !rooms.Exists(r => r.name == b.Def.Room)) continue;
                b.CalledBy = p;
                called++;
                flyer |= vulture;
                b.Note("called by whistle");
            }
            return called;
        }

        internal static bool StaysHome(AbstractCreature ac, AbstractRoom r)
        {
            foreach (Boss b in Bosses)
                if (b.State == BossState.Present && b.Body?.abstractCreature == ac && r.name == b.Def.Room && Followers.Leader(b.Body) == null) return true;
            return false;
        }
    }
}
