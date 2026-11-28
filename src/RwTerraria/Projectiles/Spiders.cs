using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiType(RwItems.SpiderEgg)]
    internal sealed class SpiderEgg : ProjAi
    {
        private const float Gravity = 0.2f;
        private const int Life = 200;

        internal override void AI(Proj p)
        {
            p.Velocity.y = Mathf.Min(p.Velocity.y + Gravity, 12f);
            p.Rotation += p.Velocity.x * 0.05f;
        }

        internal override void OnKill(Proj p)
        {
            int n = Random.Range(3, 6);
            Vector2 at = p.Host.ToRoom(p.Center - p.Velocity);
            for (int i = 0; i < n; i++) SwarmSpiders.Spawn(p.Host.Player, p.Room, at, null, p.Damage, Life);
        }
    }

    // 蛛群杖的随从槽：占三分之一召唤栏、不画不打，只牵着一只原版小蜘蛛。
    [AiType(RwItems.SwarmSpider)]
    internal sealed class SwarmSpiderSlot : ProjAi
    {
        private const int Respawn = 120;

        private sealed class Slot
        {
            internal Spider Spider;
            internal int Wait;
        }

        private static readonly GameTable<Proj, Slot> Slots = new GameTable<Proj, Slot>();

        internal override bool? AutoDirection => false;

        internal override void AI(Proj p)
        {
            Player owner = p.Host.Player;
            Slot s = Slots.GetValue(p, _ => new Slot());
            if (s.Spider != null && (s.Spider.dead || s.Spider.slatedForDeletetion || s.Spider.room != owner.room))
            {
                bool died = s.Spider.dead;
                SwarmSpiders.Remove(s.Spider);
                s.Spider = null;
                s.Wait = died ? Respawn : 0;
            }
            if (s.Spider == null && --s.Wait <= 0 && owner.room != null)
            {
                Vector2 at = p.Room == owner.room ? p.Host.ToRoom(p.Center) : owner.mainBodyChunk.pos;
                s.Spider = SwarmSpiders.Spawn(owner, owner.room, at, p, p.Damage, -1);
            }
            p.Velocity = Vector2.zero;
            if (s.Spider != null) p.Center = p.Host.ToTerra(s.Spider.mainBodyChunk.pos);
            else p.Center = p.Host.OwnerBody.Center;
        }

        internal override bool CanDamage(Proj p) => false;

        internal override bool OnTileCollide(Proj p, Vector2 lastVelocity) => false;

        internal override void OnKill(Proj p)
        {
            if (Slots.TryGetValue(p, out Slot s) && s.Spider != null) SwarmSpiders.Remove(s.Spider);
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }

    // 原版小蜘蛛当随从：只接管去向、咬谁和伤害（按泰拉伤害，不按体重咬死）。
    internal static class SwarmSpiders
    {
        private const int BiteTicks = 16, SharedBiteTicks = 2;
        private const float Seek = 300f, Home = 80f, Leash = 1200f, Reach = 4f, Pounce = 60f;

        private sealed class Bond
        {
            internal Player Owner;
            internal Proj Source;
            internal int Damage, Life, Bite;
            internal Creature Target;
            internal Vector2? Goal;
        }

        private static readonly GameTable<Spider, Bond> Bonds = new GameTable<Spider, Bond>();

        private sealed class Bitten { internal int Until; }

        private static readonly GameTable<Creature, Bitten> LastBitten = new GameTable<Creature, Bitten>();

        internal static Player Owner(Creature c) => c is Spider s && Bonds.TryGetValue(s, out Bond b) ? b.Owner : null;

        internal static void Enable()
        {
            On.Spider.Update += (orig, self, eu) =>
            {
                if (!Bonds.TryGetValue(self, out Bond b))
                {
                    orig(self, eu);
                    return;
                }
                if (b.Life > 0 && --b.Life == 0 || b.Owner.room != self.room || b.Owner.dead)
                {
                    Remove(self);
                    return;
                }
                Steer(self, b);
                orig(self, eu);
                if (self.Consious && self.grasps[0] == null && b.Target != null) Close(self, b.Target);
            };
            On.Spider.ConsiderPrey += (orig, self, crit) => !Bonds.TryGetValue(self, out _) && orig(self, crit);
            On.Spider.TileScore += (orig, self, tile) =>
                Bonds.TryGetValue(self, out Bond b) && b.Goal.HasValue ? -Vector2.Distance(self.room.MiddleOfTile(tile), b.Goal.Value) : orig(self, tile);
            On.Spider.Attached += (orig, self) =>
            {
                if (Bonds.TryGetValue(self, out Bond b)) Bite(self, b);
                else orig(self);
            };
        }

        internal static Spider Spawn(Player owner, Room room, Vector2 at, Proj source, int damage, int life)
        {
            if (room == null || owner == null) return null;
            if (room.GetTile(at).Solid) at = owner.mainBodyChunk.pos;
            var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Spider), null, room.GetWorldCoordinate(at), room.game.GetNewID())
                { saveCreature = false };
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            if (!(ac.realizedCreature is Spider s)) return null;
            s.mainBodyChunk.HardSetPosition(at);
            Bonds.Add(s, new Bond { Owner = owner, Source = source, Damage = damage, Life = life });
            return s;
        }

        internal static void Remove(Spider s)
        {
            Bonds.Remove(s);
            AbstractCreature ac = s.abstractCreature;
            s.Destroy();
            ac.Destroy();
            ac.Room?.RemoveEntity(ac);
        }

        private static void Steer(Spider s, Bond b)
        {
            b.Target = PickTarget(s, b);
            Vector2 goal = b.Target?.mainBodyChunk.pos ?? b.Owner.mainBodyChunk.pos;
            bool go = b.Target != null || !Custom.DistLess(s.mainBodyChunk.pos, goal, Home);
            b.Goal = go ? goal : (Vector2?)null;
            s.denMovement = 0;
            s.noCentipedeCounter = 2;
            // 原版没猎物时会停着发呆，要给它一个"要走"的理由
            s.moveAwayFromPos = go ? s.mainBodyChunk.pos : (Vector2?)null;
            if (!Custom.DistLess(s.mainBodyChunk.pos, b.Owner.mainBodyChunk.pos, Leash)) s.mainBodyChunk.HardSetPosition(b.Owner.mainBodyChunk.pos);
        }

        private static Creature PickTarget(Spider s, Bond b)
        {
            ProjectileHost host = ProjectileHost.For(b.Owner);
            foreach (Creature c in new[] { host.MinionTarget, PlayerSys.Riding.Target(b.Owner) })
                if (c != null && c.room == s.room && host.Chaseable(c)) return c;
            Creature best = null;
            float limit = Seek;
            foreach (Creature c in ItemUser.Targets(s.room))
            {
                float d = Vector2.Distance(c.mainBodyChunk.pos, b.Owner.mainBodyChunk.pos);
                if (d < limit && host.Chaseable(c))
                {
                    best = c;
                    limit = d;
                }
            }
            return best;
        }

        private static void Close(Spider s, Creature t)
        {
            for (int i = 0; i < t.bodyChunks.Length; i++)
            {
                BodyChunk ch = t.bodyChunks[i];
                float d = Vector2.Distance(s.mainBodyChunk.pos, ch.pos);
                if (d < s.mainBodyChunk.rad + ch.rad + Reach)
                {
                    s.Grab(t, 0, i, Creature.Grasp.Shareability.NonExclusive, 0f, false, false);
                    return;
                }
                if (d < Pounce && Random.value < 0.2f)
                {
                    s.mainBodyChunk.vel += Custom.DirVec(s.mainBodyChunk.pos, ch.pos) * 4f;
                    return;
                }
            }
        }

        private static void Bite(Spider s, Bond b)
        {
            Creature.Grasp g = s.grasps[0];
            BodyChunk ch = g.grabbed.bodyChunks[g.chunkGrabbed];
            s.graphicsAttachedToBodyChunk = ch;
            if (!(g.grabbed is Creature c) || c.dead || c != b.Target)
            {
                s.LoseAllGrasps();
                return;
            }
            Vector2 dir = Custom.DirVec(s.mainBodyChunk.pos, ch.pos);
            s.mainBodyChunk.pos += dir * (Vector2.Distance(s.mainBodyChunk.pos, ch.pos) - (s.mainBodyChunk.rad + ch.rad));
            s.mainBodyChunk.vel = ch.vel;
            if (--b.Bite > 0) return;
            int now = c.room.game.clock;
            Bitten mark = LastBitten.GetValue(c, x => new Bitten());
            if (now < mark.Until) { b.Bite = 1; return; }
            mark.Until = now + SharedBiteTicks;
            b.Bite = BiteTicks;
            int damage = b.Source?.Damage ?? b.Damage, calc = damage;
            WhipTags tags = b.Source != null ? WhipTags.For(b.Owner) : null;
            tags?.ModifyHit(b.Source, c, ref damage);
            ItemUser.Strike(b.Owner, c, damage, 0f, dir.x < 0f ? -1 : 1, "Swarm spider", 0);
            tags?.OnHit(b.Source, c, calc);
        }
    }
}
