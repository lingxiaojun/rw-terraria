using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal enum TerraPose { Idle, Walk, Jump, Fall, Climb, WallSlide, Sit }

    /// <summary>值为合成臂帧所在行。</summary>
    internal enum ArmStretch { Full, ThreeQuarters, Quarter, None }

    /// <summary>启用时手臂用伸展帧，绕肩旋转（弧度，屏幕顺时针为正，已含朝向）。</summary>
    internal struct CompositeArm
    {
        internal bool Enabled;
        internal ArmStretch Stretch;
        internal float Rotation;

        internal CompositeArm(ArmStretch stretch, float rotation)
        {
            Enabled = true;
            Stretch = stretch;
            Rotation = rotation;
        }
    }

    // 移动层写、画面层读。坐标为房间 px（y 向上），速度为雨世界 px/tick；移动层未接管时由 FromBodyChunks 推出近似值。
    internal sealed class TerraPlayerState
    {
        private static readonly GameTable<Player, TerraPlayerState> Table = new GameTable<Player, TerraPlayerState>();

        internal static TerraPlayerState For(Player p) => Table.GetValue(p, x => new TerraPlayerState());

        internal Vector2 Feet, LastFeet;
        internal Vector2 Vel;
        internal int Direction = 1;
        internal bool Grounded;
        /// <summary>-1 为重力反转。</summary>
        internal int GravDir = 1;
        internal TerraPose Pose;
        internal bool RopeSide;
        internal float WalkDistance;
        /// <summary>绘制偏移（px，y 向上）：上下台阶时位置瞬移，画面按此逐帧追上。</summary>
        internal float StepOffsetY;
        internal int SwimTime;
        internal int BodyFrame;
        /// <summary>移动层已接管，FromBodyChunks 不覆盖。</summary>
        internal bool DrivenByTerraMovement;

        internal int UseItemType;
        internal int UseStyle, ItemAnimation, ItemAnimationMax;
        /// <summary>手持物品握点，相对碰撞箱左上角的泰拉 px（y 向下）。</summary>
        internal Vector2 ItemLocation;
        /// <summary>弧度，屏幕顺时针为正。</summary>
        internal float ItemRotation;
        internal CompositeArm FrontArm, BackArm;
        internal bool LockDirection;
        /// <summary>短剑刺击：StabType 为刺出的物品（0 为无），位置为相对碰撞箱中心的泰拉 px。</summary>
        internal int StabType, StabDirection;
        internal Vector2 StabOffset;
        internal float StabRotation, StabOpacity;
        internal bool ShieldRaised;
        internal int ShieldParryTimeLeft;
        internal int CentiPlates;
        internal float CentiCharge;
        internal int Hunters, WhiskerTwitch;
        internal Vector2 HunterA, HunterB;
        internal float HunterHeat;
        /// <summary>喷射靴脚跟火焰剩余的拍数与喷口朝向（身体帧坐标：+x 朝前、+y 朝下）。</summary>
        internal int GasFlame;
        internal Vector2 GasExhaust;
        internal bool CapeGlide, SandStorm;
        internal bool EchoEyes;
        /// <summary>骑生物时整身绕脚底顺时针转的角度（度）。</summary>
        internal float Tilt;

        internal int WingFrame, MiscCounter;

        internal bool Crawling;

        // 泰拉 px，y 向下。
        internal Vector2 SeatOffset;
        internal int SeatTorso;

        internal int Width => Crawling ? TerraBody.CrawlSize : Core.TerraScale.PlayerW;
        internal int Height => Crawling ? TerraBody.CrawlSize : Core.TerraScale.PlayerH;
        internal float HitboxW => Width * Core.TerraScale.Px;
        internal float HitboxH => Height * Core.TerraScale.Px;
        internal float BodyH => Core.TerraScale.PlayerH * Core.TerraScale.Px;
        internal int BodyOffset => Crawling ? TerraBody.CrawlBodyOffset : 0;
        internal Vector2 BodyFeet => Feet + new Vector2(0f, BodyOffset * Core.TerraScale.Px);

        internal void FromBodyChunks(Player p)
        {
            if (DrivenByTerraMovement) return;
            BodyChunk low = p.bodyChunks[1];
            LastFeet = Feet;
            Feet = new Vector2(p.mainBodyChunk.pos.x, low.pos.y - low.rad);
            Vel = p.mainBodyChunk.vel;
            if (Mathf.Abs(Vel.x) > 0.3f) Direction = Vel.x > 0 ? 1 : -1;
            Grounded = low.contactPoint.y < 0;
            WalkDistance += Grounded ? Mathf.Abs(Vel.x) : 0f;
            Pose = !Grounded ? (Vel.y > 0 ? TerraPose.Jump : TerraPose.Fall)
                : Mathf.Abs(Vel.x) > 0.5f ? TerraPose.Walk : TerraPose.Idle;
        }
    }
}
