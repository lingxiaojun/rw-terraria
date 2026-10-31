using System;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 同区域换房：先实体化目标房间，就绪后再搬玩家并切相机到最近一屏。
    internal static class RoomWarp
    {
        private const int Timeout = 400;

        private static Player _player;
        private static string _room;
        private static Func<Room, Vector2?> _where;
        private static Action<bool, string> _done;
        private static int _ticks;
        private static Room _source, _destination;
        private static float _started;
        private static bool _frozen;
        private static int _startFrame;
        internal static string LastError { get; private set; }
        internal static string PhaseName => _destination == null ? "roomLoading" : "cameraLoading";

        internal static bool Busy => _player != null;
        internal static bool CanCancel => Busy && _destination == null;

        internal static bool? LastResult { get; private set; }

        internal static void Cancel()
        {
            if (_player != null) Finish(false, "cancelled");
        }

        internal static string Start(Player p, string room, Func<Room, Vector2?> where, Action<bool, string> done = null)
        {
            if (p?.room == null || p.dead || p.inShortcut) return "unavailable";
            OverWorld ow = p.room.game.overWorld;
            if (Busy || RegionWarp.Busy || ow.worldLoader != null || ow.reportBackToGate != null || Progression.Gates.Cycling(p.room)) return "busy";
            AbstractRoom a = p.room.world.GetAbstractRoom(room);
            if (a == null || a.offScreenDen || p.room.world.DisabledMapRooms.Contains(room)) return "missing";
            _player = p;
            _room = room;
            _where = where;
            _done = done;
            _ticks = 0;
            LastResult = null; LastError = null; _destination = null; _source = p.room;
            _started = Time.realtimeSinceStartup; _frozen = TerraInput.Frozen; TerraInput.Frozen = true;
            _startFrame = Time.frameCount;
            return null;
        }

        internal static void Tick(Player p)
        {
            if (p != _player) return;
            try { Update(p); }
            catch (Exception e) { Log.Error("room warp: " + e); Finish(false, "loadError"); }
        }

        private static void Update(Player p)
        {
            if (Time.frameCount == _startFrame) return;
            if (_destination != null)
            {
                RoomCamera camera = _destination.game.cameras[0];
                if (camera.room == _destination && camera.loadingRoom == null) Finish(true, _room);
                else if (Time.realtimeSinceStartup - _started > 15f) Finish(false, "cameraTimeout");
                return;
            }
            AbstractRoom a = p.room?.world?.GetAbstractRoom(_room);
            if (a == null || a.offScreenDen) { Finish(false, "missing"); return; }
            if (p.dead || p.room != _source) { Finish(false, "unavailable"); return; }
            if (++_ticks > Timeout || Time.realtimeSinceStartup - _started > 15f) { Log.Info("room warp wait: " + State(p, a)); Finish(false, "roomTimeout"); return; }
            if (a.realizedRoom == null) { p.room.world.ActivateRoom(a); return; }
            Room dest = a.realizedRoom;
            if (!dest.ReadyForPlayer || !dest.shortCutsReady) return;
            Vector2? pos = _where(dest);
            if (!pos.HasValue) { Finish(false, "noSpot"); return; }
            Move(p, dest, pos.Value);
            _destination = dest;
        }

        private static string State(Player p, AbstractRoom a)
        {
            Room r = a?.realizedRoom;
            if (r == null) return "not realized";
            return $"fullyLoaded {r.fullyLoaded}, shortcuts {r.shortCutsReady}, readyForNonAI {r.readyForNonAICreaturesToEnter}, wait {r.waitToEnterAfterFullyLoaded}, active {p.room.world.activeRooms.Contains(r)}";
        }

        private static void Finish(bool ok, string what)
        {
            Log.Info($"room warp {(ok ? "done" : "failed")}: {what}");
            AutoTest.Runner.Trace($"room warp {(ok ? "done" : "failed")}: {what}");
            LastResult = ok;
            LastError = ok ? null : what;
            Log.Info($"room warp elapsed {Time.realtimeSinceStartup - _started:0.000}s ({_ticks} ticks)");
            TerraInput.Frozen = _frozen;
            _player = null;
            _where = null;
            _source = _destination = null;
            Action<bool, string> done = _done; _done = null;
            done?.Invoke(ok, ok ? null : what);
        }

        internal static int NearestCamera(Room room, Vector2 pos)
        {
            int index = 0;
            float best = float.MaxValue;
            for (int i = 0; i < room.cameraPositions.Length; i++)
            {
                float d = (room.cameraPositions[i] + new Vector2(700f, 400f) - pos).sqrMagnitude;
                if (d < best) { best = d; index = i; }
            }
            return index;
        }

        private static void Move(Player p, Room dest, Vector2 pos)
        {
            Detach(p);
            if (p.room != dest)
            {
                p.room?.RemoveObject(p);
                p.abstractCreature.Move(dest.GetWorldCoordinate(pos));
                p.PlaceInRoom(dest);
            }
            else p.abstractCreature.pos = dest.GetWorldCoordinate(pos);
            p.SuperHardSetPosition(pos);
            foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
            if (dest.game.session is StoryGameSession s && dest.world.region != null)
                s.saveState.regionStates[dest.world.region.regionNumber]?.ReportRoomVisited(dest.abstractRoom.name);
            RoomCamera cam = dest.game.cameras[0];
            int index = NearestCamera(dest, pos);
            cam.virtualMicrophone.AllQuiet();
            cam.MoveCamera(dest, index);
        }

        // Warp only the player. Grasp/stick links to creatures in another region otherwise recurse
        // through AbstractPhysicalObject.Move using that creature's old world and room indices.
        internal static void Detach(Player p)
        {
            for (int i = 0; i < p.grasps.Length; i++)
                if (p.grasps[i] != null) p.ReleaseGrasp(i);
            for (int i = p.grabbedBy.Count - 1; i >= 0; i--) p.grabbedBy[i].Release();
            foreach (AbstractPhysicalObject connected in p.abstractCreature.GetAllConnectedObjects())
                if (connected != p.abstractCreature && connected.realizedObject is Spear spear && spear.mode == Weapon.Mode.StuckInCreature)
                    spear.ChangeMode(Weapon.Mode.Free);
            p.abstractCreature.LoseAllStuckObjects();
        }
    }
}
