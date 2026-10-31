using System.Collections.Generic;
using RainMeadow;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Online
{
    // 世界改动的同步：挖放、墙、绳、横杆、家具在本机先生效再发给同房间的人；地上物品由生成它的游戏负责
    // （生成者不在房间时由房间控制者负责），拾取要它确认；进别人控制的房间时取一次控制者的房间状态；卸下房间时把房间记录发给所有人，补齐不在场的人。
    internal static class TerraWorldSync
    {
        private const int OpTile = 1, OpWall = 2, OpRope = 3, OpBeam = 4, OpFurnitureAdd = 5, OpFurnitureRemove = 6;

        private sealed class Pending
        {
            internal readonly HashSet<int> Tiles = new HashSet<int>(), Walls = new HashSet<int>(), Ropes = new HashSet<int>(), Beams = new HashSet<int>();
            internal readonly List<int> Furniture = new List<int>();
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
            FineGrid.BeamChanged += (g, tx, ty) => Mark(g, p => p.Beams.Add(g.Index(tx, ty)));
            Stations.Edited += (room, o, added) => Mark(FineGrid.For(room), p =>
            {
                if (added) p.Furniture.AddRange(new[] { OpFurnitureAdd, o.Item, o.X, o.Y, o.FrameX, o.FrameY, o.DoorOpen });
                else p.Furniture.AddRange(new[] { OpFurnitureRemove, o.X, o.Y });
            });
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (Meadow.InLobby) Flush(self);
            };
            // 门关上房主就冬眠存档：客户端先交出加载着的房间的记录，免得别人不在的房间里的改动进不了存档
            On.ShelterDoor.Close += (orig, self) =>
            {
                orig(self);
                if (!Meadow.InLobby || Meadow.IsHost || self.room?.game.world == null) return;
                foreach (AbstractRoom a in self.room.game.world.abstractRooms)
                    if (a?.realizedRoom != null)
                    {
                        WorldRefresh.Capture(a.realizedRoom);
                        SendRecord(a.realizedRoom);
                    }
            };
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
            foreach (var kv in Edits)
            {
                Room room = kv.Key;
                RoomSession rs = Session(room);
                if (rs == null || room.game != game) continue;
                int[] data = Encode(FineGrid.For(room), kv.Value);
                if (data.Length > 0) ToOthers(rs, ApplyEdits, rs, data);
            }
            Edits.Clear();
            foreach (WorldItem it in NewItems)
                if (!it.slatedForDeletetion && Session(it.room) is RoomSession rs) ToOthers(rs, Appeared, rs, it.NetId, it.Stack.Type, it.Stack.Stack, (int)it.Stack.Prefix, it.TPos.x, it.TPos.y, it.TVel.x, it.TVel.y, it.NoGrabDelay, it.Floats);
            NewItems.Clear();
            // 进了别人控制的房间：取一次控制者的房间状态
            Player me = PlayerSys.TerraPlayers.Local(game);
            if (me?.room != null && Session(me.room) is RoomSession cur && !cur.isOwner && Synced.Add(me.room)) cur.owner.InvokeRPC(RequestRoom, cur);
        }

        // 每条：类型 + 参数；格子按 4 个小格各记 -1（空）、0（实心无类型）或放置的 tile 类型
        private static int[] Encode(FineGrid g, Pending p)
        {
            var d = new List<int>();
            foreach (int i in p.Tiles)
            {
                int tx = i % g.TilesW, ty = i / g.TilesW;
                d.Add(OpTile); d.Add(tx); d.Add(ty);
                for (int k = 0; k < 4; k++)
                {
                    int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1);
                    d.Add(!g.Solid(sx, sy) ? -1 : g.Placed.TryGetValue(g.SubIndex(sx, sy), out int kind) ? kind : 0);
                }
            }
            foreach (int i in p.Walls) { d.Add(OpWall); d.Add(i); d.Add(g.Walls.TryGetValue(i, out int w) ? w : 0); }
            foreach (int i in p.Ropes) { d.Add(OpRope); d.Add(i); d.Add(g.Ropes.TryGetValue(i, out int r) ? r : 0); }
            foreach (int i in p.Beams) { d.Add(OpBeam); d.Add(i); }
            d.AddRange(p.Furniture);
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
                            break;
                        case OpWall: { int i = d[n++]; g.SetWall(i % g.Width, i / g.Width, d[n++]); break; }
                        case OpRope: { int i = d[n++]; g.SetRope(i % g.Width, i / g.Width, d[n++]); break; }
                        case OpBeam: { int i = d[n++]; g.RemoveBeam(i % g.TilesW, i / g.TilesW); break; }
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
        private static void RequestRoom(RPCEvent rpc, RoomSession rs)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null) return;
            WorldRefresh.Capture(room);
            RoomRecord rec = WorldRefresh.Record(room);
            if (rec != null) rpc.from.InvokeRPC(RoomState, rs, rec.Encode());
            foreach (WorldItem it in WorldItem.Live)
                if (it.room == room && !it.slatedForDeletetion)
                    rpc.from.InvokeRPC(Appeared, rs, it.NetId, it.Stack.Type, it.Stack.Stack, (int)it.Stack.Prefix, it.TPos.x, it.TPos.y, it.TVel.x, it.TVel.y, it.NoGrabDelay, it.Floats);
        }

        // 换成控制者的地形与家具（地上物品另由 Appeared 逐件同步）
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

        // 别人卸下房间时发来的记录：本机没在那个房间里才换上
        [RPCMethod]
        private static void Record(string encoded)
        {
            RoomRecord rec = RoomRecord.Decode(encoded);
            if (rec == null || !(RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game)) return;
            if (game.world?.GetAbstractRoom(rec.Name)?.realizedRoom != null) return;
            RoomStore.For(game)?.Add(rec);
        }

        // ---- 剧情标记 ----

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
                else Progression.SaveFlags.SetValue(game, key, delete ? null : value, everywhere);
            }
            finally
            {
                scope?.Dispose();
                OnlineModule.Applying = false;
            }
        }

        // ---- 地上物品 ----

        internal static void ItemCreated(WorldItem it)
        {
            if (it.NetId == 0) it.NetId = (OnlineManager.mePlayer.inLobbyId << 20) | (++_itemCounter & 0xFFFFF);
            NewItems.Add(it);
        }

        // 生成它的游戏还在房间里就由它负责，否则由房间控制者负责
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
        private static void Appeared(RoomSession rs, int id, int type, int stack, int prefix, float x, float y, float vx, float vy, int noGrab, bool floats)
        {
            Room room = rs?.absroom?.realizedRoom;
            if (room == null || Find(rs, id) != null) return;
            OnlineModule.Applying = true;
            try
            {
                WorldItem it = WorldItem.Restore(room, new Vector2(x, y), type, stack, prefix);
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

        // 负责的游戏确认拾取：拿走并通知所有人，把东西给申请者
        [RPCMethod]
        private static void Pickup(RPCEvent rpc, RoomSession rs, int id)
        {
            WorldItem it = Find(rs, id);
            if (it == null) return;
            ItemStack s = it.Stack;
            it.Destroy();
            rpc.from.InvokeRPC(Grant, s.Type, s.Stack, (int)s.Prefix);
        }

        [RPCMethod]
        private static void Grant(int type, int stack, int prefix)
        {
            if (!(RWCustom.Custom.rainWorld.processManager.currentMainLoop is RainWorldGame game) || !(PlayerSys.TerraPlayers.Local(game) is Player p) || p.room == null) return;
            int left = WorldItem.Give(p, PlayerInventory.For(p), new ItemStack(type, stack, prefix));
            if (left > 0) WorldItem.Spawn(p.room, PlayerSys.PlayerBody.For(p).Center, new ItemStack(type, left, prefix));
        }
    }
}
