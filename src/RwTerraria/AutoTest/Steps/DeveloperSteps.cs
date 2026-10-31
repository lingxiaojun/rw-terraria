using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Developer;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    internal static class DeveloperSteps
    {
        internal static void Register()
        {
            Steps.Register("developer", a =>
            {
                if (a.Bool("open")) DeveloperModule.Open();
                if (a.Bool("hide") && DeveloperModule.Visible) DeveloperModule.Toggle();
                if (a.Bool("disable")) { TerraSettings.DeveloperEnabled = false; DeveloperModule.Disable(); }
                if (a.Has("field") && !(DeveloperModule.Hud?.SetField(a.Str("field", ""), a.Str("text", "")) ?? false))
                    Runner.Fail("developer: field not visible: " + a.Str("field", ""));
                if (a.Has("visible") && DeveloperModule.Visible != a.Bool("visible")) Runner.Fail("developer: visibility mismatch");
                if (a.Has("invincible") && DeveloperModule.Invincible != a.Bool("invincible")) Runner.Fail("developer: invincibility mismatch");
                if (a.Has("stage") && Stages.Tier(Runner.Game) != a.Int("stage", 0)) Runner.Fail("developer: effective stage mismatch");
                if (a.Has("actualStage") && Stages.ActualTier(Runner.Game) != a.Int("actualStage", 0)) Runner.Fail("developer: actual stage mismatch");
                if (a.Has("weather") && !string.Equals(WorldControl.Weather.ToString(), a.Str("weather", ""), StringComparison.OrdinalIgnoreCase)) Runner.Fail("developer: weather mismatch");
                if (a.Has("cyclePaused") && WorldControl.Paused != a.Bool("cyclePaused")) Runner.Fail("developer: cycle pause mismatch");
                if (a.Has("spawned") && DeveloperSpawns.Count != a.Int("spawned", 0)) Runner.Fail("developer: spawned count " + DeveloperSpawns.Count);
                if (a.Has("life") && PlayerSys.PlayerHealth.For(Runner.Player).Life != a.Int("life", 0)) Runner.Fail("developer: life mismatch");
                if (a.Has("food") && Runner.Player.playerState.foodInStomach != a.Int("food", 0)) Runner.Fail("developer: food mismatch");
                if (a.Has("room") && Runner.Room.abstractRoom.name != a.Str("room", "")) Runner.Fail("developer: unexpected room " + Runner.Room.abstractRoom.name);
                if (a.Has("inRegion") && Runner.Room.world.region?.name != a.Str("inRegion", "")) Runner.Fail("developer: unexpected region");
                if (a.Has("submerged") && Runner.Room.PointSubmerged(Runner.Player.mainBodyChunk.pos) != a.Bool("submerged")) Runner.Fail("developer: submersion mismatch");
                if (a.Has("absent") && DeveloperModule.Hud?.RectOf(a.Str("absent", "")) != null) Runner.Fail("developer: unexpected control visible");
                if (Runner.Room.world.singleRoomWorld) Runner.Fail("developer: expected full world");
                if (a.Has("key"))
                {
                    var key = (KeyCode)Enum.Parse(typeof(KeyCode), a.Str("key", ""));
                    int t = 0;
                    return () =>
                    {
                        TerraInput.RawOverride = ++t == 2 || t == 3 ? new HashSet<KeyCode> { key } : new HashSet<KeyCode>();
                        if (Array.IndexOf(TerraInput.Bindings[TerraAction.Developer], key) >= 0)
                            TerraInput.HeldOverride = t == 2 || t == 3 ? new HashSet<TerraAction> { TerraAction.Developer } : new HashSet<TerraAction>();
                        if (t < 5) return false;
                        TerraInput.RawOverride = null;
                        return true;
                    };
                }
                if (a.Bool("cancelTravel")) DeveloperTravel.Cancel();
                if (a.Has("challenge"))
                {
                    MonsterCatalog.Entry entry = MonsterCatalog.Resolve(a.Str("challenge", ""));
                    string error = entry == null ? "unknown monster" : DeveloperSpawns.Boss(Runner.Player, entry);
                    if (error != null) Runner.Fail("developer challenge refused: " + error);
                }
                // 跨区域的目标地图异步读取，读完前请求会被拒为“检查中”：重试到读完
                bool started = !a.Has("travel");
                int waited = 0;
                bool Start()
                {
                    string room = a.Str("travel", "");
                    string error = DeveloperTravel.Go(Runner.Player, a.Str("region", room.Split('_')[0]), room, a.Has("tile") ? a.Tile("tile") : (RWCustom.IntVector2?)null);
                    if (error == Lang.Get("availability.checking") && ++waited < 1200) return false;
                    if (error != null) Runner.Fail("developer travel refused: " + error);
                    return started = true;
                }
                if (a.Has("travel") && a.Bool("startOnly")) return () => started || Start();
                if (a.Has("travel") || a.Has("challenge") || a.Bool("waitTravel") || a.Bool("cancelTravel")) return () =>
                {
                    if (!started && !Start()) return false;
                    if (DeveloperTravel.Busy) return false;
                    if (TerraInput.Frozen) Runner.Fail("developer travel left input frozen");
                    string expected = a.Str("expectError", null);
                    if (DeveloperTravel.LastError != expected) Runner.Fail("developer travel: expected " + (expected ?? "success") + ", got " + DeveloperTravel.LastError);
                    if (expected == null && a.Has("travel") && Runner.Room.abstractRoom.name != a.Str("travel", "")) Runner.Fail("developer travel arrived in wrong room");
                    return true;
                };
                string click = a.Str("click", null);
                if (click == null && !a.Has("worldTile") && !a.Has("worldCreature")) return () => true;
                Vector2 at;
                if (a.Has("worldTile") || a.Has("worldCreature"))
                {
                    Vector2 roomAt = a.Has("worldTile") ? Runner.Room.MiddleOfTile(a.Tile("worldTile")) : Runner.Player.mainBodyChunk.pos;
                    if (a.Has("worldCreature"))
                        foreach (AbstractCreature ac in Runner.Room.abstractRoom.creatures)
                            if (Creatures.Monsters.Is(ac, a.Str("worldCreature", "")) && ac.realizedCreature != null) { roomAt = ac.realizedCreature.mainBodyChunk.pos; break; }
                    RoomCamera cam = Runner.Game.cameras[0];
                    Vector2 screen = Core.TerraScale.RoomToScreen(cam, roomAt, 1f);
                    at = new Vector2(screen.x, UI.Ui.H - screen.y);
                }
                else
                {
                    Rect? rect = DeveloperModule.Hud?.RectOf(click);
                    if (rect == null) { Runner.Fail("developer: control not visible: " + click); return () => true; }
                    at = rect.Value.center;
                }
                TerraInput.MouseScreenOverride = new Vector2(at.x, UI.Ui.H - at.y);
                TerraInput.HeldOverride = new HashSet<TerraAction>();
                int tick = 0;
                return () =>
                {
                    tick++;
                    TerraInput.HeldOverride = tick == 2 || tick == 3 ? new HashSet<TerraAction> { TerraAction.UseItem } : new HashSet<TerraAction>();
                    if (tick < 5) return false;
                    TerraInput.MouseScreenOverride = null;
                    return true;
                };
            });

            // bestiaryRecord monster [contentDir]：录制该怪的图鉴动图（生成素材用，见 BestiaryRecorder）
            Steps.Register("bestiaryRecord", a =>
            {
                MonsterCatalog.Entry entry = MonsterCatalog.Resolve(a.Str("monster", ""));
                if (entry == null) { Runner.Fail("bestiaryRecord: unknown monster"); return () => true; }
                BestiaryRecorder.SourceContent = a.Str("contentDir", null);
                BestiaryRecorder.Start(entry);
                return () => !BestiaryRecorder.Busy;
            });
        }
    }
}
