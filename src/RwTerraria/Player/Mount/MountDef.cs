using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 一种坐骑：数值取原版数据，贴图路径取 base/items/mounts.json。
    /// 没有导出数据的坐骑不存在；没有贴图的照常可骑，只是不画。
    /// </summary>
    internal sealed class MountDef
    {
        internal struct Frames
        {
            internal int Start, Count, Delay;
            internal bool Contains(int f) => f >= Start && f < Start + Count;
        }

        internal int Type, Buff;
        internal int HeightBoost, FlightTimeMax, FatigueMax, JumpHeight, ExtraFall, WalkingGraceTimeMax, SpawnDust;
        internal float RunSpeed, DashSpeed, SwimSpeed, Acceleration, JumpSpeed, FallDamage;
        internal bool UsesHover, ConstantJump, BlockExtraJumps, CanUseWings, DismountsOnItemUse;
        internal int[] PlayerYOffsets;
        internal int XOffset, YOffset, BodyFrame, TotalFrames;
        internal Frames Standing, Running, Flying, InAir, Idle, Swim, Dashing;
        internal bool IdleLoop;
        internal bool CanUseHooks, CanDash, Cart, OverridesBodyFrames = true, OverridesLegFrames = true;
        internal bool HidesPlayer, DontHoldItems;
        internal readonly string[] Textures = new string[4];

        /// <summary>老鼠（泰拉 55）只借给匍匐用；匍匐碰撞箱另定。</summary>
        internal const int Rat = 55, CrawlSize = 14;
        /// <summary>匍匐时 20×42 身体框比碰撞箱底边高出的泰拉 px（负即低于地面），使框中心落在躺着的身体中线（离地 10）上，物品位置随之以躺着的身体为中心。</summary>
        internal const int CrawlBodyOffset = -11;

        internal bool Slime => Type == 3;

        internal int DrawFrame(int layer, int frame, int frameExtra)
        {
            if (Type == 5) return layer == 0 ? frame : layer == 1 ? frameExtra : 0;
            return frame;
        }

        private static Dictionary<int, MountDef> _all;
        private static Dictionary<int, MountDef> _byBuff;

        internal static MountDef Get(int type)
        {
            EnsureLoaded();
            return _all.TryGetValue(type, out MountDef d) ? d : null;
        }

        internal static MountDef ForBuff(int buff)
        {
            EnsureLoaded();
            return _byBuff.TryGetValue(buff, out MountDef d) ? d : null;
        }

        private static void EnsureLoaded()
        {
            if (_all != null) return;
            _all = new Dictionary<int, MountDef>();
            _byBuff = new Dictionary<int, MountDef>();
            List<object> rows = VanillaData.List("mounts");
            if (rows == null) { Log.Warn("MountDef: no mounts in vanilla data"); return; }
            Dictionary<string, object> sets = VanillaData.Dict("mountSets");
            Dictionary<string, object> art = ContentDb.Read("base/items/mounts.json") ?? new Dictionary<string, object>();
            foreach (object o in rows)
            {
                var r = (Dictionary<string, object>)o;
                var d = new MountDef
                {
                    Type = VanillaData.Int(r, "id"),
                    Buff = VanillaData.Int(r, "buff"),
                    HeightBoost = VanillaData.Int(r, "heightBoost"),
                    FlightTimeMax = VanillaData.Int(r, "flightTimeMax"),
                    FatigueMax = VanillaData.Int(r, "fatigueMax"),
                    JumpHeight = VanillaData.Int(r, "jumpHeight"),
                    ExtraFall = VanillaData.Int(r, "extraFall"),
                    WalkingGraceTimeMax = VanillaData.Int(r, "walkingGraceTimeMax"),
                    SpawnDust = VanillaData.Int(r, "spawnDust"),
                    RunSpeed = VanillaData.Float(r, "runSpeed"),
                    DashSpeed = VanillaData.Float(r, "dashSpeed"),
                    SwimSpeed = VanillaData.Float(r, "swimSpeed"),
                    Acceleration = VanillaData.Float(r, "acceleration"),
                    JumpSpeed = VanillaData.Float(r, "jumpSpeed"),
                    FallDamage = VanillaData.Float(r, "fallDamage"),
                    UsesHover = VanillaData.Bool(r, "usesHover"),
                    ConstantJump = VanillaData.Bool(r, "constantJump"),
                    BlockExtraJumps = VanillaData.Bool(r, "blockExtraJumps"),
                    CanUseWings = VanillaData.Bool(r, "CanUseWings"),
                    DismountsOnItemUse = VanillaData.Bool(r, "dismountsOnItemUse"),
                    PlayerYOffsets = VanillaData.Ints(r.TryGetValue("playerYOffsets", out object y) ? y : null) ?? new int[0],
                    XOffset = VanillaData.Int(r, "xOffset"),
                    YOffset = VanillaData.Int(r, "yOffset"),
                    BodyFrame = VanillaData.Int(r, "bodyFrame"),
                    TotalFrames = VanillaData.Int(r, "totalFrames"),
                    Standing = ReadFrames(r, "standing"),
                    Running = ReadFrames(r, "running"),
                    Flying = ReadFrames(r, "flying"),
                    InAir = ReadFrames(r, "inAir"),
                    Idle = ReadFrames(r, "idle"),
                    Swim = ReadFrames(r, "swim"),
                    Dashing = ReadFrames(r, "dashing"),
                    IdleLoop = VanillaData.Bool(r, "idleFrameLoop"),
                };
                d.CanUseHooks = InSet(sets, "CanUseHooks", d.Type);
                d.CanDash = InSet(sets, "CanDash", d.Type);
                d.Cart = InSet(sets, "Cart", d.Type);
                d.OverridesBodyFrames = !InSet(sets, "DoesNotOverrideBodyFrames", d.Type);
                d.OverridesLegFrames = !InSet(sets, "DoesNotOverrideLegFrames", d.Type);
                d.HidesPlayer = InSet(sets, "PlayerIsHidden", d.Type);
                d.DontHoldItems = InSet(sets, "DontHoldItems", d.Type) && d.Type != Rat;
                Dictionary<string, object> a = ContentDb.Obj(art, d.Type.ToString());
                string[] keys = { "back", "backExtra", "front", "frontExtra" };
                for (int i = 0; i < keys.Length; i++) d.Textures[i] = ContentDb.Str(a, keys[i]);
                _all[d.Type] = d;
                if (d.Buff > 0 && d.Type != Rat) _byBuff[d.Buff] = d;
            }
            Log.Info($"MountDef: {_all.Count} mounts");
        }

        private static Frames ReadFrames(Dictionary<string, object> r, string name) => new Frames
        {
            Start = VanillaData.Int(r, name + "FrameStart"),
            Count = VanillaData.Int(r, name + "FrameCount"),
            Delay = VanillaData.Int(r, name + "FrameDelay"),
        };

        private static bool InSet(Dictionary<string, object> sets, string name, int type)
        {
            if (sets == null || !sets.TryGetValue(name, out object v) || !(v is List<object> l)) return false;
            foreach (object o in l) if (System.Convert.ToInt32(o) == type) return true;
            return false;
        }
    }
}
