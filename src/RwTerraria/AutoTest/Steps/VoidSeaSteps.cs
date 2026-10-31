using RWCustom;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;
using VoidSea;

namespace RwTerraria.AutoTest
{
    // 虚空之海的测试步骤
    internal static class VoidSeaSteps
    {
        private static int _markLife, _markTick;

        internal static void Register()
        {
            RegisterFilter();
            // voidSea [y | dry] [skip] [exit] [ended] [mark] [dropMin dropMax]：
            // y 把脚放到该房间纵坐标（x 缺省 2550，在原版下潜通道 2200~2900 内），dry 站到房间里最近的干地；skip 设 skipVoidSea；exit 直接调 ExitToVoidSeaSlideShow；
            // 打印场景、主蠕虫、相机与玩家状态，ended=false 断言没进结局（无切换进程、未记 ascended、下潜阶段仍为 Start、主蠕虫 Idle）；
            // mark 记下当前生命与 tick，dropMin / dropMax 断言自上次 mark 起每秒失去的生命占最大生命的比例
            Steps.Register("voidSea", a =>
            {
                Player p = Runner.Player;
                VoidSeaScene vs = Scene(p.room);
                if (vs == null) { Runner.Fail("voidSea: no VoidSeaScene in " + p.room?.abstractRoom.name); return () => true; }
                if (a.Has("skip")) p.room.game.rainWorld.skipVoidSea = a.Bool("skip");
                if (a.Has("y")) MountSteps.PlaceFeet(new Vector2(a.Float("x", 2550f), a.Float("y", 0f)));
                if (a.Bool("dry"))
                {
                    IntVector2? t = Steps.FindStandable(p.room, p.room.GetTilePosition(p.mainBodyChunk.pos));
                    if (t.HasValue) MountSteps.PlaceFeet(new Vector2(t.Value.x * 20f + 10f, t.Value.y * 20f));
                    else Runner.Fail("voidSea: no dry floor");
                }
                if (a.Bool("exit")) p.room.game.ExitToVoidSeaSlideShow();
                Report(a, p, vs);
                return () => true;
            });
        }

        private static void RegisterFilter()
        {
        }

        private static VoidSeaScene Scene(Room r)
        {
            if (r == null) return null;
            foreach (UpdatableAndDeletable u in r.updateList)
                if (u is VoidSeaScene v) return v;
            return null;
        }

        private static void Report(StepArgs a, Player p, VoidSeaScene vs)
        {
            RainWorldGame g = p.room.game;
            RoomCamera cam = g.cameras[0];
            string worm = "none";
            foreach (VoidWorm w in vs.worms)
                if (w.mainWorm && w.behavior is VoidWorm.MainWormBehavior mb) worm = $"{mb.phase.value} at {w.chunks[0].pos.y:0}";
            string keeper = "none";
            foreach (UpdatableAndDeletable u in p.room.updateList)
                if (u is VoidSpawnKeeper k) keeper = $"toRoom {k.toRoom} ideal {k.IdealSpawnNumber}";
            int spawn = 0;
            float nearest = float.MaxValue;
            foreach (UpdatableAndDeletable u in p.room.updateList)
                if (u is VoidSpawn s)
                {
                    spawn++;
                    nearest = Mathf.Min(nearest, Vector2.Distance(s.mainBody[0].pos, p.mainBodyChunk.pos));
                }
            PlayerHealth h = PlayerHealth.For(p);
            bool ascended = g.GetStorySession.saveState.deathPersistentSaveData.ascended;
            string upcoming = g.manager.upcomingProcess?.value ?? "none";
            Runner.Write($"voidSea: pos ({p.mainBodyChunk.pos.x:0},{p.mainBodyChunk.pos.y:0}) life {h.Life}/{h.LifeMax2} sub {p.Submersion:0.00} inVoidSea {p.inVoidSea} dead {p.dead}"
                + $" | phase {vs.deepDivePhase.value} dipped {vs.playerDipped} secondSpace {vs.secondSpace} ghosts {vs.playerGhosts != null} worm {worm}"
                + $" | cam voidSeaMode {cam.voidSeaMode} gold {cam.voidSeaGoldFilter:0.00} cutscene {cam.InCutscene} fx {(cam.fullScreenEffect == null ? "-" : cam.fullScreenEffect.alpha.ToString("0.000"))}"
                + $" | keeper {keeper} voidSpawn {spawn} nearest {(spawn > 0 ? nearest.ToString("0") : "-")} canSee {g.GetStorySession.saveState.CanSeeVoidSpawn}"
                + $" | {TerraBody.Of(p)?.Debug}"
                + $" | ascended {ascended} upcoming {upcoming} skip {g.rainWorld.skipVoidSea}");
            if (a.Has("ended") && !a.Bool("ended"))
            {
                bool idle = worm == "none" || worm.StartsWith("Idle");
                if (ascended || upcoming != "none" || vs.deepDivePhase != VoidSeaScene.DeepDivePhase.Start || vs.secondSpace || !idle)
                    Runner.Fail($"voidSea: ending progressed (ascended {ascended}, upcoming {upcoming}, phase {vs.deepDivePhase.value}, worm {worm})");
            }
            if (a.Has("dropMin") || a.Has("dropMax"))
            {
                float secs = (g.clock - _markTick) / 40f;
                float rate = secs > 0f ? (_markLife - h.Life) / (float)h.LifeMax2 / secs : 0f;
                Runner.Write($"voidSea: lost {_markLife - h.Life} in {secs:0.0}s = {rate:0.0000} max life/s");
                if (a.Has("dropMin") && rate < a.Float("dropMin", 0f)) Runner.Fail($"voidSea: drop rate {rate:0.0000} < {a.Float("dropMin", 0f)}");
                if (a.Has("dropMax") && rate > a.Float("dropMax", 0f)) Runner.Fail($"voidSea: drop rate {rate:0.0000} > {a.Float("dropMax", 0f)}");
            }
            if (a.Bool("mark"))
            {
                _markLife = h.Life;
                _markTick = g.clock;
            }
        }
    }
}
