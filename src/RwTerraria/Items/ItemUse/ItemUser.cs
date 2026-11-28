using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 泰拉物品使用，按 60 帧推进；坐标为泰拉空间（px，y 向下，1 小格 = 1 泰拉格）。
    internal sealed partial class ItemUser
    {
        private static readonly GameTable<Player, ItemUser> Table = new GameTable<Player, ItemUser>();

        internal static ItemUser For(Player p) => Table.GetValue(p, x => new ItemUser(x));

        private readonly Player _p;
        private PlayerInventory _inv;
        private int _selectedAtStart;
        private ItemDef _def;
        private int _itemAnimation, _itemAnimationMax, _itemTime, _toolTime, _attackCD, _reuseDelay, _boneGloveTimer, _dir = 1;
        private bool _releaseUse = true, _channel, _poundRelease = true, _delaying;
        private Vector2 _itemLocation;
        private float _itemRotation, _frameAcc;
        private CompositeArm _frontArm, _backArm;
        private readonly Dictionary<Creature, int> _meleeCooldown = new Dictionary<Creature, int>();


        private FineGrid _grid;
        private TerraTiles _t;
        private float _roomH;
        private Vector2 _pos, _mouse;
        private bool _control, _uiHeld;
        private Vector2Int? _smart;
        private string _lastRefusal;

        private ItemUser(Player p) => _p = p;

        // 联机倒地时 Player.dead 仍为假
        private bool Down => _p.dead || PlayerHealth.For(_p).Dead;

        internal void Tick()
        {
            TerraPlayerState s = TerraPlayerState.For(_p);
            PlayerInventory inv = PlayerInventory.For(_p);
            Room room = _p.room;
            RoomCamera cam = room?.game.cameras[0];
            if (room == null || Down || !s.DrivenByTerraMovement || cam == null || cam.room != room)
            {
                Cancel(s);
                return;
            }
            ApplyBufferedSelect(inv);

            _grid = FineGrid.For(room);
            _t = new TerraTiles(_grid);
            _roomH = _grid.Height * 10f;
            _pos = _t.ToTerra(s.BodyFeet, TerraScale.PlayerW, TerraScale.PlayerH);
            PB.TopLeft = _pos;
            PB.RoomH = _roomH;
            Vector2 m = TerraInput.MouseRoom(cam);
            _mouse = TerraScale.ToTerra(m, _roomH);
            bool down = TerraInput.HeldRaw(TerraAction.UseItem) || TerraInput.PressedRaw(TerraAction.UseItem);
            bool filtered = !TerraInput.IsHeld(TerraAction.UseItem) && !TerraInput.Pressed(TerraAction.UseItem);
            if (!down) _uiHeld = false;
            else if (TerraInput.UiCapturesMouse || filtered) _uiHeld = true;
            _control = down && !_uiHeld && !PlayerStats.Of(_p).CCed;
            _dir = s.Direction;
            if (TerraInput.Pressed(TerraAction.SmartCursor) && !TerraInput.UiCapturesMouse)
            {
                SmartCursor.On = !SmartCursor.On;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            }
            SmartSelect(inv);
            _smart = FindSmart(inv.Held?.Def);
            TileFeedback fb = TileFeedback.For(room);
            fb.SmartTarget = _smart;
            if (_smart.HasValue) fb.SmartBox = TargetBox(inv.Held.Def, _smart.Value.x, _smart.Value.y);
            UpdateCursorIcon(inv);
            fb.Arrow = _smart.HasValue && SmartCursor.LockDir is Vector2Int d && !Active(_grid, _smart.Value.x + d.x, _smart.Value.y - d.y) ? d : (Vector2Int?)null;

            PlayerStats stats = PlayerStats.Of(_p);
            if (TerraInput.Pressed(TerraAction.Grapple) && !stats.CCed && stats.CanUseItems && TerraBody.Of(_p) is TerraBody tb && !tb.Crawling && !tb.Slamming && !PlayerHold.For(_p).Tethered)
            {
                ItemDef hook = Projectiles.Grapples.QuickItem(inv);
                if (hook != null) Riding.Dismount(_p);
                if (hook != null) Projectiles.Grapples.TryShoot(this, hook, quick: true);
            }

            if (TerraInput.Pressed(TerraAction.Throw) && !SelectionLocked && !stats.CCed) DropHeld(inv);

            for (_frameAcc += TerraScale.FramesPerTick * EchoPowers.TimeScale(_p); _frameAcc >= 1f; _frameAcc -= 1f)
                Frame(inv, room);
            Projectiles.ProjectileHost.For(_p).Capture();
            Publish(s);
        }

        private void Cancel(TerraPlayerState s)
        {
            _smart = null;
            if (_p.room != null) TileFeedback.For(_p.room).SmartTarget = TileFeedback.For(_p.room).Arrow = null;
            FurnitureView.SetPreview(_p.room, null, false);
            StopUse();
            _def = null;
            if (Projectiles.ProjectileHost.TryGet(_p, out Projectiles.ProjectileHost host))
            {
                if (Down) host.OwnerDied();
                else host.TickAway();
            }
            Publish(s);
        }

        internal void StopUse()
        {
            // 重用延迟不因钻管、被抓而作废，留到能用物品时再走
            if (_p.dead) _reuseDelay = 0;
            else if (_delaying) _reuseDelay = _itemAnimation;
            _delaying = false;
            _itemAnimation = _itemTime = 0;
            _channel = false;
            ToggleShield(false);
        }

        private void Frame(PlayerInventory inv, Room room)
        {
            if (_control && _itemAnimation == 0 && City.Shop.TryUse(_p, inv)) _control = false;
            ApplyBufferedSelect(inv);
            ItemDef held = inv.Held?.Def;
            if (!_control) _releaseUse = _poundRelease = true;
            if (!_control || _selectBuffered >= 0) _channel = false;
            bool reuseBlocked = _selectBuffered >= 0 && (held?.Shoot <= 0 || _itemTime == 0);
            if (held != null && !reuseBlocked && (held.AutoReuse || (PlayerStats.Of(_p).AutoReuseGlove && (held.Melee || (held.Summon && Projectiles.WhipTags.ScalesWithAttackSpeed(held.Type)))))) _releaseUse = true;
            // 自动连用在动画剩 1 帧时就结束，下一次挥动提前一帧开始
            if (held != null && !reuseBlocked && held.AutoReuse && !PlayerStats.Of(_p).Flag("noItems") && _itemAnimation == 1)
            {
                _itemAnimation = 0;
                if (_reuseDelay > 0) ApplyReuseDelay();
            }
            _inv = inv;
            if (_itemAnimation == 0) _attackCD = 0;
            if (_boneGloveTimer > 0) _boneGloveTimer--;
            ShieldFrame(inv);
            if (TryMinionAltUse(held)) _selectedAtStart = inv.Selected;
            TryLunge(held);
            if (held?.Type == RwItems.QuakeHammer && _itemAnimation == 0 && AltPressed() && TrySlam(held, true)) TerraInput.Consume(TerraAction.Interact);
            if (_control && _releaseUse && _itemAnimation == 0 && _reuseDelay == 0 && _selectBuffered < 0 && held != null && held.UseStyle != 0 && (held.UseAmmo == 0 || Ammo.Find(inv, held.UseAmmo) != null) && CanEat(held) && CanUseWorld(held)
                && CanUseProjectileItem(held) && CanStartMelee(held) && PlayerStats.Of(_p).CanUseItems && (!Consumables.Handles(held) || Consumables.CanUse(_p, held)) && PlayerMana.For(_p).Pay(held))
            {
                Start(held);
                if (held.Type == RwItems.QuakeHammer && TrySlam(held, false)) _itemAnimation = _itemTime = 0;
                Projectiles.Minions.OnUseStart(Projectiles.ProjectileHost.For(_p), held);
                if (Consumables.Handles(held)) Consumables.OnStart(_p, held);
                _selectedAtStart = inv.Selected;
            }

            if (_itemAnimation > 0)
            {
                if (_def != null && _def.Mana > 0) PlayerMana.For(_p).ApplyRegenDelay(_def);
                _itemAnimation--;
            }
            if (_itemTime > 0) _itemTime--;

            if (_itemAnimation > 0 && _def != null)
            {
                if (_def.Shoot > 0 && _def.CreateTile < 0 && !(_altUse && TargetsMinions(_def)) && !BlocksShot(_def) && _itemTime == 0)
                {
                    Shoot();
                    AfterShot(_def);
                }
                if (_def.Rw != null && _itemTime == 0)
                {
                    if (_def.Type == CritterItems.TubeWorm) UseTubeWorm();
                    else if (_def.Rw.Edible) Eat(inv);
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

            if (_itemAnimation == 0) _altUse = false;
            if (_itemAnimation == 0 && _reuseDelay > 0) ApplyReuseDelay();
            if (_toolTime > 0) _toolTime--;
            if (_iconTime > 0) _iconTime--;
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
            _delaying = false;
            _channel = d.Channel;
            _channelShot = null;
            _meleeCooldown.Clear();
            _justStarted = true;
            Combat.CentiArmor.OnUse(_p, d);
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
                case 4:
                    _itemRotation = 0f;
                    _itemLocation = new Vector2(cx + (w * 0.5f - 9f - 4f) * _dir, h * 0.5f + 4f);
                    break;
                case 5:
                    if (_def.Staff)
                    {
                        float reach = _def.Type == 3476 ? 14f : 6f;
                        Vector2 r = new Vector2(Mathf.Cos(_itemRotation), Mathf.Sin(_itemRotation)) * reach * _dir;
                        _itemLocation = new Vector2(cx + Mathf.Floor(r.x), cy + Mathf.Floor(r.y));
                    }
                    else _itemLocation = new Vector2(cx - 2 * _dir, cy - h * 0.5f);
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
            if (frac < 0.333f)
            {
                float n = (w >= 92 ? 38 : w >= 64 ? 28 : w >= 52 ? 24 : w > 32 ? 14 : 10) + SwingNudge(t, 0);
                lx = TerraScale.PlayerW * 0.5f + (w * 0.5f - n) * _dir;
                ly = 24f;
            }
            else if (frac < 0.666f)
            {
                float n = (w >= 92 ? 38 : w >= 64 ? 28 : w >= 52 ? 24 : w > 32 ? 18 : 10) + SwingNudge(t, 1);
                lx = TerraScale.PlayerW * 0.5f + (w * 0.5f - n) * _dir;
                ly = (h > 64 ? 14 : h > 52 ? 12 : h > 32 ? 8 : 10) + SwingNudgeY(t, 1);
            }
            else
            {
                float n = (w >= 92 ? 38 : w >= 64 ? 28 : w >= 52 ? 24 : w >= 48 ? 18 : w > 32 ? 14 : 6) + SwingNudge(t, 2);
                lx = TerraScale.PlayerW * 0.5f - (w * 0.5f - n) * _dir;
                ly = (h > 64 ? 14 : h > 52 ? 12 : 10) + SwingNudgeY(t, 2);
            }
            _itemLocation = new Vector2(lx, ly);
        }

        private Vector2 ToRoom(Vector2 t) => TerraScale.ToRoom(t, _roomH);

        private bool CanEat(ItemDef d) =>
            d.Rw?.Effect != EatEffect.Karma || !Reinforced;

        private bool Reinforced => _p.room?.game.session is StoryGameSession s && s.saveState.deathPersistentSaveData.reinforcedKarma;

        private void Throw(PlayerInventory inv)
        {
            _itemTime = _def.UseTime;
            if (inv.Held?.Type != _def.Type) return;
            Vector2 aim = _mouse - Center;
            aim = aim.sqrMagnitude < 1e-4f ? new Vector2(_dir, 0f) : aim.normalized;
            _dir = aim.x > 0f ? 1 : -1;
            PlayerStats st = PlayerStats.Of(_p);
            _p.room.AddObject(new ThrownObject(_def.Rw, inv.Held.Data, _p, Center, aim * _def.ShootSpeed, st.WeaponDamage(_def), st.WeaponKnockback(_def, _def.KnockBack), _roomH));
            inv.ConsumeHeld();
            _p.room.PlaySound(_def.Rw.Throw == ThrowAi.Javelin ? SoundID.Slugcat_Throw_Spear : _def.Rw.Throw == ThrowAi.Toss ? SoundID.Slugcat_Throw_Misc_Inanimate : SoundID.Slugcat_Throw_Rock, _p.mainBodyChunk);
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

        internal static void RightClickDropsMouseItem(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            if (inv.Mouse == null || p.room == null || !TerraPlayers.IsLocal(p) || !TerraInput.Pressed(TerraAction.Interact) || TerraInput.UiCapturesMouse) return;
            ItemUser u = For(p);
            if (u.SelectionLocked || u._grid != FineGrid.For(p.room)) return;
            TerraInput.Consume(TerraAction.Interact);
            u.DropHeld(inv);
        }

        private void DropHeld(PlayerInventory inv)
        {
            ItemStack s = inv.Held;
            if (s == null || (inv.Mouse == null && s.Favorited)) return;
            bool fromSlot = inv.Mouse == null;
            if (!fromSlot && s.Favorited)
            {
                inv.Mouse = null;
                int left = inv.Add(s);
                if (left == 0) return;
                inv.Mouse = s = s.Copy(left);
            }
            if (RwItems.IsWorldObject(s.Type))
            {
                PhysicalObject o = HeldRwObject.TakeOut(_p, s, out int grasp);
                if (o == null) return;
                inv.ConsumeHeld();
                InterruptForDrop(inv);
                ThrownObject.BroughtIn(o);
                PlayerSys.RwPickup.JustDropped(_p, o);
                if (o is Weapon weapon)
                {
                    _p.room.PlaySound(SoundID.Slugcat_Lay_Down_Object, o.firstChunk);
                    _p.room.socialEventRecognizer.CreaturePutItemOnGround(o, _p);
                    weapon.Forbid();
                    _p.ReleaseGrasp(grasp);
                    return;
                }
                WithVanillaInput(() => _p.ThrowObject(grasp, _p.evenUpdate));
                foreach (BodyChunk ch in o.bodyChunks) ch.vel *= TossPower;
                return;
            }
            InterruptForDrop(inv);
            if (inv.Mouse == s) inv.Mouse = null;
            else inv.Slots[inv.Selected] = null;
            s.Favorited = false;
            WorldItem w = WorldItem.Spawn(_p.room, Center, s);
            w.TVel = new Vector2(4f * _dir + TerraPlayerState.For(_p).Vel.x / (TerraScale.Px * TerraScale.FramesPerTick), -2f);
            w.NoGrabDelay = 100;
            w.Thrower = _p;
        }

        private void InterruptForDrop(PlayerInventory inv)
        {
            _itemAnimation = _itemAnimationMax = 10;
            _def = null;
            _selectedAtStart = inv.Selected;
            _channel = false;
            if (_channelShot != null && _channelShot.Active) _channelShot.Kill();
            foreach (Projectiles.Proj p in Projectiles.ProjectileHost.For(_p).All)
                if (p.Active && p.Def.AiStyle == 61) p.Kill();
        }

        private void Eat(PlayerInventory inv)
        {
            _itemTime = _def.UseTime;
            if (inv.Held?.Type != _def.Type) return;
            PlayerBuffs.For(_p).AddWellFed(RwItems.WellFedFrames);
            inv.ConsumeHeld();
            _p.room.PlaySound(SoundID.Slugcat_Bite_Dangle_Fruit, _p.mainBodyChunk);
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
            ItemDef held = _inv?.Held?.Def;
            bool carried = !using_ && (held?.Type == BuildingItems.GelLantern || held?.Rw?.HeldEffect == true);
            if (carried && held.Type != CritterItems.TubeWorm)
            {
                s.UseItemType=held.Type;s.UseStyle=held.Rw!=null?0:1;s.ItemAnimation=s.ItemAnimationMax=1;
                s.ItemLocation=new Vector2(TerraScale.PlayerW*.5f+8*_dir,21f);s.ItemRotation=0;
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
            if (carried) s.FrontArm = new CompositeArm(ArmStretch.Quarter, -Mathf.PI * .5f * _dir);
            s.LockDirection = using_ && !_def.UseTurn;
            if (using_) s.Direction = _dir;
            s.StabType = 0;
            PublishLunge(s);
            PublishSlam(s);
        }

        private void PublishSlam(TerraPlayerState s)
        {
            TerraBody body = TerraBody.Of(_p);
            if (body == null || !body.SlamPose(out Vector2 handle, out float rot, out int dir)) return;
            s.UseItemType = RwItems.QuakeHammer;
            s.UseStyle = 1;
            s.ItemAnimation = s.ItemAnimationMax = 1;
            s.ItemLocation = handle;
            s.ItemRotation = rot;
            s.FrontArm = new CompositeArm(ArmStretch.Full, rot - Mathf.PI / 2f * dir);
            s.BackArm = default;
            s.LockDirection = true;
            s.Direction = dir;
        }

        private void PublishLunge(TerraPlayerState s)
        {
            TerraBody body = TerraBody.Of(_p);
            if (body == null || !body.Lunging) return;
            Vector2 d = body.LungeDir;
            int dir = d.x < 0f ? -1 : 1;
            float wind = body.LungeWindup;
            s.UseItemType = RwItems.SpiderFangDagger;
            s.UseStyle = 13;
            s.ItemAnimation = 1;
            s.ItemAnimationMax = wind < 1f ? 2 : 4;
            s.FrontArm = new CompositeArm(wind < 1f ? ArmStretch.Quarter : ArmStretch.Full, Mathf.Atan2(d.y * dir, d.x * dir) - Mathf.PI / 2f * dir);
            s.LockDirection = true;
            s.Direction = dir;
            s.StabType = RwItems.SpiderFangDagger;
            s.StabOffset = d * (wind < 1f ? Mathf.Lerp(10f, 2f, wind) : 16f);
            s.StabRotation = Mathf.Atan2(d.y, d.x) + Mathf.PI / 2f;
            s.StabDirection = dir;
            s.StabOpacity = 1f;
        }
    }
}
