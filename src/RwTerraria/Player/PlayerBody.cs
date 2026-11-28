using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>玩家在泰拉坐标系（y 向下，原点房间左上角）里的身体框：取玩家位置的唯一读口。</summary>
    internal sealed class PlayerBody
    {
        private static readonly GameTable<Player, PlayerBody> Table = new GameTable<Player, PlayerBody>();

        internal static PlayerBody For(Player p) => Table.GetValue(p, x => new PlayerBody(x));

        private readonly Player _p;
        private PlayerBody(Player p) => _p = p;

        /// <summary>身体框（20×42）左上角；匍匐时为虚框，判定相交用 Hitbox。</summary>
        internal Vector2 TopLeft { get; set; }

        internal float RoomH { get; set; }

        internal Rect Hitbox
        {
            get
            {
                TerraPlayerState s = TerraPlayerState.For(_p);
                return new Rect(TopLeft.x + (TerraScale.PlayerW - s.Width) * 0.5f, TopLeft.y + TerraScale.PlayerH + s.BodyOffset - s.Height, s.Width, s.Height);
            }
        }

        internal Rect Body => TerraPlayerState.For(_p).Crawling ? Hitbox : new Rect(TopLeft.x, TopLeft.y, TerraScale.PlayerW, TerraScale.PlayerH);

        internal Vector2 Center => Body.center;

        internal Vector2 Velocity => TerraBody.Of(_p)?.Velocity ?? Vector2.zero;

        internal Vector2 ToRoom(Vector2 t) => TerraScale.ToRoom(t, RoomH);
        internal Vector2 ToTerra(Vector2 r) => TerraScale.ToTerra(r, RoomH);
    }
}
