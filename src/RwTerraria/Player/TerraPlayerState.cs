using System.Runtime.CompilerServices;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal enum TerraPose { Idle, Walk, Jump, Fall, Climb, WallSlide }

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
        private static readonly ConditionalWeakTable<Player, TerraPlayerState> Table = new ConditionalWeakTable<Player, TerraPlayerState>();

        internal static TerraPlayerState For(Player p) => Table.GetValue(p, x => new TerraPlayerState());

        /// <summary>碰撞箱底边中点。</summary>
        internal Vector2 Feet, LastFeet;
        internal Vector2 Vel;
        internal int Direction = 1;
        internal bool Grounded;
        /// <summary>-1 为重力反转。</summary>
        internal int GravDir = 1;
        internal TerraPose Pose;
        internal bool RopeSide;
        /// <summary>累计水平行走距离（px），驱动腿部帧。</summary>
        internal float WalkDistance;
        /// <summary>绘制偏移（px，y 向上）：上下台阶时位置瞬移，画面按此逐帧追上。</summary>
        internal float StepOffsetY;
        internal int SwimTime;
        internal int BodyFrame;
        /// <summary>移动层已接管，FromBodyChunks 不覆盖。</summary>
        internal bool DrivenByTerraMovement;

        // 物品使用层写，画面层读
        /// <summary>0 为没在用。</summary>
        internal int UseItemType;
        internal int UseStyle, ItemAnimation, ItemAnimationMax;
        /// <summary>手持物品握点，相对碰撞箱左上角的泰拉 px（y 向下）。</summary>
        internal Vector2 ItemLocation;
        /// <summary>弧度，屏幕顺时针为正。</summary>
        internal float ItemRotation;
        internal CompositeArm FrontArm, BackArm;
        internal bool LockDirection;
        /// <summary>短剑刺击：位置为相对碰撞箱中心的泰拉 px；StabType 0 为无。</summary>
        internal int StabType, StabDirection;
        internal Vector2 StabOffset;
        internal float StabRotation, StabOpacity;
        /// <summary>举盾与招架窗口帧数（0 为不在窗口）。</summary>
        internal bool ShieldRaised;
        internal int ShieldParryTimeLeft;
        internal int CentiPlates;

        // 移动层写：翅膀动画帧、泰拉 miscCounter（0..299）
        internal int WingFrame, MiscCounter;

        // 移动层写：坐骑号（-1 为没骑）与贴图帧、碰撞箱加高与玩家坐高（泰拉 px）
        internal int MountType = -1, MountFrame, MountFrameExtra, HeightBoost, MountOffset;

        // 移动层写：dashDelay（< 0 冲刺中）与 eocDash，画面层据此画冲刺残影
        internal int DashDelay, EocDash;

        internal bool Crawling => MountType == MountDef.Rat;
        /// <summary>碰撞箱宽、高（泰拉 px），骑乘时高含坐骑加高。</summary>
        internal int Width => Crawling ? MountDef.CrawlSize : Core.TerraScale.PlayerW;
        internal int Height => Crawling ? MountDef.CrawlSize : Core.TerraScale.PlayerH + HeightBoost;
        /// <summary>碰撞箱宽、高（房间 px）。</summary>
        internal float HitboxW => Width * Core.TerraScale.Px;
        internal float HitboxH => Height * Core.TerraScale.Px;
        internal float BodyH => Core.TerraScale.PlayerH * Core.TerraScale.Px;
        /// <summary>玩家身体（20×42 框）底边中点：骑乘时比碰撞箱底边高出坐高，匍匐时见 MountDef.CrawlBodyOffset。</summary>
        internal Vector2 BodyFeet => Feet + new Vector2(0f, MountOffset * Core.TerraScale.Px);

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
