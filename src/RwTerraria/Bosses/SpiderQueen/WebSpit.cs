using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Bosses.SpiderQueen
{
    // 吐网（泰拉弹幕 472，黑隐士的蛛网）：命中玩家即网住（减益 149）webbed 秒；撞到地形时在落点铺一片临时蛛网。
    // 参数取发射者的怪数据 web（HostileSource 为 "键 怪id"）。
    [ProjTypes(472)]
    internal sealed class WebSpit : ProjType
    {
        private const int Webbed = 149;

        private static Dictionary<string, object> Data(Proj p)
        {
            string src = p.HostileSource ?? "";
            int sp = src.LastIndexOf(' ');
            return ContentDb.Obj(Combat.MonsterDefs.Get(sp >= 0 ? src.Substring(sp + 1) : src)?.Raw, "web");
        }

        internal override void OnHitPlayer(Proj p, Player pl)
        {
            float[] t = ContentDb.Floats(Data(p), "webbed");
            float sec = t.Length >= 2 ? Random.Range(t[0], t[1]) : Random.Range(0.5f, 2.5f);
            PlayerSys.PlayerBuffs.For(pl).Add(Webbed, Mathf.RoundToInt(sec * 60f));
        }

        internal override bool? OnTileCollide(Proj p, Vector2 lastVelocity)
        {
            Dictionary<string, object> d = Data(p);
            int[] size = ContentDb.Ints(d, "patch");
            if (p.Room != null && size.Length >= 2)
            {
                float roomH = WorldSys.FineGrid.For(p.Room).Height * 10f;
                Vector2 at = TerraScale.ToRoom(p.Center - lastVelocity.normalized * 8f, roomH);
                WorldSys.Cobwebs.AddTemporary(p.Room, Mathf.FloorToInt(at.x / 10f), Mathf.FloorToInt(at.y / 10f), size[0], size[1], Boss.Ticks(ContentDb.Float(d, "patchLife", 8f)));
            }
            return null;
        }
    }
}
