using System.Collections.Generic;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Bosses.SiLizard
{
    // 指定目标的青蜥蜴跳：按沿途检查模型反解初速度，再交给原版 InitiateJump 蓄力起跳。
    internal static class CyanLeap
    {
        internal const float Gravity = 0.9f, Drag = 0.999f, MinPower = 14f, MaxPower = 50f;

        private static readonly IntVector2[] Tiles = new IntVector2[100];

        internal struct Plan
        {
            internal IntVector2 Start;
            internal Vector2 Vel, Arrive;
            internal int Ticks;
        }

        internal static IntVector2 StartTile(Lizard l) => l.room.GetTilePosition(l.bodyChunks[1].pos);

        /// <summary>第 n tick 经过相对起点 d 处的初速度（上面的离散模型的闭式解）。</summary>
        internal static Vector2 Launch(Vector2 d, int n)
        {
            double s = (1.0 - System.Math.Pow(Drag, n)) / (1.0 - Drag);
            return new Vector2((float)(d.x / s), (float)((d.y + Gravity / (1.0 - Drag) * (n - s)) / s));
        }

        internal static bool Solve(Room room, IntVector2 start, Vector2 goal, float reach, float maxSpeed, out Plan plan, int tries = 8)
        {
            plan = default;
            Vector2 from = room.MiddleOfTile(start), d = goal - from;
            var cands = new List<KeyValuePair<float, int>>();
            for (int n = Mathf.Max(4, Mathf.CeilToInt(d.magnitude / maxSpeed)); n <= 90; n += 2)
            {
                float sp = Launch(d, n).magnitude;
                if (sp <= maxSpeed) cands.Add(new KeyValuePair<float, int>(sp, n));
            }
            cands.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < cands.Count && i < tries; i++)
            {
                Vector2 v = Launch(d, cands[i].Value);
                int t = Trace(room, from, v, goal, reach, cands[i].Value + 4, out Vector2 arrive);
                if (t < 0) continue;
                plan = new Plan { Start = start, Vel = v, Ticks = t, Arrive = arrive };
                return true;
            }
            return false;
        }

        // 到 goal 的 reach 以内返回所用 tick（之后撞到什么不管），途中不通或超时返回 -1；arrive 为最后一段的方向
        private static int Trace(Room room, Vector2 pos, Vector2 vel, Vector2 goal, float reach, int maxTicks, out Vector2 arrive)
        {
            arrive = vel.normalized;
            for (int t = 1; t <= maxTicks; t++)
            {
                Vector2 last = pos;
                pos += vel;
                vel *= Drag;
                vel.y -= Gravity;
                arrive = (pos - last).normalized;
                int n = SharedPhysics.RayTracedTilesArray(last, pos, Tiles);
                if (n >= Tiles.Length) return -1;
                Vector2 side = Projectiles.Geom.Perp(last - pos) * Custom.LerpMap(t, 5f, 20f, 10f, 20f);
                for (int i = 0; i < n; i++)
                {
                    IntVector2 c = Tiles[i];
                    if (c.y < 0 || c.y < room.defaultWaterLevel || room.GetTile(c).Solid || room.aimap.getAItile(c.x, c.y).narrowSpace) return -1;
                    Vector2 m = room.MiddleOfTile(c);
                    if (Custom.DistLess(m, goal, reach)) return t;
                    if (room.GetTile(m + side).Solid || room.GetTile(m - side).Solid) return -1;
                }
                if (Custom.DistLess(pos, goal, reach)) return t;
            }
            return -1;
        }

        /// <summary>按计划交给原版蓄力起跳；goal 为落点格。蓄力至少 tell tick；chain 为假时不留连跳（落点在半空时）。返回发动用的 JumpFinder。</summary>
        internal static LizardJumpModule.JumpFinder Start(Lizard l, Plan plan, IntVector2 goal, bool landing, bool chain, int tell)
        {
            LizardJumpModule jm = l.jumpModule;
            Room room = l.room;
            PathFinder.PathingCell cell = l.AI.pathFinder.PathingCellAtWorldCoordinate(room.GetWorldCoordinate(goal));
            if (jm == null || cell == null || cell == l.AI.pathFinder.fallbackPathingCell) return null;
            var f = new LizardJumpModule.JumpFinder(room, jm, plan.Start, false);
            f.bestJump = Instruction(room, plan, cell, landing);
            jm.InitiateJump(f, false);
            if (jm.actOnJump != f) return null;
            l.timeToRemainInAnimation = Mathf.Max(l.timeToRemainInAnimation, tell);
            if (!chain) foreach (LizardJumpModule.JumpFinder c in jm.jumpFinders) c.Destroy();
            return f;
        }

        internal static void Retarget(Lizard l, LizardJumpModule.JumpFinder f, Plan plan, IntVector2 goal, bool landing)
        {
            PathFinder.PathingCell cell = l.AI.pathFinder.PathingCellAtWorldCoordinate(l.room.GetWorldCoordinate(goal));
            if (cell == null || cell == l.AI.pathFinder.fallbackPathingCell) return;
            float power = f.bestJump.power;
            f.bestJump = Instruction(l.room, plan, cell, landing);
            f.bestJump.power = power;
            l.loungeDir = plan.Vel.normalized;
        }

        // 力度按原版初速 Lerp(14, 50, power) 反推；grabWhenLanding 同原版：落点沿来向前方 20 px、侧 15 px 处不实心时抓住
        private static LizardJumpModule.JumpFinder.JumpInstruction Instruction(Room room, Plan plan, PathFinder.PathingCell cell, bool landing)
        {
            var j = new LizardJumpModule.JumpFinder.JumpInstruction(room.MiddleOfTile(plan.Start), plan.Vel, Mathf.InverseLerp(MinPower, MaxPower, plan.Vel.magnitude));
            j.goalCell = cell;
            j.tick = plan.Ticks;
            Vector2 at = room.MiddleOfTile(cell.worldCoordinate);
            j.grabWhenLanding = landing && !room.GetTile(at + Projectiles.Geom.Perp(plan.Arrive) * 15f + plan.Arrive * 20f).Solid;
            return j;
        }
    }
}
