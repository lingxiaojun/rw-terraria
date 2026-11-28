using System;
using System.Collections.Generic;
using System.IO;

namespace RwTerraria.AutoTest
{
    // 联机测试的步骤：两个进程按同步目录里的文件对齐，传送到指定房间。
    internal static class SyncSteps
    {
        internal static void Register()
        {



            Steps.Register("warp", a =>
            {
                string room = a.Str("room", "");
                List<object> at = a.List("tile");
                RWCustom.IntVector2? tile = at.Count == 2 ? new RWCustom.IntVector2(Convert.ToInt32(at[0]), Convert.ToInt32(at[1])) : (RWCustom.IntVector2?)null;
                bool started = false;
                int t = 0;
                return () =>
                {
                    Player p = Runner.Player;
                    if (!started)
                    {
                        // 区域地图还在后台加载时开发者传送会拒绝
                        string err = a.Has("region")
                            ? Developer.DeveloperTravel.Go(p, a.Str("region", ""), room, tile, a.Str("boss", null))
                            : WorldSys.RoomWarp.Start(p, room, r => Developer.DeveloperTravel.Landing(r, tile));
                        if (err == null) started = true;
                        else if (++t > 1200) { Runner.Fail($"warp to {room}: {err}"); return true; }
                        return false;
                    }
                    if (p?.room?.abstractRoom.name == room && !p.inShortcut && !WorldSys.RoomWarp.Busy && !Developer.DeveloperTravel.Busy) { Runner.Write($"warp: in {room} after {t} ticks"); return true; }
                    if (++t > 6000) { Runner.Fail($"warp to {room}: never arrived"); return true; }
                    return false;
                };
            });
        }
    }
}
