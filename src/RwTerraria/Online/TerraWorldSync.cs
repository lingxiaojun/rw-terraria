using System.Collections.Generic;
using RainMeadow;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Online
{
    // 世界改动的同步：本机先生效再发给同房间的人，拾取与箱子占用由控制者裁决。
    internal static class TerraWorldSync
    {
        private const int OpTile = 1, OpWall = 2, OpRope = 3, OpFurnitureAdd = 5, OpFurnitureRemove = 6, OpFloor = 7, OpNativeWall = 8;

        private sealed class Pending
        {
            internal readonly HashSet<int> Tiles = new HashSet<int>(), Walls = new HashSet<int>(), Ropes = new HashSet<int>();
            internal readonly List<int> Furniture = new List<int>();
            internal readonly HashSet<Items.PlacedObject> Chests = new HashSet<Items.PlacedObject>();
            internal readonly HashSet<Items.PlacedObject> Signs = new HashSet<Items.PlacedObject>();
            /// <summary>每件 5 个数：起点 x、y（泰拉 px）、箱子 X、Y、物品类型。</summary>
            internal readonly List<int> Flights = new List<int>();
        }

        private static readonly Dictionary<Room, Pending> Edits = new Dictionary<Room, Pending>();
        private static readonly List<WorldItem> NewItems = new List<WorldItem>();
        private static readonly HashSet<Room> Synced = new HashSet<Room>();
        private static int _itemCounter;

        internal static void Enable()
        {
            FineGrid.TileChanged += (g, tx, ty) => Mark(g, p => p.Tiles.Add(g.Index(tx, ty)));
            FineGrid.WallChanged += (g, sx, sy) => Mark(g, p => p.Walls.Add(g.SubIndex(sx, sy)));
            FineGrid.RopeChanged += (g, sx, sy) => Mark(g, p => p.Ropes.Add(g.SubIndex(sx, sy)));
            Stations.Edited += (room, o, added) => Mark(FineGrid.For(room), p =>
            {
                if (added) p.Furniture.AddRange(new[] { OpFurnitureAdd, o.Item, o.X, o.Y, o.FrameX, o.FrameY, o.DoorOpen });
                else p.Furniture.AddRange(new[] { OpFurnitureRemove, o.X, o.Y });
            });
            Items.Signs.Changed+=(room,o)=>Mark(FineGrid.For(room),p=>p.Signs.Add(o));
            Items.Chests.Changed += (room, o) => Mark(FineGrid.For(room), p => p.Chests.Add(o));
            Items.Chests.Flew += (room, from, o, type) => Mark(FineGrid.For(room), p => p.Flights.AddRange(new[] { (int)from.x, (int)from.y, o.X, o.Y, type }));
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (Meadow.InLobby) Flush(self);
            };
            // 门关上房主就冬眠存档：客户端先交出加载着的房间的记录，免得别人不在的房间里的改动进不了存档。
            On.ShelterDoor.Close += (orig, self) =>
            {
                orig(self);
                if (Meadow.InLobby && !Meadow.IsHost && self.room?.game.world != null) HandOverRooms(self.room.game);
            };
        }

        internal static void HandOverRooms(RainWorldGame game)
        {
            foreach (AbstractRoom a in game.world.abstractRooms)
                if (a?.realizedRoom != null)
                {
                    WorldRefresh.Capture(a.realizedRoom);
                    SendRecord(a.realizedRoom);
                }
        }

        private static void Mark(FineGrid g, System.Action<Pending> add)
        {
            if (!Meadow.InLobby || OnlineModule.Applying || g?.Room == null) return;
            if (!Edits.TryGetValue(g.Room, out Pending p)) Edits[g.Room] = p = new Pending();
            add(p);
        }

        private static RoomSession Session(Room room) =>
            room != null && RoomSession.map.TryGetValue(room.abstractRoom, out RoomSession rs) && rs.isActive ? rs : null;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static bool OwnsRoom(Room room) => Session(room) is RoomSession rs ? rs.isOwner : true;

        private static void ToOthers(RoomSession rs, System.Delegate rpc, params object[] args)
        {
            foreach (OnlinePlayer p in rs.participants) if (!p.isMe) p.InvokeRPC(rpc, args);
        }

        private static void Flush(RainWorldGame game)
        {
            var unsent = new List<Room>();
            foreach (var kv in Edits)
            {
                Room room = kv.Key;
                RoomSession rs = Session(room);
                if (room.game != game) continue;
                // 刚进房、联机会话还没激活的那几帧先留着，激活后再发，不然改动丢了、方块会被控制者的记录盖回去
                if (rs == null) { unsent.Add(room); continue; }
                int[] data = Encode(FineGrid.For(room), kv.Value);
                if (data.Length > 0) ToOthers(rs, ApplyEdits, rs, data);
                foreach(Items.PlacedObject sign in kv.Value.Signs)ToOthers(rs,SignState,rs,sign.X,sign.Y,sign.Name);
                foreach (Items.PlacedObject o in kv.Value.Chests)
                    if (FurnitureGrid.For(FineGrid.For(room)).Objects.Contains(o)) ToOthers(rs, ChestState, rs, o.X, o.Y, Items.Chests.Encode(o) ?? "");
                if (kv.Value.Flights.Count > 0) ToOthers(rs, ChestFlights, rs, kv.Value.Flights.ToArray());
            }
            foreach (Room room in new List<Room>(Edits.Keys))
                if (!unsent.Contains(room) || room.abstractRoom.realizedRoom != room) Edits.Remove(room);
            StackTimeout(game);
            foreach (WorldItem it in NewItems)
                if (!it.slatedForDeletetion && Session(it.room) is RoomSession rs) ToOthers(rs, Appeared, rs, it.NetId, it.Stack.Type, it.Stack.Stack, (int)it.Stack.Prefix, it.Stack.Data ?? "", it.TPos.x, it.TPos.y, it.TVel.x, it.TVel.y, it.NoGrabDelay, it.Floats);
            NewItems.Clear();
            Player me = PlayerSys.TerraPlayers.Local(game);
            if (me?.room != null && Session(me.room) is RoomSession cur && !cur.isOwner && Synced.Add(me.room)) cur.owner.InvokeRPC(RequestRoom, cur);
        }

        [RPCMethod]
        private static void SignState(RoomSession rs,int x,int y,string text)
        {
            Room room=rs?.absroom?.realizedRoom;if(room==null)return;
            Items.PlacedObject o=Stations.At(room,x,y);if(o?.Tile!=55)return;
            o.Name=(text??"").Substring(0,Mathf.Min(text?.Length??0,120));
        }
        private static int[] Encode(FineGrid g, Pending p)
        {
            var d = new List<int>(p.Furniture);
            foreach (int i in p.Tiles)
            {
                int tx = i % g.TilesW, ty = i / g.TilesW;
                d.Add(OpTile); d.Add(tx); d.Add(ty);
                for (int k = 0; k < 4; k++)
                {
                    int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1);
                    d.Add(!g.Solid(sx, sy) ? -1 : g.Placed.TryGetValue(g.SubIndex(sx, sy), out int kind) ? kind : 0);
                }
                for (int k = 0; k < 4; k++) d.Add(g.ShapeAt(tx * 2 + (k & 1), ty * 2 + (k >> 1)));
                d.Add(g.PlacedBeams.TryGetValue(i, out int rods) ? rods : 0);
                d.Add(g.RemovedBeams.Contains(i) ? 1 : 0);
                d.Add(OpFloor); d.Add(tx); d.Add(ty); d.Add(g.RemovedFloors.Contains(i) ? 1 : 0);
                d.Add(OpNativeWall); d.Add(tx); d.Add(ty); d.Add(g.RemovedWalls.Contains(i) ? 1 : 0);
            }
            foreach (int i in p.Walls) { d.Add(OpWall); d.Add(i); d.Add(g.Walls.TryGetValue(i, out int w) ? w : 0); }
            foreach (int i in p.Ropes) { d.Add(OpRope); d.Add(i); d.Add(g.Ropes.TryGetValue(i, out int r) ? r : 0); }
            return d.ToArray();
        }

        [RPCMethod]
        private static void ApplyEdits(RoomSession rs, int[] d)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null) return;
            FineGrid g = FineGrid.For(room);
            OnlineModule.Applying = true;
            try
            {
                for (int n = 0; n < d.Length;)
                {
                    switch (d[n++])
                    {
                        case OpTile:
                            int tx = d[n++], ty = d[n++];
                            for (int k = 0; k < 4; k++)
                            {
                                int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1), v = d[n++];
                                g.Force(sx, sy, v >= 0);
                                g.SetPlaced(sx, sy, Mathf.Max(v, 0));
                            }
                            for (int k = 0; k < 4; k++) WorldRefresh.SetShape(g, tx * 2 + (k & 1), ty * 2 + (k >> 1), d[n++]);
                            g.SetBeams(tx, ty, d[n++], d[n++] != 0);
                            break;
                        case OpWall: { int i = d[n++]; g.SetWall(i % g.Width, i / g.Width, d[n++]); break; }
                        case OpFloor: { int x=d[n++],y=d[n++];g.SetFloorRemoved(x,y,d[n++]!=0);break; }
                        case OpNativeWall: { int x=d[n++],y=d[n++];g.SetWallRemoved(x,y,d[n++]!=0);break; }
                        case OpRope: { int i = d[n++]; g.SetRope(i % g.Width, i / g.Width, d[n++]); break; }
                        case OpFurnitureAdd: Stations.Restore(room, d[n++], d[n++], d[n++], d[n++], d[n++], d[n++]); break;
                        case OpFurnitureRemove:
                            Items.PlacedObject o = Stations.At(room, d[n++], d[n++]);
                            if (o != null) FurnitureGrid.For(g).Remove(o);
                            break;
                        default: return;
                    }
                }
            }
            finally { OnlineModule.Applying = false; }
        }

        [RPCMethod]
        private static void ChestState(RoomSession rs, int x, int y, string code)
        {
            Items.PlacedObject o = ChestAt(rs, x, y);
            if (o != null) Items.Chests.Apply(o, code);
        }

        private static readonly Dictionary<string, OnlinePlayer> ChestUsers = new Dictionary<string, OnlinePlayer>();

        private static string ChestKey(Room room, int x, int y) => room.abstractRoom.name + "," + x + "," + y;

        private static Items.PlacedObject ChestAt(RoomSession rs, int x, int y)
        {
            Room room = rs?.absroom?.realizedRoom;
            Items.PlacedObject o = room == null ? null : Stations.At(room, x, y);
            return o?.Items != null && o.X == x && o.Y == y ? o : null;
        }

        private static OnlinePlayer UserOf(RoomSession rs, Room room, Items.PlacedObject o)
        {
            if (!ChestUsers.TryGetValue(ChestKey(room, o.X, o.Y), out OnlinePlayer u)) return null;
            foreach (OnlinePlayer p in rs.participants) if (p == u) return u;
            return null;
        }

        internal static bool ChestBusy(Room room, Items.PlacedObject o) => Session(room) is RoomSession rs && UserOf(rs, room, o) is OnlinePlayer u && !u.isMe;

        internal static bool TryUseChest(Room room, Items.PlacedObject o)
        {
            if (!(Session(room) is RoomSession rs)) return true;
            if (UserOf(rs, room, o) is OnlinePlayer u && !u.isMe) return false;
            if (!rs.isOwner)
            {
                rs.owner.InvokeRPC(RequestChest, rs, o.X, o.Y);
                return false;
            }
            ChestUsers[ChestKey(room, o.X, o.Y)] = OnlineManager.mePlayer;
            ToOthers(rs, ChestUser, rs, o.X, o.Y, (int)OnlineManager.mePlayer.inLobbyId);
            return true;
        }

        internal static void ChestClosed(Room room, Items.PlacedObject o)
        {
            ChestUsers.Remove(ChestKey(room, o.X, o.Y));
            if (Session(room) is RoomSession rs) ToOthers(rs, ChestUser, rs, o.X, o.Y, -1);
        }

        [RPCMethod]
        private static void RequestChest(RPCEvent rpc, RoomSession rs, int x, int y)
        {
            Items.PlacedObject o = ChestAt(rs, x, y);
            if (o == null || UserOf(rs, rs.absroom.realizedRoom, o) is OnlinePlayer u && u != rpc.from) return;
            ChestUsers[ChestKey(rs.absroom.realizedRoom, x, y)] = rpc.from;
            foreach (OnlinePlayer p in rs.participants) if (!p.isMe && p != rpc.from) p.InvokeRPC(ChestUser, rs, x, y, (int)rpc.from.inLobbyId);
            rpc.from.InvokeRPC(ChestGranted, rs, x, y, Items.Chests.Encode(o) ?? "");
        }

        [RPCMethod]
        private static void ChestUser(RoomSession rs, int x, int y, int user)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null) return;
            OnlinePlayer who = null;
            foreach (OnlinePlayer p in rs.participants) if (p.inLobbyId == user) who = p;
            if (who == null) ChestUsers.Remove(ChestKey(room, x, y));
            else ChestUsers[ChestKey(room, x, y)] = who;
        }

        [RPCMethod]
        private static void ChestFlights(RoomSession rs, int[] d)
        {
            OnlineModule.Applying = true;
            try
            {
                for (int n = 0; n + 4 < d.Length; n += 5)
                    if (ChestAt(rs, d[n + 2], d[n + 3]) is Items.PlacedObject o) Items.Chests.Fly(rs.absroom.realizedRoom, new Vector2(d[n], d[n + 1]), o, d[n + 4]);
            }
            finally { OnlineModule.Applying = false; }
        }

        // 快速堆叠交给房间控制者执行，物品在路上时不在任何一边的背包里。

        private sealed class StackWait
        {
            internal RoomSession Session;
            internal OnlinePlayer Owner;
            internal int[] Slots;
            internal ItemStack[] Items;
        }

        private static StackWait _stack;

        internal static bool StackPending => _stack != null;

        private static string Pack(ItemStack[] items) => string.Join("\n", System.Array.ConvertAll(items, s => s?.Encode() ?? ""));

        private static ItemStack[] Unpack(string s) => System.Array.ConvertAll(s.Split('\n'), ItemStack.Decode);

        internal static bool StackOnOwner(Room room, Vector2 pos, int[] slots, ItemStack[] items, bool smart)
        {
            if (!(Session(room) is RoomSession rs) || rs.isOwner) return false;
            _stack = new StackWait { Session = rs, Owner = rs.owner, Slots = slots, Items = items };
            rs.owner.InvokeRPC(StackRequest, rs, slots, Pack(items), smart, pos.x, pos.y);
            return true;
        }

        private static void StackTimeout(RainWorldGame game)
        {
            if (_stack == null || _stack.Session.isActive && _stack.Session.owner == _stack.Owner) return;
            StackWait w = _stack;
            _stack = null;
            if (PlayerSys.TerraPlayers.Local(game) is Player p && p.room != null) Items.Chests.StackReturned(p, w.Slots, w.Items, new bool[w.Slots.Length], new List<Items.PlacedObject>());
        }

        [RPCMethod]
        private static void StackRequest(RPCEvent rpc, RoomSession rs, int[] slots, string items, bool smart, float x, float y)
        {
            Room room = rs?.absroom?.realizedRoom;
            ItemStack[] src = Unpack(items);
            var blocked = new bool[src.Length];
            var busy = new List<int>();
            if (room != null)
                foreach (Items.PlacedObject o in Items.Chests.Transfer(room, new Vector2(x, y), src, smart, o => UserOf(rs, room, o) != null, blocked)) busy.AddRange(new[] { o.X, o.Y });
            rpc.from.InvokeRPC(StackResult, rs, slots, Pack(src), System.Array.ConvertAll(blocked, b => b ? 1 : 0), busy.ToArray());
        }

        [RPCMethod]
        private static void StackResult(RoomSession rs, int[] slots, string items, int[] blocked, int[] busy)
        {
            if (_stack == null) return;
            _stack = null;
            Player p = PlayerSys.TerraPlayers.Local(rs.absroom.world.game);
            if (p?.room == null) return;
            var chests = new List<Items.PlacedObject>();
            for (int n = 0; n + 1 < busy.Length; n += 2)
                if (ChestAt(rs, busy[n], busy[n + 1]) is Items.PlacedObject o) chests.Add(o);
            Items.Chests.StackReturned(p, slots, Unpack(items), System.Array.ConvertAll(blocked, b => b != 0), chests);
        }

        [RPCMethod]
        private static void ChestGranted(RoomSession rs, int x, int y, string code)
        {
            Items.PlacedObject o = ChestAt(rs, x, y);
            Player me = o == null ? null : PlayerSys.TerraPlayers.Local(rs.absroom.realizedRoom.game);
            if (me?.room == rs.absroom.realizedRoom) Items.Chests.Granted(me, o, code);
            else if (o != null) ChestClosed(rs.absroom.realizedRoom, o);
        }

        [RPCMethod]
        private static void RequestRoom(RPCEvent rpc, RoomSession rs)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null) return;
            WorldRefresh.Capture(room);
            RoomRecord rec = WorldRefresh.Record(room);
            if (rec != null) rpc.from.InvokeRPC(RoomState, rs, rec.Encode());
            if (FurnitureGrid.TryGet(FineGrid.For(room), out FurnitureGrid f))
                foreach (Items.PlacedObject o in f.Objects)
                    if (o.Items != null && UserOf(rs, room, o) is OnlinePlayer u) rpc.from.InvokeRPC(ChestUser, rs, o.X, o.Y, (int)u.inLobbyId);
            foreach (WorldItem it in WorldItem.Live)
                if (it.room == room && !it.slatedForDeletetion)
                    rpc.from.InvokeRPC(Appeared, rs, it.NetId, it.Stack.Type, it.Stack.Stack, (int)it.Stack.Prefix, it.Stack.Data ?? "", it.TPos.x, it.TPos.y, it.TVel.x, it.TVel.y, it.NoGrabDelay, it.Floats);
        }

        [RPCMethod]
        private static void RoomState(RoomSession rs, string encoded)
        {
            Room room = rs?.absroom?.realizedRoom;
            RoomRecord rec = RoomRecord.Decode(encoded);
            if (room == null || rec == null) return;
            OnlineModule.Applying = true;
            try
            {
                WorldRefresh.Wipe(room, items: false);
                RoomStore.For(room.game)?.Add(rec);
                WorldRefresh.Apply(room, rec);
            }
            finally { OnlineModule.Applying = false; }
        }

        internal static void RoomUnloaded(Room room)
        {
            Synced.Remove(room);
            Edits.Remove(room);
            SendRecord(room);
        }

        private static void SendRecord(Room room)
        {
            RoomRecord rec = WorldRefresh.Record(room);
            if (rec == null) return;
            string encoded = rec.Encode();
            foreach (OnlinePlayer p in OnlineManager.players) if (!p.isMe) p.InvokeRPC(Record, encoded);
        }

        [RPCMethod]
        private static void Record(string encoded)
        {
            RoomRecord rec = RoomRecord.Decode(encoded);
            if (rec == null || !(RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game)) return;
            if (game.world?.GetAbstractRoom(rec.Name)?.realizedRoom != null) return;
            RoomStore.For(game)?.Add(rec);
        }

        internal static void SendSummon(string region, string room)
        {
            foreach (OnlinePlayer p in OnlineManager.players) if (!p.isMe) p.InvokeRPC(Summon, region, room);
        }

        [RPCMethod]
        private static void Summon(string region, string room)
        {
            if (!(RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game)) return;
            Player p = PlayerSys.TerraPlayers.Local(game);
            if (p?.room == null || p.dead || p.room.abstractRoom.name == room) return;
            System.Func<Room, UnityEngine.Vector2?> where = r => Developer.DeveloperTravel.Landing(r, null);
            string err = string.Equals(region, p.room.world.region.name, System.StringComparison.OrdinalIgnoreCase)
                ? WorldSys.RoomWarp.Start(p, room, where) : WorldSys.RegionWarp.Start(p, region, room, where);
            Core.Log.Info($"boss summon to {region}/{room}: {err ?? "warping"}");
        }

        internal static void SpendKarma(bool flowerFirst) => OnlineManager.lobby.owner.InvokeRPC(KarmaSpent, flowerFirst);

        [RPCMethod]
        private static void KarmaSpent(bool flowerFirst)
        {
            if (RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game) PlayerSys.EchoPowers.SpendKarma(game, flowerFirst);
        }

        internal static void SendFlag(int op, string key, string value, bool everywhere, bool milestone)
        {
            foreach (OnlinePlayer p in OnlineManager.players) if (!p.isMe) p.InvokeRPC(Flag, op, key, value ?? "", value == null, everywhere, milestone);
        }

        [RPCMethod]
        private static void Flag(int op, string key, string value, bool delete, bool everywhere, bool milestone)
        {
            if (!(RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game)) return;
            OnlineModule.Applying = true;
            System.IDisposable scope = milestone ? Progression.SaveFlags.Milestone() : null;
            try
            {
                if (op == (int)OnlineModule.FlagOp.Set) Progression.SaveFlags.Set(game, key);
                else if (op == (int)OnlineModule.FlagOp.Clear) Progression.SaveFlags.Clear(game, key);
                else if (op == (int)OnlineModule.FlagOp.Add) Progression.Story.ApplyAdd(game, key, value);
                else Progression.SaveFlags.SetValue(game, key, delete ? null : RotGrowth.MergeElsewhere(game, key, Cobwebs.MergeElsewhere(game, key, value)), everywhere);
                if (op == (int)OnlineModule.FlagOp.Set) LifeCrystals.TakenElsewhere(game, key);
            }
            finally
            {
                scope?.Dispose();
                OnlineModule.Applying = false;
            }
        }

        internal static void ItemCreated(WorldItem it)
        {
            if (it.NetId == 0) it.NetId = (OnlineManager.mePlayer.inLobbyId << 20) | (++_itemCounter & 0xFFFFF);
            NewItems.Add(it);
        }

        private static OnlinePlayer Authority(WorldItem it, RoomSession rs)
        {
            int creator = it.NetId >> 20;
            foreach (OnlinePlayer p in rs.participants) if (p.inLobbyId == creator) return p;
            return rs.owner;
        }

        internal static bool RequestPickup(WorldItem it)
        {
            RoomSession rs = Session(it.room);
            if (rs == null || it.NetId == 0) return false;
            OnlinePlayer a = Authority(it, rs);
            if (a == null || a.isMe) return false;
            a.InvokeRPC(Pickup, rs, it.NetId);
            return true;
        }

        internal static void ItemDestroyed(WorldItem it)
        {
            RoomSession rs = Session(it.room);
            if (rs == null || it.NetId == 0 || Authority(it, rs)?.isMe != true) return;
            NewItems.Remove(it);
            ToOthers(rs, Gone, rs, it.NetId);
        }

        private static WorldItem Find(RoomSession rs, int id)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null) return null;
            foreach (WorldItem it in WorldItem.Live) if (it.NetId == id && it.room == room && !it.slatedForDeletetion) return it;
            return null;
        }

        [RPCMethod]
        private static void Appeared(RoomSession rs, int id, int type, int stack, int prefix, string data, float x, float y, float vx, float vy, int noGrab, bool floats)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null || Find(rs, id) != null) return;
            OnlineModule.Applying = true;
            try
            {
                WorldItem it = WorldItem.Restore(room, new Vector2(x, y), type, stack, prefix, data == "" ? null : data);
                it.NetId = id;
                it.TVel = new Vector2(vx, vy);
                it.NoGrabDelay = noGrab;
                it.Floats = floats;
            }
            finally { OnlineModule.Applying = false; }
        }

        [RPCMethod]
        private static void Gone(RoomSession rs, int id)
        {
            WorldItem it = Find(rs, id);
            if (it == null) return;
            OnlineModule.Applying = true;
            try { it.Destroy(); }
            finally { OnlineModule.Applying = false; }
        }

        [RPCMethod]
        private static void Pickup(RPCEvent rpc, RoomSession rs, int id)
        {
            WorldItem it = Find(rs, id);
            if (it == null) return;
            ItemStack s = it.Stack;
            it.Destroy();
            rpc.from.InvokeRPC(Grant, 0, s.Encode());
        }

        [RPCMethod]
        private static void Grant(int coins, string stack)
        {
            if (!(RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game) || !(PlayerSys.TerraPlayers.Local(game) is Player p) || p.room == null) return;
            WorldItem.Receive(p, coins, ItemStack.Decode(stack));
        }

        internal static void ShopRequest(Room room, int op, int slot, string seen, int paid, string item)
        {
            if (Session(room) is RoomSession rs) rs.owner.InvokeRPC(ShopApply, rs, op, slot, seen, paid, item);
        }

        [RPCMethod]
        private static void ShopApply(RPCEvent rpc, RoomSession rs, int op, int slot, string seen, int paid, string item)
        {
            Room room = rs?.absroom?.realizedRoom;
            long coins = paid;
            ItemStack give = ItemStack.Decode(item);
            if (room != null) City.Shop.Apply(room, (City.Shop.Op)op, slot, seen, paid, give, out coins, out give);
            if (coins > 0 || give != null) rpc.from.InvokeRPC(Grant, (int)coins, give?.Encode() ?? "");
        }
    }
}
