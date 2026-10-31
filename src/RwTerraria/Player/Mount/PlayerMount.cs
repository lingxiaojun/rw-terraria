using System.Runtime.CompilerServices;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 玩家当前骑的坐骑：骑乘状态即增益（有增益就骑、没了就下，不计时不存档），这里管状态与动画帧，碰撞箱与移动部分在 TerraBody。
    /// 匍匐也记在这里（Def 为老鼠）以沿用坐骑的限制，但不靠增益、不画坐骑，只经 EnterCrawl / LeaveCrawl 切换。
    /// </summary>
    internal sealed class PlayerMount
    {
        internal const int StateStanding = 0, StateRunning = 1, StateInAir = 2, StateFlying = 3, StateSwimming = 4, StateDashing = 5;
        private const int Bee = 5;

        private static readonly ConditionalWeakTable<Player, PlayerMount> Table = new ConditionalWeakTable<Player, PlayerMount>();

        internal static PlayerMount For(Player p) => Table.GetValue(p, x => new PlayerMount(x));

        private readonly Player _p;
        private int _frame, _frameState, _idleTime, _idleTimeNext, _flyTime, _walkingGraceTimeLeft, _frameExtra;
        private float _frameCounter, _frameExtraCounter;
        // 疲劳不随上下坐骑清零，只在落地时恢复；上限随坐骑
        private float _fatigue, _fatigueMax;

        private PlayerMount(Player p) => _p = p;

        internal MountDef Def { get; private set; }
        internal int Frame => _frame;
        internal int FrameExtra => _frameExtra;
        internal int FrameState => _frameState;
        internal int FlyTime => _flyTime;
        internal int RunningGraceTime => _walkingGraceTimeLeft;

        internal bool Crawling => Def != null && Def.Type == MountDef.Rat;

        internal int PlayerOffset => Def != null && _frame < Def.TotalFrames && _frame < Def.PlayerYOffsets.Length ? Def.PlayerYOffsets[_frame] : 0;

        internal void Mount(MountDef d)
        {
            if (d == null || d == Def || Crawling || d.Type == Bee && TerraBody.Of(_p)?.Wet == true) return;
            if (Def != null) PlayerBuffs.For(_p).Remove(Def.Buff);
            Def = d;
            _flyTime = 0;
            _fatigueMax = d.FatigueMax;
            PlayerBuffs.For(_p).Add(d.Buff, 3600);
            AutoTest.Runner.Trace($"mount {d.Type} (buff {d.Buff})");
        }

        internal void Dismount(string why)
        {
            if (Def == null || Crawling) return;
            PlayerBuffs.For(_p).Remove(Def.Buff);
            AutoTest.Runner.Trace($"dismount {Def.Type}: {why}");
            Def = null;
            ResetAnimation();
        }

        internal void EnterCrawl()
        {
            if (Crawling) return;
            Dismount("crawl");
            Def = MountDef.Get(MountDef.Rat);
            ResetAnimation();
            AutoTest.Runner.Trace("crawl: on");
        }

        internal void LeaveCrawl()
        {
            if (!Crawling) return;
            Def = null;
            ResetAnimation();
            AutoTest.Runner.Trace("crawl: off");
        }

        private void ResetAnimation()
        {
            _frame = _frameState = _idleTime = _idleTimeNext = _flyTime = _walkingGraceTimeLeft = _frameExtra = 0;
            _frameCounter = _frameExtraCounter = 0f;
            _fatigueMax = Def?.FatigueMax ?? 0f;
        }

        internal void Update()
        {
            if (_p.dead || PlayerHealth.For(_p).Dead) { LeaveCrawl(); Dismount("dead"); return; }
            if (Crawling) return;
            if (_p.Sleeping) { Dismount("sleeping"); return; }
            PlayerStats st = PlayerStats.Of(_p);
            if (Def != null && st.CCed) { Dismount("crowd control"); return; }
            MountDef want = null;
            foreach (PlayerBuffs.Buff b in PlayerBuffs.For(_p).Active)
            {
                MountDef m = MountDef.ForBuff(b.Type);
                if (m != null) want = m;
            }
            if (want != null) Mount(want);
            else Dismount("buff gone");
        }


        internal static bool CanUseItem(Player p, VanillaDataSys.ItemDef d)
        {
            MountDef m = MountDef.Get(d.MountType);
            return m != null && m.Type != MountDef.Rat && (TerraBody.Of(p)?.CanMount(m) ?? false);
        }

        internal static void UseItem(Player p, VanillaDataSys.ItemDef d)
        {
            AutoTest.Runner.Trace($"mount item {d.Type} used (riding {For(p).Def?.Type ?? -1})");
            For(p).Mount(MountDef.Get(d.MountType));
        }

        internal static void TryEarlyDismount(Player p)
        {
            PlayerMount pm = For(p);
            if (pm.Def != null && pm.Def.DismountsOnItemUse && !pm.Crawling) pm.Dismount("item use");
        }

        internal static void QuickMount(Player p)
        {
            PlayerMount pm = For(p);
            if (pm.Def != null)
            {
                pm.Dismount("quick mount");
                return;
            }
            PlayerStats st = PlayerStats.Of(p);
            if (p.dead || PlayerHealth.For(p).Dead || st.CCed || !st.CanUseItems) return;
            VanillaDataSys.ItemDef item = QuickMountItem(Items.PlayerInventory.For(p))?.Def;
            MountDef m = MountDef.Get(item?.MountType ?? -1);
            if (m == null || !(TerraBody.Of(p)?.CanMount(m) ?? false)) return;
            if (m.DismountsOnItemUse && Core.TerraInput.IsHeld(Core.TerraAction.UseItem)) return;
            pm.Mount(m);
            if (pm.Def == m && item.UseSound != null) PlayerSound.AtCenter(p, item.UseSound);
        }

        internal static Items.ItemStack QuickMountItem(Items.PlayerInventory inv)
        {
            Items.ItemStack s = inv.MountItem;
            if (Items.PlayerInventory.IsMountItem(s?.Def)) return s;
            for (int i = 0; i < Items.PlayerInventory.TotalSlots; i++)
                if (Items.PlayerInventory.IsMountItem(inv.Slots[i]?.Def)) return inv.Slots[i];
            return null;
        }


        internal float RunSpeed
        {
            get
            {
                if (Def.Type == 5 && _frameState == StateInAir) return Def.RunSpeed + 4f * (1f - _fatigue / _fatigueMax);
                return Def.RunSpeed;
            }
        }

        internal bool CanFly => Def != null && Def.FlightTimeMax != 0;

        /// <summary>悬停类坐骑不走 Flight，由 Hover 每帧接管竖直速度。</summary>
        internal bool CanHover => Def != null && Def.UsesHover;

        internal bool HoverState => _frameState == StateInAir || _frameState == StateSwimming;

        internal float FatigueRatio => _fatigue / _fatigueMax;

        internal bool SpendHover(float rate)
        {
            if (_flyTime > 0) _flyTime--;
            else if (_fatigue < _fatigueMax) _fatigue += rate;
            else return false;
            return true;
        }

        internal void FatigueRecovery() => _fatigue = _fatigue > 2f ? _fatigue - 2f : 0f;

        internal bool Flight()
        {
            if (_flyTime <= 0) return false;
            _flyTime--;
            return true;
        }

        internal void ResetFlightTime() => _flyTime = Def != null ? Def.FlightTimeMax : 0;


        internal void UpdateFrame(int state, Vector2 vel, bool justJumped, bool controlDown)
        {
            MountDef d = Def;
            if (d == null) return;
            if (_frameState != state)
            {
                _frameState = state;
                _frameCounter = 0f;
            }
            if (state != StateStanding) _idleTime = 0;
            if (vel.y == 0f) _walkingGraceTimeLeft = d.WalkingGraceTimeMax;
            else if (_walkingGraceTimeLeft > 0) _walkingGraceTimeLeft--;
            if (justJumped || controlDown && vel.y > 0f) _walkingGraceTimeLeft = 0;
            if (d.Type == 5 && state != StateInAir)
            {
                _frameExtra = 0;
                _frameExtraCounter = 0f;
            }
            switch (state)
            {
                case StateStanding:
                    if (d.Idle.Count != 0)
                    {
                        if (_idleTime == 0) _idleTimeNext = Random.Range(900, 1500);
                        _idleTime++;
                    }
                    _frameCounter += 1f;
                    if (d.Idle.Count != 0 && _idleTime >= _idleTimeNext) Idle(d);
                    else Advance(d.Standing);
                    break;
                case StateRunning:
                    _frameCounter += Mathf.Abs(vel.x);
                    Advance(d.Running);
                    break;
                case StateInAir:
                    _frameCounter += 1f;
                    Advance(d.InAir);
                    if (d.Type == 5) BeeWings(d);
                    break;
                case StateFlying:
                    _frameCounter += 1f;
                    Advance(d.Flying);
                    break;
                case StateSwimming:
                    _frameCounter += (int)((Mathf.Abs(vel.x) + Mathf.Abs(vel.y)) / 2f);
                    Advance(d.Swim);
                    break;
                case StateDashing:
                    _frameCounter += Mathf.Abs(vel.x);
                    Advance(d.Dashing);
                    break;
            }
        }

        private void Advance(MountDef.Frames f)
        {
            if (_frameCounter > f.Delay)
            {
                _frameCounter -= f.Delay;
                _frame++;
            }
            if (!f.Contains(_frame)) _frame = f.Start;
        }

        private void BeeWings(MountDef d)
        {
            _frameExtraCounter += 6f - 4f * FatigueRatio;
            if (_frameExtraCounter > d.Flying.Delay)
            {
                _frameExtra++;
                _frameExtraCounter -= d.Flying.Delay;
            }
            if (!d.Flying.Contains(_frameExtra)) _frameExtra = d.Flying.Start;
        }

        private void Idle(MountDef d)
        {
            int n = (int)((_idleTime - _idleTimeNext) / (float)d.Idle.Delay);
            if (n >= d.Idle.Count)
            {
                if (d.IdleLoop)
                {
                    _idleTime = _idleTimeNext;
                    _frame = d.Idle.Start;
                }
                else
                {
                    _frameCounter = 0f;
                    _frame = d.Standing.Start;
                    _idleTime = 0;
                }
                return;
            }
            _frame = d.Idle.Start + n;
            if (!d.Idle.Contains(_frame)) _frame = d.IdleLoop ? d.Idle.Start : d.Standing.Start;
        }
    }
}
