using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;

namespace RwTerraria.VanillaDataSys
{
    /// <summary>泰拉装备、套装、增益的效果表，导出器在空白玩家上执行泰拉代码比对字段得到。</summary>
    internal static class EquipData
    {
        internal enum OpKind : byte { Set, Add, Mul, ArrayOn, ArrayOff, AddBuff }

        internal struct Op
        {
            internal string Field;
            internal OpKind Kind;
            internal float Value;
            internal int Index;
        }

        internal sealed class EquipDef
        {
            internal Op[] Armor;
            internal Op[] Func;
        }

        internal sealed class BuffDef
        {
            internal int Type;
            internal string Key;
            internal bool Debuff, MeleeBuff, VanityPet, LightPet, IsWellFed, IsFedState, TimeLeftDoesNotDecrease, ExtendedByDifficulty, NoTimeDisplay, NoSave;
            /// <summary>大于 0 时重复添加按时间累加到此上限。</summary>
            internal int AddCap;
            internal Op[] Effects;
        }

        internal struct Wing
        {
            internal int FlyTime;
            internal float Speed, Accel, HoverSpeed, HoverAccel;
            internal bool Hover;
        }

        private static Dictionary<int, EquipDef> _equips;
        private static Dictionary<int, BuffDef> _buffs;
        private static Dictionary<string, float> _defaults;
        private static Wing[] _wings;
        private static Dictionary<string, object> _constants;

        internal static EquipDef Equip(int type)
        {
            Load();
            return _equips.TryGetValue(type, out EquipDef e) ? e : null;
        }

        internal static BuffDef Buff(int type)
        {
            Load();
            return _buffs.TryGetValue(type, out BuffDef b) ? b : null;
        }

        internal static float Default(string field)
        {
            Load();
            return _defaults.TryGetValue(field, out float v) ? v : 0f;
        }

        private static readonly Dictionary<int, Wing> ModWings = new Dictionary<int, Wing>();

        internal static Wing WingStats(int slot)
        {
            if (slot >= Items.RwItems.FirstId)
            {
                if (ModWings.TryGetValue(slot, out Wing known)) return known;
                Dictionary<string, object> w = null;
                foreach (object e in Items.RwItems.Entries.Values)
                    if (Core.ContentDb.Int(e as Dictionary<string, object>, "id", 0) == slot) w = Core.ContentDb.Obj(e as Dictionary<string, object>, "wing");
                return ModWings[slot] = w == null ? default : new Wing { FlyTime = Core.ContentDb.Int(w, "flyTime", 0), Speed = Core.ContentDb.Float(w, "speed", 0f), Accel = Core.ContentDb.Float(w, "accel", 1f),
                    Hover = Core.ContentDb.Bool(w, "hover"), HoverSpeed = Core.ContentDb.Float(w, "hoverSpeed", -1f), HoverAccel = Core.ContentDb.Float(w, "hoverAccel", 1f) };
            }
            Load();
            return slot > 0 && slot < _wings.Length ? _wings[slot] : default;
        }

        internal static int Constant(string key, int fallback)
        {
            Load();
            return _constants != null && _constants.TryGetValue(key, out object v) ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : fallback;
        }

        internal static float ConstantF(string key, float fallback)
        {
            Load();
            return _constants != null && _constants.TryGetValue(key, out object v) ? Convert.ToSingle(v, CultureInfo.InvariantCulture) : fallback;
        }

        private static void Load()
        {
            if (_equips != null) return;
            _equips = new Dictionary<int, EquipDef>();
            _buffs = new Dictionary<int, BuffDef>();
            _defaults = new Dictionary<string, float>();
            _wings = new Wing[0];
            Dictionary<string, object> eq = VanillaData.Dict("equips");
            if (eq != null)
                foreach (KeyValuePair<string, object> kv in eq)
                    if (int.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && kv.Value is Dictionary<string, object> r)
                        _equips[id] = new EquipDef { Armor = Ops(r, "armor"), Func = Ops(r, "func") };
            Dictionary<string, object> bf = VanillaData.Dict("buffs");
            if (bf != null)
                foreach (KeyValuePair<string, object> kv in bf)
                {
                    if (!int.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || !(kv.Value is Dictionary<string, object> b)) continue;
                    _buffs[id] = new BuffDef
                    {
                        Type = id,
                        Key = VanillaData.Str(b, "key"),
                        Debuff = VanillaData.Bool(b, "debuff"),
                        MeleeBuff = VanillaData.Bool(b, "meleeBuff"),
                        VanityPet = VanillaData.Bool(b, "vanityPet"),
                        LightPet = VanillaData.Bool(b, "lightPet"),
                        IsWellFed = VanillaData.Bool(b, "IsWellFed"),
                        IsFedState = VanillaData.Bool(b, "IsFedState"),
                        TimeLeftDoesNotDecrease = VanillaData.Bool(b, "TimeLeftDoesNotDecrease"),
                        ExtendedByDifficulty = VanillaData.Bool(b, "BuffTimeIsExtendedWithGameDifficulty"),
                        NoTimeDisplay = VanillaData.Bool(b, "buffNoTimeDisplay"),
                        NoSave = VanillaData.Bool(b, "buffNoSave"),
                        AddCap = VanillaData.Int(b, "addCap"),
                        Effects = Ops(b, "effects"),
                    };
                }
            Dictionary<string, object> df = VanillaData.Dict("fieldDefaults");
            if (df != null)
                foreach (KeyValuePair<string, object> kv in df) _defaults[kv.Key] = Convert.ToSingle(kv.Value, CultureInfo.InvariantCulture);
            foreach (int b in new[] { Items.RwItems.CentiwingStaff, Items.RwItems.SpiderSwarmStaff })
                _buffs[b] = new BuffDef { Type = b, NoTimeDisplay = true };
            _buffs[Items.RwItems.MushroomBrew] = new BuffDef { Type = Items.RwItems.MushroomBrew, Effects = new[] {
                new Op { Field = "moveSpeed", Kind = OpKind.Add, Value = 0.5f }, new Op { Field = "meleeSpeed", Kind = OpKind.Add, Value = 0.2f } } };
            _buffs[Items.RwItems.WormGrassWard] = new BuffDef { Type = Items.RwItems.WormGrassWard };
            _buffs[PlayerSys.EchoPowers.Stance] = new BuffDef { Type = PlayerSys.EchoPowers.Stance, NoSave = true };
            _buffs[PlayerSys.EchoPowers.Transcendent] = new BuffDef { Type = PlayerSys.EchoPowers.Transcendent, NoSave = true, NoTimeDisplay = true };
            _buffs[PlayerSys.EchoPowers.StillTime] = new BuffDef { Type = PlayerSys.EchoPowers.StillTime, NoSave = true };
            _buffs[PlayerSys.EchoPowers.Linger] = new BuffDef { Type = PlayerSys.EchoPowers.Linger, NoSave = true, NoTimeDisplay = true };
            foreach (int b in new[] { PlayerSys.EchoPowers.StanceCooldown, PlayerSys.EchoPowers.BlinkCooldown, PlayerSys.EchoPowers.OfferCooldown, PlayerSys.EchoPowers.StillCooldown })
                _buffs[b] = new BuffDef { Type = b, Debuff = true, NoSave = true };
            List<object> wl = VanillaData.List("wings");
            if (wl != null)
            {
                _wings = new Wing[wl.Count];
                for (int i = 0; i < wl.Count; i++)
                    if (wl[i] is Dictionary<string, object> w)
                        _wings[i] = new Wing
                        {
                            FlyTime = VanillaData.Int(w, "flyTime"),
                            Speed = VanillaData.Float(w, "speed", -1f),
                            Accel = VanillaData.Float(w, "accel", 1f),
                            Hover = VanillaData.Bool(w, "hover"),
                            HoverSpeed = VanillaData.Float(w, "hoverSpeed", -1f),
                            HoverAccel = VanillaData.Float(w, "hoverAccel", 1f),
                        };
            }
            _constants = VanillaData.Dict("constants");
            Log.Info($"EquipData: {_equips.Count} equips, {_buffs.Count} buffs, {_wings.Length} wings");
        }

        internal static Op[] Ops(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object o) || !(o is List<object> l)) return null;
            var ops = new List<Op>(l.Count);
            foreach (object e in l)
            {
                if (!(e is List<object> t) || t.Count < 3) continue;
                string f = Convert.ToString(t[0], CultureInfo.InvariantCulture);
                if (f == "addBuff")
                {
                    ops.Add(new Op { Field = f, Kind = OpKind.AddBuff, Index = Convert.ToInt32(t[1], CultureInfo.InvariantCulture), Value = Convert.ToSingle(t[2], CultureInfo.InvariantCulture) });
                    continue;
                }
                string k = Convert.ToString(t[1], CultureInfo.InvariantCulture);
                var op = new Op { Field = f };
                switch (k)
                {
                    case "[]": op.Kind = OpKind.ArrayOn; op.Index = Convert.ToInt32(t[2], CultureInfo.InvariantCulture); break;
                    case "[]-": op.Kind = OpKind.ArrayOff; op.Index = Convert.ToInt32(t[2], CultureInfo.InvariantCulture); break;
                    case "+": op.Kind = OpKind.Add; op.Value = Num(t[2]); break;
                    case "*": op.Kind = OpKind.Mul; op.Value = Num(t[2]); break;
                    default: op.Kind = OpKind.Set; op.Value = Num(t[2]); break;
                }
                ops.Add(op);
            }
            return ops.Count > 0 ? ops.ToArray() : null;
        }

        private static float Num(object o) => o is bool b ? (b ? 1f : 0f) : Convert.ToSingle(o, CultureInfo.InvariantCulture);
    }

    internal sealed class ArmorSet
    {
        internal int Head, Body, Legs;
        internal string TextKey;
        internal EquipData.Op[] Effects;

        private static Dictionary<int, List<ArmorSet>> _containing;

        internal static List<ArmorSet> Containing(int item)
        {
            Load();
            return item > 0 && _containing.TryGetValue(Items.CentiItems.SetPart(item), out List<ArmorSet> l) ? l : null;
        }

        internal static void Add(ArmorSet s)
        {
            Load();
            foreach (int part in new[] { s.Head, s.Body, s.Legs })
            {
                if (part == 0) continue;
                if (!_containing.TryGetValue(part, out List<ArmorSet> l)) _containing[part] = l = new List<ArmorSet>();
                if (!l.Exists(x => x.TextKey == s.TextKey)) l.Add(s);
            }
        }

        internal static ArmorSet Complete(int head, int body, int legs)
        {
            foreach (int part in new[] { head, body })
            {
                List<ArmorSet> l = Containing(part);
                if (l == null) continue;
                foreach (ArmorSet s in l)
                    if (s.Found(head, body, legs) == s.Needed) return s;
            }
            return null;
        }

        internal int Needed => (Head != 0 ? 1 : 0) + (Body != 0 ? 1 : 0) + (Legs != 0 ? 1 : 0);

        internal int Found(int head, int body, int legs) =>
            (Head != 0 && Items.CentiItems.SetPart(head) == Head ? 1 : 0) + (Body != 0 && Items.CentiItems.SetPart(body) == Body ? 1 : 0)
            + (Legs != 0 && Items.CentiItems.SetPart(legs) == Legs ? 1 : 0);

        private static void Load()
        {
            if (_containing != null) return;
            _containing = new Dictionary<int, List<ArmorSet>>();
            var all = new List<ArmorSet>();
            Dictionary<string, object> fx = VanillaData.Dict("setEffects");
            List<object> sets = VanillaData.List("sets");
            if (sets == null) return;
            foreach (object o in sets)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                all.Add(new ArmorSet
                {
                    Head = VanillaData.Int(d, "head"),
                    Body = VanillaData.Int(d, "body"),
                    Legs = VanillaData.Int(d, "legs"),
                    TextKey = VanillaData.Str(d, "text"),
                    Effects = fx != null ? EquipData.Ops(fx, VanillaData.Str(d, "effect")) : null,
                });
            }
            foreach (Func<ArmorSet, int> part in new Func<ArmorSet, int>[] { s => s.Head, s => s.Body, s => s.Legs })
            {
                var groups = new Dictionary<int, List<ArmorSet>>();
                foreach (ArmorSet s in all)
                {
                    int k = part(s);
                    if (!groups.TryGetValue(k, out List<ArmorSet> l)) groups[k] = l = new List<ArmorSet>();
                    l.Add(s);
                }
                foreach (KeyValuePair<int, List<ArmorSet>> kv in groups) _containing[kv.Key] = kv.Value;
            }
            _containing.Remove(0);
        }
    }
}
