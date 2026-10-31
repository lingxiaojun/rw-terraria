using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 拴着玩家的弹幕（鱼叉）要的玩家状态。
    internal sealed partial class ItemUser
    {
        internal bool HoldingShooterOf(int projType)
        {
            ItemDef d = (_inv ?? PlayerInventory.For(_p)).Held?.Def;
            return d != null && d.Shoot == projType;
        }

        internal void FaceProjectile(Vector2 projCenter, int projAlpha, int projType, float minSpeed = 0f)
        {
            if (projAlpha > 0 || !HoldingShooterOf(projType)) return;
            Vector2 d = Center - projCenter;
            if (minSpeed > 0f && Mathf.Abs(d.x) + Mathf.Abs(d.y) <= minSpeed) return;
            int n = projCenter.x < Center.x ? 1 : -1;
            _itemRotation = Mathf.Atan2(d.y * n, d.x * n);
        }
    }
}
