using System.Collections.Generic;
using MoreSlugcats;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 美食家近战：按玩家的按键做砸和翻滚；路线上有无辜者就不出招。
    internal static class CatMelee
    {
        internal enum Kind { None, Slam, Roll }

        private const float Tile = CatFoe.Tile, Gravity = 0.9f, AirSpeed = 4.5f;

        private static float W(string key) => CatHunt.W(key);

        internal static (float damage, float bonus) Slam(float drop, float fallSpeed, float speed)
        {
            if (fallSpeed <= 10f && speed <= 25f) return (0f, 0f);
            float dmg = drop < 100f ? 2f : drop < 200f ? 4f : drop < 320f ? 8f : drop < 600f ? 12f : 20f;
            int st = Mathf.Min(240, (int)(120f * Mathf.Floor(speed / 7f)));
            return (dmg, st < 25 ? 0f : st);
        }

        internal static (float damage, float bonus) RollHit => (1f, 120f);

        internal static bool Fit(Player p) => p.SlugCatClass == MoreSlugcatsEnums.SlugcatStatsName.Gourmand && !p.gourmandExhausted && p.gravity != 0f && !p.submerged
            && p.grabbedBy.TrueForAll(g => !g.pacifying);

        internal static bool Ready(Player p) => Fit(p) && p.gourmandAttackNegateTime <= 0;

        internal static void Pick(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            if (m.MeleeCooldown > 0) m.MeleeCooldown--;
            if (m.Melee != Kind.None || m.MeleeCooldown > 0 || ai.behaviorType != SlugNPCAI.BehaviorType.Attacking || ai.grabTarget != null || CatBrain.Wield(p, cat) != CatBrain.Arm.Melee || !Ready(p)) return;
            Creature prey = CatHunt.Target(cat, p.room);
            if (prey == null || prey.dead || prey.room != p.room) return;
            m.Prey = prey;
            m.Phase = m.PhaseTicks = 0;
            bool ground = p.bodyMode == Player.BodyModeIndex.Stand || p.bodyMode == Player.BodyModeIndex.Crawl;
            m.Melee = Can(CatRoute.Graph(p), p.room, p.mainBodyChunk.pos, ground, prey.mainBodyChunk.pos, prey.mainBodyChunk.vel, Bystanders(p.room, cat.Clan, p), prey);
        }

        internal static Kind Can(CatNav.NavGraph g, Room room, Vector2 from, bool ground, Vector2 at, Vector2 vel, List<(IntVector2 at, Creature c)> by, Creature prey)
        {
            IntVector2 me = room.GetTilePosition(from), to = room.GetTilePosition(at);
            float drop = from.y - at.y;
            if (drop >= W("slamMinDrop") * Tile && !room.PointSubmerged(at) && Fall(room, drop) is float fall
                && Mathf.Abs(at.x + vel.x * fall * 0.5f - from.x) <= AirSpeed * fall && room.VisualContact(from, at) && Clear(by, me, to, true, prey) && Safe(g, room, me, to, true)) return Kind.Slam;
            if (ground && Mathf.Abs(at.x - from.x) <= W("rollRange") * Tile && FlatRun(room, me, to) && Clear(by, me, to, false, prey) && Safe(g, room, me, to, false)) return Kind.Roll;
            return Kind.None;
        }

        internal static float Fall(Room room, float drop) => Mathf.Sqrt(2f * drop / (Gravity * room.gravity));

        internal static float FallSpeed(Room room, float fall) => Gravity * room.gravity * fall;

        internal static List<(IntVector2 at, Creature c)> Bystanders(Room room, Clan clan, Player self)
        {
            var by = new List<(IntVector2, Creature)>();
            bool spared = ModManager.CoopAvailable && !Custom.rainWorld.options.friendlyFire;
            foreach (AbstractCreature a in room.abstractRoom.creatures)
                if (a.realizedCreature is Creature c && c != self && c.room == room && !c.dead && !c.inShortcut && a.creatureTemplate.type != MoreSlugcatsEnums.CreatureTemplateType.SlugNPC && !(spared && c is Player) && !CatHunt.Hostile(clan, c))
                    foreach (BodyChunk b in c.bodyChunks) by.Add((room.GetTilePosition(b.pos), c));
            return by;
        }

        private static bool Safe(CatNav.NavGraph g, Room room, IntVector2 from, IntVector2 to, bool slam)
        {
            if (g == null) return false;
            int dir = to.x >= from.x ? 1 : -1, over = slam ? 1 : (int)W("rollOvershoot");
            var plants = NavWorms.PlantsOf(room);
            bool Bad(int x, int y)
            {
                Vector2 h = room.MiddleOfTile(x, y), f = h - new Vector2(0f, 20f);
                return CatNav.GrassAt(g, h, f) + NavWorms.PlantShares(plants, g.Kit.Rad0, g.Kit.Rad1, h, f) > 0f;
            }
            for (int x = Mathf.Min(from.x, to.x + dir * over) - 1; x <= Mathf.Max(from.x, to.x + dir * over) + 1; x++)
                for (int y = Mathf.Min(from.y, to.y) - 1; y <= Mathf.Max(from.y, to.y) + 1; y++)
                    if (Bad(x, y)) return false;
            if (slam)
                for (int x = to.x - SlamDrift; x <= to.x + SlamDrift; x++)
                    for (int y = Landing(room, new IntVector2(x, to.y)).y; y < to.y; y++)
                        if (Bad(x, y)) return false;
            return true;
        }

        // 砸中弹起后落到地面的横向漂移（格）
        private const int SlamDrift = 2;

        internal static IntVector2 Landing(Room room, IntVector2 at)
        {
            int y = at.y;
            while (y > 0 && !room.GetTile(at.x, y - 1).Solid) y--;
            return new IntVector2(at.x, y);
        }

        internal static bool Clear(List<(IntVector2 at, Creature c)> by, IntVector2 from, IntVector2 to, bool slam, Creature prey)
        {
            int dir = to.x >= from.x ? 1 : -1, over = slam ? 1 : (int)W("rollOvershoot");
            int x0 = Mathf.Min(from.x, to.x + dir * over) - 1, x1 = Mathf.Max(from.x, to.x + dir * over) + 1;
            int y0 = Mathf.Min(from.y, to.y) - 1, y1 = Mathf.Max(from.y, to.y) + 1;
            return !by.Exists(b => b.c != prey && b.at.x >= x0 && b.at.x <= x1 && b.at.y >= y0 && b.at.y <= y1);
        }

        internal static void Drive(SlugNPCAI ai, Cat cat)
        {
            CatMind m = cat.Mind;
            Player p = ai.cat;
            if (m.Prey == null || m.Prey.dead || m.Prey.room != p.room || ai.behaviorType != SlugNPCAI.BehaviorType.Attacking) { End(m, W("meleeCooldown")); return; }
            m.PhaseTicks++;
            if (m.Melee == Kind.Slam) Slam(m, p);
            else Roll(m, p);
        }

        private static void End(CatMind m, float cooldown)
        {
            m.Melee = Kind.None;
            m.MeleeCooldown = (int)cooldown;
            m.Phase = m.PhaseTicks = 0;
        }

        private static void Slam(CatMind m, Player p)
        {
            Vector2 me = p.mainBodyChunk.pos, at = m.Prey.mainBodyChunk.pos;
            int dir = Mathf.Abs(at.x - me.x) < 8f ? 0 : (int)Mathf.Sign(at.x - me.x);
            bool onSomething = p.canJump > 0 || p.bodyMode == Player.BodyModeIndex.ClimbingOnBeam || p.animation == Player.AnimationIndex.HangFromBeam;
            if (m.PhaseTicks > W("slamTicks") || onSomething && m.PhaseTicks > W("slamLaunchTicks")) { End(m, W("meleeCooldown")); return; }
            bool platform = p.room.GetTile(p.bodyChunks[1].pos + new Vector2(0f, -Tile)).Terrain == Room.Tile.TerrainType.Floor;
            p.input[0] = !onSomething ? Keys(dir, -1) : platform ? Keys(0, -1) : Keys(dir, 0, jmp: m.PhaseTicks % 2 == 1);
        }

        private static bool FlatRun(Room room, IntVector2 from, IntVector2 at)
        {
            IntVector2 me = Grounded(room, from), to = Grounded(room, at);
            if (Mathf.Abs(me.y - to.y) > 1) return false;
            int dir = to.x >= me.x ? 1 : -1;
            for (int x = me.x - dir * (int)W("rollRunUp"); x != to.x; x += dir)
            {
                if (x < 0 || x >= room.TileWidth || room.GetTile(x, me.y).Solid || room.GetTile(x, me.y + 1).Solid) return false;
                Room.Tile below = room.GetTile(x, me.y - 1);
                if (!below.Solid && below.Terrain != Room.Tile.TerrainType.Floor && below.Terrain != Room.Tile.TerrainType.Slope) return false;
            }
            return true;
        }

        private static IntVector2 Grounded(Room room, IntVector2 t)
        {
            for (int i = 0; i < 3 && !room.GetTile(t.x, t.y - 1).Solid && room.GetTile(t.x, t.y - 1).Terrain != Room.Tile.TerrainType.Floor; i++) t.y--;
            return t;
        }

        private static void Roll(CatMind m, Player p)
        {
            float gap = m.Prey.mainBodyChunk.pos.x - p.mainBodyChunk.pos.x;
            int toward = (int)Mathf.Sign(gap);
            switch (m.Phase)
            {
                case 0:
                    if (Mathf.Abs(gap) > W("rollStartMax") * Tile || p.bodyMode != Player.BodyModeIndex.Stand && p.bodyMode != Player.BodyModeIndex.Crawl)
                    {
                        p.input[0] = Keys(toward, p.standing ? 0 : 1);
                        if (m.PhaseTicks > W("rollApproach")) End(m, W("meleeRetry"));
                        return;
                    }
                    m.RollDir = toward;
                    Next(m);
                    p.input[0] = Keys(-m.RollDir, p.standing ? 0 : 1);
                    return;
                case 1:
                    p.input[0] = Keys(-m.RollDir, p.standing ? 0 : 1);
                    if (p.initSlideCounter > 10) Next(m);
                    else if (m.PhaseTicks > W("rollRunTicks")) End(m, W("meleeRetry"));
                    return;
                case 2:
                    p.input[0] = Keys(m.RollDir, 0, jmp: p.slideCounter > 0);
                    if (p.slideCounter > 0) Next(m);
                    else if (m.PhaseTicks > 6) End(m, W("meleeRetry"));
                    return;
                case 3:
                    if (p.animation == Player.AnimationIndex.Flip && p.bodyChunks[1].vel.y > 0f) m.RollDir = toward;
                    p.input[0] = p.animation == Player.AnimationIndex.Flip ? Keys(m.RollDir, -1, diagonal: m.RollDir) : Keys(m.RollDir);
                    if (p.animation == Player.AnimationIndex.Roll) Next(m);
                    else if (m.PhaseTicks > 8 && p.canJump > 0 || m.PhaseTicks > 60) End(m, W("meleeCooldown"));
                    return;
                default:
                    p.input[0] = Keys(m.RollDir, -1, diagonal: m.RollDir);
                    if (p.animation != Player.AnimationIndex.Roll || gap * m.RollDir < -W("rollOvershoot") * Tile || m.PhaseTicks > W("rollTicks"))
                    {
                        p.input[0] = default;
                        End(m, W("meleeCooldown"));
                    }
                    return;
            }
        }

        private static void Next(CatMind m)
        {
            m.Phase++;
            m.PhaseTicks = 0;
        }

        private static Player.InputPackage Keys(int x = 0, int y = 0, bool jmp = false, int diagonal = 0)
        {
            var input = default(Player.InputPackage);
            input.x = x;
            input.y = y;
            input.jmp = jmp;
            input.downDiagonal = diagonal;
            return input;
        }
    }
}
