using System;
using MonoMod.RuntimeDetour;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 每个方向的业力要求 = 门另一侧区域的进入阶段（可按门覆盖）。
    // karmaRequirements[0] 为从左往右，[1] 为从右往左。
    internal static class Gates
    {
        internal static void Enable()
        {
            // 构造时管道表还没建好，等到建好后的第一次 Update 再改
            On.RegionGate.Update += (orig, self, eu) =>
            {
                // 传送离开门房间期间门不起动，否则会当作玩家穿过了门而切换世界
                if (self.mode == RegionGate.Mode.MiddleClosed && (WorldSys.RoomWarp.Busy || WorldSys.RegionWarp.Busy)) return;
                if (self.room.shortcuts != null && !Applied.TryGetValue(self, out _))
                {
                    Applied.Add(self, Applied);
                    try { Apply(self); }
                    catch (Exception e) { Log.Error($"gates: {self.room.abstractRoom.name}: {e}"); }
                }
                orig(self, eu);
            };
            _meetHook = new Hook(typeof(RegionGate).GetProperty("MeetRequirement").GetGetMethod(), (Func<Func<RegionGate, bool>, RegionGate, bool>)MeetRequirement);
            Core.GameplayHooks.Track(_meetHook);
        }

        /// <summary>房间里的门正在开关或换世界。</summary>
        internal static bool Cycling(Room room)
        {
            RegionGate g = room?.regionGate;
            return g != null && g.mode != RegionGate.Mode.MiddleClosed && g.mode != RegionGate.Mode.Closed && g.mode != RegionGate.Mode.Broken;
        }

        private static Hook _meetHook;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RegionGate, object> Applied = new System.Runtime.CompilerServices.ConditionalWeakTable<RegionGate, object>();
        private static string _lastCheck;

        private static bool MeetRequirement(Func<RegionGate, bool> orig, RegionGate self)
        {
            bool r = orig(self);
            int side = self.letThroughDir ? 0 : 1;
            string key = self.room.abstractRoom.name + side + r;
            if (key != _lastCheck)
            {
                _lastCheck = key;
                Log.Info($"gates: {self.room.abstractRoom.name} {(self.letThroughDir ? "left->right" : "right->left")} needs {self.karmaRequirements[side].value}, karma {Stages.Data(self.room.game)?.karma + 1} -> {(r ? "pass" : "blocked")}");
            }
            return r;
        }

        internal static string OtherRegion(string gate, string from)
        {
            string[] p = gate.Split('_');
            if (p.Length < 3) return null;
            from = Region.GetVanillaEquivalentRegionAcronym(from);
            if (Region.GetVanillaEquivalentRegionAcronym(p[1]) == from) return p[2];
            if (Region.GetVanillaEquivalentRegionAcronym(p[2]) == from) return p[1];
            return null;
        }

        internal static int Requirement(string gate, string from)
        {
            string to = OtherRegion(gate, from);
            return to == null ? 1 : Stages.EntryTier(to, gate);
        }

        internal static string NavigationRequirement(RainWorldGame game, string gate, string from, bool fake = false)
        {
            Room room = game.world.region?.name == from ? game.world.GetAbstractRoom(gate)?.realizedRoom : null;
            if (room != null) foreach (UpdatableAndDeletable u in room.updateList)
            {
                if (!(u is RegionGate g)) continue;
                if (room.shortcuts == null) break;
                if (!Applied.TryGetValue(g, out _)) { Applied.Add(g, Applied); Apply(g); }
                bool? left = HereOnLeft(room);
                if (left.HasValue) return g.karmaRequirements[left.Value ? 0 : 1]?.value ?? "?";
            }
            return fake ? "1" : Requirement(gate, from).ToString();
        }

        private static void Apply(RegionGate g)
        {
            Room room = g.room;
            if (room.roomSettings.GetEffectAmount(RoomSettings.RoomEffect.Type.FakeGate) > 0f) return;
            string gate = room.abstractRoom.name, here = room.world.region.name;
            string there = OtherRegion(gate, here);
            if (there == null) return;
            bool? side = HereOnLeft(room);
            if (!side.HasValue) { Log.Warn($"gates: {gate}: no exit into {here}, keeping vanilla requirements"); return; }
            bool hereOnLeft = side.Value;
            int toRight = Stages.EntryTier(hereOnLeft ? there : here, gate);
            int toLeft = Stages.EntryTier(hereOnLeft ? here : there, gate);
            string vanilla = g.karmaRequirements[0]?.value + "/" + g.karmaRequirements[1]?.value;
            Set(g, 0, toRight);
            Set(g, 1, toLeft);
            Log.Info($"gates: {gate} in {here}: left->right {toRight}, right->left {toLeft} ({(hereOnLeft ? here : there)} on the left, vanilla {vanilla})");
        }

        // 连着本区域房间（连接序号不为 -1）的出口在门的左半边则本区域在左
        private static bool? HereOnLeft(Room room)
        {
            int[] con = room.abstractRoom.connections;
            foreach (ShortcutData s in room.shortcuts)
                if (s.shortCutType == ShortcutData.Type.RoomExit && s.destNode >= 0 && s.destNode < con.Length && con[s.destNode] >= 0)
                    return s.StartTile.x < room.TileWidth / 2;
            return null;
        }

        private static void Set(RegionGate g, int side, int tier)
        {
            tier = Math.Max(1, tier);
            var req = new RegionGate.GateRequirement(tier.ToString());
            g.karmaRequirements[side] = req;
            // 门符号贴图只有 1-5，更高要求显示为 5
            GateKarmaGlyph glyph = g.karmaGlyphs?[side];
            if (glyph == null) return;
            glyph.requirement = Futile.atlasManager.DoesContainElementWithName("gateSymbol" + tier) ? req : RegionGate.GateRequirement.FiveKarma;
            glyph.symbolDirty = true;
        }
    }
}
