using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 匍匐的自动测试步骤：断言姿态、走到某处、尝试用物品、按键移动、进出管道。
    internal static class CrawlSteps
    {
        private static Player P => Runner.Player;

        internal static void Register()
        {

            // terrainEdit rect|cells [place]：把雨世界格矩形 rect [x0,y0,x1,y1]（或小格矩形 cells）内的小格全部放实心（place）或挖空，不看保护
            Steps.Register("terrainEdit", a =>
            {
                bool fine = a.Has("cells");
                List<object> r = a.List(fine ? "cells" : "rect");
                int x0 = Convert.ToInt32(r[0]), y0 = Convert.ToInt32(r[1]), x1 = Convert.ToInt32(r[2]), y1 = Convert.ToInt32(r[3]);
                WorldSys.FineGrid g = WorldSys.FineGrid.For(Runner.Room);
                bool place = a.Bool("place");
                int n = 0;
                int k = fine ? 1 : 2, e = fine ? 0 : 1;
                for (int sx = x0 * k; sx <= x1 * k + e; sx++)
                    for (int sy = y0 * k; sy <= y1 * k + e; sy++)
                        if (g.Force(sx, sy, place) == WorldSys.EditResult.Changed) n++;
                Runner.Write($"terrainEdit {(place ? "place" : "dig")} {(fine ? "cells" : "tiles")} ({x0},{y0})-({x1},{y1}): {n} cells changed");
                return () => true;
            });

        }
    }
}
