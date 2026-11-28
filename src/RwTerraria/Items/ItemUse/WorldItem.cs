using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>泰拉掉落物在细网格上逐帧模拟，碰撞盒一律 16×16。</summary>
    internal sealed class WorldItem : CosmeticSprite
    {
        private const float Gravity = 0.1f, MaxFall = 7f, WetGravity = 0.08f, WetMaxFall = 5f;
        private const int GrabRange = 42, ClaimTimeout = 120, Size = 16, StackRange = 30;
        private const float GrabSpeed = 0.45f, GrabSpeedMax = 4f, ScavRange = 120f, ScavReach = 14f;

        internal static readonly List<WorldItem> Live = new List<WorldItem>();

        internal readonly ItemStack Stack;
        internal Vector2 TPos, TVel;
        internal int NoGrabDelay;
        internal Player Thrower;
        internal int NetId;
        internal bool Claimed;
        private int _claimAge;
        private Vector2 _lastRoomCenter, _roomCenter;
        private float _frameAcc;
        private bool _beingGrabbed;

        internal void Shift(float dx)
        {
            TPos.x += dx / TerraScale.Px;
            _lastRoomCenter.x += dx;
            _roomCenter.x += dx;
            pos.x += dx;
            lastPos.x += dx;
        }

        internal bool Floats;

        internal static WorldItem Spawn(Room room, Vector2 centerT, int type, int stack) => Spawn(room, centerT, new ItemStack(type, stack));

        internal static WorldItem Spawn(Room room, Vector2 centerT, ItemStack item)
        {
            ItemSources.Check(item.Type, "world spawn");
            if (RwItems.IsWorldObject(item.Type))
            {
                Vector2 at = TerraScale.ToRoom(centerT, FineGrid.For(room).Height * 10f);
                int real = Mathf.Clamp(RwPickup.RealRoom(room), 0, item.Stack);
                for (int i = 0; i < real; i++) RwItems.SpawnObject(room, item.Base.Rw, at, item.Data);
                if (real == item.Stack) return null;
                item = item.Copy(item.Stack - real);
            }
            var it = new WorldItem(item, centerT);
            room.AddObject(it);
            Live.Add(it);
            Online.OnlineModule.ItemCreated(it);
            return it;
        }

        internal static WorldItem Restore(Room room, Vector2 tpos, int type, int stack, int prefix = 0, string data = null)
        {
            var it = new WorldItem(new ItemStack(type, stack, prefix) { Data = data }, Vector2.zero);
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
            TPos = centerT - new Vector2(Size / 2, Size / 2);
            TVel = new Vector2(Random.Range(-30, 31) * 0.1f, Random.Range(-40, -14) * 0.1f);
        }

        internal Rect Box => new Rect(TPos.x, TPos.y, Size, Size);
        internal Vector2 CenterT => TPos + new Vector2(Size * 0.5f, Size * 0.5f);

        internal static WorldItem Under(Room room, Vector2 mouseRoom)
        {
            Vector2 m = TerraScale.ToTerra(mouseRoom, FineGrid.For(room).Height * 10f);
            foreach (WorldItem w in Live)
            {
                if (w.room != room || w.slatedForDeletetion) continue;
                Vector2 size = Textures.Size(w.Stack.Texture);
                if (new Rect(w.TPos.x + Size * 0.5f - size.x * 0.5f, w.TPos.y + Size - size.y, size.x, size.y).Contains(m)) return w;
            }
            return null;
        }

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
            _roomCenter = TerraScale.ToRoom(TPos + new Vector2(Size * 0.5f, Size * 0.5f), roomH);
            pos = _roomCenter;
            if (TPos.y > roomH / TerraScale.Px + 200f) Destroy();
        }

        private void Frame(in TerraTiles t, float roomH, Player p)
        {
            if (NoGrabDelay > 0) NoGrabDelay--;
            if (Claimed && ++_claimAge > ClaimTimeout) Claimed = false;
            _beingGrabbed = false;
            if (Thrower != null && PlayerInventory.IsCoin(Stack.Type) && TakenByScavenger(roomH)) return;
            if (p != null && NoGrabDelay == 0) GrabBy(p, roomH);
            if (slatedForDeletetion) return;
            if (_beingGrabbed)
            {
                TPos += TVel;
                return;
            }
            if (!Online.OnlineModule.InLobby) Combine();
            Glow();
            if (Floats)
            {
                TVel *= 0.95f;
                if (Mathf.Abs(TVel.x) < 0.1f) TVel.x = 0f;
                if (Mathf.Abs(TVel.y) < 0.1f) TVel.y = 0f;
                TVel = TerraCollision.TileCollision(t, TPos, TVel, Size, Size, false, false, out _, out _, out _);
                TPos += TVel;
                return;
            }
            bool wet = Wet(roomH);
            Vector2 wetVel = TVel * 0.5f;
            TVel.y = Mathf.Min(TVel.y + (wet ? WetGravity : Gravity), wet ? WetMaxFall : MaxFall);
            TVel.x *= 0.95f;
            if (Mathf.Abs(TVel.x) < 0.1f) TVel.x = 0f;
            Vector2 before = TVel;
            TVel = TerraCollision.TileCollision(t, TPos, TVel, Size, Size, false, false, out _, out _, out _);
            if (TVel.x != before.x) wetVel.x = TVel.x;
            if (TVel.y != before.y) wetVel.y = TVel.y;
            TPos += wet ? wetVel : TVel;
        }

        private bool Wet(float roomH) => room.PointSubmerged(TerraScale.ToRoom(CenterT, roomH));

        private void Combine()
        {
            int max = PlayerInventory.MaxStack(Stack);
            if (Stack.Stack >= max || !PassivelyStacks(Stack.Base)) return;
            for (int i = Live.IndexOf(this) + 1; i < Live.Count && Stack.Stack < max; i++)
            {
                WorldItem o = Live[i];
                if (o.room != room || o.slatedForDeletetion || o.Claimed || !o.Stack.SameKind(Stack)
                    || Mathf.Abs(TPos.x - o.TPos.x) + Mathf.Abs(TPos.y - o.TPos.y) > StackRange) continue;
                int n = Mathf.Min(o.Stack.Stack, max - Stack.Stack);
                o.Stack.Stack -= n;
                Stack.Stack += n;
                float w = (float)n / Stack.Stack;
                TPos = Vector2.Lerp(o.TPos, TPos, w);
                TVel = Vector2.Lerp(o.TVel, TVel, w);
                if (o.Stack.Stack <= 0) { o.Destroy(); i--; }
            }
        }

        private static bool PassivelyStacks(ItemDef d)
        {
            if (d == null || d.MaxStack == 1) return false;
            switch (d.Type)
            {
                case 71: case 72: case 73: case 74: case 75: return false;
            }
            if (PlayerInventory.OnlyNeedOne(d)) return false;
            return RwItems.IsWorldObject(d.Type) || d.CreateTile >= 0 || d.CreateWall > 0 || (d.Ammo > 0 && !d.NotAmmo) || d.Consumable || d.Material;
        }

        private void Glow()
        {
            if (Stack.Type == FallenStars.Item) TerraLights.Add(room, CenterT, 0.8f, 0.7f, 0.1f);
        }

        private void GrabBy(Player p, float roomH)
        {
            TerraPlayerState s = TerraPlayerState.For(p);
            if (Claimed || !s.DrivenByTerraMovement || p.dead) return;
            Vector2 pp = new Vector2(s.Feet.x / TerraScale.Px - s.Width * 0.5f, (roomH - s.Feet.y) / TerraScale.Px - s.Height);
            var hit = new Rect(pp.x, pp.y, s.Width, s.Height);
            PlayerInventory inv = PlayerInventory.For(p);
            if (!inv.HasRoom(Stack) && !IsPickup(Stack.Type)) return;
            if (hit.Overlaps(Box))
            {
                if (inv.Held != null || s.ItemAnimation <= 0) Pickup(p, inv);
                return;
            }
            PlayerStats st = PlayerStats.Of(p);
            int type = Stack.Type;
            bool star = type == Items.CreatureDrops.Star, heart = type == Items.CreatureDrops.Heart;
            int range = GrabRange;
            if (st.Flag("manaMagnet") && star) range += 300;
            if (st.Flag("lifeMagnet") && heart) range += 250;
            if (st.Flag("treasureMagnet")) range += 150;
            if (!new Rect(pp.x - range, pp.y - range, s.Width + range * 2, s.Height + range * 2).Overlaps(Box)) return;
            _beingGrabbed = true;
            Vector2 center = pp + new Vector2(s.Width, s.Height) * 0.5f;
            if (st.Flag("manaMagnet") && star) { PullDirect(center, 12f, 5); return; }
            if (st.Flag("lifeMagnet") && heart) { PullDirect(center, 15f, 5); return; }
            float pvx = s.Vel.x / (TerraScale.Px * TerraScale.FramesPerTick);
            float pcx = pp.x + s.Width * 0.5f, pcy = pp.y + s.Height * 0.5f, icx = TPos.x + Size * 0.5f, icy = TPos.y + Size * 0.5f;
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

        private bool TakenByScavenger(float roomH)
        {
            Vector2 at = TerraScale.ToRoom(CenterT, roomH);
            Scavenger near = null;
            float dist = ScavRange;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Scavenger s && s.Consious && Vector2.Distance(s.mainBodyChunk.pos, at) < dist)
                {
                    near = s;
                    dist = Vector2.Distance(s.mainBodyChunk.pos, at);
                }
            int wanted = near == null ? 0 : City.Shop.Donatable(Thrower, Stack.Type);
            if (wanted <= 0) return false;
            if (dist > ScavReach)
            {
                PullDirect(TerraScale.ToTerra(near.mainBodyChunk.pos, roomH), 8f, 5);
                TPos += TVel;
                return true;
            }
            int take = Mathf.Min(wanted, Stack.Stack);
            City.Shop.Donate(Thrower, near, Stack.Type, take);
            Stack.Stack -= take;
            if (Stack.Stack <= 0) Destroy();
            else Thrower = null;
            return true;
        }

        private void PullDirect(Vector2 playerCenter, float speed, int acc)
        {
            Vector2 d = playerCenter - CenterT;
            float len = d.magnitude;
            if (len < 0.001f) return;
            d *= speed / len;
            TVel = (TVel * (acc - 1) + d) / acc;
        }

        private static bool IsPickup(int type) => type == Items.CreatureDrops.Heart || type == Items.CreatureDrops.Star;

        private void Pickup(Player p, PlayerInventory inv)
        {
            // 联机时由负责它的游戏确认后再给，防止两人同时捡到
            if (Online.OnlineModule.RequestPickup(this))
            {
                Claimed = true;
                _claimAge = 0;
                return;
            }
            Stack.New = Thrower == null && !PlayerInventory.IsCoin(Stack.Type);
            Stack.Stack = Give(p, inv, Stack);
            if (Stack.Stack <= 0) Destroy();
        }

        internal static void Receive(Player p, long coins, ItemStack s)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            Vector2 at = PlayerBody.For(p).Center;
            if (coins > 0 && !Npcs.Coins.Earn(inv, coins))
                for (int t = 0; t < 4 && coins > 0; t++, coins /= 100)
                {
                    long n = t == 3 ? coins : coins % 100;
                    if (n > 0) Spawn(p.room, at, new ItemStack(71 + t, (int)n));
                }
            if (s == null) return;
            int left = Give(p, inv, s);
            if (left > 0) Spawn(p.room, at, s.Copy(left));
        }

        internal static int Give(Player p, PlayerInventory inv, ItemStack s)
        {
            if (s.Type == Items.CreatureDrops.Heart)
            {
                PlayerSys.PlayerHealth.For(p).Heal(20);
                DamageNumber.OnPlayer(p, "20", DamageNumber.HealLife);
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                return 0;
            }
            if (s.Type == Items.CreatureDrops.Star)
            {
                PlayerSys.PlayerMana.For(p).Restore(100);
                DamageNumber.OnPlayer(p, "100", DamageNumber.HealMana);
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                return 0;
            }
            int left = inv.Add(s);
            if (left < s.Stack) PopupText.Item(p.room, p.mainBodyChunk.pos, s, s.Stack - left);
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
            sp.y = c.y - (Size - size.y) * 0.5f * TerraScale.Px;
            sp.scale = TerraScale.Px;
            sp.rotation = TVel.x * 0.2f * Mathf.Rad2Deg;
            sp.color = TerraLight.Object(room, rCam, _roomCenter, true);
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
