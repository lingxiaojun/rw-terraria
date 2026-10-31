using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 泰拉物品使用，按泰拉 60 帧推进：itemAnimation 管动画和命中窗口，itemTime 管发射/放置，toolTime 管镐斧。
    /// 泰拉空间：泰拉 px，y 向下，原点房间左上角，1 小格 = 1 泰拉格。
    /// </summary>
    internal sealed partial class ItemUser
    {
        private static readonly ConditionalWeakTable<Player, ItemUser> Table = new ConditionalWeakTable<Player, ItemUser>();

        internal static ItemUser For(Player p) => Table.GetValue(p, x => new ItemUser(x));

        private readonly Player _p;
        private PlayerInventory _inv;
        private int _selectedAtStart;
        private ItemDef _def;
        private int _itemAnimation, _itemAnimationMax, _itemTime, _toolTime, _attackCD, _reuseDelay, _boneGloveTimer, _dir = 1;
        private bool _releaseUse = true, _channel;
        private Vector2 _itemLocation;
        private float _itemRotation, _frameAcc;
        private CompositeArm _frontArm, _backArm;
        private readonly Dictionary<Creature, int> _meleeCooldown = new Dictionary<Creature, int>();

        private int _stabType;
        private float _stabAi;
        private Vector2 _stabVel;
        private ItemDef _stabDef;

        private FineGrid _grid;
        private TerraTiles _t;
        private float _roomH;
        private Vector2 _pos, _mouse;
        private bool _control, _uiHeld;
        private Vector2Int? _smart;
        private string _lastRefusal;

        private ItemUser(Player p) => _p = p;

        internal void Tick()
        {
            TerraPlayerState s = TerraPlayerState.For(_p);
            PlayerInventory inv = PlayerInventory.For(_p);
            Room room = _p.room;
            RoomCamera cam = room?.game.cameras[0];
            if (room == null || _p.dead || !s.DrivenByTerraMovement || cam == null || cam.room != room)
            {
                Cancel(s);
                return;
            }
            if (_itemAnimation > 0 && inv.Mouse == null) inv.Selected = _selectedAtStart;

            _grid = FineGrid.For(room);
            _t = new TerraTiles(_grid);
            _roomH = _grid.Height * 10f;
            // 物品相关位置按身体框算（骑乘时即身体所在；匍匐时中心在躺着的身体中线）
            _pos = _t.ToTerra(s.BodyFeet, TerraScale.PlayerW, TerraScale.PlayerH);
            PB.TopLeft = _pos;
            PB.RoomH = _roomH;
            Vector2 m = TerraInput.MouseRoom(cam);
            _mouse = TerraScale.ToTerra(m, _roomH);
            // 按住期间被界面占用、屏蔽（全屏地图）或用掉的左键，松开前都不算使用（防止移出界面或界面关闭时误用手上物品）
            bool down = TerraInput.HeldRaw(TerraAction.UseItem) || TerraInput.PressedRaw(TerraAction.UseItem);
            bool filtered = !TerraInput.IsHeld(TerraAction.UseItem) && !TerraInput.Pressed(TerraAction.UseItem);
            if (!down) _uiHeld = false;
            else if (TerraInput.UiCapturesMouse || filtered) _uiHeld = true;
            _control = down && !_uiHeld && !PlayerStats.Of(_p).CCed;
            PlayerMount riding = PlayerMount.For(_p);
            if (_control && riding.Def != null && inv.Held?.Def?.MountType != riding.Def.Type) PlayerMount.TryEarlyDismount(_p);
            if (riding.Def != null && riding.Def.DontHoldItems)
            {
                _itemAnimation = _itemTime = 0;
                _stabType = 0;
                _channel = false;
            }
            _dir = s.Direction;
            if (TerraInput.Pressed(TerraAction.SmartCursor) && !TerraInput.UiCapturesMouse)
            {
                SmartCursor.On = !SmartCursor.On;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            }
            SmartSelect(inv);
            _smart = FindSmart(inv.Held?.Def);
            TileFeedback.For(room).SmartTarget = _smart;

            if (TerraInput.Pressed(TerraAction.Grapple) && !TerraInput.UiCapturesMouse && !PlayerStats.Of(_p).CCed && !PlayerMount.For(_p).Crawling && !PlayerHold.For(_p).Tethered)
            {
                ItemDef hook = Projectiles.Grapples.QuickItem(inv);
                PlayerMount mount = PlayerMount.For(_p);
                if (hook != null && mount.Def != null && !mount.Def.CanUseHooks) mount.Dismount("grapple");
                if (hook != null) PlayerMount.TryEarlyDismount(_p);
                if (hook != null) Projectiles.Grapples.TryShoot(this, hook, quick: true);
            }

            if (TerraInput.Pressed(TerraAction.Throw) && _itemAnimation == 0 && !PlayerStats.Of(_p).CCed) DropHeld(inv);

            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
                Frame(inv, room);
            Projectiles.ProjectileHost.For(_p).Capture();
            Publish(s);
        }

        private void Cancel(TerraPlayerState s)
        {
            _smart = null;
            if (_p.room != null) TileFeedback.For(_p.room).SmartTarget = null;
            _itemAnimation = 0;
            _stabType = 0;
            _def = null;
            _channel = false;
            ToggleShield(false);
            if (Projectiles.ProjectileHost.TryGet(_p, out Projectiles.ProjectileHost host)) host.Suspend(_p.dead);
            Publish(s);
        }

        private void Frame(PlayerInventory inv, Room room)
        {
            ItemDef held = inv.Held?.Def;
            if (!_control) { _releaseUse = true; _channel = false; }
            if (held != null && (held.AutoReuse || (PlayerStats.Of(_p).AutoReuseGlove && (held.Melee || (held.Summon && Projectiles.WhipTags.ScalesWithAttackSpeed(held.Type)))))) _releaseUse = true;
            _inv = inv;
            if (_itemAnimation == 0) _attackCD = 0;
            if (_boneGloveTimer > 0) _boneGloveTimer--;
            ShieldFrame(inv);
            if (TryMinionAltUse(held)) _selectedAtStart = inv.Selected;
            if (_control && _releaseUse && _itemAnimation == 0 && held != null && held.UseStyle != 0 && (held.UseAmmo == 0 || Ammo.Find(inv, held.UseAmmo) != null) && CanEat(held) && CanUseWorld(held)
                && CanUseProjectileItem(held) && CanStartMelee(held) && PlayerStats.Of(_p).CanUseItems && (!Consumables.Handles(held) || Consumables.CanUse(_p, held))
                && (held.MountType < 0 || PlayerMount.CanUseItem(_p, held)) && PlayerMana.For(_p).Pay(held))
            {
                Start(held);
                if (held.MountType >= 0) PlayerMount.UseItem(_p, held);
                Projectiles.Minions.OnUseStart(Projectiles.ProjectileHost.For(_p), held);
                if (Consumables.Handles(held)) Consumables.OnStart(_p, held);
                _selectedAtStart = inv.Selected;
            }

            if (_itemAnimation > 0 && _def != null)
            {
                if (_def.Mana > 0) PlayerMana.For(_p).ApplyRegenDelay(_def);
                if (_def.Shoot > 0 && _def.CreateTile < 0 && !(_altUse && TargetsMinions(_def)) && !BlocksShot(_def) && ShootNow())
                {
                    Shoot();
                    AfterShot(_def);
                }
                if (_def.Rw != null && _itemTime == 0)
                {
                    if (_def.Type == CritterItems.TubeWorm) UseTubeWorm();
                    else if (_def.Rw.FoodPoints > 0) Eat(inv);
                    else if (_def.Rw.Throw != ThrowAi.None) Throw(inv);
                    else if (_def.Rw.Effect != EatEffect.None) EatEffectItem(inv);
                    else if (_def.Type == RwItems.OverseerSeed)
                    {
                        _itemTime = _def.UseTime;
                        Progression.FpOverseers.UseSeed(_p);
                    }
                }
                if (Consumables.Handles(_def) && _itemTime == 0 && inv.Held?.Type == _def.Type)
                {
                    _itemTime = Consumables.Apply(_p, _def);
                    if (_def.Consumable) inv.ConsumeHeld();
                }
                ApplyUseStyle();
                // toolTime 跟随 itemTime，跨挥动不重置：按住时每 useTime 一击
                if (_def.IsTool && _toolTime == 0 && _control) UseTool(room);
                if (_def.CreateTile >= 0 && _itemTime == 0 && _control && inv.Held?.Type == _def.Type) Place(inv);
                if (_def.CreateWall > 0 && _itemTime == 0 && _control && inv.Held?.Type == _def.Type) PlaceWall(inv);
                if (_itemTime == 0 && inv.Held?.Type == _def.Type) UseWorld(inv);
                if (_def.Damage > 0) BoneGlove();
                if (!_def.NoMelee && _def.Damage >= 0)
                {
                    Rect box = MeleeHitbox();
                    if (box.width > 0f)
                    {
                        EmitUseVisuals(room, box);
                        if (_def.Damage > 0) MeleeHit(room);
                    }
                }
            }
            if (_stabType != 0)
                for (int k = 0; k < 2 && _stabType != 0; k++) StabUpdate(room);

            if (_itemAnimation > 0) _itemAnimation--;
            if (_itemTime > 0) _itemTime--;
            if (_itemAnimation == 0) _altUse = false;
            if (_itemAnimation == 0 && _reuseDelay > 0) ApplyReuseDelay();
            if (_toolTime > 0) _toolTime--;
            if (_attackCD > 0) _attackCD--;
            TickRapidAttack();
            PlayerSys.PlayerConcealment.Tick(_p);
            _justStarted = false;
            Tick(_meleeCooldown);
            // 弹幕在玩家之后更新，持续型弹幕会把使用动画续上
            Projectiles.ProjectileHost.For(_p).Frame();
            EmitLights(room);
            if (_itemAnimation == 0) _def = null;
        }

        private static readonly List<Creature> Expired = new List<Creature>();

        private static void Tick(Dictionary<Creature, int> d)
        {
            Expired.Clear();
            foreach (Creature c in new List<Creature>(d.Keys))
                if (--d[c] <= 0) Expired.Add(c);
            foreach (Creature c in Expired) d.Remove(c);
        }

        private void Start(ItemDef d)
        {
            _releaseUse = false;
            _def = d;
            _itemAnimation = _itemAnimationMax = Mathf.Max(1, PlayerStats.Of(_p).ItemAnimation(d));
            _reuseDelay = d.ReuseDelay;
            _channel = d.Channel;
            _channelShot = null;
            _meleeCooldown.Clear();
            StartMelee(d);
            _dir = _mouse.x < _pos.x + TerraScale.PlayerW * 0.5f ? -1 : 1;
            if (d.UseSound != null && !d.SkipsInitialUseSound)
                Audio.TerraSound.Play(d.UseSound, _p.room, TerraScale.ToRoom(_pos + new Vector2(TerraScale.PlayerW, TerraScale.PlayerH) * 0.5f, _roomH), d.UseSoundPitch);
            if (d.Shoot == 0) _itemRotation = 0f;
        }

        private Vector2 TextureSize => Core.Textures.Size(_def.Texture);

        private void ApplyUseStyle()
        {
            _frontArm = _backArm = default;
            Vector2 size = TextureSize;
            float w = size.x, h = size.y, frac = (float)_itemAnimation / _itemAnimationMax;
            const float cx = TerraScale.PlayerW * 0.5f, cy = TerraScale.PlayerH * 0.5f;
            switch (_def.UseStyle)
            {
                case 1:
                    ApplySwing();
                    break;
                case 2:
                {
                    float t = 1f - frac;
                    ArmStretch st = t > 0.75f ? ArmStretch.None : t > 0.5f ? ArmStretch.Quarter : t > 0.25f ? ArmStretch.ThreeQuarters : ArmStretch.Full;
                    _frontArm = _backArm = new CompositeArm(st, -Mathf.PI / 2f * _dir);
                    int reach = st == ArmStretch.Full ? 8 : st == ArmStretch.ThreeQuarters ? 6 : st == ArmStretch.Quarter ? 4 : 2;
                    _itemLocation = new Vector2(cx + (reach + 10 - (int)w / 2) * _dir, cy + (int)h / 2 - 4);
                    break;
                }
                case 3:
                    if (frac > 0.666f)
                    {
                        _itemLocation = new Vector2(-1000f, -1000f);
                        _itemRotation = -1.3f * _dir;
                    }
                    else
                    {
                        float push = frac * w * _dir * PlayerStats.Of(_p).ItemScale(_def) * 1.2f - 10 * _dir;
                        if (push > -4f && _dir == -1) push = -8f;
                        if (push < 4f && _dir == 1) push = 8f;
                        _itemLocation = new Vector2(cx + (w * 0.5f - 4f) * _dir - push, 24f);
                        _itemRotation = 0.8f * _dir;
                    }
                    break;
                case 4:
                    _itemRotation = 0f;
                    _itemLocation = new Vector2(cx + (w * 0.5f - 9f - 4f) * _dir, h * 0.5f + 4f);
                    break;
                case 5:
                    _itemLocation = new Vector2(cx - 2 * _dir, cy - h * 0.5f);
                    break;
                case 13:
                {
                    int cycle = _def.UseTime > 0 ? _def.UseTime : _itemAnimationMax;
                    float t = 1f - (float)(_itemAnimation % cycle) / cycle;
                    ArmStretch st = t > 0.66f ? ArmStretch.Full : t > 0.33f ? ArmStretch.ThreeQuarters : ArmStretch.Quarter;
                    _frontArm = new CompositeArm(st, _itemRotation - Mathf.PI / 2f * _dir);
                    break;
                }
            }
        }

        private void ApplySwing()
        {
            Vector2 size = TextureSize;
            float w = size.x, h = size.y, frac = (float)_itemAnimation / _itemAnimationMax;
            int t = _def.Type;
            _itemRotation = (frac - 0.5f) * -_dir * 3.5f - _dir * 0.3f;
            float lx, ly;
            Vector2 better;
            if (frac < 0.333f)
            {
                float n = (w >= 92 ? 38 : w >= 64 ? 28 : w >= 52 ? 24 : w > 32 ? 14 : 10) + SwingNudge(t, 0);
                lx = TerraScale.PlayerW * 0.5f + (w * 0.5f - n) * _dir;
                ly = 24f;
                better = new Vector2(-4f, 1f);
            }
            else if (frac < 0.666f)
            {
                float n = (w >= 92 ? 38 : w >= 64 ? 28 : w >= 52 ? 24 : w > 32 ? 18 : 10) + SwingNudge(t, 1);
                lx = TerraScale.PlayerW * 0.5f + (w * 0.5f - n) * _dir;
                ly = (h > 64 ? 14 : h > 52 ? 12 : h > 32 ? 8 : 10) + SwingNudgeY(t, 1);
                better = new Vector2(-6f, -4f);
            }
            else
            {
                float n = (w >= 92 ? 38 : w >= 64 ? 28 : w >= 52 ? 24 : w >= 48 ? 18 : w > 32 ? 14 : 6) + SwingNudge(t, 2);
                lx = TerraScale.PlayerW * 0.5f - (w * 0.5f - n) * _dir;
                ly = (h > 64 ? 14 : h > 52 ? 12 : 10) + SwingNudgeY(t, 2);
                better = new Vector2(4f, -2f);
            }
            _itemLocation = new Vector2(lx, ly);
            if (BetterMeleeLocation(t)) _itemLocation += new Vector2(better.x * _dir, better.y);
        }

        private Vector2 ToRoom(Vector2 t) => TerraScale.ToRoom(t, _roomH);
        private Vector2 ToTerra(Vector2 r) => TerraScale.ToTerra(r, _roomH);

        private bool CanEat(ItemDef d) =>
            d.Rw == null || (d.Rw.Effect == EatEffect.Karma ? !Reinforced : d.Rw.FoodPoints == 0 || _p.FoodInStomach < _p.MaxFoodInStomach);

        private bool Reinforced => _p.room?.game.session is StoryGameSession s && s.saveState.deathPersistentSaveData.reinforcedKarma;

        private void Throw(PlayerInventory inv)
        {
            _itemTime = _def.UseTime;
            if (inv.Held?.Type != _def.Type) return;
            Vector2 aim = _mouse - Center;
            aim = aim.sqrMagnitude < 1e-4f ? new Vector2(_dir, 0f) : aim.normalized;
            _dir = aim.x > 0f ? 1 : -1;
            _p.room.AddObject(new ThrownObject(_def.Rw, inv.Held.Data, _p, Center, aim * _def.ShootSpeed, _def.Damage, _def.KnockBack, _roomH));
            inv.ConsumeHeld();
            _p.room.PlaySound(_def.Rw.Throw == ThrowAi.Javelin ? SoundID.Slugcat_Throw_Spear : _def.Rw.Throw == ThrowAi.Toss ? SoundID.Slugcat_Throw_Misc_Inanimate : SoundID.Slugcat_Throw_Rock, _p.mainBodyChunk);
            AutoTest.Runner.Trace($"throw {_def.Rw.Name} ({_def.Type}) vel {aim * _def.ShootSpeed}");
        }

        private void UseTubeWorm()
        {
            _itemTime = _def.UseTime;
            if (!(HeldRwObject.Of(_p) is TubeWorm worm) || worm.dead) return;
            _dir = _mouse.x < Center.x ? -1 : 1;
            TubeWorm.Tongue t = worm.tongues[0];
            if (t.Attached)
            {
                t.Release();
                return;
            }
            Vector2 dir = TerraInput.IsHeld(TerraAction.Up) ? Vector2.up : new Vector2(_dir, 0.7f).normalized;
            WithVanillaInput(() => t.Shoot(dir));
        }

        private void WithVanillaInput(System.Action act)
        {
            Player.InputPackage was = _p.input[0];
            bool side = TerraInput.IsHeld(TerraAction.Left) || TerraInput.IsHeld(TerraAction.Right);
            _p.input[0] = new Player.InputPackage(false, Options.ControlSetup.Preset.None, side ? _dir : 0, TerraInput.IsHeld(TerraAction.Up) ? 1 : 0, false, false, false, false, false);
            _p.flipDirection = _dir;
            try { act(); }
            finally { _p.input[0] = was; }
        }

        private const float TossPower = 0.6f;

        private void DropHeld(PlayerInventory inv)
        {
            ItemStack s = inv.Held;
            if (s == null || (inv.Mouse == null && s.Favorited)) return;
            if (RwItems.IsWorldObject(s.Type))
            {
                PhysicalObject o = HeldRwObject.TakeOut(_p, s, out int grasp);
                if (o == null) return;
                inv.ConsumeHeld();
                ThrownObject.BroughtIn(o);
                // 武器照泰拉丢弃不伤人，放在脚边；其余照雨世界轻抛
                if (o is Weapon weapon)
                {
                    _p.room.PlaySound(SoundID.Slugcat_Lay_Down_Object, o.firstChunk);
                    _p.room.socialEventRecognizer.CreaturePutItemOnGround(o, _p);
                    weapon.Forbid();
                    _p.ReleaseGrasp(grasp);
                    AutoTest.Runner.Trace($"put down {s.Base.Rw.Name} ({s.Type})");
                    return;
                }
                WithVanillaInput(() => _p.ThrowObject(grasp, _p.evenUpdate));
                foreach (BodyChunk ch in o.bodyChunks) ch.vel *= TossPower;
                AutoTest.Runner.Trace($"toss {s.Base.Rw.Name} ({s.Type}) vel {o.firstChunk.vel}");
                return;
            }
            if (inv.Mouse == s) inv.Mouse = null;
            else inv.Slots[inv.Selected] = null;
            s.Favorited = false;
            WorldItem w = WorldItem.Spawn(_p.room, Center, s);
            w.TVel = new Vector2(4f * _dir + TerraPlayerState.For(_p).Vel.x / (TerraScale.Px * TerraScale.FramesPerTick), -2f);
            w.NoGrabDelay = 100;
            AutoTest.Runner.Trace($"drop {s.Type} x{s.Stack}");
        }

        private void Eat(PlayerInventory inv)
        {
            _itemTime = _def.UseTime;
            if (inv.Held?.Type != _def.Type) return;
            int before = _p.FoodInStomach;
            _p.AddFood(_def.Rw.FoodPoints);
            PlayerBuffs.For(_p).AddWellFed(RwItems.WellFedFrames);
            inv.ConsumeHeld();
            if (_def.Type == CritterItems.Hazer && inv.Add(CritterItems.InkSac, 1) > 0) WorldItem.Spawn(_p.room, Center, CritterItems.InkSac, 1);
            _p.room.PlaySound(SoundID.Slugcat_Bite_Dangle_Fruit, _p.mainBodyChunk);
            AutoTest.Runner.Trace($"eat {_def.Rw.Name}: food {before} -> {_p.FoodInStomach}, well fed {PlayerBuffs.For(_p).WellFed:0}");
        }

        private void EatEffectItem(PlayerInventory inv)
        {
            _itemTime = _def.UseTime;
            if (inv.Held?.Type != _def.Type) return;
            if (_def.Rw.Effect == EatEffect.Karma)
            {
                if (!(_p.room.game.session is StoryGameSession s)) return;
                s.saveState.deathPersistentSaveData.reinforcedKarma = true;
                HUD.HUD hud = _p.room.game.cameras[0].hud;
                if (hud?.karmaMeter != null) hud.karmaMeter.reinforceAnimation = 0;
                _p.room.PlaySound(SoundID.Slugcat_Eat_Karma_Flower, _p.mainBodyChunk);
            }
            else
            {
                _p.mushroomCounter += 320;
                _p.room.PlaySound(SoundID.Slugcat_Bite_Dangle_Fruit, _p.mainBodyChunk);
            }
            inv.ConsumeHeld();
            AutoTest.Runner.Trace($"eat {_def.Rw.Name}: reinforced {Reinforced}, mushroom {_p.mushroomCounter}");
        }

        private void Publish(TerraPlayerState s)
        {
            bool using_ = _itemAnimation > 0 && _def != null;
            s.UseItemType = using_ ? _def.Type : 0;
            s.UseStyle = using_ ? _def.UseStyle : 0;
            s.ItemAnimation = _itemAnimation;
            s.ItemAnimationMax = _itemAnimationMax;
            s.ItemLocation = _itemLocation;
            s.ItemRotation = _itemRotation;
            ItemDef held = PlayerMount.For(_p).Def?.DontHoldItems == true ? null : _inv?.Held?.Def;
            if (!using_ && held != null && held.HoldStyle == 1 && WorldSys.TerraLights.TorchOfItem(held.Type) >= 0)
            {
                s.UseItemType = held.Type;
                s.UseStyle = 0;
                s.ItemAnimation = s.ItemAnimationMax = 1;
                s.ItemLocation = HeldTorchLocation(held);
                s.ItemRotation = 0f;
            }
            if (!using_ && held != null && held.FishingPole > 0 && Projectiles.ProjectileHost.For(_p).CountStyle(61) > 0)
            {
                s.UseItemType = held.Type;
                s.ItemAnimation = s.ItemAnimationMax = 1;
                s.ItemLocation = new Vector2(TerraScale.PlayerW * 0.5f + (int)(Core.Textures.Size(held.Texture).x * 0.18f) * _dir, 28f);
                s.ItemRotation = 0f;
            }
            s.FrontArm = using_ ? _frontArm : default;
            s.BackArm = using_ ? _backArm : default;
            s.LockDirection = using_ && !_def.UseTurn;
            if (using_) s.Direction = _dir;
            s.StabType = _stabType;
            if (_stabType != 0)
            {
                s.StabOffset = _stabVel * (_stabAi - 1f);
                s.StabRotation = Mathf.Atan2(_stabVel.y, _stabVel.x) + Mathf.PI / 2f;
                s.StabDirection = _stabVel.x < 0f ? -1 : 1;
                s.StabOpacity = Mathf.Clamp01(_stabAi / 7f) * Mathf.Clamp01((16f - _stabAi) / 4f);
            }
        }
    }
}
