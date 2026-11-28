using System;
using System.Text.RegularExpressions;
using MonoMod.RuntimeDetour;
using RWCustom;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 通往本 mod 不含的区域的门方向改成永久锁（karmaRequirements[0] 为从左往右，[1] 为从右往左）。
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

        internal static bool Cycling(Room room)
        {
            RegionGate g = room?.regionGate;
            return g != null && g.mode != RegionGate.Mode.MiddleClosed && g.mode != RegionGate.Mode.Closed && g.mode != RegionGate.Mode.Broken;
        }

        private static Hook _meetHook;
        private static readonly GameTable<RegionGate, object> Applied = new GameTable<RegionGate, object>();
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

        private static readonly System.Collections.Generic.Dictionary<string, string> VanillaOf = new System.Collections.Generic.Dictionary<string, string>();
        private static object _vanillaMods;

        // 原版的换算每次都查模组文件，地图每帧画门图标都要用，按启用的模组列表缓存
        internal static string Vanilla(string region)
        {
            lock (VanillaOf)
            {
                if (!ReferenceEquals(_vanillaMods, ModManager.ActiveMods)) { VanillaOf.Clear(); _vanillaMods = ModManager.ActiveMods; }
                if (!VanillaOf.TryGetValue(region, out string v)) VanillaOf[region] = v = Region.GetVanillaEquivalentRegionAcronym(region);
                return v;
            }
        }

        internal static string OtherRegion(string gate, string from)
        {
            string[] p = gate.Split('_');
            if (p.Length < 3) return null;
            from = Vanilla(from);
            if (Vanilla(p[1]) == from) return p[2];
            if (Vanilla(p[2]) == from) return p[1];
            return null;
        }

        /// <summary>从 from 过门的业力要求；对面区域本 mod 不含时为永久锁。</summary>
        internal static string Lock(string gate, string from)
        {
            string to = OtherRegion(gate, from);
            if (to == null) return RegionGate.GateRequirement.OneKarma.value;
            if (!ContentDb.Layers.RegionCodes().Contains(to)) return RegionGate.GateRequirement.DemoLock.value;
            int side = Vanilla(gate.Split('_')[1]) == Vanilla(from) ? 1 : 2;
            foreach (string[] f in LockLines())
            {
                if (f[0] != gate || f.Length <= side) continue;
                string v = f[side].Trim();
                return ModManager.MMF && MoreSlugcats.MMF.cfgDisableGateKarma.Value && int.TryParse(v, out _) ? RegionGate.GateRequirement.OneKarma.value : v;
            }
            return RegionGate.GateRequirement.OneKarma.value;
        }

        private static string[] _lockSrc;
        private static string[][] _lockLines;

        private static string[][] LockLines()
        {
            string[] src = Custom.rainWorld.progression.karmaLocks;
            if (src != _lockSrc) _lockLines = Array.ConvertAll(_lockSrc = src, l => Regex.Split(l, " : "));
            return _lockLines;
        }

        internal static int Requirement(string gate, string from) => int.TryParse(Lock(gate, from), out int n) ? n : 0;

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
            return fake ? RegionGate.GateRequirement.OneKarma.value : Lock(gate, from);
        }

        private static void Apply(RegionGate g)
        {
            Room room = g.room;
            if (room.roomSettings.GetEffectAmount(RoomSettings.RoomEffect.Type.FakeGate) > 0f) return;
            string gate = room.abstractRoom.name, here = room.world.region.name;
            string there = OtherRegion(gate, here);
            if (there == null || ContentDb.Layers.RegionCodes().Contains(there)) return;
            bool? hereOnLeft = HereOnLeft(room);
            if (!hereOnLeft.HasValue) { Log.Warn($"gates: {gate}: no exit into {here}, keeping vanilla requirements"); return; }
            int side = hereOnLeft.Value ? 0 : 1;
            g.karmaRequirements[side] = RegionGate.GateRequirement.DemoLock;
            GateKarmaGlyph glyph = g.karmaGlyphs?[side];
            if (glyph != null) { glyph.requirement = RegionGate.GateRequirement.DemoLock; glyph.symbolDirty = true; }
            Log.Info($"gates: {gate} in {here}: {there} is not in the mod, {(hereOnLeft.Value ? "left->right" : "right->left")} locked");
        }

        private static bool? HereOnLeft(Room room)
        {
            int[] con = room.abstractRoom.connections;
            foreach (ShortcutData s in room.shortcuts)
                if (s.shortCutType == ShortcutData.Type.RoomExit && s.destNode >= 0 && s.destNode < con.Length && con[s.destNode] >= 0)
                    return s.StartTile.x < room.TileWidth / 2;
            return null;
        }
    }
}
