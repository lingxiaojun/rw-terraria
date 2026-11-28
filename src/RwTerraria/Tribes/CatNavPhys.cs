using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 预测用的猫：照原版碰撞和移动逐拍算两块身体。
    internal struct NavPhys
    {
        internal struct Chunk
        {
            internal Vector2 pos, lastPos, vel;
            internal float rad;
            internal int cx, cy, lcx, lcy, onSlope;
        }

        // 姿势：' ' 无，P 爬竖杆，H 吊横杆，G 翻上横杆，S 站横杆，U 爬上杆顶，T 杆顶，L 扒台沿，l 台沿趴行，D 趴下，u 站起，c 趴着掉头，
        //       V 挂在竖杆下端，F 空翻，r 蹬墙火箭跳，w 水面游，d 潜游，X 管道里掉头
        // 身体：D 空中，S 站，C 趴，W 贴墙，B 在杆上，R 管道，w 游泳，Z 晕
        internal Chunk c0, c1;
        internal char anim, body;
        internal int canJump, canWallJump, jumpStun, noGrab, want, wallSlide, slideUpPole, superLaunch, killSuper, simHold, flip, lastFlip, ledge, lowerOn, upperOff, corridor, sinceCorridor, stun, animFrame;
        internal int sms, poleSkip, shootUp, crawlTurn, slideCounter, initSlide, slideDir, forceFeet, pullup, canCorridorJump, vSlide, hSlide, backwards, waterJumpDelay;
        internal float jumpBoost, diveForce, aerobic, fric, breath, swimForce, swimCycle, waterFric, wri, drown;
        internal bool standing, dead, goThroughFloors, corridorDrop, straightUp, tired, shortcut, submerged, lungsEx;
        internal bool exhausted, weak, mal, hurt, camo;
        internal (int x, int y, bool j) in0, in1, in2, in3;
        private Vector2 feetStuck, upPos; private bool stuck;
        private IntVector2? dropGrab, turn;
        internal int shortcutDelay, pipeTicks; private IntVector2? pipe, npcTo; private float radAdd;
        internal NavVines vines; internal int vk; internal NavVineLine[] own; private int vine, vineDelay, wantGrab; private float vineF; private Vector2 vineCursor; private IntVector2 zgDir;
        private int turnCount;
        private int jumpChunk, jumpMate, jumpPart; private float jumpMass;
        private float wiggle; private IntVector2 wigCount, wigDir; private bool wigJump; private int noWiggle;
        internal bool dice;
        internal float push; internal int guessAge, turnSeed;
        internal float tide;
        internal const float Push = 0.5f;
        internal WaterLine wline; internal int wk; internal float[] w; internal float wsin;

        internal NavCat cat;
        internal NavReads reads;
        private const float G = 0.9f, Buoyancy = 0.95f;
        private static readonly float Bounce = 0.1f, StopVel = 1f + 9f * (1f - Bounce);
        private float PupHalf => cat.IsSlugpup ? 0.5f : 1f;
        private static readonly (int, int)[] Opposite = { (-1, 0), (-1, 1), (0, 1), (1, 1) };

        private Room.Tile Tile(int x, int y) { reads?.Add(x, y); return cat.Room.GetTile(x, y); }
        private Room.Tile Tile(IntVector2 t) => Tile(t.x, t.y);
        private bool Sees(Vector2 a, Vector2 b)
        {
            if (reads != null) for (int x = TX(Mathf.Min(a.x, b.x)); x <= TX(Mathf.Max(a.x, b.x)); x++) for (int y = TX(Mathf.Min(a.y, b.y)); y <= TX(Mathf.Max(a.y, b.y)); y++) reads.Add(x, y);
            return cat.Room.VisualContact(a, b);
        }
        private Room.Tile Tile(Vector2 p) => Tile(TX(p.x), TX(p.y));
        private bool Solid(int x, int y) => Tile(x, y).Terrain == Room.Tile.TerrainType.Solid;
        private bool Solid(Vector2 p) => Tile(p).Terrain == Room.Tile.TerrainType.Solid;
        private bool VB(int x, int y) => Tile(x, y).verticalBeam;
        private bool VB(Vector2 p) => Tile(p).verticalBeam;
        private bool HB(int x, int y) => Tile(x, y).horizontalBeam;
        private bool HB(Vector2 p) => Tile(p).horizontalBeam;
        private bool Air(int x, int y) => Tile(x, y).Terrain == Room.Tile.TerrainType.Air;
        private static int TX(float v) => (int)((v + 20f) / 20f) - 1;
        internal static IntVector2 T(Vector2 p) => new IntVector2(TX(p.x), TX(p.y));
        private static Vector2 Mid(int x, int y) => new Vector2(x * 20f + 10f, y * 20f + 10f);
        private static Vector2 Mid(Vector2 p) => Mid(TX(p.x), TX(p.y));
        private static Vector2 Mid(IntVector2 t) => Mid(t.x, t.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] private static float Sq(float x, float y) => x * x + y * y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] private static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        private static Vector2 Norm(float x, float y) { float m = Len(x, y); return m > 1E-05f ? new Vector2(x / m, y / m) : new Vector2(0f, 0f); }
        private static Vector2 DirVec(Vector2 a, Vector2 b) => Sq(a.x - b.x, a.y - b.y) < 9.9999994E-11f ? new Vector2(0f, 1f) : Norm(b.x - a.x, b.y - a.y);
        private static Vector2 Perp(Vector2 a, Vector2 b) { Vector2 v = Norm(a.x - b.x, a.y - b.y); return new Vector2(-v.y, v.x); }

        private bool ST(int c, int dx, int dy)
        {
            Vector2 p = c == 0 ? c0.pos : c1.pos;
            Room.Tile t = Tile(TX(p.x) + dx, TX(p.y) + dy);
            return t.Terrain == Room.Tile.TerrainType.Solid || t.Terrain == Room.Tile.TerrainType.Floor && dy < 0 && !goThroughFloors;
        }

        private bool SolidFloor(int x, int y)
        {
            Room.Tile t = Tile(x, y);
            if (t.Terrain == Room.Tile.TerrainType.Solid) return true;
            if (t.Terrain != Room.Tile.TerrainType.Floor || goThroughFloors) return false;
            return TX(Mathf.Min(cat.Room.PixelHeight, Mathf.Min(c0.lastPos.y, c1.lastPos.y))) > y;
        }

        private int Slope(int x, int y)
        {
            if (Tile(x, y).Terrain != Room.Tile.TerrainType.Slope) return 0;
            if (Solid(x - 1, y)) return Solid(x, y - 1) ? 1 : Solid(x, y + 1) ? 2 : 0;
            if (Solid(x + 1, y)) return Solid(x, y - 1) ? 3 : Solid(x, y + 1) ? 4 : 0;
            return 0;
        }

        private float LevelAt(float x)
        {
            if (wline == null) return cat.Room.floatWaterLevel + tide;
            if (w != null) return wline.Level(w, wsin, x);
            var st = wline.State(wk);
            return wline.Level(st.w, st.sin, x);
        }

        internal bool Wet => Near(c0) || Near(c1);

        internal const float WetMargin = 5f;

        private bool Near(Chunk c) => !Dry(c) && c.pos.y - c.rad <= LevelAt(c.pos.x) + WetMargin;

        private bool Dry(Chunk c) => wline != null ? c.pos.y - c.rad > wline.top : !cat.Room.water || c.pos.y - c.rad >= cat.Room.floatWaterLevel + tide;

        private float Sub(Chunk c)
        {
            if (Dry(c)) return 0f;
            float level = LevelAt(c.pos.x);
            return level > (cat.Room.abstractRoom.size.y + 20) * 20f ? 1f : Mathf.InverseLerp(c.pos.y - c.rad, c.pos.y + c.rad, level);
        }

        private void Body(ref Chunk c, int index)
        {
            c.vel.y -= G;
            if (cat.Room.water && !Dry(c) && c.pos.y - c.rad < LevelAt(c.pos.x))
            {
                float sub = Sub(c);
                if (c.vel.x > c.vel.y * 5f && Mathf.Abs(c.vel.x) > 10f && c.vel.y < 0f && sub < 0.5f) { c.vel.y *= -0.5f; c.vel.x *= 0.75f; }
                else
                {
                    c.vel.y += Buoyancy * sub;
                    float k = Mathf.Lerp(0.999f, Mathf.Lerp(waterFric * wri, waterFric, Mathf.Pow(1f / Mathf.Max(1f, c.vel.magnitude - 10f), 0.5f)), sub);
                    c.vel.x *= k; c.vel.y *= k;
                }
            }
            else { c.vel.x *= 0.999f; c.vel.y *= 0.999f; }
            c.lastPos = c.pos;
            c.pos.x += c.vel.x; c.pos.y += c.vel.y;
            c.onSlope = 0;
            c.lcx = c.cx; c.lcy = c.cy;
            Vertical(ref c, index);
            Slopes(ref c);
            Horizontal(ref c, index);
            if (c.pos.x < -1200f) { c.vel.x = 0f; c.pos.x = -1200f; }
            else if (c.pos.x > cat.Room.PixelWidth + 1200f) { c.vel.x = 0f; c.pos.x = cat.Room.PixelWidth + 1200f; }
            if (c.pos.y < -1200f) { c.vel.y = 0f; c.pos.y = -1200f; }
            else if (c.pos.y > cat.Room.PixelHeight + 1200f) { c.vel.y = 0f; c.pos.y = cat.Room.PixelHeight + 1200f; }
        }

        private void Vertical(ref Chunk c, int index)
        {
            c.cy = 0;
            float r = c.rad;
            int tpy = TX(c.lastPos.y);
            bool inside = Solid(TX(c.lastPos.x), TX(c.lastPos.y));
            if (c.pos.y > c.lastPos.y)
            {
                for (int y = TX(c.lastPos.y + r); y <= TX(c.pos.y + r + 0.01f); y++)
                    for (int x = TX(c.pos.x - r + 1f); x <= TX(c.pos.x + r - 1f); x++)
                        if (Solid(x, y) && !Solid(x, y - 1) && (tpy < y || inside))
                        {
                            c.pos.y = y * 20f - r;
                            if (c.vel.y > 1f) Impact(index, 0, 1, Mathf.Abs(c.vel.y), c.lcy < 1);
                            c.cy = 1;
                            c.vel.y = -Mathf.Abs(c.vel.y) * Bounce;
                            if (Mathf.Abs(c.vel.y) < StopVel) c.vel.y = 0f;
                            c.vel.x *= Mathf.Clamp01(fric * 2f);
                            return;
                        }
            }
            else if (c.pos.y < c.lastPos.y)
            {
                for (int y = TX(c.lastPos.y - r); y >= TX(c.pos.y - r - 0.01f); y--)
                    for (int x = TX(c.pos.x - r + 1f); x <= TX(c.pos.x + r - 1f); x++)
                        if (SolidFloor(x, y) && !SolidFloor(x, y + 1) && (tpy > y || inside))
                        {
                            c.pos.y = (y + 1) * 20f + r;
                            if (c.vel.y < -1f) Impact(index, 0, -1, Mathf.Abs(c.vel.y), c.lcy > -1);
                            c.cy = -1;
                            c.vel.y = Mathf.Abs(c.vel.y) * Bounce;
                            if (c.vel.y < G || c.vel.y < StopVel) c.vel.y = 0f;
                            c.vel.x *= Mathf.Clamp01(fric * 2f);
                            return;
                        }
            }
        }

        private void Slopes(ref Chunk c)
        {
            int tx = TX(c.pos.x), ty = TX(c.pos.y), ox = 0, oy = 0;
            int dir = Slope(tx, ty);
            Vector2 mid = Mid(tx, ty);
            float sr = c.rad;
            if (Tile(tx, ty).Terrain != Room.Tile.TerrainType.Slope)
            {
                if (Slope(tx - 1, ty) != 0 && c.pos.x - sr <= mid.x - 10f) { dir = Slope(tx - 1, ty); ox = -1; }
                else if (Slope(tx + 1, ty) != 0 && c.pos.x + sr >= mid.x + 10f) { dir = Slope(tx + 1, ty); ox = 1; }
                else if (c.pos.y - sr < mid.y - 10f) { dir = Slope(tx, ty - 1); oy = -1; }
                else if (c.pos.y + sr > mid.y + 10f && Slope(tx, ty + 1) != 0) { dir = Slope(tx, ty + 1); oy = 1; }
            }
            if (dir == 0) return;
            Vector2 v = Mid(tx + ox, ty + oy);
            float left = v.x - 10f, bottom = v.y - 10f;
            if (dir == 1 || dir == 3)
            {
                int side = dir == 3 ? -1 : 1;
                float h = dir == 3 ? c.pos.x - left + bottom : 20f - (c.pos.x - left) + bottom;
                if (c.pos.y > h + sr + sr) return;
                c.pos.y = h + sr + sr; c.cy = -1;
                c.vel.x *= 1f - fric;
                c.vel.x += Mathf.Abs(c.vel.y) * Mathf.Clamp(0.5f - fric, 0f, 0.5f) * side * 0.2f;
                c.vel.y = 0f; c.onSlope = side;
            }
            else
            {
                float h = dir == 4 ? 20f - (c.pos.x - left) + bottom : c.pos.x - left + bottom;
                if (c.pos.y < h - sr - sr) return;
                c.pos.y = h - sr - sr; c.cy = 1; c.vel.y = 0f; c.vel.x *= 1f - fric;
            }
        }

        private void Horizontal(ref Chunk c, int index)
        {
            c.cx = 0;
            if (c.vel.x == 0f) return;
            float r = c.rad;
            int tpx = TX(c.lastPos.x);
            bool inside = Solid(TX(c.lastPos.x), TX(c.lastPos.y));
            int y0 = TX(c.pos.y - r + 1f), y1 = TX(c.pos.y + r - 1f);
            if (c.vel.x > 0f)
            {
                for (int x = TX(c.lastPos.x + r); x <= TX(c.pos.x + r + 0.01f); x++)
                    for (int y = y0; y <= y1; y++)
                        if (Solid(x, y) && !Solid(x - 1, y) && (tpx < x || inside))
                        {
                            c.pos.x = x * 20f - r;
                            if (c.vel.x > 1f) Impact(index, 1, 0, Mathf.Abs(c.vel.x), c.lcx < 1);
                            c.cx = 1;
                            c.vel.x = -Mathf.Abs(c.vel.x) * Bounce;
                            if (Mathf.Abs(c.vel.x) < StopVel) c.vel.x = 0f;
                            c.vel.y *= Mathf.Clamp01(fric * 2f);
                            return;
                        }
            }
            else
            {
                for (int x = TX(c.lastPos.x - r); x >= TX(c.pos.x - r - 0.01f); x--)
                    for (int y = y0; y <= y1; y++)
                        if (Solid(x, y) && !Solid(x + 1, y) && (tpx > x || inside))
                        {
                            c.pos.x = (x + 1) * 20f + r;
                            if (c.vel.x < -1f) Impact(index, -1, 0, Mathf.Abs(c.vel.x), c.lcx > -1);
                            c.cx = -1;
                            c.vel.x = Mathf.Abs(c.vel.x) * Bounce;
                            if (Mathf.Abs(c.vel.x) < StopVel) c.vel.x = 0f;
                            c.vel.y *= Mathf.Clamp01(fric * 2f);
                            return;
                        }
            }
        }

        private void Impact(int chunk, int dx, int dy, float speed, bool first)
        {
            if (first)
            {
                IntVector2 t = T(chunk == 0 ? c0.pos : c1.pos);
                bool door = false;
                if (cat.Mmf && stun == 0 && !dead && pipe == null && shortcutDelay < 1 && Tile(t.x, t.y).Terrain == Room.Tile.TerrainType.ShortcutEntrance && (in0.x != 0 || in0.y != 0))
                {
                    ShortcutData.Type k = cat.Room.shortcutData(t).shortCutType;
                    door = k == ShortcutData.Type.RoomExit || k == ShortcutData.Type.Normal;
                }
                if (speed > 5f && door) Enter(t);
                else if (speed > cat.DieSpeed && dy < 0) dead = true;
                else if (speed > cat.StunSpeed) { Stun((int)Custom.LerpMap(speed, cat.StunSpeed, cat.DieSpeed, 40f, 140f, 2.5f)); dead = true; }
            }
            if (cat.WallPounce && body != 'R' && want > 0 && dx != 0 && chunk == 0 && speed > 7f && in0.x == dx && !standing)
            {
                c1.pos = c0.pos;
                c0.pos += new Vector2(dx * -10f, 10f);
                c0.vel = new Vector2(dx * -17f, 10f); c1.vel = new Vector2(dx * -17f, 10f);
                jumpStun = 20 * -dx;
                anim = 'r';
            }
        }

        private void Stun(int st)
        {
            standing = false; stuck = false;
            stun = Math.Max(stun, st);
        }

        private void AerobicIncrease(float f) => aerobic = Mathf.Min(1f, aerobic + f / 9f);

        internal static float Rest(float aerobic, bool tired, bool moving, bool crawl, bool mal)
        {
            float tiring = 1f + 3f * Mathf.InverseLerp(0.9f, 1f, aerobic), rec = mal ? 1.2f : 1f;
            return aerobic - rec / ((tired ? (crawl ? (moving ? 400f : 125f) : (moving ? 800f : 200f)) : (moving ? 1100f : 400f)) * tiring);
        }

        internal static int Drag(float aerobic, bool exhausted) => exhausted ? (int)Custom.LerpMap(aerobic, 0.7f, 0.4f, 6f, 0f) : (int)Custom.LerpMap(aerobic, 1f, 0.4f, 2f, 0f, 2f);

        private void Lungs()
        {
            if (Sub(c0) > 0.9f)
            {
                if (!submerged) { swimForce = Mathf.InverseLerp(0f, 8f, Mathf.Abs(c0.vel.x)); swimCycle = 0f; }
                breath -= 1f / (40f * (lungsEx ? 4.5f : 9f) * (cat.Room.game.setupValues.lungs / 100f)) * cat.LungsFac;
                if (breath < NavAir.Drown) dice = true;
                submerged = true;
            }
            else
            {
                if (submerged && breath < NavAir.Drown) lungsEx = true;
                if (!lungsEx && breath > 0.9f) breath = 1f;
                if (breath <= 0f) breath = 0f;
                breath += 1f / (lungsEx ? 240f : 60f);
                if (breath >= 1f) { breath = 1f; lungsEx = false; drown = 0f; }
                submerged = false;
                if (lungsEx && anim != 'w') swimCycle += 0.1f;
            }
            if (lungsEx) sms = Math.Max(sms, drown > 0f ? 10 : 5);
        }

        internal void Tick(int x, int y, bool j)
        {
            if (guessAge > 0) guessAge++;
            WaterTick();
            bool moving = in0.x != 0 || in0.y != 0;
            if (weak)
            {
                if (aerobic == 1f) exhausted = true;
                else if (aerobic < 0.4f) exhausted = false;
                if (camo) exhausted = true;
                sms = Math.Max(sms, Drag(aerobic, exhausted));
                if (exhausted)
                {
                    if (aerobic > 0.9f) dice = true;
                    if (!lungsEx || anim == 'w') swimCycle += 0.05f;
                }
            }
            else exhausted = false;
            if (lungsEx && !tired) aerobic = 1f;
            else aerobic = Mathf.Max(1f - breath, Rest(aerobic, tired, moving, body == 'C', mal));
            if (hurt && aerobic > 0.98f) dice = true;
            if (poleSkip > 0) poleSkip--;
            if (shootUp > 0)
            {
                noGrab = Math.Max(noGrab, 2);
                shootUp--;
                if (!in0.j || in0.y < 1 || c0.pos.y < c0.lastPos.y) shootUp = 0;
            }
            fric = stun >= 10 ? 0.3f : 0.5f;
            if (c0.cy != 0 && c0.cy == -c1.cy && Solid(new Vector2((c0.pos.x + c1.pos.x) / 2f, (c0.pos.y + c1.pos.y) / 2f)))
            {
                Vector2 n = Perp(c0.pos, c1.pos);
                if (!Sees(c0.pos, c1.pos) && !Sees(c0.pos + n * c0.rad, c1.pos + n * c1.rad) && !Sees(c0.pos - n * c0.rad, c1.pos - n * c1.rad))
                    c1.pos = c1.lastPos = c0.pos + DirVec(c0.pos, c1.pos) * 2f;
            }
            sinceCorridor = body == 'R' ? 0 : sinceCorridor + 1;
            if (want > 0) want--;
            else if (in0.j && !in1.j)
            {
                bool still = standing && anim == ' ' && Mathf.Abs(c1.lastPos.y - c1.pos.y) < 20f && c1.vel.y < 5f && c0.pos.y > c1.pos.y + 5f;
                if (still && body == 'D' && c1.cy == 0 && c0.cy == 0 && c1.cx == 0 && c0.cx == 0 && !ST(1, -1, 0) && !ST(1, 1, 0))
                {
                    float my = Mid(c1.pos).y;
                    bool onBeam = HB(c1.pos) && in0.x != 0 && Mathf.Min(Mathf.Abs(my - c1.pos.y), Mathf.Abs(my - c1.lastPos.y)) < 7.5f;
                    if (onBeam && in0.y <= 0 && poleSkip < 1)
                    {
                        c0.vel.y = 4.5f; c1.vel.y = 3.5f;
                        float d = my + 5f - c1.pos.y;
                        c1.pos.y += d; c0.pos.y += d;
                        jumpBoost = 6f; poleSkip = 6; want = 0; canJump = 0;
                    }
                    else { poleSkip = Math.Min(30, poleSkip + 12); want = 5; }
                }
                else want = 5;
            }
            wallSlide = body == 'W' ? wallSlide + 1 : 0;
            if (canWallJump != 0) canWallJump -= Math.Sign(canWallJump);
            if (jumpChunk != 0) jumpChunk -= Math.Sign(jumpChunk);
            if (noGrab > 0) noGrab--;
            if (forceFeet > 0) forceFeet--;
            if (canJump > 0) canJump--;
            if (sms > 0) sms--;
            if (backwards > 0) backwards--;
            if (vSlide > 0) vSlide--;
            if (hSlide > 0) hSlide--;
            if (waterJumpDelay > 0) waterJumpDelay--;
            if (jumpStun != 0) jumpStun -= Math.Sign(jumpStun);
            if (!dead) Lungs();
            in3 = in2; in2 = in1; in1 = in0;
            in0 = stun == 0 ? (x, y, j) : (0, 0, false);
            if (superLaunch > 10 && in0.j && in1.j && in2.j && in0.y < 1) in0.x = 0;
            if (stun > 0) { anim = ' '; body = 'Z'; }
            if (body != 'R' && body != 'w')
            {
                float k = Mathf.Clamp01(1f - fric * (c0.pos.y > c1.pos.y ? 2f : 0.5f));
                if (c0.cx != 0 && in0.x == c0.cx && c0.vel.y < 0f) c0.vel.y *= k;
                if (c1.cx != 0 && in0.x == c1.cx && c1.vel.y < 0f) c1.vel.y *= k;
            }
            if (TX(c0.pos.y) <= TX(c1.pos.y) && ST(0, 0, 1)) standing = false;
            if (c0.pos.x == c1.pos.x && c0.vel.x == 0f && c1.vel.x == 0f && c0.pos.y < c1.pos.y) { c0.vel.x = push; c1.vel.x = -push; if (guessAge == 0) guessAge = 1; }
            if (cat.IsGourmand && aerobic >= 0.95f) tired = true;
            if (aerobic < 0.4f) tired = false;
            if (tired) { sms = Math.Max(sms, Drag(aerobic, true)); lungsEx = true; }
            float camL = float.MaxValue, camR = float.MinValue;
            foreach (Vector2 cam in cat.Room.cameraPositions) { camL = Mathf.Min(camL, cam.x); camR = Mathf.Max(camR, cam.x); }
            if (cat.Room.cameraPositions.Length > 0)
            {
                if (c0.pos.x < camL + 20f) c0.pos.x = c1.pos.x = camL + 20f;
                if (c0.pos.x > camR + 1366f) c0.pos.x = c1.pos.x = camR + 1366f;
            }
            if (stun > 0) stun--;
            if (shortcutDelay > 0) shortcutDelay--;
            if (c0.pos.y < (body == 'W' ? -250f : -500f) && (!cat.Room.water || cat.Room.defaultWaterLevel < -10)) dead = true;
            bool sucked = pipe != null && Suck();
            if (pipe == null)
            {
                Body(ref c0, 0);
                Body(ref c1, 1);
                float dx = c1.pos.x - c0.pos.x, dy = c1.pos.y - c0.pos.y;
                float dist = Len(dx, dy);
                if (dist > 0f && (turn == null || dist > (cat.ShortLink ? 12f : 17f)))
                {
                    float k = ((cat.ShortLink ? 12f : 17f) - dist) * 0.5f, px = dx / dist * k, py = dy / dist * k;
                    c0.pos.x -= px; c0.pos.y -= py; c0.vel.x -= px; c0.vel.y -= py;
                    c1.pos.x += px; c1.pos.y += py; c1.vel.x += px; c1.vel.y += py;
                }
            }
            goThroughFloors = false;
            if (stun < 1 && !dead && !shortcut && pipe == null) Movement();
            Wiggle();
            if (sucked) { if (npcTo is IntVector2 d) Through(d, d, (int)Vector2.Distance(IntVector2.ToVector2(cat.Room.shortcutData(pipe.Value).DestTile), IntVector2.ToVector2(d))); else Through(pipe.Value, pipe.Value, 0); }
            Vines(1);
            Falls();
            if (others != null) Bump();
            if (bodies != null) bodies(ref this, bodyT++);
        }

        internal struct Mate { internal NavPhys p; internal int y; internal bool still; internal Vector2[] head, foot; internal int k; }
        internal Mate[] others;
        internal delegate void BodyPush(ref NavPhys q, int t);
        internal BodyPush bodies; internal int bodyT;

        private void Bump()
        {
            for (int i = 0; i < others.Length; i++)
            {
                ref Mate b = ref others[i];
                if (b.head != null)
                {
                    if (b.k >= b.head.Length) continue;
                    b.p.c0.vel = b.head[b.k] - b.p.c0.pos; b.p.c1.vel = b.foot[b.k] - b.p.c1.pos; b.p.c0.pos = b.head[b.k]; b.p.c1.pos = b.foot[b.k]; b.k++;
                    Chunk o0 = b.p.c0, o1 = b.p.c1;
                    if (Collide(i, ref o0, b.p.cat.Mass0, ref o1, b.p.cat.Mass1)) Climb(ref this, ref b.p);
                    continue;
                }
                if (b.still) { if (!Near(b.p)) continue; b.still = false; }
                b.p.Tick(0, b.y, false);
                if (!Collide(i, ref b.p.c0, b.p.cat.Mass0, ref b.p.c1, b.p.cat.Mass1)) continue;
                Climb(ref this, ref b.p);
                Climb(ref b.p, ref this);
            }
        }

        private bool Collide(int i, ref Chunk o0, float m0, ref Chunk o1, float m1)
        {
            bool head = Shove(ref c0, cat.Mass0, ref o0, m0) | Shove(ref c0, cat.Mass0, ref o1, m1);
            bool f0 = Shove(ref c1, cat.Mass1, ref o0, m0);
            if (!head && f0) Mount(i, 0, o0);
            bool f1 = Shove(ref c1, cat.Mass1, ref o1, m1);
            if (!head && !f0 && f1) Mount(i, 1, o1);
            return head || f0 || f1;
        }

        private void Mount(int i, int part, Chunk o)
        {
            if (jumpChunk < 0 || body != 'D' || c1.pos.y <= o.pos.y - o.rad / 2f) return;
            jumpChunk = 5; jumpMate = i; jumpPart = part;
        }

        private void JumpOnMate()
        {
            int i = jumpMate; jumpMate = -1;
            bool mate = i >= 0 && others != null && i < others.Length;
            float mass = mate ? others[i].p.cat.TotalMass : jumpMass;
            if (mass <= 0f) return;
            float f = Mathf.Pow(Mathf.Clamp(mass / cat.TotalMass, 0f, 1f), 0.7f);
            c0.vel.y *= 1f - f * 0.9f; c1.vel.y *= 1f - f * 0.9f;
            c0.vel.y += 4f * f; c1.vel.y += 3f * f;
            jumpBoost = 7f;
            if (!mate || others[i].head != null) return;
            ref NavPhys o = ref others[i].p;
            if (jumpPart == 0) o.c0.vel.y -= 7f * f * cat.TotalMass / o.cat.Mass0; else o.c1.vel.y -= 7f * f * cat.TotalMass / o.cat.Mass1;
            o.stun = Math.Max(o.stun, 1); others[i].still = false;
        }

        private bool Near(NavPhys o) => Close(c0, o.c0) || Close(c0, o.c1) || Close(c1, o.c0) || Close(c1, o.c1);
        private static bool Close(Chunk a, Chunk b) { float dx = a.pos.x - b.pos.x, dy = a.pos.y - b.pos.y, r = a.rad + b.rad + 2f; return dx * dx + dy * dy < r * r; }

        private static bool Shove(ref Chunk a, float ma, ref Chunk b, float mb)
        {
            float dx = b.pos.x - a.pos.x, dy = b.pos.y - a.pos.y, r = a.rad + b.rad, d2 = dx * dx + dy * dy;
            if (d2 >= r * r) return false;
            float d = Mathf.Sqrt(d2), nx = d > 0f ? dx / d : 0f, ny = d > 0f ? dy / d : 1f, over = r - d, k = mb / (ma + mb);
            a.pos.x -= nx * over * k; a.pos.y -= ny * over * k; a.vel.x -= nx * over * k; a.vel.y -= ny * over * k;
            b.pos.x += nx * over * (1f - k); b.pos.y += ny * over * (1f - k); b.vel.x += nx * over * (1f - k); b.vel.y += ny * over * (1f - k);
            return true;
        }

        private static void Climb(ref NavPhys a, ref NavPhys o)
        {
            if (a.cat.Body || o.cat.Body || a.stun >= 10 || a.dead || o.stun >= 10 || o.dead) return;
            bool moving = a.c0.vel.x != 0f, otherMoving = o.c0.vel.x != 0f;
            if (!moving && !otherMoving) return;
            float k = a.body == 'B' ? 0.5f : 1f;
            bool down = o.cat.Id > a.cat.Id || otherMoving && !moving;
            Lift(ref a.c0, down, k); Lift(ref a.c1, down, k);
        }

        private static void Lift(ref Chunk c, bool down, float k)
        {
            if (down) { if (c.vel.y > -3f) c.vel.y -= 0.5f * k; }
            else if (c.vel.y < 5f) c.vel.y += 2.5f * k;
        }

        private void Falls()
        {
            if (in0.y > 0) return;
            foreach (var (left, right, flow) in cat.Falls)
            {
                Fall(ref c0, cat.Mass0, left, right, flow);
                Fall(ref c1, cat.Mass1, left, right, flow);
            }
        }

        private void Fall(ref Chunk c, float mass, float left, float right, float flow)
        {
            float level = LevelAt(c.pos.x), sub = Sub(c);
            if (c.pos.y <= level - 120f || c.pos.y >= level + 40f || sub <= 0f) return;
            float f = Mathf.Pow(Mathf.InverseLerp(level - 120f, level - 40f, c.pos.y), 2f) * Mathf.Pow(sub, 0.1f) * flow;
            if (c.pos.x > left && c.pos.x < right) c.vel.y -= f * 0.3f / mass;
            float depth = (Mathf.InverseLerp(level - 60f, level - 10f, c.pos.y) - 0.5f) * 2f;
            float l = c.pos.x < left ? Mathf.InverseLerp(left - 40f, left, c.pos.x) : Mathf.InverseLerp(left + 20f, left, c.pos.x);
            float r = c.pos.x > right ? Mathf.InverseLerp(right + 40f, right, c.pos.x) : Mathf.InverseLerp(right - 20f, right, c.pos.x);
            c.vel.x -= f * 0.17f * -1f * (l * depth) / mass;
            c.vel.x -= f * 0.17f * 1f * (r * depth) / mass;
        }

        internal IntVector2 Foot => T(c1.pos);

        internal bool EnterNpc(IntVector2 from, IntVector2 to)
        {
            if (cat.Room.shortcutData(from).shortCutType != ShortcutData.Type.NPCTransportation || cat.Room.shortcutData(to).shortCutType != ShortcutData.Type.NPCTransportation) return false;
            pipe = from; radAdd = 0.9f; npcTo = to;
            return true;
        }

        private void Enter(IntVector2 t)
        {
            if (cat.Room.shortcutData(t).shortCutType == ShortcutData.Type.Normal) { pipe = t; radAdd = 0.9f; }
            else shortcut = true;
        }

        private bool Suck()
        {
            radAdd += 0.2f;
            Vector2 to = Mid(pipe.Value) + cat.Room.ShorcutEntranceHoleDirection(pipe.Value).ToVector2() * -5f;
            int left = 0;
            for (int k = 0; k < 2; k++)
            {
                ref Chunk c = ref k == 0 ? ref c0 : ref c1;
                c.vel *= 0.06f;
                if (!((c.pos - to).magnitude < Mathf.Max(10f, radAdd))) { c.lastPos = c.pos; c.pos += DirVec(c.pos, to) * 4.5f; left++; }
                else c.pos = c.lastPos = to;
            }
            return left == 0;
        }

        private void Through(IntVector2 pos, IntVector2 last, int wait)
        {
            pipe = null; npcTo = null;
            int n = wait;
            do
            {
                IntVector2 next = ShortcutHandler.NextShortcutPosition(pos, last, cat.Room);
                last = pos; pos = next;
                int s = Tile(pos).shortCut;
                if (++n > 1000 || (s == 2 || s == 3) && Tile(pos).Terrain != Room.Tile.TerrainType.ShortcutEntrance) { shortcut = true; return; }
            } while (Tile(pos).Terrain != Room.Tile.TerrainType.ShortcutEntrance);
            Vector2 d = cat.Room.ShorcutEntranceHoleDirection(pos).ToVector2();
            for (int k = 0; k < 2; k++)
            {
                ref Chunk c = ref k == 0 ? ref c0 : ref c1;
                c.pos = c.lastPos = Mid(pos) - d * ((-0.5f + k) * 5f);
                c.vel = d * 2f;
            }
            shortcutDelay = 20;
            if (wline != null) for (int t = 0; t < 3 * n - 2; t++) { if (w != null) wline.Step(w, ref wsin); else wk++; }
            pipeTicks += 3 * n - 2;
            Vines(3 * n - 2);
        }

        private void Vines(int n)
        {
            if (vines == null) return;
            if (own != null)
                foreach (NavVineLine l in own)
                {
                    if (l == null || !l.open) continue;
                    if (l.pushed != vk) { l.open = false; continue; }
                    for (int t = 0; t < n; t++) l.First.Step();
                    l.k0 += n;
                }
            vk += n;
        }

        private NavVine V(int i) => own?[i] is NavVineLine l ? l.open ? l.First : l.At(vk) : vines.line[i].At(vk);

        private NavVine Mine(int i)
        {
            if (own?[i] is NavVineLine l && l.open) { l.pushed = vk; return l.First; }
            NavVine s = V(i).Clone();
            own = own == null ? new NavVineLine[vines.Count] : (NavVineLine[])own.Clone();
            own[i] = new NavVineLine(s, vk) { open = true, pushed = vk };
            return s;
        }

        private static ClimbableVinesSystem.VinePosition At(IClimbableVine v, float f)
        {
            var p = vinePos ?? (vinePos = new ClimbableVinesSystem.VinePosition(v, f));
            p.vine = v; p.floatPos = f;
            return p;
        }
        [ThreadStatic] private static ClimbableVinesSystem.VinePosition vinePos;

        private bool Overlap(Vector2 pos, float rad, out int vi, out float vf)
        {
            float best = float.MaxValue; vi = -1; vf = 0f;
            for (int i = 0; i < vines.Count; i++)
            {
                if (!vines.Reach(i, pos, rad)) continue;
                NavVine v = V(i);
                if (!v.Near(pos, rad)) continue;
                for (int j = 0; j < v.TotalPositions() - 1; j++)
                {
                    if (!NavVines.Sys.OverlappingSegment(v.Pos(j), v.Rad(j), v.Pos(j + 1), v.Rad(j + 1), pos, rad)) continue;
                    Vector2 b = NavVines.Sys.ClosestPointOnSegment(v.Pos(j), v.Pos(j + 1), pos);
                    float d = Vector2.Distance(pos, b);
                    if (d < best)
                    {
                        best = d;
                        float t = Mathf.InverseLerp(0f, Vector2.Distance(v.Pos(j), v.Pos(j + 1)), Vector2.Distance(v.Pos(j), b));
                        vi = i; vf = Mathf.Lerp(NavVines.Sys.FloatAtSegment(v, j), NavVines.Sys.FloatAtSegment(v, j + 1), t);
                    }
                }
            }
            return vi >= 0;
        }

        private bool Switch(Vector2 goalPos, float rad, out int vi, out float vf)
        {
            vi = -1; vf = 0f;
            NavVine cur = V(vine);
            int num = NavVines.Sys.PrevSegAtFloat(cur, vineF);
            int num2 = Custom.IntClamp(num + 1, 0, cur.TotalPositions() - 1);
            float t = Mathf.InverseLerp(NavVines.Sys.FloatAtSegment(cur, num), NavVines.Sys.FloatAtSegment(cur, num2), vineF);
            Vector2 vector = Vector2.Lerp(cur.Pos(num), cur.Pos(num2), t);
            if (Mathf.Abs(Vector2.Dot((cur.Pos(num) - cur.Pos(num2)).normalized, (vector - goalPos).normalized)) > 0.5f) return false;
            float best = float.MaxValue;
            for (int i = 0; i < vines.Count; i++)
            {
                if (!vines.Reach(i, vector, rad)) continue;
                NavVine v = V(i);
                if (!v.Near(vector, rad)) continue;
                for (int j = 0; j < v.TotalPositions() - 1; j++)
                {
                    if (!NavVines.Sys.OverlappingSegment(v.Pos(j), v.Rad(j), v.Pos(j + 1), v.Rad(j + 1), vector, rad)) continue;
                    Vector2 vector2 = NavVines.Sys.ClosestPointOnSegment(v.Pos(j), v.Pos(j + 1), vector);
                    float d = Vector2.Distance(vector2, goalPos);
                    d *= 1f - 0.25f * Mathf.Abs(Vector2.Dot((v.Pos(j) - v.Pos(j + 1)).normalized, (vector - goalPos).normalized));
                    if (i == vine)
                    {
                        float num5 = Mathf.Lerp(NavVines.Sys.FloatAtSegment(v, j), NavVines.Sys.FloatAtSegment(v, j + 1), Mathf.InverseLerp(0f, Vector2.Distance(v.Pos(j), v.Pos(j + 1)), Vector2.Distance(v.Pos(j), vector2))) * NavVines.Sys.TotalLength(v);
                        if (Mathf.Abs(vineF * NavVines.Sys.TotalLength(cur) - num5) < 100f) d = float.MaxValue;
                    }
                    if (d < best)
                    {
                        best = d;
                        float t2 = Mathf.InverseLerp(0f, Vector2.Distance(v.Pos(j), v.Pos(j + 1)), Vector2.Distance(v.Pos(j), vector2));
                        vi = i; vf = Mathf.Lerp(NavVines.Sys.FloatAtSegment(v, j), NavVines.Sys.FloatAtSegment(v, j + 1), t2);
                    }
                }
            }
            return vi >= 0;
        }

        private void GrabVine()
        {
            if (vineDelay > 0) vineDelay--;
            if (anim == 'v' || vineDelay != 0 || vines == null || cat.Mmf && anim == 'P' || !(wantGrab > 0 || in0.y > 0)) return;
            int n = Custom.IntClamp((int)(Vector2.Distance(c0.lastPos, c0.pos) / 5f), 1, 10);
            for (int m = 0; m < n; m++)
            {
                Vector2 pos = Vector2.Lerp(c0.lastPos, c0.pos, n > 1 ? (float)m / (float)(n - 1) : 0f);
                if (!Overlap(pos, c0.rad, out int vi, out float vf)) continue;
                if (vines.foreign[vi]) { dice = true; return; }
                anim = 'v'; vine = vi; vineF = vf; wantGrab = 0;
                return;
            }
        }

        private void OnVine(ref float drs0, ref float drs1)
        {
            drs0 = drs1 = 0f; body = 'D';
            Vector2 dir = in0.x != 0 || in0.y != 0 ? new Vector2(in0.x, in0.y).normalized : new Vector2(0f, 0f);
            if (dir.magnitude > 0f)
            {
                vineCursor = Vector2.ClampMagnitude(vineCursor + dir * Custom.LerpMap(Vector2.Dot(dir, vineCursor.normalized), -1f, 1f, 10f, 3f), 30f);
                NavVine v = V(vine);
                Vector2 was = NavVines.Sys.OnVinePos(At(v, vineF));
                vineF += NavVines.Sys.ClimbOnVineSpeed(At(v, vineF), c0.pos + vineCursor) * Mathf.Lerp(2.1f, 1.5f, 1f) / NavVines.Sys.TotalLength(v);
                vineF = Mathf.Clamp(vineF, 0f, 1f);
                Vector2 push = (was - NavVines.Sys.OnVinePos(At(v, vineF))) * 0.05f;
                NavVines.Sys.PushAtVine(At(Mine(vine), vineF), push);
                if (vineDelay == 0 && Switch(c0.pos + vineCursor, c0.rad, out int vi, out float vf))
                {
                    if (vines.foreign[vi]) { dice = true; return; }
                    vine = vi; vineF = vf; vineDelay = 10;
                }
                animFrame++;
                if (animFrame > 30) animFrame = 0;
            }
            else vineCursor *= 0.8f;
            c0.vel += vineCursor / 190f;
            c1.vel -= vineCursor / 190f;
            Vector2 p2 = NavVines.Sys.OnVinePos(At(V(vine), vineF));
            if (in0.x != 0) zgDir.x = in0.x;
            if (in0.y != 0) zgDir.y = in0.y;
            bool off = false;
            if (in0.j && !in1.j)
            {
                off = true;
                if (dir.magnitude > 0f)
                {
                    c0.vel = c0.vel + dir.normalized * 4f;
                    c1.vel = c1.vel + dir.normalized * 3.5f;
                    c0.vel = Vector2.Lerp(c0.vel, Vector2.ClampMagnitude(c0.vel, 5f), 0.5f);
                    c1.vel = Vector2.Lerp(c1.vel, Vector2.ClampMagnitude(c1.vel, 5f), 0.5f);
                    NavVines.Sys.PushAtVine(At(Mine(vine), vineF), -dir.normalized * 15f);
                    vineDelay = 10;
                }
            }
            if (!off && Custom.DistLess(c0.pos, p2, 40f + NavVines.Sys.VineRad(At(V(vine), vineF))))
            {
                Connect(NavVines.Sys.VineRad(At(V(vine), vineF)));
                Vector2 side = Custom.PerpendicularVector(NavVines.Sys.VineDir(At(V(vine), vineF)));
                c0.vel += side * (0.2f * (float)((Mathf.Abs(side.x) > Mathf.Abs(side.y)) ? zgDir.x : zgDir.y));
            }
            else anim = ' ';
        }

        private void Connect(float conRad)
        {
            NavVine v = V(vine);
            int num = NavVines.Sys.PrevSegAtFloat(v, vineF);
            int num2 = Custom.IntClamp(num + 1, 0, v.TotalPositions() - 1);
            float t = Mathf.InverseLerp(NavVines.Sys.FloatAtSegment(v, num), NavVines.Sys.FloatAtSegment(v, num2), vineF);
            Vector2 vector = Vector2.Lerp(v.Pos(num), v.Pos(num2), t);
            float num3 = cat.Mass0 / (cat.Mass0 + Mathf.Lerp(v.Mass(num), v.Mass(num2), t));
            float num4 = Vector2.Distance(c0.pos, vector);
            Vector2 vector2 = Custom.DirVec(c0.pos, vector);
            if (num4 <= conRad) return;
            Vector2 vector3 = vector2 * ((num4 - conRad) * (1f - num3));
            Vector2 movement = -vector2 * ((num4 - conRad) * num3);
            c0.pos += vector3;
            c0.vel += vector3;
            NavVine m = Mine(vine);
            m.Push(num, movement);
            m.Push(num2, movement);
        }

        private void Wiggle()
        {
            if (in0.j && !in1.j && !wigJump) { wiggle += 0.025f; wigJump = true; }
            IntVector2 cnt = wigCount;
            bool turned = false;
            if (in0.x != 0 && in0.x != in1.x && in0.x != wigDir.x)
            {
                turned = true;
                if (cnt.y > 0) { wiggle += 1f / 30f; wigCount.y--; }
                wigDir.x = in0.x; wigJump = false;
                if (wigCount.x < 5) wigCount.x++;
            }
            if (in0.y != 0 && in0.y != in1.y && in0.y != wigDir.y)
            {
                turned = true;
                if (cnt.x > 0) { wiggle += 1f / 30f; wigCount.x--; }
                wigDir.y = in0.y; wigJump = false;
                if (wigCount.y < 5) wigCount.y++;
            }
            noWiggle = turned ? 0 : noWiggle + 1;
            wiggle -= Custom.LerpMap(noWiggle, 5f, 35f, 0f, 1f / 30f);
            if (noWiggle > 20)
            {
                if (wigCount.x > 0) wigCount.x--;
                if (wigCount.y > 0) wigCount.y--;
            }
            wiggle = Mathf.Clamp(wiggle, 0f, 1f);
        }

        private void Movement()
        {
            DirectIntoHoles();
            int num = jumpStun != 0 ? Math.Sign(jumpStun) : in0.x;
            lastFlip = flip;
            if (num != 0) flip = num;
            int pairs = 0;
            for (int c = 0; c < 2; c++)
                foreach (var (dx, dy) in Opposite)
                    if (ST(c, dx, dy) && ST(c, -dx, -dy)) pairs++;
            bool pin = c1.onSlope == 0 && in0.x == 0 && standing && stun < 1 && c1.cy == -1;
            if (stuck && !pin) stuck = false;
            else if (!stuck && pin) { feetStuck = new Vector2(c1.pos.x, Mid(c1.pos).y - 10f + c1.rad); stuck = true; }
            if (stuck)
            {
                feetStuck.x += (c1.pos.x - feetStuck.x) * (1f - fric);
                c1.pos = feetStuck;
                if (!ST(1, 0, -1))
                {
                    bool right = ST(1, 1, -1) && !ST(1, 1, 0), left = ST(1, -1, -1) && !ST(1, -1, 0);
                    if (left && !right) feetStuck.x -= 1.6f * fric;
                    else if (right && !left) feetStuck.x += 1.6f * fric;
                    else stuck = false;
                }
            }
            if (pairs > 1 && c0.onSlope == 0 && c1.onSlope == 0 && (!ST(0, 0, 0) || !ST(1, 0, 0)) || ST(0, -1, 0) && ST(0, 1, 0) || ST(1, -1, 0) && ST(1, 1, 0))
                corridor++;
            else
            {
                corridor = 0;
                body = 'D';
                if (c0.cy == -1 || c1.cy == -1)
                {
                    canJump = 5;
                    body = c0.pos.y > c1.pos.y + 3f && !ST(1, 0, 1) && anim != 'c' && c0.cy > -1 ? 'S' : 'C';
                }
                else if (jumpBoost > 0f && (in0.j || simHold > 0)) { jumpBoost -= 1.5f; c0.vel.y += (jumpBoost + 1f) * 0.3f; c1.vel.y += (jumpBoost + 1f) * 0.3f; }
                else jumpBoost = 0f;
                if (c0.cx != 0 && c0.cx == in0.x) body = 'W';
                if (in0.x != 0 && c0.pos.y > c1.pos.y && anim != 'c' && !ST(0, in0.x, 0) && ST(1, in0.x, 0) && c1.cx == in0.x) { body = 'C'; anim = 'l'; }
                if (in0.y == 1 && ST(0, 0, 1) && !ST(1, 0, 1) && (ST(1, -1, 1) || ST(1, 1, 1)))
                {
                    anim = ' '; c1.vel.y += 2f; c0.vel.x -= (c0.pos.x - c1.pos.x) * 0.25f; c0.vel.y -= 1f;
                }
            }
            if (in0.y > 0 && in0.x == 0 && body == 'D' && c0.pos.y - c0.lastPos.y < 2f && c1.cy == 0 && !ST(0, 0, 1) && ST(0, -1, 1) && ST(0, 1, 1) && !ST(1, -1, 0) && !ST(1, 1, 0)
                && TX(c0.pos.x) == TX(c1.pos.x) && TX(c0.pos.y) == TX(c1.pos.y) + 1 && Mathf.Abs(c0.pos.x - Mid(c0.pos).x) < 5f)
            {
                c0.pos.x = Mid(c0.pos).x; c0.pos.y += 1f; c0.vel.y += 1f; c1.vel.y += 1f; c1.pos.y += 1f;
            }
            if (in0.y == 1 && in1.y != 1) { if (c1.onSlope == 0 || !ST(0, 0, 1)) standing = true; }
            else if (in0.y == -1 && in1.y != -1) standing = false;
            if (corridor > 2 && !corridorDrop) { body = 'R'; anim = turn != null ? 'X' : ' '; }
            if (corridorDrop)
            {
                body = 'D'; anim = ' ';
                if (in0.y >= 0 || corridor < 2) corridorDrop = false;
                if (c0.pos.y < c1.pos.y)
                    for (int k = 0; k < Custom.IntClamp((int)(c0.vel.y * -0.3f), 1, 10); k++)
                        if (ST(0, 0, -k)) { corridorDrop = false; break; }
            }
            if (body != 'W' || Sub(c0) == 1f)
            {
                bool down = in0.y < 0;
                float s1 = Sub(c1);
                if ((Sub(c0) > 0.2f || s1 > 0.2f) && body != 'R')
                {
                    if ((anim != 'w' || down || c0.pos.y < LevelAt(c0.pos.x) - 80f) && c0.pos.y < LevelAt(c0.pos.x) - (down ? 10f : 30f) && s1 > (down ? -1f : 0.6f)) { body = 'w'; anim = 'd'; }
                    else if ((!ST(1, 0, -1) || s1 == 1f) && "TPGUHSLV".IndexOf(anim) < 0) { body = 'w'; anim = 'w'; }
                }
            }
            GrabVine();
            float drs0 = 3.6f, drs1 = 3.6f, num5 = 2.4f;
            Animation(ref drs0, ref drs1);
            if (c0.cx == in0.x && in0.x != 0 && c0.pos.y > Mid(c0.pos).y && (body == 'D' || body == 'W') && !ST(0, -in0.x, 0) && !ST(0, 0, -2) && !ST(0, in0.x, 1)) { anim = 'L'; body = 'D'; }
            crawlTurn = body == 'C' ? crawlTurn + 1 : 0;
            if (standing && ST(1, 0, 1)) standing = false;
            if (in0.y > 0 && in1.y == 0 && !VB(c1.pos) && VB(TX(c1.pos.x), TX(c1.pos.y - 20f))) { anim = 'T'; c1.vel = Vector2.zero; wantGrab = -1; }
            BodyMode(ref drs0, ref drs1);
            Grab();
            if (body != 'R' && anim != 'P' && anim != 'H' && anim != 'G' && anim != 'L' && (drs0 > 0f || drs1 > 0f))
            {
                if (sms > 0)
                {
                    float s = Mathf.InverseLerp(10f, 0f, sms);
                    drs0 *= 0.5f + 0.5f * s; drs1 *= 0.5f + 0.5f * s; num5 *= 0.4f + 0.6f * s;
                }
                Run(ref c0, num, num5, drs0);
                Run(ref c1, num, num5, drs1);
            }
            int num17 = superLaunch > 0 && killSuper < 1 ? 1 : 0;
            if (body == 'C' && c0.cy < 0 && c1.cy < 0)
            {
                if (in0.x == 0 && in0.y == 0)
                {
                    num17 = 0; want = 0;
                    if (in0.j) { if (superLaunch < 20) superLaunch++; else killSuper = 15; }
                }
                if (!in0.j && in1.j) want = 1;
            }
            if (killSuper > 0) killSuper--;
            if (simHold > 0) simHold--;
            if (canJump > 0 && want > 0) { canJump = 0; want = 0; Jump(); }
            else if (canWallJump != 0 && want > 0 && in0.x != -Math.Sign(canWallJump)) { WallJump(Math.Sign(canWallJump)); want = 0; }
            else if (jumpChunk > 0 && want > 0) { jumpChunk = -5; want = 0; JumpOnMate(); }
            superLaunch -= num17;
            for (int i = 0; i < 2 && shortcutDelay < 1 && pipe == null && !shortcut; i++)
            {
                Vector2 p = i == 0 ? c0.pos : c1.pos;
                if (Tile(p).Terrain != Room.Tile.TerrainType.ShortcutEntrance) continue;
                ShortcutData.Type k = cat.Room.shortcutData(T(p)).shortCutType;
                if (k == ShortcutData.Type.DeadEnd || k == ShortcutData.Type.CreatureHole || k == ShortcutData.Type.NPCTransportation) continue;
                IntVector2 hole = cat.Room.ShorcutEntranceHoleDirection(T(p));
                if (in0.x == -hole.x && in0.y == -hole.y) Enter(T(p));
            }
        }

        private void DirectIntoHoles()
        {
            foreach (IntVector2 d in Custom.fourDirections)
                if (Solid(new Vector2(c0.pos.x + d.x * 20f, c0.pos.y + d.y * 20f))) return;
            if ((in0.x == 0 || in0.y != 0) && (in0.y == 0 || in0.x != 0)) return;
            Vector2 a = new Vector2(c0.pos.x + 20f * in0.x, c0.pos.y + 20f * in0.y);
            if (Solid(a) || (!Solid(new Vector2(a.x - 20f, a.y)) || !Solid(new Vector2(a.x + 20f, a.y))) && (!Solid(new Vector2(a.x, a.y - 20f)) || !Solid(new Vector2(a.x, a.y + 20f)))) return;
            Vector2 b = new Vector2(c0.pos.x + 40f * in0.x, c0.pos.y + 40f * in0.y);
            if (Tile(b).Terrain == Room.Tile.TerrainType.ShortcutEntrance)
            {
                ShortcutData.Type k = cat.Room.shortcutData(T(b)).shortCutType;
                if (k != ShortcutData.Type.Normal && k != ShortcutData.Type.RoomExit) return;
            }
            Vector2 m = Mid(a);
            c0.vel.x += (m.x - c0.pos.x) / 10f; c0.vel.y += (m.y - c0.pos.y) / 10f;
        }

        private void Run(ref Chunk c, int num, float num5, float cap)
        {
            float a = num5 * fric;
            if (num < 0) { if (c.vel.x - a < -cap) a = cap + c.vel.x; if (a > 0f) c.vel.x -= a; }
            else if (num > 0) { if (c.vel.x + a > cap) a = cap - c.vel.x; if (a > 0f) c.vel.x += a; }
            if (c0.cy != 0 || c1.cy != 0)
            {
                float target = in0.x != 0 ? Mathf.Clamp(c.vel.x, -cap, cap) : 0f;
                c.vel.x += (target - c.vel.x) * Mathf.Pow(fric, 1.5f);
            }
        }

        private void Animation(ref float drs0, ref float drs1)
        {
            if (slideUpPole > 0 && anim != 'P') slideUpPole = 0;
            switch (anim)
            {
                case 'v': OnVine(ref drs0, ref drs1); break;
                case 'X':
                    {
                        Vector2 d = turn.Value.ToVector2();
                        if (body == 'R' && turnCount < 40)
                        {
                            sms = Math.Max(10, sms); c0.vel.x *= 0.5f; c0.vel.y *= 0.5f; c1.vel.x *= 0.5f; c1.vel.y *= 0.5f;
                            if (turnCount < 30)
                            {
                                float deg = (turnCount * 137.508f + turnSeed * 61f) * Mathf.Deg2Rad;
                                c0.vel.x += Mathf.Cos(deg); c0.vel.y += Mathf.Sin(deg);
                                if (guessAge == 0) guessAge = 1;
                            }
                            else { c0.vel.x += d.x * 0.5f; c0.vel.y += d.y * 0.5f; c1.vel.x -= d.x * 0.5f; c1.vel.y -= d.y * 0.5f; }
                            turnCount++;
                            break;
                        }
                        c0.vel.x += d.x * 6f; c0.vel.y += d.y * 6f; c1.vel.x += d.x * 5f; c1.vel.y += d.y * 5f;
                        turn = null; anim = ' ';
                        break;
                    }
                case 'c':
                    body = 'D';
                    c0.vel.x += flip; c1.vel.x -= 2f * flip;
                    if (in0.x > 0 != c0.pos.x < c1.pos.x)
                    {
                        c0.vel.y -= 3f;
                        if (c0.pos.y < c1.pos.y + 2f) { anim = ' '; c0.vel.y -= 1f; }
                    }
                    else c0.vel.y += 2f;
                    if (in0.x == 0 || ST(1, 0, 1)) anim = ' ';
                    break;
                case 'u':
                    if (!standing) { anim = 'D'; break; }
                    c0.vel.x *= 0.7f;
                    if (!ST(0, 0, 1) && (c1.onSlope == 0 || in0.x == 0)) { body = 'S'; if (c0.pos.y > c1.pos.y + 3f) anim = ' '; }
                    else anim = ' ';
                    break;
                case 'D':
                    if (standing) { anim = 'u'; break; }
                    c0.vel.y -= 2f; c0.vel.x += flip; c1.vel.x -= flip;
                    if (c0.pos.y < c1.pos.y || c0.cy == -1) anim = ' ';
                    break;
                case 'l':
                    c0.vel.x += flip * 2f; body = 'C';
                    if (!ST(0, flip, 0) && (ST(0, 0, -1) && ST(1, 0, -1) || c0.cx == flip && in0.x != 0 || c0.cy > -1 && c1.cy > -1)) anim = ' ';
                    break;
                case 'L':
                    body = 'D';
                    if (!(ST(0, flip, 0) && !ST(0, flip, 1))) { anim = ' '; ledge = 0; break; }
                    c0.vel.x *= 0.5f; c0.vel.y *= 0.5f;
                    {
                        Vector2 m = Mid(c0.pos);
                        c0.pos = new Vector2((c0.pos.x + m.x + flip * ledge) / 2f, (c0.pos.y + m.y + (8f + ledge)) / 2f); c0.lastPos = c0.pos;
                    }
                    c1.vel.x += flip; canJump = 1;
                    if (in0.x == flip || in0.y == 1) { ledge++; c1.vel.x += -0.5f * flip; c1.vel.y += -0.5f; }
                    else if (ledge > 0) ledge--;
                    if (in0.y == -1 && in1.y != -1) { c0.pos.y -= 10f; in1.y = -1; anim = ' '; ledge = 0; }
                    else if (in0.x == -flip && in1.x == 0) { c0.vel.y += 10f; anim = ' '; ledge = 0; }
                    standing = true;
                    break;
                case 'H':
                    {
                        body = 'B'; standing = true;
                        c0.vel.y = 0f; c0.vel.x *= 0.2f; c0.pos.y = Mid(c0.pos).y;
                        if (in0.x != 0 && c0.cx != in0.x)
                        {
                            if (c1.cx != in0.x) c0.vel.x += in0.x * 1.2f * cat.PoleFac * Custom.LerpMap(sms, 0f, 10f, 1f, 0.5f);
                            if (++animFrame > 20) { animFrame = 1; AerobicIncrease(0.05f); }
                            c1.vel.x += flip * (0.5f + 0.5f * Mathf.Sin(animFrame / 20f * Mathf.PI * 2f)) * -0.5f;
                        }
                        else if (animFrame < 10) animFrame++;
                        else if (animFrame > 10) animFrame--;
                        bool up = false;
                        if (in0.y < 0 && in1.y == 0) anim = ' ';
                        else if (in0.y > 0 && in1.y == 0)
                        {
                            if (VB(c0.pos)) { anim = 'P'; flip = c0.pos.x < Mid(c0.pos).x ? -1 : 1; }
                            else up = true;
                        }
                        else if (in0.j && !in1.j) up = true;
                        if (up)
                        {
                            anim = 'G'; pullup = 0; straightUp = false;
                            Vector2 side = new Vector2(c0.pos.x + flip * 20f, c0.pos.y);
                            if (Solid(side) || !HB(side)) flip = -flip;
                            side = new Vector2(c0.pos.x + flip * 20f, c0.pos.y);
                            if (Solid(side) || !HB(side)) { flip = -flip; straightUp = true; }
                            if (!straightUp && Solid(new Vector2(c0.pos.x + flip * 20f, c0.pos.y + 20f))) straightUp = true;
                            upPos = new Vector2(c0.pos.x, Mid(c0.pos).y + 20f);
                        }
                        if (!HB(c0.pos)) anim = ' ';
                        break;
                    }
                case 'G':
                    {
                        if (++pullup > 200) { pullup = 0; anim = ' '; break; }
                        body = 'B';
                        c0.vel = Vector2.zero;
                        forceFeet = 20;
                        if (straightUp)
                        {
                            if (in0.y < 0 || c0.cy > 0) straightUp = false;
                            if (Solid(upPos))
                                for (int n = 1; n >= -1; n -= 2)
                                    if (!Solid(new Vector2(upPos.x + flip * n * 20f, upPos.y))) { upPos.x += flip * n * 20f; break; }
                            Vector2 d0 = DirVec(c0.pos, upPos), d1 = DirVec(c1.pos, new Vector2(upPos.x + 0f, upPos.y + -20f));
                            c0.vel.x += d0.x * 1.8f; c0.vel.y += d0.y * 1.8f;
                            c1.vel.x += d1.x * 1.8f; c1.vel.y += d1.y * 1.8f;
                            if (HB(c1.pos) && c1.pos.y > upPos.y - 25f) { noGrab = 15; anim = 'S'; c1.pos.y = Mid(c1.pos).y + 5f; c1.vel.y = 0f; }
                            else if (!HB(c0.pos) && !HB(c1.pos) || !(Len(c0.pos.x - upPos.x, c0.pos.y - upPos.y) < 25f)) anim = ' ';
                            break;
                        }
                        c0.pos.y = Mid(c0.pos).y;
                        c1.vel.y += 2f; c1.vel.x += flip * 0.5f;
                        float s = Mathf.Sign(c1.pos.x - c0.pos.x);
                        if (c1.pos.y > c0.pos.y - 15f && !HB(new Vector2(c0.pos.x + s * 35f, c0.pos.y)) && HB(new Vector2(c0.pos.x + s * -15f, c0.pos.y))) { c0.vel.x -= s * 1.5f; c1.vel.x -= s * 0.5f; }
                        if (c1.cy > 0)
                        {
                            if (!Solid(new Vector2(c0.pos.x, c0.pos.y + 20f))) straightUp = true;
                            else anim = 'H';
                        }
                        if (c1.pos.y > c0.pos.y) { noGrab = 15; anim = 'S'; c1.pos.y = Mid(c0.pos).y + 5f; c1.vel.y = 0f; }
                        if (!HB(c0.pos)) { pullup = 0; anim = ' '; }
                        break;
                    }
                case 'S':
                    body = 'B'; standing = true; canJump = 5; c1.vel.x *= 0.5f;
                    if (c0.cy < 1 || !ST(1, 0, 1))
                    {
                        c1.vel.y = 0f; c1.pos.y = Mid(c1.pos).y + 5f; c0.vel.y += 2f;
                        drs0 = drs1 = 2.1f * cat.RunFac;
                        if (in0.y < 0 && in1.y == 0) anim = ' ';
                    }
                    else anim = ' ';
                    animFrame = in0.x != 0 ? animFrame + 1 : 0;
                    if (animFrame > 6) animFrame = 0;
                    if (in0.y == 1 && in1.y == 0 && HB(TX(c0.pos.x), TX(c0.pos.y) + 1)) { c0.pos.y += 8f; c1.pos.y += 8f; anim = 'H'; }
                    break;
                case 'P':
                    {
                        body = 'B'; standing = true; canJump = 1;
                        if (c0.cx != 0) flip = -c0.cx;
                        if (c1.cx != 0) flip = -c1.cx;
                        c0.vel.x = 0f;
                        bool side = !(!ST(0, 0, 1) && in0.y > 0 && (c0.cy < 0 || ST(0, flip, 1)));
                        if (side && ST(0, flip, 0)) flip = -flip;
                        float off = side ? flip * 5f : 0f;
                        c0.pos.x = (c0.pos.x + Mid(c0.pos).x + off) / 2f;
                        c1.pos.x = (c1.pos.x * 7f + Mid(c0.pos).x + off) / 8f;
                        c0.vel.y *= 0.5f;
                        if (in0.y > 0)
                        {
                            if (++animFrame > 20) { animFrame = 0; AerobicIncrease(0.1f); }
                            c0.vel.y += cat.PoleFac * Custom.LerpMap(sms, 0f, 10f, 1f, 0.2f);
                        }
                        else if (in0.y < 0) c0.vel.y -= 2.2f;
                        c0.vel.y += 1f + G; c1.vel.y -= 1f - G;
                        if (slideUpPole > 0)
                        {
                            slideUpPole--;
                            if (slideUpPole > 8) animFrame = 12;
                            if (slideUpPole == 0) sms = Math.Max(sms, 16);
                            if (slideUpPole > 14) { float s = 2f * (cat.IsSlugpup ? 0.3f : 1f); c0.pos.y += s; c1.pos.y += s; }
                            c0.vel.y += Custom.LerpMap(slideUpPole, 17f, 0f, 3f, -1.2f, 0.45f) * PupHalf;
                            c1.vel.y += Custom.LerpMap(slideUpPole, 17f, 0f, 1.5f, -1.4f, 0.45f) * PupHalf;
                        }
                        goThroughFloors = in0.x == 0;
                        if (in0.x != 0 && in1.x != in0.x && in0.x == flip && in0.x == lastFlip)
                        {
                            if (HB(c0.pos) && !ST(0, 0, -1)) anim = 'H';
                            else if (HB(c1.pos)) anim = 'S';
                        }
                        if (in0.x == flip && in1.x == 0 && flip == lastFlip && VB(TX(c0.pos.x) + flip, TX(c0.pos.y)))
                        {
                            c0.pos.x = Mid(TX(c0.pos.x) + flip, TX(c0.pos.y)).x - flip * 5f; flip = -flip; jumpStun = 11 * flip;
                        }
                        if (c1.cy < 0 && in0.y < 0) anim = 'u';
                        if (!VB(c0.pos))
                            anim = VB(TX(c0.pos.x), TX(c0.pos.y) - 1) ? 'U' : VB(TX(c0.pos.x), TX(c0.pos.y) + 1) ? 'V' : ' ';
                        break;
                    }
                case 'U':
                    {
                        body = 'B'; standing = true; canJump = 5; c0.vel.y += G; c1.vel.y += G;
                        Vector2 p = Vector2.zero;
                        if (!VB(c0.pos) && VB(TX(c0.pos.x), TX(c0.pos.y - 20f))) p = Mid(c0.pos);
                        else if (!VB(c1.pos) && VB(TX(c1.pos.x), TX(c1.pos.y - 20f))) p = Mid(c1.pos);
                        if (Sq(p.x, p.y) < 9.9999994E-11f) { anim = ' '; break; }
                        c0.pos.x = (14f * c0.pos.x + p.x) / 15f; c1.pos.x = (4f * c1.pos.x + p.x) / 5f;
                        c0.vel.y += 0.1f; c1.pos.y = (4f * c1.pos.y + p.y) / 5f;
                        if (Len(c1.pos.x - p.x, c1.pos.y - p.y) < 6f) anim = 'T';
                        break;
                    }
                case 'T':
                    body = 'B'; standing = true; canJump = 5;
                    c1.vel.x *= 0.5f; c1.vel.y *= 0.5f;
                    {
                        Vector2 m = Mid(c1.pos);
                        c1.pos = new Vector2((c1.pos.x + m.x) / 2f, (c1.pos.y + m.y) / 2f);
                    }
                    c0.vel.y += 1.5f; c0.vel.y += in0.y * 0.1f; c0.vel.x += in0.x * 0.1f;
                    if (in0.y > 0 && in1.y == 0) { c1.vel.y -= 1f; canJump = 0; anim = ' '; }
                    if (in0.y < 0 && in1.y == 0 || c0.pos.y < c1.pos.y || !VB(TX(c1.pos.x), TX(c1.pos.y - 20f))) anim = ' ';
                    break;
                case 'V':
                    body = 'B'; standing = false;
                    if (in0.y < 0 && in1.y == 0 || c1.vel.magnitude > 10f || c0.vel.magnitude > 10f || !VB(TX(c0.pos.x), TX(c0.pos.y + 20f))) { anim = ' '; standing = true; }
                    else
                    {
                        c0.pos.x = Mathf.Lerp(c0.pos.x, Mid(c0.pos).x, 0.5f);
                        c0.pos.y = Mathf.Max(c0.pos.y, Mid(c0.pos).y + 5f + c0.vel.y);
                        c0.vel.x = 0f; c0.vel.y *= 0.5f; c1.vel.x += in0.x;
                        if (in0.y > 0) c0.vel.y += 2.5f;
                        if (VB(c0.pos)) anim = 'P';
                    }
                    if (in0.j && !in1.j)
                    {
                        anim = ' ';
                        if (in0.x == 0) { c0.pos.y += 16f; c0.vel.y = 10f; standing = true; }
                        else { c1.vel.x += 2f * in0.x; c1.vel.y += 4f; c0.vel.x += 3f * in0.x; c0.vel.y += 6f; }
                    }
                    break;
                case 'r':
                    {
                        body = 'D'; standing = false;
                        c1.vel.x *= 0.99f; c1.vel.y *= 0.99f;
                        Vector2 n = Norm(c0.vel.x, c0.vel.y);
                        c0.vel.x += n.x; c0.vel.y += n.y; c1.vel.x -= n.x; c1.vel.y -= n.y;
                        c0.vel.y += 0.1f; c1.vel.y += 0.1f;
                        if (c1.cx != 0 || c1.cy != 0) anim = ' ';
                        break;
                    }
                case 'd':
                    {
                        drs0 = drs1 = 0f;
                        canJump = 0; standing = false; goThroughFloors = true;
                        Vector2 axis = Norm(c0.pos.x - c1.pos.x, c0.pos.y - c1.pos.y), n0 = Norm(c0.vel.x, c0.vel.y), n1 = Norm(c1.vel.x, c1.vel.y);
                        float along = (Mathf.Abs(n0.x * axis.x + n0.y * axis.y) + Mathf.Abs(n1.x * axis.x + n1.y * axis.y)) / 2f;
                        if (in0.j && !in1.j && breath > cat.BoostMin)
                        {
                            if (waterJumpDelay == 0) { swimCycle = 2.7f; Vector2 d = DirVec(c1.pos, c0.pos); c0.vel.x += d.x * cat.BoostForce; c0.vel.y += d.y * cat.BoostForce; breath -= cat.BoostCost; }
                            else swimCycle = 0f;
                            waterJumpDelay = cat.BoostCool;
                        }
                        swimCycle += 0.01f;
                        if (in0.x != 0 || in0.y != 0)
                        {
                            float f = 0.2f + Mathf.InverseLerp(0f, 12f, Vector2.Angle(new Vector2(c0.lastPos.x - c1.lastPos.x, c0.lastPos.y - c1.lastPos.y), new Vector2(c0.pos.x - c1.pos.x, c0.pos.y - c1.pos.y))) * 0.8f;
                            if (sms > 0) f *= 0.5f;
                            swimForce = Mathf.Lerp(swimForce, f, f > swimForce ? 0.7f : 0.05f);
                            swimCycle += Mathf.Lerp(swimForce, 1f, 0.5f) / 10f;
                            if (breath < 0.5f && breath > 1f / 6f) swimCycle += 0.05f;
                            if (c0.cx != 0 || c0.cy != 0) swimForce *= 0.5f;
                            float sub = Sub(c0);
                            if (swimCycle > 4f) swimCycle = 0f;
                            else if (swimCycle > 3f) { Vector2 d = DirVec(c1.pos, c0.pos); float k = 0.7f * Mathf.Lerp(swimForce * cat.SwimFac, 1f, 0.5f) * sub; c0.vel.x += d.x * k; c0.vel.y += d.y * k; }
                            if (breath < NavAir.Drown) dice = true;
                            Vector2 dir = Norm(in0.x, in0.y);
                            float k0 = 0.5f * swimForce * Mathf.Lerp(along, 1f, 0.5f) * sub * cat.SwimFac, k1 = 0.1f * sub;
                            c0.vel.x += dir.x * k0; c0.vel.y += dir.y * k0;
                            c1.vel.x -= dir.x * k1; c1.vel.y -= dir.y * k1;
                            Vector2 dv = DirVec(c1.pos, c0.pos);
                            float k2 = 0.4f * swimForce * along * sub * cat.SwimFac;
                            c0.vel.x += dv.x * k2; c0.vel.y += dv.y * k2;
                            if (c0.vel.magnitude < 3f)
                            {
                                float k3 = 0.2f * Mathf.InverseLerp(3f, 1.5f, c0.vel.magnitude);
                                c0.vel.x += dir.x * k3; c0.vel.y += dir.y * k3;
                                float k4 = 0.1f * Mathf.InverseLerp(3f, 1.5f, c0.vel.magnitude);
                                c1.vel.x -= dir.x * k4; c1.vel.y -= dir.y * k4;
                            }
                        }
                        waterFric = Mathf.Lerp(0.92f, 0.96f, along);
                        if (body != 'w') anim = ' ';
                        break;
                    }
                case 'w':
                    canJump = 0; swimCycle += 0.025f; waterFric = 0.96f; swimForce *= 0.5f;
                    if (in0.y > -1 && c0.vel.y > -5f && c0.vel.y < 3f && waterJumpDelay == 0 && !in0.j)
                    {
                        c0.vel.y *= 0.8f; c1.vel.y *= 0.8f;
                        c0.vel.y += Mathf.Clamp((c0.pos.y - (LevelAt(c0.pos.x) + 15f)) * -0.1f, -0.5f, 1.5f);
                        c1.vel.y -= 0.5f;
                    }
                    else if (in0.y == -1) { c0.vel.y -= 0.2f; c1.vel.y += 0.1f; }
                    else if (in0.y == 1) c0.vel.y += 0.5f;
                    drs0 = 2.7f; drs1 = 0f;
                    if (in0.x != 0) { c1.vel.x -= in0.x * 0.2f; swimCycle += 1f / 30f; }
                    if (in0.j && !in1.j)
                    {
                        if (waterJumpDelay == 0)
                        {
                            if (c0.vel.y < 2f && c1.vel.y < 2f) { c0.vel.y += 6f; c1.vel.y += 6f; }
                            else { Vector2 d = DirVec(c1.pos, c0.pos); c0.vel.x += d.x * 4f; c0.vel.y += d.y * 4f; c1.vel.y += c1.vel.y < 4f ? 3f : 1.5f; }
                            waterJumpDelay = 17;
                        }
                        else
                        {
                            if (waterJumpDelay < 10) waterJumpDelay = 10;
                            c0.vel.y += 4f; c1.vel.x *= 0.75f;
                        }
                    }
                    if (body != 'w') anim = ' ';
                    break;
                case 'F':
                    {
                        body = 'D';
                        Vector2 p = Perp(c1.pos, c0.pos);
                        float k = slideDir * 0.38f, vx = p.x * k, vy = p.y * k;
                        c0.vel.x -= vx; c0.vel.y -= vy; c1.vel.x += vx; c1.vel.y += vy;
                        standing = false;
                        if (c0.cx != 0 || c0.cy != 0 || c1.cx != 0 || c1.cy != 0) { anim = ' '; standing = c0.pos.y > c1.pos.y; }
                        break;
                    }
            }
        }

        private void BodyMode(ref float drs0, ref float drs1)
        {
            diveForce = Mathf.Max(0f, diveForce - 0.05f);
            wri = Mathf.InverseLerp(0f, 0.3f, diveForce) * 0.85f;
            if (dropGrab != null && body != 'D' && body != 'R') dropGrab = null;
            upperOff = c0.cy < 0 ? 0 : upperOff + 1;
            lowerOn = c1.cy < 0 ? lowerOn + 1 : 0;
            switch (body)
            {
                case 'D':
                    if (in0.y < 0) goThroughFloors = true;
                    if (standing)
                    {
                        c0.vel.y += 4f; c1.vel.y -= 4f;
                        drs0 = 4.2f * cat.RunFac; drs1 = 4f * cat.RunFac;
                        if (in0.y != 0) drs1 = 2f;
                        if (in0.y > 0 && !ST(0, 0, 1) && ST(0, -1, 1) && ST(0, 1, 1)) c0.vel.x = c0.vel.x * 0.8f - (c0.pos.x - Mid(c0.pos).x) * 0.4f;
                    }
                    else
                    {
                        drs0 = in0.y != 0 ? 2.5f : 4f;
                        if (anim == 'c') drs0 *= 0.75f;
                        drs1 = drs0;
                    }
                    if (in0.y < 0 && c0.cy == 0 && c0.cx == 0 && c1.cy == 0 && c1.cx == 0 && c0.vel.y < -6f)
                    {
                        diveForce = Mathf.Min(1f, diveForce + 1f / 7f);
                        c0.vel.y -= 1.2f * diveForce; c1.vel.y += 1.2f * diveForce;
                    }
                    if (dropGrab == null) break;
                    {
                        IntVector2 t = dropGrab.Value, h = T(c0.pos), f = T(c1.pos);
                        if ((h == t || f == t) && !in0.j && stun < 10)
                        {
                            c0.pos = Mid(t);
                            if (VB(t.x, t.y)) anim = 'P';
                            else if (HB(t.x, t.y)) anim = 'H';
                            if (c1.pos.y > c0.pos.y) { float s = c1.pos.x < c0.pos.x ? -2f : 2f; c1.vel.x += s; c1.pos.x += s; }
                            dropGrab = null;
                        }
                        else if (h.y > t.y + 2 || h.y < t.y || f.y < t.y || h.x != t.x && f.x != t.x) dropGrab = null;
                    }
                    break;
                case 'C':
                    {
                        drs0 = in0.y != 0 ? 1f : 2.5f;
                        bool back = in0.x > 0 == c0.pos.x < c1.pos.x;
                        if (back && c0.onSlope == 0 && c1.onSlope == 0)
                        {
                            drs0 *= 0.75f;
                            if (crawlTurn > 5 && !ST(0, 0, 1) && !ST(1, 0, 1) && in0.x != 0)
                            {
                                crawlTurn = 0;
                                if (!ST(0, -1, 1) || !ST(0, 1, 1)) anim = 'c';
                            }
                        }
                        drs1 = drs0;
                        if (c0.onSlope != 0 || c1.onSlope != 0)
                        {
                            drs0 *= back ? 0.5f : 0.75f;
                            if (c0.onSlope != 0) c0.vel.y -= 1.5f;
                            if (c1.onSlope != 0) c1.vel.y -= 1.5f;
                        }
                        if (c0.cy > -1 && in0.x != 0 && c1.pos.y < c0.pos.y - 3f && c1.cx == in0.x) c1.pos.y += 1f;
                        if (in0.y < 0)
                        {
                            goThroughFloors = true;
                            if (!DropCenter(ref c0, 0)) DropCenter(ref c1, 1);
                        }
                        if (standing && (lowerOn >= 3 || c1.cy < 0 && !Air(TX(c1.pos.x), TX(c1.pos.y) - 1) && !Air(TX(c0.pos.x), TX(c0.pos.y) - 1)))
                        {
                            anim = 'u';
                            if (in0.x == 0)
                            {
                                if (c1.cy == -1 && ST(1, 0, -1) && !ST(1, 0, 1)) { feetStuck = Mid(c1.pos) + new Vector2(0f, -10f + c1.rad); stuck = true; }
                                else if (c0.cy == -1 && ST(0, 0, -1) && !ST(0, 0, 1)) { feetStuck = c0.pos + new Vector2(0f, -1f); stuck = true; }
                            }
                        }
                        if (c1.onSlope != 0 && c1.cy > -1 && in0.x == 0) c0.vel.x += c1.onSlope;
                        animFrame = in0.x != 0 && Mathf.Abs(c1.pos.x - c1.lastPos.x) > 0.5f ? animFrame + 1 : 0;
                        if (animFrame > 10) animFrame = 0;
                        break;
                    }
                case 'S':
                    c0.vel.y += 1.5f; c1.vel.y -= 4.5f;
                    if (!standing && lowerOn >= 5 && upperOff >= 5)
                    {
                        bool down = true;
                        IntVector2 ft = T(c1.pos);
                        if (TX(c0.pos.y) == ft.y + 1 && ST(1, flip, 0) && ST(0, flip, -1))
                        {
                            Room.Tile.TerrainType slope = Room.Tile.TerrainType.Slope;
                            bool step = Tile(ft.x, ft.y).Terrain != slope && Tile(ft.x, ft.y - 1).Terrain != slope && Tile(ft.x + flip, ft.y).Terrain != slope;
                            if (!step) step = ST(0, flip, 0) && ST(1, flip, 0);
                            if (step)
                            {
                                down = false;
                                if (Air(ft.x - flip, ft.y))
                                {
                                    if (!Air(ft.x - flip, ft.y - 1)) c1.vel.x += -1.1f * flip;
                                    else if (in0.x != flip)
                                    {
                                        if (ST(0, flip, 1)) flip = -flip;
                                        else if (in0.y < 0 && in1.y < 0 && in2.y < 0 && in3.y < 0) { c1.vel.x += -0.4f * flip; c0.vel.y -= 1f; }
                                    }
                                }
                            }
                        }
                        if (down) anim = 'D';
                    }
                    drs0 = 4.2f * cat.RunFac; drs1 = 4f * cat.RunFac;
                    if (in0.y != 0) drs1 = 2f;
                    if (c1.onSlope != 0)
                    {
                        drs0 *= 0.75f; drs1 *= 0.75f;
                        if (c0.cy == 1) standing = false;
                        if (in0.x == c1.onSlope) c1.vel.y -= G;
                        c1.pos.y -= 2f;
                    }
                    if (in0.x != 0)
                    {
                        if (c1.cx == in0.x) { c0.vel.x += in0.x; c0.vel.y += 2f; c1.vel.y += 2f; }
                        animFrame++;
                    }
                    else animFrame = 0;
                    if (animFrame > 6) { animFrame = 0; if (aerobic < 0.7f) AerobicIncrease(0.05f); }
                    if (slideCounter > 0)
                    {
                        slideCounter++;
                        if (slideCounter > 20 || in0.x != -slideDir) slideCounter = 0;
                        float n = -Mathf.Sin(slideCounter / 20f * Mathf.PI * 0.5f) + 0.5f;
                        c0.vel.x += n * 3.5f * slideDir - slideDir * (n < 0f ? 0.8f : 0.5f) * (cat.IsSlugpup ? 0.25f : 1f);
                        c1.vel.x += n * 3.5f * slideDir + slideDir * 0.5f;
                    }
                    else if (in0.x != 0)
                    {
                        if (in0.x == slideDir) { if (initSlide < 30) initSlide++; }
                        else
                        {
                            if (initSlide > 10 && c0.vel.x > 0f == slideDir > 0 && Mathf.Abs(c0.vel.x) > 1f) slideCounter = 1;
                            else slideDir = in0.x;
                            initSlide = 0;
                        }
                    }
                    else if (initSlide > 0) initSlide--;
                    break;
                case 'R':
                    Corridor(ref drs0, ref drs1);
                    break;
                case 'W':
                    if (c0.pos.y > c1.pos.y)
                    {
                        if (in0.x != 0 && in0.x == c0.cx) canWallJump = in0.x * -15;
                        canJump = 1;
                    }
                    if (in0.x != 0 && ST(0, in0.x, 0) && ST(1, in0.x, 0)) { float up = G * Custom.LerpMap(wallSlide, 0f, 30f, 0.8f, 0f); c0.pos.y += up; c1.pos.y += up; }
                    c1.vel.y += Sub(c1);
                    break;
                case 'w':
                    GravitateToOpening();
                    goThroughFloors = true;
                    break;
                case 'B':
                    if ((anim == 'G' || anim == 'S') && !HB(c1.pos))
                    {
                        Vector2 fwd = new Vector2(c1.pos.x + flip * 20f, c1.pos.y), bwd = new Vector2(c1.pos.x - flip * 20f, c1.pos.y);
                        if (forceFeet > 0 && HB(fwd)) { c1.pos.x = Mid(fwd).x - flip * 8f; c1.vel.x = 0f; forceFeet = 20; }
                        else if (forceFeet > 0 && HB(bwd)) { c1.pos.x = Mid(bwd).x + flip * 8f; c1.vel.x = 0f; forceFeet = 20; }
                        else if (!HB(new Vector2(c1.pos.x, c1.pos.y + 20f)) || anim != 'G') anim = ' ';
                    }
                    if ("TPGHSUV".IndexOf(anim) < 0) body = 'D';
                    break;
            }
        }

        private void GravitateToOpening()
        {
            bool side = in0.x != 0 && in0.y == 0;
            if (side ? ST(0, in0.x, 0) || !ST(0, in0.x, 1) || !ST(0, in0.x, -1) || ST(0, 0, 1) && ST(0, 0, -1)
                     : in0.y == 0 || in0.x != 0 || ST(0, 0, in0.y) || !ST(0, 1, in0.y) || !ST(0, -1, in0.y) || ST(0, 1, 0) && ST(0, -1, 0)) return;
            Vector2 m = Mid(T(c0.pos) + (side ? new IntVector2(in0.x, 0) : new IntVector2(0, in0.y)));
            if (Sq(c1.pos.x - m.x, c1.pos.y - m.y) < Sq(c0.pos.x - m.x, c0.pos.y - m.y)) { Vector2 d = DirVec(c1.pos, m); c1.vel.x += d.x; c1.vel.y += d.y; }
            else { Vector2 d = DirVec(c0.pos, m); c0.vel.x += d.x; c0.vel.y += d.y; }
            Center(ref c0, side); Center(ref c1, side);
        }

        private static void Center(ref Chunk c, bool side)
        {
            if (side) c.vel.y -= (c.pos.y - Mid(c.pos).y) * 0.1f;
            else c.vel.x -= (c.pos.x - Mid(c.pos).x) * 0.1f;
            c.vel = Vector2.Lerp(c.vel, Vector2.ClampMagnitude(c.vel, 2f), 0.5f);
        }

        private bool DropCenter(ref Chunk c, int k)
        {
            if (ST(k, 0, -1) || !ST(k, -1, -1) && !ST(k, 1, -1)) return false;
            c.vel.x = c.vel.x * 0.8f - (c.pos.x - Mid(c.pos).x) * 0.4f;
            c.vel.y -= 1f;
            return true;
        }

        private void Corridor(ref float drs0, ref float drs1)
        {
            goThroughFloors = true;
            if (turn != null) { c0.vel.y += G; c1.vel.y += G; return; }
            bool headDown = c0.pos.y < c1.pos.y;
            if (in0.y < 0 && !in0.j && !ST(0, 0, -1) && !ST(0, 0, -2) && !ST(0, 0, -3)
                && (headDown && ST(0, -1, 1) && ST(0, 1, 1) && (!ST(0, -1, 0) || !ST(0, 1, 0)) || c0.pos.y > c1.pos.y && ST(1, -1, 1) && ST(1, 1, 1) && (!ST(1, -1, 0) || !ST(1, 1, 0))))
            {
                Vector2 p = headDown ? c0.pos : c1.pos;
                if (Tile(p).AnyBeam) dropGrab = T(p);
                else if (Tile(new Vector2(p.x, p.y - 20f)).AnyBeam) dropGrab = T(new Vector2(p.x, p.y - 20f));
            }
            else dropGrab = null;
            bool vert = Mathf.Abs(c0.pos.x - c1.pos.x) < 5f && ST(0, -1, 0) && ST(0, 1, 0);
            bool horiz = Mathf.Abs(c0.pos.y - c1.pos.y) < 7.5f && ST(0, 0, -1) && ST(0, 0, 1);
            bool press = in0.j && !in1.j, brace = false;
            if (press && in0.y < 0 && !ST(0, 0, -1) && !ST(1, 0, -1)) { corridorDrop = true; canCorridorJump = 0; }
            else if (vert)
            {
                if (c0.pos.y > c1.pos.y) brace = ST(1, 0, -1);
                else if (press && headDown && in0.y > 0) { turn = new IntVector2(0, 1); turnCount = 0; canCorridorJump = 0; }
            }
            else if (horiz)
            {
                if (press && in0.x != 0 && c0.pos.x < c1.pos.x == in0.x > 0) { turn = new IntVector2(in0.x, 0); turnCount = 0; canCorridorJump = 0; }
                else brace = ST(1, -flip, 0) && !ST(0, flip, 0);
            }
            if (brace) canCorridorJump = 5;
            else if (canCorridorJump > 0) canCorridorJump--;
            if (press && sms < 1 && vSlide < 1)
            {
                if (vert && in0.y > -1 && c0.pos.y > c1.pos.y)
                {
                    c0.vel.y += 15f * PupHalf; c1.vel.y += 10f * PupHalf;
                    if (canCorridorJump > 0) { shootUp = 30; vSlide = 22; sms = 2; }
                    else { vSlide = 34; sms = 18; }
                    canCorridorJump = 0;
                }
                else if (horiz)
                {
                    flip = c0.pos.x > c1.pos.x ? 1 : -1;
                    if (in0.x == flip || in0.x == 0)
                    {
                        if (canCorridorJump > 0 && in0.x != 0)
                        {
                            c0.pos.x += 12f * flip * PupHalf; c1.pos.x += 12f * flip * PupHalf;
                            c0.pos.y = Mid(c0.pos).y; c1.pos.y = c0.pos.y;
                            c0.vel.x += 7f * flip * PupHalf; c1.vel.x += 7f * flip * PupHalf;
                            hSlide = 25; sms = 5;
                        }
                        else { c0.vel.x += 6f * flip; c1.vel.x += 4f * flip; hSlide = 15; sms = 15; }
                    }
                }
            }
            if (vSlide == 1 || hSlide == 1) sms = 15;
            float slide = Mathf.InverseLerp(0f, 10f, Math.Max(vSlide, hSlide)) * PupHalf;
            float damp = 0.9f - 0.3f * fric * (1f - slide);
            c0.vel.x *= damp; c0.vel.y *= damp; c1.vel.x *= damp; c1.vel.y *= damp;
            float lift = G * Mathf.Clamp(fric * 8f, 0.2f, 1f) * Mathf.Lerp(1f, 0.2f, Mathf.InverseLerp(0f, 10f, vSlide));
            c0.vel.y += lift; c1.vel.y += lift;
            c0.vel.y -= Buoyancy * Sub(c0); c1.vel.y -= Buoyancy * Sub(c1);
            drs0 = drs1 = 0f;
            float force = 2.4f * Mathf.Clamp(fric + 0.2f, 0.2f, 0.5f) * cat.CorridorFac * Mathf.Lerp(0.1f, 1f, Mathf.InverseLerp(10f, 0f, sms));
            if (in0.x != 0 && in0.y != 0) force *= 0.4f;
            if (in0.x != 0 && in0.x > 0 == c0.pos.x < c1.pos.x) backwards += 2;
            else if (in0.y > 0 && c0.pos.y < c1.pos.y) backwards += 2;
            if (backwards > 20) backwards = 20;
            if (backwards > 10) force *= 0.6f;
            if (!CorridorPush(ref c0, ref c1, 0, force)) CorridorPush(ref c1, ref c0, 1, force);
            c0.vel.x += force * in0.x * 0.1f; c0.vel.y += force * in0.y * 0.1f;
            standing = c0.pos.y > c1.pos.y + 5f;
            animFrame = (in0.x != 0 || in0.y != 0) && vSlide < 16 ? animFrame + 1 : 0;
            if (animFrame > 12) animFrame = 1;
            if (in0.y > 0 && (cat.Mmf || shootUp < 1) && (!ST(0, -1, 0) || !ST(0, 1, 0)) && VB(c0.pos)) { body = 'B'; anim = 'P'; }
            else if (in0.x != 0 && HB(c0.pos) && ST(1, 0, -1) && ST(1, 0, 1) && !ST(0, in0.x, -1)) { body = 'B'; anim = 'H'; }
        }

        private bool CorridorPush(ref Chunk a, ref Chunk b, int k, float force)
        {
            if (in0.x != 0 && !ST(k, in0.x, 0))
            {
                float d = (a.pos.y - Mid(a.pos).y) * 0.2f;
                a.vel.x += force * in0.x; a.vel.y = a.vel.y * 0.8f - d;
                if (in0.y == 0) b.vel.y = b.vel.y * 0.8f - d;
                return true;
            }
            if (in0.y != 0 && !ST(k, 0, in0.y))
            {
                float d = (a.pos.x - Mid(a.pos).x) * 0.2f;
                a.vel.y += force * in0.y; a.vel.x = a.vel.x * 0.8f - d;
                if (in0.x == 0) b.vel.x = b.vel.x * 0.8f - d;
                return true;
            }
            return false;
        }

        private void Grab()
        {
            wantGrab = in0.y > 0 && !((Sub(c0) + Sub(c1)) / 2f > 0.9f) ? 1 : 0;
            if (wantGrab <= 0 || noGrab > 0 || anim == 'P' || anim == 'H' || anim == 'G' || anim == 'U' || anim == 'V' || anim == 'd' || anim == 'v') return;
            if (!(body == 'D' || body == 'W' || body == 'S' || body == 'B' || body == 'w')) return;
            if (!(sinceCorridor >= 20 || c1.pos.y <= c0.pos.y || TX(c0.pos.x) != TX(c1.pos.x))) return;
            int x = TX(c0.pos.x);
            for (int y = Mathf.Max(TX(c0.lastPos.y), TX(c0.pos.y)); y >= Mathf.Min(TX(c0.lastPos.y), TX(c0.pos.y)); y--)
                if (HB(x, y)) { anim = 'H'; c0.vel.y = 0f; c1.vel.y *= 0.25f; c0.pos.y = Mid(x, y).y; break; }
            int tx = TX(c0.pos.x), ty = TX(c0.pos.y);
            int reach = c1.cy < 0 && in0.x == 0 ? 3 : 1;
            for (int i = 0; i < reach; i++)
            {
                int off = i == 0 ? 0 : i == 1 ? -1 : 1;
                if (!VB(tx + off, ty)) continue;
                Vector2 m = Mid(tx + off, ty);
                flip = off == 0 && Mathf.Abs(c0.vel.x) > 5f ? Math.Sign(c0.vel.x) : c0.pos.x < m.x ? -1 : 1;
                anim = 'P'; c0.vel = Vector2.zero; c0.pos.x = m.x;
            }
            if (anim != 'H' && anim != 'P' && VB(new Vector2(c0.pos.x, c0.pos.y + 20f)) && !VB(c0.pos))
            {
                c0.pos = Mid(c0.pos) + new Vector2(0f, 5f); c0.vel = Vector2.zero; c1.vel = Vector2.ClampMagnitude(c1.vel, 9f); anim = 'V';
            }
        }

        private void Jump()
        {
            stuck = false;
            AerobicIncrease(cat.IsGourmand ? 0.75f : 1f);
            if (body == 'W')
            {
                WallJump(canWallJump != 0 ? Math.Sign(canWallJump) : c0.cx == 0 ? -flip : -c0.cx);
                return;
            }
            if (body == 'R')
            {
                c0.vel.y = 6f; c1.vel.y = 5f; standing = true; jumpBoost = cat.IsSlugpup ? 4f : 8f;
                return;
            }
            if (anim == 'L') { if (in0.x != 0) WallJump(-in0.x); return; }
            if (anim == 'P')
            {
                jumpBoost = 0f;
                if (in0.x == 0)
                {
                    if (in0.y > 0)
                    {
                        if (sms < 1 && slideUpPole < 1)
                        {
                            float s = cat.IsSlugpup ? 2.25f : 4.5f, v = cat.IsSlugpup ? 1f : 2f;
                            c0.pos.y += s; c1.pos.y += s; c0.vel.y += v; c1.vel.y += v; slideUpPole = 17;
                        }
                    }
                    else
                    {
                        anim = ' ';
                        c0.vel.y = 2f;
                        if (in0.y > -1) c0.vel.x = 2f * flip;
                    }
                    return;
                }
                anim = ' ';
                c0.vel = cat.IsSlugpup ? new Vector2(5f * flip, 7f) : new Vector2(6f * flip, 8f);
                c1.vel = cat.IsSlugpup ? new Vector2(4.5f * flip, 6f) : new Vector2(5f * flip, 7f);
                return;
            }
            anim = ' ';
            int num4 = in0.x;
            if (standing)
            {
                if (slideCounter > 0 && slideCounter < 10)
                {
                    c0.vel.y = 9f; c1.vel.y = 7f;
                    c0.vel.x *= 0.5f; c1.vel.x *= 0.5f;
                    c0.vel.x -= slideDir * 4f;
                    jumpBoost = cat.IsSlugpup ? 3f : 5f;
                    anim = 'F';
                    slideCounter = 0;
                }
                else { c0.vel.y = 4f; c1.vel.y = 3f; jumpBoost = cat.IsSlugpup ? 7f : 8f; }
            }
            else
            {
                float num5 = 1.5f;
                if (superLaunch >= 20) { superLaunch = 0; num5 = cat.IsSlugpup ? 5.5f : 9f; num4 = c0.pos.x > c1.pos.x ? 1 : -1; simHold = 6; }
                c0.pos.y += 6f;
                if (c0.cy == -1) { c0.vel.y += 3f; if (num4 == 0) c0.vel.y += 3f; }
                c1.vel.y += 4f; jumpBoost = 6f;
                if (num4 != 0 && c0.pos.x > c1.pos.x == num4 > 0) { c0.vel.x += num4 * num5; c1.vel.x += num4 * num5; }
            }
            if (c1.onSlope != 0)
            {
                if (num4 == -c1.onSlope) c1.vel.x += c1.onSlope * 8f;
                else { c0.vel.x += c1.onSlope * 1.8f; c1.vel.x += c1.onSlope * 1.2f; }
            }
        }

        private void WallJump(int d)
        {
            bool ledgeAbove = in0.x != 0 && c0.cx == in0.x && ST(0, in0.x, 0) && !ST(0, in0.x, 1);
            if (ST(1, 0, -1) || ST(0, 0, -1) || Sub(c1) > 0.1f || ledgeAbove)
            {
                float k = (exhausted ? 1f - 0.5f * aerobic : 1f) * (c0.cy > -1 && c1.cy > -1 && Sub(c0) + Sub(c1) == 0f ? 0.7f : 1f);
                c0.vel.y = 8f * k; c1.vel.y = 7f * k;
                c0.pos.y += 10f * Mathf.Min(1f, k); c1.pos.y += 10f * Mathf.Min(1f, k);
                jumpBoost = 0f;
            }
            else
            {
                c0.vel = cat.IsSlugpup ? new Vector2(5f * d, 6f) : new Vector2(6f * d, 8f);
                c1.vel = cat.IsSlugpup ? new Vector2(4f * d, 5f) : new Vector2(5f * d, 7f);
                standing = true; jumpStun = 8 * d; jumpBoost = 0f;
                if (exhausted) { float k = 1f - 0.5f * aerobic; c0.vel *= k; c1.vel *= k; }
            }
            canWallJump = 0;
        }

        private void WaterTick()
        {
            if (wline == null) return;
            float visc = wline.visc;
            for (int k = 0; k < 2; k++)
            {
                ref Chunk c = ref k == 0 ? ref c0 : ref c1;
                if (Dry(c) && c.lastPos.y - c.rad > wline.top) continue;
                if (visc > 0f && Sub(c) > 0f)
                {
                    float sub = Sub(c);
                    if (sub < 1f) { c.vel.x *= 1f - 0.75f * visc; c.vel.y *= c.vel.y > 0f ? 1f - 0.075f * visc : 1f - 0.15f * visc; }
                    else { c.vel.x *= 1f - 0.225f * visc; c.vel.y *= c.vel.y > 0f ? 1f - 0.1f * visc : 1f - 0.15f * visc; }
                }
                float level = LevelAt(c.pos.x), mass = k == 0 ? cat.Mass0 : cat.Mass1;
                if (c.vel.y < -3f && c.lastPos.y > level && c.pos.y <= level || c.vel.y > 3f && c.lastPos.y < level && c.pos.y >= level)
                {
                    float hit = Mathf.Lerp(c.vel.y * c.rad * Mathf.Lerp(mass, 1f, 0.3f) / 3f, 10f, 0.5f);
                    if (Mathf.Abs(hit) > Mathf.Abs(c.vel.y)) hit = c.vel.y;
                    Own();
                    int i = wline.Closest(w, wsin, c.pos.x);
                    w[i] += hit / 2f * (1f - visc);
                    if (i > 0) w[i - 1] += hit / 6f * (1f - visc);
                    if (i < wline.n - 1) w[i + 1] += hit / 6f * (1f - visc);
                }
                else if (c.pos.y - c.rad < level && c.pos.y + c.rad > level)
                {
                    Own();
                    int i = wline.Previous(w, wsin, c.pos.x), j = Custom.IntClamp(i + 1, 0, wline.n - 1);
                    w[i] -= c.vel.x * c.rad * 0.03f * (1f - visc);
                    w[j] += c.vel.x * c.rad * 0.03f * (1f - visc);
                    if (Mathf.Abs(c.vel.y) > 2f) { w[i] += c.vel.y * c.rad * 0.01f * (1f - visc); w[j] += c.vel.y * c.rad * 0.01f * (1f - visc); }
                }
            }
            if (w != null) wline.Step(w, ref wsin);
            else wk++;
        }

        private void Own()
        {
            if (w != null) return;
            var st = wline.State(wk);
            w = (float[])st.w.Clone(); wsin = st.sin;
        }

        internal NavPhys Fork() { NavPhys q = default; ForkTo(ref q); return q; }

        internal void ForkTo(ref NavPhys q, Mate[] mates = null)
        {
            q = this;
            if (w != null) q.w = (float[])w.Clone();
            if (own != null) foreach (NavVineLine l in own) if (l != null) l.open = false;
            if (others != null)
            {
                q.others = mates != null && mates.Length == others.Length ? mates : new Mate[others.Length];
                for (int i = 0; i < others.Length; i++) { q.others[i] = others[i]; q.others[i].p = others[i].p.Fork(); }
            }
        }

        private char Mode()
        {
            if (pipe != null || Solid(c0.pos) || Solid(c1.pos)) return '\0';
            if (anim == 'v') return 'R';
            if (body == 'w') return anim == 'd' ? 'D' : 'W';
            if (anim == 'H' || anim == 'S' || anim == 'T' || anim == 'V') return anim;
            if (body == 'B') return anim == 'P' ? 'P' : '\0';
            if (body == 'R') return c1.pos.y - c0.pos.y > Mathf.Abs(c1.pos.x - c0.pos.x) ? 'K' : 'C';
            return canJump > 0 && (body == 'S' || body == 'C') ? 'G' : '\0';
        }

        private bool Named => Mode() != '\0';

        internal string Key() => Pose() is var k && k.m != '\0' ? NavPose.Name(k.m, k.t) : null;

        internal (char m, IntVector2 t) Pose()
        {
            char m = Mode();
            if (m == 'R') return (m, T(NavVines.Sys.OnVinePos(At(cat.Vines.line[vine].First, vineF))));
            return m == '\0' ? (m, default(IntVector2)) : (m, NavPose.Place(cat.Room, m, T(NavPose.HeadNamed(m) ? c0.pos : c1.pos)));
        }

        internal void Nudge(Vector2 d, Vector2 dv)
        {
            c0.pos += d; c1.pos += d; c0.lastPos += d; c1.lastPos += d;
            c0.vel += dv; c1.vel += dv;
        }

        internal static NavPhys At(NavCat cat, char mode, int x, int y, int face, int arrive = 0)
        {
            string node = NavPose.Name(mode, new IntVector2(x, y));
            return Place(cat, mode, x, y, face, arrive, Shift(cat, node, face));
        }

        private static readonly (Vector2 d, int flat)[] Shifts = { (default, 0), (new Vector2(6f, 0f), 0), (new Vector2(-6f, 0f), 0), (default, 1), (default, -1), (new Vector2(0f, 6f), 0) };

        internal static int Shift(NavCat cat, string node, int face) => cat.Keep(cat.Placed, (node, face), () =>
        {
            char m = node[0]; IntVector2 t = NavPose.Tile(node);
            if (m == 'R' || m == 'C' || m == 'K') return 0;
            for (int i = 0; i < Shifts.Length; i++) if ((Shifts[i].flat == 0 || m == 'D' || m == 'W') && Place(cat, m, t.x, t.y, face, face, i).Key() == node) return i;
            return 0;
        });

        internal static Vector2 Offset(int shift) => Shifts[shift].d;

        private static NavPhys Place(NavCat cat, char mode, int x, int y, int face, int arrive, int shift)
        {
            if (arrive == 0) arrive = face;
            var p = new NavPhys { cat = cat, flip = arrive, lastFlip = arrive, standing = true, sinceCorridor = 99, breath = 1f, waterFric = 0.96f, push = Push, vines = cat.Vines };
            p.c0.rad = 9f; p.c1.rad = 8f;
            float link = cat.ShortLink ? 12f : 17f;
            Vector2 m = Mid(x, y);
            switch (mode)
            {
                case 'G': p.c1.pos = new Vector2(m.x, y * 20f + 8f); p.c0.pos = p.c1.pos + new Vector2(0f, link); p.body = 'S'; p.anim = ' '; p.canJump = 5; p.c1.cy = -1; p.lowerOn = p.upperOff = 10; break;
                case 'P': p.c0.pos = m + new Vector2(face * 5f, 0f); p.c1.pos = p.c0.pos - new Vector2(0f, link); p.body = 'B'; p.anim = 'P'; p.canJump = 1; break;
                case 'H': p.c0.pos = m; p.c1.pos = m - new Vector2(0f, link); p.body = 'B'; p.anim = 'H'; p.animFrame = 10; break;
                case 'S': p.c1.pos = m + new Vector2(0f, 5f); p.c0.pos = p.c1.pos + new Vector2(0f, link); p.body = 'B'; p.anim = 'S'; p.canJump = 5; break;
                case 'T': p.c1.pos = m; p.c0.pos = m + new Vector2(0f, link); p.body = 'B'; p.anim = 'T'; p.canJump = 5; break;
                case 'W': p.c0.pos = m + new Vector2(0f, 2f); p.c1.pos = p.c0.pos - new Vector2(0f, link); break;
                case 'D': p.c0.pos = m + new Vector2(0f, 2f); p.c1.pos = p.c0.pos - new Vector2(0f, link); p.body = 'w'; p.anim = 'd'; break;
                case 'V': p.c0.pos = m + new Vector2(0f, 5f); p.c1.pos = p.c0.pos - new Vector2(0f, link); p.body = 'B'; p.anim = 'V'; break;
                case 'R':
                    if (p.vines != null && p.Overlap(m, 15f, out int vi, out float vf))
                    {
                        p.vine = vi; p.vineF = vf; p.c0.pos = NavVines.Sys.OnVinePos(At(p.V(vi), vf)); p.c1.pos = p.c0.pos - new Vector2(0f, link);
                        p.body = 'D'; p.anim = 'v';
                    }
                    p.dice = p.anim != 'v' || T(p.c0.pos).x != x || T(p.c0.pos).y != y;
                    break;
                case 'C':
                    {
                        bool across = cat.Room.GetTile(x, y + 1).Solid && cat.Room.GetTile(x, y - 1).Solid;
                        IntVector2[] tryDirs = across ? new[] { new IntVector2(face, 0), new IntVector2(-face, 0) } : new[] { new IntVector2(0, 1), new IntVector2(face, 0), new IntVector2(-face, 0) };
                        IntVector2 d = Array.Find(tryDirs, q => !cat.Room.GetTile(x + q.x, y + q.y).Solid);
                        p.c1.pos = m; p.c0.pos = m + d.ToVector2() * link;
                        p.body = 'R'; p.anim = ' '; p.corridor = 10; p.sinceCorridor = 0; p.goThroughFloors = true;
                        break;
                    }
                case 'K': p.c0.pos = m; p.c1.pos = m + new Vector2(0f, link); p.body = 'R'; p.anim = ' '; p.corridor = 10; p.sinceCorridor = 0; p.goThroughFloors = true; break;
            }
            var (off, flat) = Shifts[shift];
            p.c0.pos += off; p.c1.pos += off;
            if (flat != 0) p.c1.pos = p.c0.pos - new Vector2(flat * face * link, 0f);
            p.c0.lastPos = p.c0.pos; p.c1.lastPos = p.c1.pos;
            NavDrive.Align(ref p, NavPose.Name(mode, new IntVector2(x, y)), face, off);
            return p;
        }

        internal static NavPhys From(Player p, NavCat cat)
        {
            Chunk C(BodyChunk b) => new Chunk { pos = b.pos, lastPos = b.lastPos, vel = b.vel, rad = b.rad, cx = b.ContactPoint.x, cy = b.ContactPoint.y, lcx = b.lastContactPoint.x, lcy = b.lastContactPoint.y, onSlope = b.onSlope };
            (int, int, bool) I(int i) => (p.input[i].x, p.input[i].y, p.input[i].jmp);
            var a = p.animation; var m = p.bodyMode;
            char k = a == Player.AnimationIndex.None ? ' ' : a == Player.AnimationIndex.CrawlTurn ? 'c' : a == Player.AnimationIndex.StandUp ? 'u' : a == Player.AnimationIndex.DownOnFours ? 'D'
                    : a == Player.AnimationIndex.LedgeCrawl ? 'l' : a == Player.AnimationIndex.LedgeGrab ? 'L' : a == Player.AnimationIndex.HangFromBeam ? 'H' : a == Player.AnimationIndex.GetUpOnBeam ? 'G'
                    : a == Player.AnimationIndex.StandOnBeam ? 'S' : a == Player.AnimationIndex.ClimbOnBeam ? 'P' : a == Player.AnimationIndex.GetUpToBeamTip ? 'U' : a == Player.AnimationIndex.HangUnderVerticalBeam ? 'V'
                    : a == Player.AnimationIndex.BeamTip ? 'T' : a == Player.AnimationIndex.SurfaceSwim ? 'w' : a == Player.AnimationIndex.DeepSwim ? 'd' : a == Player.AnimationIndex.Flip ? 'F'
                    : a == Player.AnimationIndex.RocketJump ? 'r' : a == Player.AnimationIndex.CorridorTurn ? 'X' : a == Player.AnimationIndex.VineGrab ? 'v' : '?';
            var q = new NavPhys
            {
                cat = cat, c0 = C(p.bodyChunks[0]), c1 = C(p.bodyChunks[1]), push = Push,
                anim = k == '?' ? ' ' : k, dice = k == '?' || Burdened(p) || p.Adrenaline > 0f || p.grabbedBy.Count > 0 || cat.Room.gravity != 1f,
                body = m == Player.BodyModeIndex.Default ? 'D' : m == Player.BodyModeIndex.Stand ? 'S' : m == Player.BodyModeIndex.Crawl ? 'C' : m == Player.BodyModeIndex.WallClimb ? 'W'
                    : m == Player.BodyModeIndex.ClimbingOnBeam ? 'B' : m == Player.BodyModeIndex.CorridorClimb ? 'R' : m == Player.BodyModeIndex.Swimming ? 'w' : 'Z',
                canJump = p.canJump, canWallJump = p.canWallJump, jumpStun = p.jumpStun, noGrab = p.noGrabCounter, want = p.wantToJump, wallSlide = p.wallSlideCounter, slideUpPole = p.slideUpPole,
                superLaunch = p.superLaunchJump, killSuper = p.killSuperLaunchJumpCounter, simHold = p.simulateHoldJumpButton, flip = p.flipDirection, lastFlip = p.lastFlipDirection,
                ledge = p.ledgeGrabCounter, lowerOn = p.lowerBodyFramesOnGround, upperOff = p.upperBodyFramesOffGround, corridor = p.goIntoCorridorClimb, sinceCorridor = p.timeSinceInCorridorMode,
                stun = p.stun, animFrame = p.animationFrame, sms = p.slowMovementStun, poleSkip = p.poleSkipPenalty, shootUp = p.shootUpCounter, crawlTurn = p.crawlTurnDelay,
                slideCounter = p.slideCounter, initSlide = p.initSlideCounter, slideDir = p.slideDirection, forceFeet = p.forceFeetToHorizontalBeamTile, pullup = p.pullupSoftlockSafety,
                canCorridorJump = p.canCorridorJump, vSlide = p.verticalCorridorSlideCounter, hSlide = p.horizontalCorridorSlideCounter, backwards = p.backwardsCounter, waterJumpDelay = p.waterJumpDelay,
                jumpBoost = p.jumpBoost, diveForce = p.diveForce, aerobic = p.aerobicLevel, fric = p.surfaceFriction, breath = p.airInLungs, swimForce = p.swimForce, swimCycle = p.swimCycle,
                waterFric = p.waterFriction, wri = p.waterRetardationImmunity, drown = p.drown,
                standing = p.standing, dead = p.dead, goThroughFloors = p.GoThroughFloors, corridorDrop = p.corridorDrop, straightUp = p.straightUpOnHorizontalBeam, tired = p.gourmandExhausted,
                shortcutDelay = p.shortcutDelay, submerged = p.submerged, lungsEx = p.lungsExhausted,
                exhausted = p.exhausted, mal = p.Malnourished, hurt = ModManager.MSC && p.Wounded, camo = p.camoRechargePenalty > 0,
                weak = p.Malnourished || ModManager.MSC && (p.saintWeakness > 0 || p.Wounded) || p.camoRechargePenalty > 0,
                in0 = I(0), in1 = I(1), in2 = I(2), in3 = I(3),
                feetStuck = p.feetStuckPos ?? default, stuck = p.feetStuckPos.HasValue, upPos = p.upOnHorizontalBeamPos, dropGrab = p.dropGrabTile,
                turn = p.corridorTurnDir, turnCount = p.corridorTurnCounter,
                jumpChunk = p.jumpChunkCounter, jumpMate = -1, jumpMass = p.jumpChunk != null && p.jumpChunk.owner.room == p.room ? p.jumpChunk.owner.TotalMass : 0f,
                wiggle = p.wiggle, wigCount = p.wiggleDirectionCounters, wigDir = p.lastWiggleDir, wigJump = p.lastWiggleJump, noWiggle = p.noWiggleCounter,
                vines = NavVines.Of(cat.Room), vineCursor = p.vineClimbCursor, vineDelay = p.vineGrabDelay, wantGrab = p.wantToGrab, zgDir = p.zeroGPoleGrabDir,
            };
            if (k == 'v') { q.vine = q.vines == null || p.vinePos == null ? -1 : cat.Room.climbableVines.vines.IndexOf(p.vinePos.vine); if (q.vine < 0 || q.vines.foreign[q.vine]) q.dice = true; else q.vineF = p.vinePos.floatPos; }
            if (p.enteringShortCut is IntVector2 e)
            {
                if (p.room?.shortcutData(e).shortCutType != ShortcutData.Type.NPCTransportation) q.Enter(e);
                else if (!(p.AI?.transportDelay > 0 && p.NPCTransportationDestination.room == cat.Room.abstractRoom.index && q.EnterNpc(e, p.NPCTransportationDestination.Tile))) q.shortcut = true;
                q.radAdd = p.shortCutRadAdd;
            }
            else if (p.inShortcut) { if (p.inShortcutVessel is ShortcutHandler.ShortCutVessel v && v.room == cat.Room.abstractRoom) q.Through(v.pos, v.lastPos, v.wait); else q.shortcut = true; }
            if (cat.Room.waterObject != null) q.wline = new WaterLine(cat.Room.waterObject);
            return q;
        }

        private static bool Burdened(Player p) => Array.Exists(p.grasps, g => g?.grabbed is PhysicalObject o
            && (o is Player q && !q.dead || p.HeavyCarry(o) || o is JetFish || o is TubeWorm || o is MoreSlugcats.EnergyCell));

        internal bool air;
        internal bool Kickable => air && canWallJump != 0;
        internal bool Lost => dead || dice || shortcut;

        internal int Step(int x, int y, bool j)
        {
            Tick(x, y, j);
            if (Lost) return -1;
            bool named = Named;
            air |= !named;
            return air && named ? 1 : 0;
        }

        internal string Settle(List<Vector2> head, List<Vector2> foot)
        {
            for (int t = 0; t < 40 || (stun > 0 || body == 'w') && t < 300; t++)
            {
                Vector2 a = c0.pos, b = c1.pos;
                Tick(0, 0, false);
                head?.Add(c0.pos); foot?.Add(c1.pos);
                if (Lost) return null;
                if (stun == 0 && Sq(c0.pos.x - a.x, c0.pos.y - a.y) < 0.25f && Sq(c1.pos.x - b.x, c1.pos.y - b.y) < 0.25f && Named) return Key();
            }
            return null;
        }

        internal (IntVector2 at, int ticks, int stun, bool dies) Knocked()
        {
            Stun(1);
            for (int t = 1; t < 300; t++)
            {
                Vector2 a = c0.pos, b = c1.pos;
                float v = Mathf.Max(c0.vel.magnitude, c1.vel.magnitude);
                Tick(0, 0, false);
                if (dead || shortcut) return (Foot, t, stun, dead && (v > cat.DieSpeed || c1.pos.y < 0f));
                if (stun == 0 && Sq(c0.pos.x - a.x, c0.pos.y - a.y) < 0.25f && Sq(c1.pos.x - b.x, c1.pos.y - b.y) < 0.25f && Named) return (Foot, t, 0, false);
            }
            return (Foot, 300, 0, false);
        }

        internal string Run((int x, int y, bool j)[] keys, (int x, int y, bool j)[] kick, List<Vector2> head, List<Vector2> foot, bool whole = false)
        {
            var cur = keys; int flipKick = 1; bool kicked = false;
            for (int k = 0; k < cur.Length; k++)
            {
                if (whole)
                {
                    int s = Step(cur[k].x, cur[k].y, cur[k].j);
                    head?.Add(c0.pos); foot?.Add(c1.pos);
                    if (s < 0) return null;
                    if (k == cur.Length - 1) return Settle(head, foot);
                    continue;
                }
                if (kick != null && !kicked && Kickable) { cur = kick; flipKick = Math.Sign(canWallJump); kicked = true; k = 0; }
                int st = Step(cur[k].x * flipKick, cur[k].y, cur[k].j);
                head?.Add(c0.pos); foot?.Add(c1.pos);
                if (st < 0) return null;
                if (st > 0) return Settle(head, foot);
            }
            return null;
        }
    }

    // 不受这只猫扰动的水面时间线，按拍缓存、只读共享
    internal sealed class WaterLine
    {
        internal readonly int n;
        internal readonly float visc, top;
        private readonly float r, tw, wl, wa, ws, rbl, rba, level, dsin, amp2;
        private readonly float[] x0;
        private readonly bool[] solid;
        private readonly int row0;
        private readonly bool front;
        private readonly Room room;
        private (float[] w, float sin)[] line = new (float[], float)[64];
        private volatile int count;
        [ThreadStatic] private static float[] scratch;

        internal WaterLine(Water water)
        {
            var sf = water.MainSurface;
            n = sf.totalPoints; r = water.R; tw = water.triangleWidth; visc = water.viscosity; room = water.room; front = room.waterInFrontOfTerrain; level = water.fWaterLevel;
            wl = sf.waveLength; wa = sf.waveAmplitude; ws = sf.waveSpeed; rbl = sf.rollBackLength; rba = sf.rollBackAmp;
            top = Top(water);
            dsin = ws * Mathf.Pow(1f - visc, 2f); amp2 = wa * rba * Mathf.Pow(1f - visc, 3f);
            x0 = new float[n]; solid = new bool[7 * n];
            row0 = room.GetTilePosition(new Vector2(0f, level)).y;
            var w = new float[4 * n];
            for (int i = 0; i < n; i++)
            {
                var p = sf.points[i, 0];
                x0[i] = p.defaultPos.x; w[i] = p.height; w[n + i] = p.lastHeight; w[2 * n + i] = float.NaN;
                for (int d = -3; d <= 3; d++) solid[i * 7 + d + 3] = room.GetTile(new Vector2(x0[i], (row0 + d) * 20f + 10f)).Terrain == Room.Tile.TerrainType.Solid;
            }
            line[0] = (w, sf.sinCounter);
            count = 1;
        }

        internal (float[] w, float sin) State(int k)
        {
            if (k < count) return line[k];
            lock (this)
            {
                while (count <= k)
                {
                    var last = line[count - 1];
                    float[] w = (float[])last.w.Clone(); float sin = last.sin;
                    Step(w, ref sin);
                    if (count == line.Length) { var grown = new (float[], float)[line.Length * 2]; Array.Copy(line, grown, count); line = grown; }
                    line[count] = (w, sin);
                    count++;
                }
                return line[k];
            }
        }

        internal static float Top(Water water) => water.fWaterLevel + 40f + water.MainSurface.waveAmplitude * (1f + water.MainSurface.rollBackAmp) + 1f;

        private Vector2 Pos(float[] w, float sin, int i)
        {
            if (!float.IsNaN(w[2 * n + i])) return new Vector2(w[2 * n + i], w[3 * n + i]);
            Vector2 v = PosX(w, sin, i);
            w[3 * n + i] = v.y; w[2 * n + i] = v.x;
            return v;
        }

        private Vector2 PosX(float[] w, float sin, int i)
        {
            int L = n;
            float s0 = sin + dsin, a = -i * tw / wl, avg = w[L + i] * 3f, cnt = 3f;
            for (int k = -1; k < 2; k += 2)
                if (i + k * 2 > 0 && i + k * 2 < n && Mathf.Abs(w[L + i] - w[L + i + k]) > Mathf.Abs(w[L + i] - w[L + i + k * 2])) { avg += w[L + i + k]; cnt += 1f; }
            Vector2 d = Custom.DegToVec((a - s0) * 360f);
            Vector2 p = new Vector2(0f + d.x * wa, avg / cnt + d.y * wa);
            if (amp2 == 0f) return p;
            Vector2 e = Custom.DegToVec((a + s0) * 360f * rbl);
            return new Vector2(p.x + e.x * amp2, p.y + e.y * amp2);
        }

        internal float Level(float[] w, float sin, float x)
        {
            int i = Previous(w, sin, x), j = Custom.IntClamp(i + 1, 0, n - 1);
            Vector2 a = Pos(w, sin, i), b = Pos(w, sin, j);
            float t = Mathf.InverseLerp(x0[i] + a.x, x0[j] + b.x, x);
            return Mathf.Lerp(level + a.y, level + b.y, t);
        }

        internal int Previous(float[] w, float sin, float x)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt((x + 250f) / tw) + 2, 0, n - 1);
            while (i > 0 && x < x0[i] + Pos(w, sin, i).x) i--;
            return i;
        }

        internal int Closest(float[] w, float sin, float x)
        {
            int i = Custom.IntClamp(Previous(w, sin, x), 0, n - 2);
            return Mathf.Abs(x0[i] + Pos(w, sin, i).x - x) < Mathf.Abs(x0[i + 1] + Pos(w, sin, i + 1).x - x) ? i : i + 1;
        }

        internal void Step(float[] w, ref float sin)
        {
            if (scratch == null || scratch.Length < n) scratch = new float[n];
            float[] next = scratch;
            int H = 0, L = n;
            float sum = 0f, r2 = r * r;
            for (int i = 0; i < n; i++)
            {
                if (i == 0) next[i] = (2f * w[H + i] + (r - 1f) * w[L + i] + 2f * r2 * (w[H + i + 1] - w[H + i])) / (1f + r);
                else if (i == n - 1) next[i] = (2f * w[H + i] + (r - 1f) * w[L + i] + 2f * r2 * (w[H + i - 1] - w[H + i])) / (1f + r);
                else
                {
                    next[i] = r2 * (w[H + i - 1] + w[H + i + 1]) + 2f * (1f - r2) * w[H + i] - w[L + i];
                    if (solid[i * 7 + room.GetTilePosition(new Vector2(0f, level + w[H + i])).y - row0 + 3]) next[i] *= front ? 0.95f : 0.75f;
                }
                next[i] *= 0.99f * (0.1f * (1f - visc) + 0.9f);
                sum += w[H + i];
            }
            sum /= n * 1.5f;
            for (int i = 0; i < n; i++)
            {
                w[L + i] = w[H + i];
                float v = next[i] - sum;
                if (i > 0 && i < n - 1) v = Mathf.Lerp(v, Mathf.Lerp(next[i - 1], next[i + 1], 0.5f), 0.01f);
                w[H + i] = Mathf.Clamp(v, -40f, 40f);
                w[2 * n + i] = float.NaN;
            }
            sin -= dsin;
        }
    }

    // 模拟查过的格，按 4×4 块记，局部更新只重做查过改动块的
    internal sealed class NavReads
    {
        private readonly HashSet<int> set = new HashSet<int>(); private int last = int.MinValue;
        internal void Add(int x, int y) { int b = Key(x >> 2, y >> 2); if (b != last) { last = b; set.Add(b); } }
        internal void Add(int[] blocks) { if (blocks != null) set.UnionWith(blocks); }
        internal static int Key(int bx, int by) => bx << 16 | by & 0xffff;
        internal int[] Blocks() { var a = set.ToArray(); Array.Sort(a); return a; }
        internal static int[] Union(int[] a, int[] b) { if (a == null) return b; if (b == null) return a; var r = new NavReads(); r.Add(a); r.Add(b); return r.Blocks(); }
        internal static HashSet<int> Of(List<IntRect> edits) { var h = new HashSet<int>(); foreach (IntRect r in edits) for (int x = r.left >> 2; x <= r.right >> 2; x++) for (int y = r.bottom >> 2; y <= r.top >> 2; y++) h.Add(Key(x, y)); return h; }
        internal static bool Meets(int[] blocks, HashSet<int> hit) => blocks == null || Array.Exists(blocks, hit.Contains);
    }

    // 一只猫在一个房间里的职业参数、房间格子和视线缓存。
    internal sealed class NavCat
    {
        internal readonly Room Room;
        internal readonly float RunFac, PoleFac, CorridorFac, LungsFac, StunSpeed, DieSpeed;
        internal readonly bool IsSlugpup, ShortLink, IsGourmand;
        internal readonly float Mass0, Mass1, Rad0, Rad1;
        internal readonly bool Mmf, WallPounce;
        internal readonly float SwimFac, BoostForce, BoostCost, BoostMin; internal readonly int BoostCool;
        internal readonly int Id;
        internal readonly bool Body, Harm;
        internal float TotalMass => Mass0 + Mass1;
        internal readonly float Tide;
        internal readonly (float left, float right, float flow)[] Falls;
        private readonly NavVines raw; private NavVines settled;
        internal NavVines Vines { get { if (raw == null) return null; Fresh(); lock (raw) return settled ?? (settled = raw.Settled()); } }
        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, bool> sight = new System.Collections.Concurrent.ConcurrentDictionary<long, bool>();
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), int> Placed = new System.Collections.Concurrent.ConcurrentDictionary<(string, int), int>();

        internal NavCat(BodyChunk b)
        {
            Body = true; Mass0 = b.mass; Rad0 = b.rad; Id = b.owner.abstractPhysicalObject.ID.number;
            Harm = b.owner is Creature c && !c.dead && c.abstractCreature.creatureTemplate.type != MoreSlugcats.MoreSlugcatsEnums.CreatureTemplateType.SlugNPC;
        }

        // 地形一改就清，旧边落点状态里引用的旧 NavCat 也一样
        private static readonly ConditionalWeakTable<Room, StrongBox<int>> edited = new ConditionalWeakTable<Room, StrongBox<int>>();
        internal static int Stamp(Room room) => edited.GetOrCreateValue(room).Value;
        internal static void Edited(Room room) => System.Threading.Interlocked.Increment(ref edited.GetOrCreateValue(room).Value);
        private StrongBox<int> stamp; private int fresh;
        internal NavCat Fresh()
        {
            int v = (stamp ?? (stamp = edited.GetOrCreateValue(Room))).Value;
            if (v != fresh) { Placed.Clear(); sight.Clear(); if (raw != null) lock (raw) settled = null; fresh = v; }
            return this;
        }

        // 算的途中地形改了就不留，免得旧值在清缓存之后才写进去
        internal T Keep<K, T>(System.Collections.Concurrent.ConcurrentDictionary<K, T> d, K k, Func<T> make)
        {
            Fresh();
            if (d.TryGetValue(k, out T v)) return v;
            int before = stamp.Value;
            v = make();
            d.TryAdd(k, v);
            if (stamp.Value != before) d.TryRemove(k, out _);
            return v;
        }

        internal NavCat(Player p, Room room = null)
        {
            Room = room ?? p.room;
            // 按职业常态身体建图、不按此刻饿瘦，免得存档状态一变图就过期
            SlugcatStats stats = new SlugcatStats(p.SlugCatClass, false);
            float weigh = stats.bodyWeightFac / Mathf.Max(0.01f, p.slugcatStats.bodyWeightFac);
            RunFac = stats.runspeedFac; PoleFac = stats.poleClimbSpeedFac; CorridorFac = stats.corridorClimbSpeedFac; LungsFac = stats.lungsFac;
            IsSlugpup = p.isSlugpup; ShortLink = p.isSlugpup && p.playerState.isPup; IsGourmand = p.isGourmand;
            StunSpeed = IsGourmand ? 40f : 35f; DieSpeed = IsGourmand ? 80f : 60f;
            Mass0 = p.bodyChunks[0].mass * weigh; Mass1 = p.bodyChunks[1].mass * weigh; Rad0 = p.bodyChunks[0].rad; Rad1 = p.bodyChunks[1].rad;
            Id = p.abstractCreature.ID.number;
            Mmf = ModManager.MMF; WallPounce = Mmf && CatRoute.Pounce;
            SwimFac = stats.swimForceFac; BoostForce = stats.swimBoostForce; BoostMin = stats.swimBoostMinAir; BoostCool = stats.swimBoostCooldown;
            BoostCost = Mmf && CatRoute.FreeSwim ? 0f : stats.swimBoostCost;
            raw = NavVines.Of(Room);
            if (Room.waterObject is Water water)
            {
                var sf = water.MainSurface;
                Tide = sf.waveAmplitude * (1f + sf.rollBackAmp * Mathf.Pow(1f - water.viscosity, 3f));
            }
            Falls = Room.updateList.OfType<WaterFall>().Select(w => (w.tilePos.x * 20f, (w.tilePos.x + w.width) * 20f, w.flow)).ToArray();
            NavWorms.Remember(Room);
        }

        internal bool Sees(IntVector2 a, IntVector2 b)
        {
            long k = ((long)(a.x & 0xFFFF) << 48) | ((long)(a.y & 0xFFFF) << 32) | ((long)(b.x & 0xFFFF) << 16) | (long)(b.y & 0xFFFF);
            return Keep(sight, k, () => Room.VisualContact(a, b));
        }
    }
}
