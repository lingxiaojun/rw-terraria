using System;
using System.Collections.Generic;
using MonoMod.Cil;
using MoreSlugcats;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 跨区域传送：目标世界与落点都就绪后才走雨世界正常的换世界流程。
    internal sealed class RegionWarp : ISpecialWarp
    {
        private enum Phase { Starting, Loading, Room, Landing, FadeOut, Camera, FadeIn }
        private static RegionWarp _active;
        private static readonly List<WorldLoader> Discarded = new List<WorldLoader>();
        private readonly Player _player;
        private readonly Pylon _target;
        private readonly string _region, _room;
        private readonly Func<Room, Vector2?> _where;
        private readonly Action<bool, string> _done;
        private readonly Room _source;
        private readonly float _started;
        private WorldLoader _loader;
        private Room _destination;
        private Vector2 _position;
        private Phase _phase;
        private FadeOut _fade;
        private float _phaseStarted;
        private int _phaseTicks;
        private int _lastTick = -1;
        private readonly int _startFrame;
        private bool _committed;

        internal static bool Busy => _active != null;
        internal static bool Holds(Player p) => _active != null && _active._player == p;
        internal static bool CanCancel => _active != null && !_active._committed;
        internal static bool? LastResult { get; private set; }
        internal static string LastError { get; private set; }
        internal static string PhaseName => _active == null ? "regionLoading" : _active._phase == Phase.Room ? "roomLoading" : _active._phase == Phase.Landing ? "landingLoading" : _active._phase == Phase.Camera || _active._phase == Phase.FadeIn ? "cameraLoading" : "regionLoading";

        private static bool _switching;

        internal static void Enable()
        {
            // 本传送换世界时跳过强制整堆回收
            IL.OverWorld.WorldLoaded += il =>
            {
                var c = new ILCursor(il);
                if (c.TryGotoNext(MoveType.Before, i => i.MatchCall(typeof(GC), nameof(GC.Collect))))
                {
                    c.Remove();
                    c.EmitDelegate<Action>(() => { if (!_switching) GC.Collect(); });
                }
                else Log.Error("region warp: GC.Collect not found in OverWorld.WorldLoaded");
            };
            On.RainWorldGame.ShutDownProcess += (orig, game) =>
            {
                if (_active?._source.game == game) _active.Finish(false, "cancelled");
                RoomWarp.Cancel();
                WorldMapData.Reset(game);
                orig(game);
            };
            // 被取消的加载器仍要主线程确认才能让工作线程结束
            On.MainLoopProcess.RawUpdate += (orig, process, dt) =>
            {
                orig(process, dt);
                if (Discarded.Count == 0) return;
                var loader = Discarded[0];
                try
                {
                    if (!loader.Finished) loader.Update();
                    else if (Prepare(loader.ReturnWorld()))
                    {
                        // 与当前世界共用的门房间不卸
                        World dropped = loader.ReturnWorld();
                        foreach (Room r in dropped.activeRooms)
                            if (r.world == dropped && dropped.game.world.GetAbstractRoom(r.abstractRoom.name)?.realizedRoom == null) r.Unloaded();
                        Discarded.RemoveAt(0);
                    }
                }
                catch (Exception e) { Log.Error("discarded warp cleanup: " + e); Discarded.RemoveAt(0); }
            };
        }

        internal static void Cancel()
        {
            if (CanCancel) _active.Finish(false, "cancelled");
        }

        private RegionWarp(Player player, Pylon target, string region, string room, Func<Room, Vector2?> where, Action<bool, string> done)
        {
            _player = player; _target = target; _region = region; _room = room; _where = where;
            _done = done;
            _source = player.room;
            _started = _phaseStarted = Time.realtimeSinceStartup;
            _startFrame = Time.frameCount;
        }

        internal static string Start(Player p, string region, string room, Func<Room, Vector2?> where, Pylon target = null, Action<bool, string> done = null)
        {
            if (p?.room == null || p.dead || p.inShortcut) return "unavailable";
            if (!ContentDb.Layers.RegionCodes().Contains(region) || !Progression.Stages.RegionExists(region)) return "unavailable";
            OverWorld ow = p.room.game.overWorld;
            if (ow.GetRegion(region) == null) return "missing";
            if (Busy || RoomWarp.Busy || ow.worldLoader != null || ow.reportBackToGate != null) return "busy";
            _active = new RegionWarp(p, target, region, room, where, done);
            LastResult = null; LastError = null;
            return null;
        }

        internal static void Tick(Player p)
        {
            RegionWarp warp = _active;
            if (warp == null || p != warp._player || warp._lastTick == TerraInput.Ticks) return;
            if (Time.frameCount == warp._startFrame) return;
            warp._lastTick = TerraInput.Ticks;
            try { warp.Update(); }
            catch (Exception e) { Log.Error("region warp: " + e); warp.Finish(false, "loadError"); }
        }

        private void Next(Phase phase)
        {
            Log.Info($"region warp {_phase}: {Time.realtimeSinceStartup - _phaseStarted:0.000}s");
            _phase = phase; _phaseStarted = Time.realtimeSinceStartup; _phaseTicks = 0;
        }

        private static bool Prepare(World world)
        {
            for (int i = world.loadingRooms.Count - 1; i >= 0; i--)
            {
                RoomPreparer preparer = world.loadingRooms[i];
                if (preparer.failed) throw new InvalidOperationException("room preparation failed");
                if (preparer.done) world.loadingRooms.RemoveAt(i);
                else preparer.Update();
            }
            return world.loadingRooms.Count == 0;
        }

        private void Update()
        {
            if (!_committed && (_player.dead || _player.room != _source)) { Finish(false, "unavailable"); return; }
            if (++_phaseTicks > 30 * 40) { Finish(false, _phase == Phase.Loading ? "regionTimeout" : _phase == Phase.Camera ? "cameraTimeout" : "roomTimeout"); return; }
            switch (_phase)
            {
                case Phase.Starting:
                    var ow = _source.game.overWorld;
                    _loader = new WorldLoader(_source.game, ow.PlayerCharacterNumber, ow.PlayerTimelinePosition, false, _region, ow.GetRegion(_region), _source.game.setupValues);
                    _loader.NextActivity(); Next(Phase.Loading); break;
                case Phase.Loading:
                    _loader.Update();
                    if (!_loader.Finished) return;
                    World world = _loader.ReturnWorld();
                    AbstractRoom ar = world.GetAbstractRoom(_room);
                    if (ar == null || ar.offScreenDen || world.DisabledMapRooms.Contains(_room)) { Finish(false, "missing"); return; }
                    // 先对上周期时间，免得避难所门、巢里的生物按周期第 0 拍初始化
                    RainCycle now = _source.world.rainCycle, next = world.rainCycle;
                    next.baseCycleLength = now.baseCycleLength; next.cycleLength = now.cycleLength; next.timer = now.timer;
                    if (now.timer != 0) next.preTimer = next.maxPreTimer = 0;
                    world.ActivateRoom(ar); _destination = ar.realizedRoom;
                    Next(Phase.Room); break;
                case Phase.Room:
                    LevelPreload.Start(_destination);
                    Prepare(_destination.world);
                    // 这里跑 room.Update 会在玩家进入前开打或放过场
                    if (_destination.fullyLoaded && _destination.waitToEnterAfterFullyLoaded > 0) _destination.waitToEnterAfterFullyLoaded--;
                    // 房里的生物到这时才实体化，不等会当面冒出来
                    if (!_destination.ReadyForPlayer || !_destination.shortCutsReady || !_destination.readyForAI || !LevelPainter.Prepared(_destination)) return;
                    Next(Phase.Landing); break;
                case Phase.Landing:
                    if (_target != null && !_target.Placed) Pylons.OnRoomLoaded(_destination);
                    Vector2? at = _where != null ? _where(_destination) : _target?.Placed == true ? Pylons.Feet(_target) : (Vector2?)null;
                    if (!at.HasValue) { Finish(false, "noSpot"); return; }
                    _position = at.Value;
                    _fade = new FadeOut(_source, Color.black, _target == null ? 6f : 24f, false);
                    _source.AddObject(_fade); Next(Phase.FadeOut); break;
                case Phase.FadeOut:
                    if (!_fade.IsDoneFading()) return;
                    Commit(); break;
                case Phase.Camera:
                    RoomCamera camera = _destination.game.cameras[0];
                    if (camera.room != _destination || camera.loadingRoom != null || !Bosses.BossDirector.Settled(_destination)) return;
                    _fade?.Destroy();
                    _fade = new FadeOut(_destination, Color.black, _target == null ? 6f : 24f, true);
                    _destination.AddObject(_fade); Next(Phase.FadeIn); break;
                case Phase.FadeIn:
                    if (_fade == null || _fade.IsDoneFading() || _fade.slatedForDeletetion) Finish(true, _room);
                    break;
            }
        }

        private void Commit()
        {
            OverWorld ow = _source.game.overWorld;
            if (ow.worldLoader != null || ow.reportBackToGate != null) { Finish(false, "busy"); return; }
            RoomWarp.Detach(_player);
            ow.worldLoadedFromWarp = false;
            ow.currentSpecialWarp = OverWorld.SpecialWarpType.WARP_SINGLEROOM;
            ow.specialWarpCallback = this; ow.singleRoomWorldWarpGoal = _room; ow.worldLoader = _loader;
            _committed = true;
            // 换世界不带这些：暴雨已下的标记（不带会再下一遍）、黄昏时间点、洪水位
            RainCycle old = _source.world.rainCycle;
            float rise = _destination.world.RoomToWorldPos(default, _destination.abstractRoom.index).y - _source.world.RoomToWorldPos(default, _source.abstractRoom.index).y;
            _switching = true;
            try { ow.WorldLoaded(false); }
            finally { _switching = false; }
            RainCycle cycle = _destination.world.rainCycle;
            cycle.deathRainHasHit = old.deathRainHasHit;
            cycle.sunDownStartTime = old.sunDownStartTime;
            if (ModManager.PrecycleModule)
            {
                GlobalRain rain = _source.game.globalRain;
                rain.flood += rise;
                if (rain.drainWorldFlood > 0f) rain.drainWorldFlood += rise;
            }
            // 门的新旧两份共用这个图集名，WorldLoaded 卸旧区域时会连新房间的遮罩一起删掉。
            if (_destination.roomRain != null && !Futile.atlasManager.DoesContainElementWithName("RainMask_" + _room))
            {
                UnityEngine.Object.Destroy(_destination.roomRain.shelterTex);
                RoomRain.GenerateShelterTex(_destination.roomRain, _destination);
            }
            Next(Phase.Camera);
        }

        public Room getSourceRoom() => _source;
        [Obsolete] public void NewWorldLoaded() { }
        public void NewWorldLoaded(Room room)
        {
            _destination = room;
            // 目标房间在换世界前加载，回响按当时的旧世界放，换完补上
            GhostWorldPresence ghost = room.world.worldGhost;
            if (ghost?.ghostRoom == room.abstractRoom && !room.updateList.Exists(u => u is Ghost))
            {
                PlacedObject spot = room.roomSettings.placedObjects.Find(o => o.type == PlacedObject.Type.GhostSpot);
                if (spot != null) room.AddObject(new Ghost(room, spot, ghost));
            }
            _player.SuperHardSetPosition(_position);
            foreach (BodyChunk c in _player.bodyChunks) c.vel = Vector2.zero;
            _player.abstractCreature.pos.Tile = room.GetTilePosition(_position);
            RoomCamera camera = room.game.cameras[0];
            camera.virtualMicrophone.AllQuiet();
            camera.MoveCamera(room, RoomWarp.NearestCamera(room, _position));
            if (_target != null) Pylons.ArriveSound(_player);
        }

        private void Finish(bool ok, string reason)
        {
            if (_active != this) return;
            _fade?.Destroy();
            if (!_committed && _loader != null) Discarded.Add(_loader);
            OverWorld ow = _source.game.overWorld;
            if (ow.specialWarpCallback == this) { ow.specialWarpCallback = null; if (ow.worldLoader == _loader) ow.worldLoader = null; }
            LastResult = ok; LastError = ok ? null : reason;
            _active = null;
            string message = $"region warp {(ok ? "done" : "failed")}: {reason}, {Time.realtimeSinceStartup - _started:0.000}s";
            Log.Info(message);
            _done?.Invoke(ok, ok ? null : reason);
        }
    }
}
