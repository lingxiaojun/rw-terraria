using RWCustom;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 泰拉玩家把幼崽顶在头上；族里的幼崽按部族好感挣脱
    internal static class PupCarry
    {
        private const float HoverSlack = 6f;
        private const int StruggleTicks = 40, StrayTicks = 200, SnatchGap = 400;

        private sealed class Held { internal int Ticks, Stray; internal long SnatchedAt = long.MinValue / 2; }
        private static readonly GameTable<Player, Held> held = new GameTable<Player, Held>();

        internal static void Enable()
        {
            On.Player.GraphicsModuleUpdated += (orig, self, actuallyViewed, eu) =>
            {
                orig(self, actuallyViewed, eu);
                if (self.slugOnBack?.slugcat is Player pup && TerraBody.Of(self) is TerraBody b) Seat(self, b, pup, eu);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.slugOnBack?.slugcat is Player pup && TerraBody.Of(self) != null) Tick(self, pup);
            };
        }

        internal static Player Target(Player p, Vector2 mouse)
        {
            if (p.slugOnBack == null || p.room == null || TerraBody.Of(p) == null) return null;
            if (p.slugOnBack.slugcat is Player on) return Over(on, mouse) ? on : null;
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
                if (ac.realizedCreature is Player q && q.isSlugpup && q.isNPC && !q.dead && q.room == p.room && !q.inShortcut && q.onBack == null && q.grabbedBy.Count == 0
                    && Over(q, mouse) && PipeInteract.InReach(p, p.room.GetTilePosition(q.mainBodyChunk.pos))) return q;
            return null;
        }

        internal static bool Click(Player p, Vector2 mouse)
        {
            if (!(Target(p, mouse) is Player pup)) return false;
            if (pup == p.slugOnBack.slugcat) { Drop(p, pup, Vector2.zero); return true; }
            p.slugOnBack.SlugToBack(pup);
            Held h = held.GetOrCreateValue(pup);
            h.Ticks = h.Stray = 0;
            long now = p.room.game.clock;
            if (Clans.CatOf(pup.abstractCreature) is Cat cat && ClanFavor.Tier(cat.Clan, p) <= ClanFavor.Stance.Neutral && now - h.SnatchedAt >= SnatchGap) { ClanFavor.Snatched(cat, p); h.SnatchedAt = now; }
            return true;
        }

        private static bool Over(Player q, Vector2 mouse)
        {
            foreach (BodyChunk ch in q.bodyChunks)
                if (Custom.DistLess(ch.pos, mouse, ch.rad + HoverSlack)) return true;
            return false;
        }

        private static void Tick(Player p, Player pup)
        {
            if (!(Clans.CatOf(pup.abstractCreature) is Cat cat)) return;
            Held h = held.GetOrCreateValue(pup);
            ClanFavor.Stance tier = ClanFavor.Tier(cat.Clan, p);
            if (tier >= ClanFavor.Stance.Allied) return;
            if (tier == ClanFavor.Stance.Friendly)
            {
                h.Stray = pup.abstractCreature.Room == cat.Clan.Life.Anchor ? 0 : h.Stray + 1;
                if (h.Stray > StrayTicks) Drop(p, pup, new Vector2(Random.Range(-3f, 3f), 5f));
                return;
            }
            pup.bodyChunks[0].vel += Custom.RNV() * 2f;
            if (++h.Ticks > StruggleTicks) Drop(p, pup, new Vector2(Random.value < 0.5f ? -4f : 4f, 6f));
        }

        private static void Seat(Player p, TerraBody b, Player pup, bool eu)
        {
            TerraPlayerState s = TerraPlayerState.For(p);
            Vector2 up = new Vector2(0f, s.GravDir), top = s.Feet + up * (b.Box.height * TerraScale.Px);
            Vector2 low = top + up * pup.bodyChunks[1].rad;
            pup.bodyChunks[1].MoveFromOutsideMyUpdate(eu, low);
            pup.bodyChunks[0].MoveFromOutsideMyUpdate(eu, low + up * 12f);
            foreach (BodyChunk ch in pup.bodyChunks) ch.vel = s.Vel;
        }

        private static void Drop(Player p, Player pup, Vector2 hop)
        {
            p.slugOnBack.DropSlug();
            if (hop != Vector2.zero) { foreach (BodyChunk ch in pup.bodyChunks) ch.vel = hop; return; }
            TerraPlayerState s = TerraPlayerState.For(p);
            Vector2 at = s.Feet + new Vector2(s.Direction * 14f, pup.bodyChunks[1].rad);
            if (p.room.GetTile(at).Solid) at.x = s.Feet.x;
            pup.bodyChunks[1].HardSetPosition(at);
            pup.bodyChunks[0].HardSetPosition(at + new Vector2(0f, 12f));
            foreach (BodyChunk ch in pup.bodyChunks) ch.vel = Vector2.zero;
        }
    }
}
