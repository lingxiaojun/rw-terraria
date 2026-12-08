using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.Tribes;
using RwTerraria.WorldSys;
using static RwTerraria.Tribes.CatNav;
using RWCustom;
using UnityEngine;

// rec 职业 跑道房|区域 水房|区域 藤房|区域 输出目录：录一种体型的全部跳跃模板和走、爬速度，写 输出目录/职业.txt（给区域就找第一间合适的房）。
static class Rec
{
    const int Up = 16, Deck = 6;
    static Room room; static Player p; static ClimbableVinesSystem.VinePosition vine; static Vector2 headHit;
    static readonly List<(int sx, int sy, bool was)> edits = new List<(int, int, bool)>();
    static readonly List<IntVector2> beams = new List<IntVector2>();

    internal static void Go(string[] a)
    {
        string cls = a[1];
        On.BodyChunk.Update += (o, self) => { o(self); if (self.owner == p && self.index == 0) headHit = self.pos; };
        Run.LoadRegion(a[2].Split('_')[0]);
        var made = new List<Tmpl>();
        IntVector2 L = Open(a[2], cls, Runway);
        var kinds = new List<(string, int, int)> { ("站", 1, 0), ("站", 20, 0), ("站", 20, 8), ("站", 20, 16), ("跑", 20, 0), ("跑", 20, 8), ("跑", 20, 16), ("蓄", 0, 0), ("翻", 20, 0), ("墙", 1, 0), ("倾", 15, 0), ("杆", 1, 0), ("背杆", 1, 0), ("走下", 0, 0) };
        for (int h = 2; h <= 14; h++) kinds.Add(("冲", 30, h));
        foreach (var (kind, hold, sw) in kinds)
        {
            if (kind == "墙") for (int y = L.y; y <= L.y + 10; y++) Wall(L.x - 1, y);
            if (kind == "倾") for (int y = L.y; y <= L.y + 3; y++) Pole(L.x, y);
            if (kind == "杆" || kind == "背杆") for (int y = L.y + 9; y <= L.y + 15; y++) Pole(L.x, y);
            if (kind == "冲") for (int y = L.y; y < L.y + sw; y++) { Wall(L.x - 1, y); Wall(L.x + 1, y); }
            bool ground = kind == "站" || kind == "跑" || kind == "蓄" || kind == "翻" || kind == "走下";
            var (d0, d1) = kind == "站" ? (0, 0) : kind == "蓄" ? (-2, 1) : kind == "跑" ? (-RunUp - 1, 0) : kind == "翻" ? (0, RunUp) : (-4, 0);
            if (ground) for (int x = L.x + d0; x <= L.x + d1; x++) for (int y = L.y; y < L.y + Deck; y++) Wall(x, y);
            AimapSync.Flush(room);
            IntVector2 at = kind == "倾" ? L + new IntVector2(0, 4) : kind == "杆" || kind == "背杆" ? L + new IntVector2(0, 12) : ground ? L + new IntVector2(0, Deck) : L;
            foreach (int air in new[] { 1, 0, -1 }) made.Add(One(kind, hold, air, at, sw));
            Restore();
        }
        int walk = Pace(L, false), crawl = Pace(L, true);
        IntVector2 W = Open(a[3], cls, Surface);
        foreach (int air in new[] { 1, 0, -1 }) made.Add(One("水", 3, air, W));
        IntVector2 V = Open(a[4], cls, Vine);
        foreach (int air in new[] { 1, 0, -1 }) made.Add(One("藤", 1, air, V));
        made.RemoveAll(m => m == null);
        string Pts(List<Vector2> l) => string.Join(";", l.Select(v => string.Format(Inv, "{0:0.###},{1:0.###}", v.x, v.y)));
        var sb = new System.Text.StringBuilder($"BODY {walk} {crawl}\n");
        foreach (Tmpl m in made) sb.Append(string.Format(Inv, "{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}\n", m.Kind, m.Hold, m.Air, m.Sw, m.Vx0, m.Lift, Pts(m.Feet), Pts(m.Head), Pts(m.HeadHit)));
        System.IO.File.WriteAllText(System.IO.Path.Combine(a[5], cls + ".txt"), sb.ToString());
        Console.WriteLine($"REC {cls}: {made.Count} 条，走 {walk} 拍/格，爬 {crawl} 拍/格；" + string.Join(" ", made.Select(m => $"{Nm(m)}:{m.Feet.Count}拍")));
    }

    static IntVector2 Open(string arg, string cls, Func<Room, IntVector2?> find)
    {
        foreach (AbstractRoom ar in arg.Contains("_") ? new[] { Run.world.GetAbstractRoom(arg) } : Run.world.abstractRooms)
        {
            if (room != null && room.abstractRoom != ar) { room.abstractRoom.Abstractize(); room = null; }
            try { room = Sim.room = Run.Realize(ar); } catch { room = null; continue; }
            Run.NoCreatures();
            if (!(find(room) is IntVector2 at)) continue;
            p = Sim.cat = Sim.NewCat(cls, 1); Sim.ks = (Keys)p.controller;
            for (int t = 0; t < 40; t++) Sim.Step();
            Console.WriteLine($"REC 在 {ar.name} {at.x},{at.y}");
            return at;
        }
        throw new Exception("找不到合适的房：" + arg);
    }

    static void Tick(int x = 0, int y = 0, bool j = false) => Sim.Keys(x, y, j);
    static Vector2 Feet => p.bodyChunks[1].pos;
    static bool Hit => p.bodyChunks[0].contactPoint.x != 0 || p.bodyChunks[1].contactPoint.x != 0 || p.bodyChunks[0].contactPoint.y > 0 || p.bodyChunks[1].contactPoint.y < 0;

    static void Place(Vector2 c, bool head)
    {
        p.SuperHardSetPosition(c);
        if (head) { p.bodyChunks[0].pos = c + new Vector2(0f, 17f); p.bodyChunks[1].pos = c; foreach (BodyChunk b in p.bodyChunks) b.lastPos = b.pos; }
        foreach (BodyChunk b in p.bodyChunks) b.vel = Vector2.zero;
    }

    static Tmpl One(string kind, int hold, int air, IntVector2 S, int sw = 0)
    {
        var m = new Tmpl { Kind = kind, Hold = hold, Air = air, Sw = sw, Vx0 = kind == "杆" || kind == "背杆" ? 5f : 0f };
        bool ground = kind == "站" || kind == "跑" || kind == "蓄" || kind == "翻" || m.WalkOff;
        Vector2 mid = room.MiddleOfTile(S);
        if (ground) Place(room.MiddleOfTile(m.Run ? S - new IntVector2(RunUp, 0) : m.Flip ? S + new IntVector2(RunUp, 0) : m.WalkOff ? S - new IntVector2(4, 0) : S), false);
        else Place(kind == "藤" ? room.climbableVines.OnVinePos(vine) - new Vector2(0f, 17f) : room.MiddleOfTile(kind == "倾" ? S - new IntVector2(0, 1) : kind == "墙" ? S + new IntVector2(0, 4) : S), true);
        for (int t = 0, still = 0; ; )
        {
            if (ground)
            {
                bool ok = p.bodyMode == Player.BodyModeIndex.Stand && p.bodyChunks[0].pos.y - Feet.y > 8f && p.bodyChunks.All(c => (c.pos - c.lastPos).magnitude < 0.3f);
                still = ok ? still + 1 : 0;
                int y = p.bodyMode == Player.BodyModeIndex.Crawl ? 1 : 0;
                bool wait = ++t < 25 || still < 10 && t < 300;
                Tick(0, y);
                if (wait) continue;
                if (still < 10) Console.WriteLine($"REC {Nm(m)} 没站稳 {p.bodyMode} {p.animation}");
                break;
            }
            bool calm = p.bodyChunks.All(c => (c.pos - c.lastPos).magnitude < 0.3f);
            still = calm ? still + 1 : 0;
            bool ready = kind == "藤" ? p.animation == Player.AnimationIndex.VineGrab && still >= 20
                : kind == "水" ? p.animation == Player.AnimationIndex.SurfaceSwim && p.bodyChunks[0].vel.magnitude < 1.5f
                : kind == "倾" ? p.animation == Player.AnimationIndex.BeamTip
                : m.OnPole ? p.animation == Player.AnimationIndex.ClimbOnBeam
                : kind == "墙" ? p.bodyMode == Player.BodyModeIndex.WallClimb && p.bodyChunks[0].pos.y > Feet.y && p.bodyChunks[0].ContactPoint.x == -1
                : p.bodyMode == Player.BodyModeIndex.CorridorClimb && p.bodyChunks[0].pos.y > Feet.y && room.GetTile(room.GetTilePosition(Feet) + new IntVector2(0, -1)).Solid && still >= 10;
            if (++t >= (kind == "倾" || kind == "墙" ? 0 : 30) && ready) break;
            if (t >= 600) { Console.WriteLine($"REC {Nm(m)} 进不了起跳姿势 {p.bodyMode} {p.animation}"); return null; }
            Tick(kind == "墙" ? -1 : 0, kind == "倾" && p.animation != Player.AnimationIndex.BeamTip || m.OnPole && p.bodyMode != Player.BodyModeIndex.ClimbingOnBeam || kind == "藤" && p.animation != Player.AnimationIndex.VineGrab ? 1 : 0);
        }
        for (int t = 0, charge = 0; ; )
        {
            if (m.Run && Feet.x < mid.x) { if (++t > 80) return Skip(m); Tick(1); continue; }
            if (m.WalkOff && Feet.x < mid.x + 10f) { if (++t > 200) return Skip(m); Tick(1); continue; }
            if (m.Flip && p.slideCounter == 0) { int x = Feet.x > mid.x && t == 0 ? -1 : 1; if (x == 1) t++; if (t > 20) return Skip(m); Tick(x); continue; }
            if (m.Charge)
            {
                if (++t < 4) { Tick(1); continue; }
                if (p.bodyMode != Player.BodyModeIndex.Crawl) { if (t > 60) return Skip(m); Tick(0, -1); continue; }
                if (p.bodyChunks[0].contactPoint.y >= 0 || p.bodyChunks[1].contactPoint.y >= 0) { if (++t > 80) return Skip(m); Tick(); continue; }
                if (p.superLaunchJump < 20 && ++charge < 60) { Tick(0, 0, true); continue; }
            }
            if (kind == "倾" && (p.animation == Player.AnimationIndex.BeamTip || ++t < 3)) { Tick(1); continue; }
            if (m.OnPole)
            {
                int side = kind == "杆" ? 1 : -1; float sx = mid.x + 5f * side;
                bool sat = Mathf.Abs(Feet.x - sx) < 0.3f && Mathf.Abs(p.bodyChunks[0].pos.x - sx) < 0.3f && p.bodyChunks.All(c => (c.pos - c.lastPos).magnitude < 0.3f);
                if (!sat) { if (++t > 200) return Skip(m); Tick(side); continue; }
            }
            break;
        }
        IntVector2 J = kind == "墙" ? room.GetTilePosition(p.bodyChunks[0].pos) - new IntVector2(0, 1) : kind == "藤" ? room.GetTilePosition(room.climbableVines.OnVinePos(p.vinePos)) : S;
        Vector2 origin = new Vector2(m.Charge ? (Feet.x + p.bodyChunks[0].pos.x) / 2f : room.MiddleOfTile(J).x, Feet.y);
        m.Lift = Feet.y - J.y * 20f;
        if (ground) m.Vx0 = p.bodyChunks[1].vel.x;
        int up = kind == "倾" || m.OnPole || kind == "墙" ? 0 : 1;
        bool aloft = false, flown = false;
        for (int t = 0; ; t++)
        {
            if (ground && t > 0) aloft |= p.bodyChunks[1].contactPoint.y >= 0 && p.bodyMode == Player.BodyModeIndex.Default;
            int x = ground ? (aloft && t > sw ? air : 1) : kind == "水" ? air : kind == "墙" ? (t == 0 ? -1 : air) : kind == "藤" ? (t == 0 ? 1 : air) : kind == "倾" || m.OnPole ? (aloft ? air : 1) : p.bodyMode == Player.BodyModeIndex.CorridorClimb ? 0 : air;
            // 离地后不按上；蓄力跳第 1 拍点一下上直起身
            flown |= (kind != "水" || t > 2) && p.bodyMode == Player.BodyModeIndex.Default && p.animation != Player.AnimationIndex.VineGrab;   // 水跳第 2 拍再按一次跳，之前还会落回水面
            int y = m.Charge ? (t == 1 ? 1 : 0) : flown ? 0 : ground ? 1 : up;
            bool j = kind == "水" ? t == 0 || t == 2 : t < hold;
            m.Feet.Add(Feet - origin); m.Head.Add(p.bodyChunks[0].pos - origin); m.HeadHit.Add((t == 0 ? p.bodyChunks[0].pos : headHit) - origin);
            if (!ground) aloft |= p.bodyMode == Player.BodyModeIndex.Default;
            bool down = kind == "水" && t + 1 > 5 && p.bodyChunks[1].vel.y < 0 && Feet.y < origin.y + 2f;
            bool hit = ground ? t > 0 && aloft && Hit
                : aloft && (kind != "墙" || t + 1 > 8) && Hit && !(kind == "冲" && room.GetTilePosition(Feet).y < S.y + sw)
                  || kind == "藤" && t > 0 && p.animation == Player.AnimationIndex.VineGrab || kind == "冲" && aloft && p.bodyMode == Player.BodyModeIndex.CorridorClimb;
            if (down || hit || t + (ground ? 0 : 1) > (kind == "冲" ? 240 : 120))
            {
                if (hit && m.Feet.Count > 4) { m.Feet.RemoveAt(m.Feet.Count - 1); m.Head.RemoveAt(m.Head.Count - 1); m.HeadHit.RemoveAt(m.HeadHit.Count - 1); }
                return m;
            }
            Tick(x, y, j);
        }
    }

    static Tmpl Skip(Tmpl m) { Console.WriteLine($"REC {Nm(m)} 起跳前的动作没做成，跳过"); return null; }

    static int Pace(IntVector2 L, bool crawl)
    {
        if (crawl) { for (int x = L.x; x <= L.x + 8; x++) Wall(x, L.y + 1); AimapSync.Flush(room); }
        Place(room.MiddleOfTile(new IntVector2(L.x - 4, L.y)), true);
        Tick();
        int a0 = crawl ? L.x + 1 : L.x - 1, enter = -1, t = 0, res;
        while (true)
        {
            t++;
            if (t < 25) { Tick(0, !crawl && p.bodyMode != Player.BodyModeIndex.Stand ? (p.input[0].y == 1 ? 0 : 1) : 0); continue; }
            int f = room.GetTilePosition(Feet).x;
            if (enter < 0 && f >= a0) enter = t;
            if (f < a0 + 6 && t <= 400) { Tick(1, crawl && p.bodyMode == Player.BodyModeIndex.Stand ? -1 : 0); continue; }
            res = enter >= 0 && f >= a0 + 6 ? Mathf.RoundToInt((t - enter) / 6f) : crawl ? 8 : 5;
            break;
        }
        Restore();
        return res;
    }

    static void Wall(int x, int y)
    {
        var fg = FineGrid.For(room);
        for (int q = 0; q < 4; q++) { int sx = x * 2 + (q & 1), sy = y * 2 + (q >> 1); bool was = fg.Solid(sx, sy); if (fg.Force(sx, sy, true) == EditResult.Changed) edits.Add((sx, sy, was)); }
    }
    static void Pole(int x, int y) { room.GetTile(x, y).verticalBeam = true; beams.Add(new IntVector2(x, y)); }
    static void Restore()
    {
        var fg = FineGrid.For(room);
        for (int q = edits.Count - 1; q >= 0; q--) fg.Force(edits[q].sx, edits[q].sy, edits[q].was);
        foreach (IntVector2 b in beams) room.GetTile(b).verticalBeam = false;
        edits.Clear(); beams.Clear(); AimapSync.Flush(room);
    }

    static IntVector2? Vine(Room r)
    {
        foreach (var kv in VineTiles(r, VineShape(r)))
        {
            IntVector2 t = kv.Key; bool ok = true;
            for (int x = t.x - 1; x <= t.x + 8 && ok; x++) for (int y = t.y - 8; y <= t.y + 3 && ok; y++) if (r.GetTile(x, y).Solid || Sub(r, x, y)) ok = false;
            if (ok) { vine = kv.Value; return t; }
        }
        return null;
    }

    static IntVector2? Runway(Room r)
    {
        for (int y = 2; y < r.TileHeight - Up - 1; y++)
            for (int x = RunUp + 2; x < r.TileWidth - 16; x++)
            {
                bool ok = !Sub(r, x, y);
                for (int dx = -RunUp - 1; dx <= 10 && ok; dx++)
                {
                    if (!r.GetTile(x + dx, y - 1).Solid || r.GetTile(x + dx, y).Solid) ok = false;
                    for (int dy = 0; dy <= Up && ok; dy++) { var t = r.GetTile(x + dx, y + dy); if (t.Solid || t.verticalBeam || t.horizontalBeam || t.Terrain == Room.Tile.TerrainType.ShortcutEntrance) ok = false; }
                }
                if (ok) return new IntVector2(x, y);
            }
        return null;
    }

    static IntVector2? Surface(Room r)
    {
        bool Surf(int x, int y) => Sub(r, x, y) && !Sub(r, x, y + 1) && !r.GetTile(x, y).Solid;
        for (int y = 1; y < r.TileHeight - 8; y++)
            for (int x = 5; x < r.TileWidth - 5; x++)
                if (Enumerable.Range(-3, 7).All(d => Surf(x + d, y) && Enumerable.Range(1, 5).All(h => { var t = r.GetTile(x + d, y + h); return !t.Solid && !t.verticalBeam && !t.horizontalBeam; }))) return new IntVector2(x, y);
        return null;
    }
}
