using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 向导：沿固定主线给玩家指路的黄色监视者，只留指路箭头和进子区域时的地名。
    internal static class OverseerGuide
    {
        private static readonly HashSet<string> TutorialRooms = new HashSet<string> { "SU_C04", "SU_A22", "SU_A43", "SL_C12" };
        private const string Pebbles = "SS_AI", Moon = "SL_AI";
        private static readonly string[] ToPebbles = { "HI", "SH", "UW", "SS" }, ToMoon = { "SS", "UW", "SH", "SL" };
        private static readonly FieldInfo ShowGateSymbol = typeof(OverseersWorldAI.DirectionFinder).GetField("showGateSymbol", BindingFlags.Instance | BindingFlags.NonPublic);
        private static bool _subregion;
        private static List<string> _gates;

        internal static void Enable()
        {
            On.WorldLoader.OverseerSpawnConditions += (orig, self, character) => Wanted(self.world);
            On.OverseersWorldAI.DirectionFinder.ctor += (orig, self, world) =>
            {
                orig(self, world);
                Retarget(self, world);
            };
            On.Overseer.TryAddHologram += (orig, self, message, communicateWith, importance) =>
            {
                if (!self.PlayerGuide || message == OverseerHolograms.OverseerHologram.Message.ProgressionDirection) orig(self, message, communicateWith, importance);
            };
            // 别的关注不再被选中，免得压过指路
            On.OverseerCommunicationModule.ReevaluateConcern += (orig, self, player) =>
            {
                self.imageToShow = null;
                self.forcedDirectionToGive = null;
                self.inputInstruction = null;
                self.GuideState.guideSymbol = Symbol(player.room?.game);
                orig(self, player);
            };
            On.OverseerCommunicationModule.PlayerShelterNeed += (orig, self, player) => 0f;
            On.OverseerCommunicationModule.PlayerBatsNeed += (orig, self, player) => 0f;
            On.OverseerCommunicationModule.CreatureDangerScore += (orig, self, creature, player) => 0f;
            On.OverseerCommunicationModule.FoodDelicousScore += (orig, self, food, player) => 0f;
            On.OverseerTutorialBehavior.Update += (orig, self) => { };
            // 联机客户端上“上一个房间”可能不在本机世界里，画飞行路线会每拍空引用，这时直接出现
            On.Overseer.ZipIntoRoom += (orig, self, otherRoom) =>
            {
                if (self.room?.world.GetAbstractRoom(otherRoom.room) != null) orig(self, otherRoom);
            };
            // 母体会跟着离幼体最近的活物，泰拉远程打死幼体时最近的常是旁边的监视者，所以跳过它们
            On.SmallNeedleWorm.ClosestCreature += (orig, self) =>
            {
                Creature c = orig(self);
                if (!(c is Overseer) || self.grabbedBy.Count > 0) return c;
                Creature best = null;
                foreach (AbstractCreature ac in self.room.abstractRoom.creatures)
                    if (ac.realizedCreature is Creature o && !(o is Overseer) && !(o is NeedleWorm) && !o.dead && !ac.creatureTemplate.smallCreature
                        && (best == null || Custom.DistLess(self.mainBodyChunk.pos, o.DangerPos, Vector2.Distance(self.mainBodyChunk.pos, best.DangerPos)))) best = o;
                return best;
            };
            On.RoomSpecificScript.AddRoomSpecificScript += (orig, room) =>
            {
                if (!TutorialRooms.Contains(room.abstractRoom.name)) orig(room);
            };
            On.HUD.SubregionTracker.Update += (orig, self) =>
            {
                _subregion = true;
                try { orig(self); }
                finally { _subregion = false; }
            };
            On.HUD.TextPrompt.AddMessage_string_int_int_bool_bool += (orig, self, text, wait, time, darken, hideHud) =>
            {
                if (_subregion || !Saves.TerraSession.Active) orig(self, text, wait, time, darken, hideHud);
            };
        }

        private static string Goal(RainWorldGame game)
        {
            if (Stages.Tier(game) < 2) return Pebbles;
            return game.GetStorySession.saveState.miscWorldSaveData.EverMetMoon ? null : Moon;
        }

        private static int Symbol(RainWorldGame game) => game != null && Goal(game) == Moon ? 1 : ModManager.MSC ? 3 : 2;

        private static bool Wanted(World world)
        {
            RainWorldGame game = world?.game;
            if (!(game?.session is StoryGameSession s) || world.region == null || world.region.regionParams.playerGuideOverseerSpawnChance <= 0f) return false;
            if (s.saveState.guideOverseerDead || s.saveState.miscWorldSaveData.playerGuideState.angryWithPlayer) return false;
            string goal = Goal(game);
            Log.Info($"guide: {world.region.name} goal {goal ?? "none"}");
            return goal != null;
        }

        private static void Retarget(OverseersWorldAI.DirectionFinder f, World world)
        {
            string target = world.game.session is StoryGameSession ? Target(world.game, world.region.name) : null;
            AbstractRoom room = target == null ? null : world.GetAbstractRoom(target);
            f.destroy = room == null;
            if (f.destroy) return;
            foreach (float[] row in f.matrix)
                for (int j = 0; j < row.Length; j++) row[j] = -1f;
            f.checkNext.Clear();
            f.done = false;
            f.showToRoom = room.index;
            ShowGateSymbol.SetValue(f, room.gate);
            f.minKarma = room.gate ? System.Math.Max(0, Gates.Requirement(target, world.region.name) - 1) : 0;
            // 门房间的断开出口不当起点，否则寻路越界。
            for (int m = 0; m < room.connections.Length; m++)
            {
                if (room.connections[m] < 0) continue;
                f.checkNext.Add(new IntVector2(room.index - world.firstRoomIndex, m));
                f.matrix[room.index - world.firstRoomIndex][m] = 0f;
            }
            Log.Info($"guide: in {world.region.name}, leading to {target}");
        }

        internal static string Target(RainWorldGame game, string region)
        {
            string goal = Goal(game);
            if (goal == null) return null;
            string here = Same(region);
            string[] route = goal == Pebbles ? ToPebbles : ToMoon;
            if (here == route[route.Length - 1]) return goal;
            var first = new Dictionary<string, string> { [here] = null };
            var steps = new Dictionary<string, int> { [here] = 0 };
            var queue = new Queue<string>();
            queue.Enqueue(here);
            while (queue.Count > 0)
            {
                string r = queue.Dequeue();
                foreach (string gate in AllGates().OrderBy(g => Gates.Requirement(g, r)))
                {
                    string o = Gates.OtherRegion(gate, r);
                    if (o == null || first.ContainsKey(Same(o)) || Gates.Requirement(gate, r) <= 0) continue;
                    first[Same(o)] = first[r] ?? gate;
                    steps[Same(o)] = steps[r] + 1;
                    queue.Enqueue(Same(o));
                }
            }
            int at = System.Array.IndexOf(route, here);
            if (at >= 0) return first.TryGetValue(route[at + 1], out string next) && steps[route[at + 1]] == 1 ? next : null;
            string best = null;
            for (int i = 0; i < route.Length; i++)
                if (steps.TryGetValue(route[i], out int n) && (best == null || n <= steps[best])) best = route[i];
            return best == null ? null : first[best];
        }

        private static string Same(string region) => Gates.Vanilla(region);

        private static List<string> AllGates()
        {
            if (_gates != null) return _gates;
            var gates = new HashSet<string>();
            foreach (string code in ContentDb.Layers.RegionCodes())
            {
                string path = AssetManager.ResolveFilePath(Path.Combine("World", code, "world_" + code + ".txt"));
                if (!File.Exists(path)) continue;
                foreach (string line in File.ReadAllLines(path))
                {
                    string name = line.Split(':')[0].Trim();
                    if (name.StartsWith("(")) name = name.Substring(name.IndexOf(')') + 1);
                    if (name.StartsWith("GATE_")) gates.Add(name);
                }
            }
            return _gates = gates.ToList();
        }
    }
}
