using RwTerraria.Projectiles;

namespace RwTerraria.Items
{
    // 持续型弹幕与玩家使用状态的联动：弹幕消失时结束持续使用。
    internal sealed partial class ItemUser
    {
        private Proj _channelShot;

        internal void TrackChannel(Proj p)
        {
            if (_def != null && _def.Channel && p.Type == _def.Shoot) _channelShot = p;
        }

        internal void TryCancelChannel(Proj p)
        {
            if (p == _channelShot) _channel = false;
        }
    }
}
