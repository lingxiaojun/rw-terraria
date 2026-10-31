using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>泰拉掉落物，在细网格上逐帧模拟；坐标为碰撞盒左上角（泰拉 px，y 向下）。</summary>
    internal sealed class WorldItem : CosmeticSprite
    {
        private const float Gravity = 0.1f, MaxFall = 7f, WetGravity = 0.08f, WetMaxFall = 5f;
        private const int GrabRange = 42, ClaimTimeout = 120;
        private const float GrabSpeed = 0.45f, GrabSpeedMax = 4f;

        internal static readonly List<WorldItem> Live = new List<WorldItem>();

        internal readonly ItemStack Stack;
        internal Vector2 TPos, TVel;
        internal int NoGrabDelay;
        /// <summary>联机时各游戏共用的编号（单人为 0）。</summary>
        internal int NetId;
        /// <summary>已向负责它的游戏申请拾取：等结果期间不显示、不再申请，久无回音则恢复。</summary>
        internal bool Claimed;
        private int _claimAge;
        private readonly int _w, _h;
        private Vector2 _lastRoomCenter, _roomCenter;
        private float _frameAcc;
        private bool _beingGrabbed;

        private static readonly HashSet<int> NoGravity = new HashSet<int> { 575 };

        internal bool Floats;

        internal static WorldItem Spawn(Room room, Vector2 centerT, int type, int stack) => Spawn(room, centerT, new ItemStack(type, stack));

        /// <summary>雨世界实物落到世界里一律是真物体（返回 null）。</summary>
        internal static WorldItem Spawn(Room room, Vector2 centerT, ItemStack item)
        {
            ItemSources.Check(item.Type, "world spawn");
            if (RwItems.IsWorldObject(item.Type))
            {
                Vector2 at = TerraScale.ToRoom(centerT, FineGrid.For(room).Height * 10f);
                for (int i = 0; i < item.Stack; i++) RwItems.SpawnObject(room, item.Base.Rw, at, item.Data);
                return null;
            }
            var it = new WorldItem(item, centerT);
            room.AddObject(it);
            Live.Add(it);
            Online.OnlineModule.ItemCreated(it);
            return it;
        }

        internal static WorldItem Restore(Room room, Vector2 tpos, int type, int stack, int prefix = 0)
        {
            var it = new WorldItem(new ItemStack(type, stack, prefix), Vector2.zero);
            it.TPos = tpos;
            it.TVel = Vector2.zero;
            room.AddObject(it);
            Live.Add(it);
            Online.OnlineModule.ItemCreated(it);
            return it;
        }

        private WorldItem(ItemStack stack, Vector2 centerT)
        {
            Stack = stack;
            ItemDef d = stack.Def;
            _w = d?.Width > 0 ? d.Width : 16;
            _h = d?.Height > 0 ? d.Height : 16;
            TPos = centerT - new Vector2(_w / 2, _h / 2);
            TVel = new Vector2(Random.Range(-30, 31) * 0.1f, Random.Range(-40, -14) * 0.1f);
        }

        internal Rect Box => new Rect(TPos.x, TPos.y, _w, _h);
        internal Vector2 CenterT => TPos + new Vector2(_w * 0.5f, _h * 0.5f);

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (!Live.Contains(this)) Live.Add(this);
            FineGrid grid = FineGrid.For(room);
            var t = new TerraTiles(grid);
            float roomH = grid.Height * 10f;
            Player p = TerraPlayers.Local(room);
            _frameAcc += TerraScale.FramesPerTick;
            for (; _frameAcc >= 1f && !slatedForDeletetion; _frameAcc -= 1f)
                Frame(t, roomH, p);
            _lastRoomCenter = _roomCenter;
            _roomCenter = TerraScale.ToRoom(TPos + new Vector2(_w * 0.5f, _h * 0.5f), roomH);
            pos = _roomCenter;
            if (TPos.y > roomH / TerraScale.Px + 200f) Destroy();
        }

        private void Frame(in TerraTiles t, float roomH, Player p)
        {
            if (NoGrabDelay > 0) NoGrabDelay--;
            if (Claimed && ++_claimAge > ClaimTimeout) Claimed = false;
            _beingGrabbed = false;
            if (p != null && NoGrabDelay == 0) GrabBy(p, roomH);
            if (slatedForDeletetion) return;
            if (_beingGrabbed)
            {
                TPos += TVel;
                return;
            }
            if (Floats || NoGravity.Contains(Stack.Type))
            {
                TVel *= 0.95f;
                if (Mathf.Abs(TVel.x) < 0.1f) TVel.x = 0f;
                if (Mathf.Abs(TVel.y) < 0.1f) TVel.y = 0f;
                TVel = TerraCollision.TileCollision(t, TPos, TVel, _w, _h, false, false, out _, out _, out _);
                TPos += TVel;
                return;
            }
            bool wet = room.PointSubmerged(TerraScale.ToRoom(TPos + new Vector2(_w * 0.5f, _h * 0.5f), roomH));
            TVel.y = Mathf.Min(TVel.y + (wet ? WetGravity : Gravity), wet ? WetMaxFall : MaxFall);
            TVel.x *= 0.95f;
            if (Mathf.Abs(TVel.x) < 0.1f) TVel.x = 0f;
            TVel = TerraCollision.TileCollision(t, TPos, TVel, _w, _h, false, false, out _, out _, out _);
            TPos += TVel;
        }

        private void GrabBy(Player p, float roomH)
        {
            TerraPlayerState s = TerraPlayerState.For(p);
            if (Claimed || !s.DrivenByTerraMovement || p.dead) return;
            Vector2 pp = new Vector2(s.Feet.x / TerraScale.Px - s.Width * 0.5f, (roomH - s.Feet.y) / TerraScale.Px - s.Height);
            var hit = new Rect(pp.x, pp.y, s.Width, s.Height);
            PlayerInventory inv = PlayerInventory.For(p);
            if (!CanAccept(inv)) return;
            if (hit.Overlaps(Box))
            {
                if (inv.Held != null || s.ItemAnimation <= 0) Pickup(p, inv);
                return;
            }
            PlayerStats st = PlayerStats.Of(p);
            int type = Stack.Type;
            bool coin = PlayerInventory.IsCoin(type), star = type == Items.CreatureDrops.Star, heart = type == Items.CreatureDrops.Heart;
            int range = GrabRange;
            if (st.Flag("manaMagnet") && star) range += 300;
            if (st.Flag("lifeMagnet") && heart) range += 250;
            if (!new Rect(pp.x - range, pp.y - range, s.Width + range * 2, s.Height + range * 2).Overlaps(Box)) return;
            _beingGrabbed = true;
            Vector2 center = pp + new Vector2(s.Width, s.Height) * 0.5f;
            if (st.Flag("manaMagnet") && star) { PullDirect(center, 12f, 5); return; }
            if (st.Flag("lifeMagnet") && heart) { PullDirect(center, 15f, 5); return; }
            float pvx = s.Vel.x / (TerraScale.Px * TerraScale.FramesPerTick);
            float pcx = pp.x + s.Width * 0.5f, pcy = pp.y + s.Height * 0.5f, icx = TPos.x + _w * 0.5f, icy = TPos.y + _h * 0.5f;
            if (pcx > icx)
            {
                if (TVel.x < GrabSpeedMax + pvx) TVel.x += GrabSpeed;
                if (TVel.x < 0f) TVel.x += GrabSpeed * 0.75f;
            }
            else
            {
                if (TVel.x > -GrabSpeedMax + pvx) TVel.x -= GrabSpeed;
                if (TVel.x > 0f) TVel.x -= GrabSpeed * 0.75f;
            }
            if (pcy > icy)
            {
                if (TVel.y < GrabSpeedMax) TVel.y += GrabSpeed;
                if (TVel.y < 0f) TVel.y += GrabSpeed * 0.75f;
            }
            else
            {
                if (TVel.y > -GrabSpeedMax) TVel.y -= GrabSpeed;
                if (TVel.y > 0f) TVel.y -= GrabSpeed * 0.75f;
            }
        }

        private void PullDirect(Vector2 playerCenter, float speed, int acc)
        {
            Vector2 d = playerCenter - CenterT;
            float len = d.magnitude;
            if (len < 0.001f) return;
            d *= speed / len;
            TVel = (TVel * (acc - 1) + d) / acc;
        }

        private bool CanAccept(PlayerInventory inv)
        {
            if (Stack.Type == Items.CreatureDrops.Heart || Stack.Type == Items.CreatureDrops.Star || PlayerInventory.IsCoin(Stack.Type)) return true;
            int max = Stack.Def?.MaxStack ?? 9999;
            for (int i = 0; i < PlayerInventory.MainSlots; i++)
            {
                ItemStack s = inv.Slots[i];
                if (s == null || (s.SameKind(Stack) && s.Stack < max)) return true;
            }
            return false;
        }

        private void Pickup(Player p, PlayerInventory inv)
        {
            // 联机时由负责它的游戏确认后再给（防止两人同时捡到）
            if (Online.OnlineModule.RequestPickup(this))
            {
                Claimed = true;
                _claimAge = 0;
                return;
            }
            Stack.Stack = Give(p, inv, Stack);
            if (Stack.Stack <= 0) Destroy();
        }

        internal static int Give(Player p, PlayerInventory inv, ItemStack s)
        {
            if (s.Type == Items.CreatureDrops.Heart)
            {
                PlayerSys.PlayerHealth.For(p).Heal(20);
                DamageNumber.OnPlayer(p, "20", DamageNumber.HealLife);
                AutoTest.Runner.Trace("pickup heart: heal 20");
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                return 0;
            }
            if (s.Type == Items.CreatureDrops.Star)
            {
                PlayerSys.PlayerMana.For(p).Restore(100);
                DamageNumber.OnPlayer(p, "100", DamageNumber.HealMana);
                AutoTest.Runner.Trace("pickup star: mana +100");
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                return 0;
            }
            int left = inv.Add(s);
            if (left < s.Stack) PopupText.Item(p.room, p.mainBodyChunk.pos, s, s.Stack - left);
            AutoTest.Runner.Trace($"pickup {s.Type} x{s.Stack - left}");
            if (left < s.Stack) Audio.TerraSound.PlayUi(PlayerInventory.IsCoin(s.Type) ? Audio.TerraSoundID.CoinPickup : Audio.TerraSoundID.Grab);
            return left;
        }

        public override void Destroy()
        {
            Online.OnlineModule.ItemDestroyed(this);
            Live.Remove(this);
            base.Destroy();
        }

        private string Element(out Vector2 size)
        {
            size = Core.Textures.Size(Stack.Texture);
            return Core.Textures.Element(Stack.Texture);
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            string el = Element(out _);
            sLeaser.sprites = new[] { new FSprite(el ?? "pixel") };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Items"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            FSprite sp = sLeaser.sprites[0];
            sp.isVisible = !Claimed;
            string el = Element(out Vector2 size);
            if (el != null && sp.element.name != el) sp.element = Futile.atlasManager.GetElementWithName(el);
            Vector2 c = Vector2.Lerp(_lastRoomCenter, _roomCenter, timeStacker) - camPos;
            sp.x = c.x;
            sp.y = c.y - (_h - size.y) * 0.5f * TerraScale.Px;
            sp.scale = TerraScale.Px;
            sp.rotation = TVel.x * 0.2f * Mathf.Rad2Deg;
            sp.color = TerraLight.Object(room, rCam, _roomCenter, true);
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
