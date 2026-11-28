using System;
using RwTerraria.Tribes;
using RWCustom;
using UnityEngine;

// throwcal 房 职业 摆法...：每种摆法朝左右各投一次矛，逐拍比 CatThrow 推的和原版实际的矛位置
// 摆法：节点名（摆成标准姿势）或 x,y（从这格落下）；后缀 :拍数 先按投的方向走这么多拍，:下 一直按着下。扎住、撞墙那拍不算偏差。
static class ThrowCal
{
    static string S(Vector2 v) => $"{v.x:0.0},{v.y:0.0}";

    internal static void Go(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), a[2]);
        Run.NoCreatures();
        Player c = Sim.cat; Room room = Sim.room;
        int bad = 0, all = 0;
        Console.WriteLine($"房 重力{room.gravity} 特效[{string.Join(" ", room.roomSettings.effects.ConvertAll(e => e.type + ":" + e.amount))}]");
        for (int i = 3; i < a.Length; i++)
            foreach (int dir in new[] { -1, 1 })
            {
                string[] f = a[i].Split(':');
                int hold = f.Length > 1 && int.TryParse(f[1], out int h) ? h : 0, y = Array.IndexOf(f, "下") > 0 ? -1 : 0;
                if (char.IsDigit(f[0][0])) { var xy = f[0].Split(','); Vector2 at = room.MiddleOfTile(int.Parse(xy[0]), int.Parse(xy[1])); foreach (BodyChunk ch in c.bodyChunks) { ch.pos = ch.lastPos = at; ch.vel = Vector2.zero; } }
                else Sim.Put(c, f[0]);
                for (int t = 0; t < 20; t++) Sim.Keys(0, y, false);
                for (int t = 0; t < hold; t++) Sim.Keys(dir, y, false);
                if (c.room == null || c.inShortcut) { Console.WriteLine($"投 {f[0]} 键{dir} 猫进了管道，跳过"); continue; }
                var spear = new AbstractSpear(room.world, null, room.GetWorldCoordinate(c.mainBodyChunk.pos), Run.game.GetNewID(), false);
                room.abstractRoom.AddEntity(spear); spear.RealizeInRoom();
                var s = (Spear)spear.realizedObject;
                c.SlugcatGrab(s, 0);
                c.input[0].x = dir; c.input[0].y = y;
                var kit = CatThrow.Kit.Of(c, true, s); var body = CatThrow.Body.Of(c);
                CatThrow.Shot? guess = CatThrow.Start(room, kit, body, dir);
                string pose = $"{f[0]}{(hold > 0 ? $" 走{hold}" : "")}{(y < 0 ? " 下" : "")} 键{dir} {c.bodyMode}/{c.animation} 头{S(body.Head)} 臀{S(body.Hips)} 速{S(body.Vel)}";
                c.ThrowObject(0, false);
                if (s.mode != Weapon.Mode.Thrown) { Console.WriteLine($"投 {pose} 原版没投出 估{(guess == null ? "不投" : "投")}"); all++; if (guess != null) bad++; Clean(s); continue; }
                if (!(guess is CatThrow.Shot g)) { Console.WriteLine($"投 {pose} 估不投 原版投了"); all++; bad++; Clean(s); continue; }
                Vector2 pos = g.Pos, vel = g.Vel; float worst = 0f; int t1 = 0, gone = -1; IntVector2 went = s.throwDir;
                string start = $"向{g.Dir.x};{g.Dir.y}/{s.throwDir.x};{s.throwDir.y} 位{S(g.Pos)}/{S(s.firstChunk.pos)} 速{S(g.Vel)}/{S(s.firstChunk.vel)}";
                for (; t1 < 40 && s.mode == Weapon.Mode.Thrown; t1++)
                {
                    if (gone < 0 && (vel.magnitude < g.Exit || g.Frames >= 0 && t1 + 1 >= g.Frames)) gone = t1 + 1;
                    Sim.Keys(t1 < 4 ? dir : 0, y, false);   // 同 CatBrain.HoldAfterThrow，免得 changeDirCounter 把矛掉头
                    CatThrow.Step(room, ref pos, ref vel, g.Lift);
                    if (s.mode == Weapon.Mode.Thrown && s.firstChunk.ContactPoint.x == 0 && s.firstChunk.ContactPoint.y == 0) worst = Mathf.Max(worst, Vector2.Distance(pos, s.firstChunk.pos));
                    if (Environment.GetEnvironmentVariable("TCDBG") == "1") Console.WriteLine($"  拍{t1 + 1} 估{S(pos)} {S(vel)} 实{S(s.firstChunk.pos)} {S(s.firstChunk.vel)} {s.mode} 触{s.firstChunk.ContactPoint} 水{room.FloatWaterLevel(s.firstChunk.pos):0.0}");
                }
                bool ok = g.Dir.x == went.x && g.Dir.y == went.y && worst < 2f;
                all++; if (!ok) bad++;
                Console.WriteLine($"投 {(ok ? "符" : g.Dir.x != dir ? "不符(键与姿势方向相反，部族不这样投)" : "不符")} {pose} {start} 飞{t1}拍(估失速{(gone < 0 ? "-" : gone.ToString())}拍) 最大偏{worst:0.0}");
                Clean(s);
            }
        Console.WriteLine($"THROWCAL 共{all} 不符{bad}（含键与姿势方向相反的）");
    }

    static void Clean(Spear s) { s.room?.RemoveObject(s); s.Destroy(); s.abstractPhysicalObject.Destroy(); }
}
