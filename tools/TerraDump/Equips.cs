using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

// 在空白玩家上执行泰拉装备、套装、增益代码，比对执行前后的字段，导出为操作表：
// [字段, "=", 值] 赋值、[字段, "+", 增量] 相加、[字段, "*", 倍数] 相乘、[数组字段, "[]" / "[]-", 下标] 置真 / 置假、["addBuff", 类型, 帧数]。
// 加法与赋值的区分：把改动的字段先挪开一个偏移再执行一次，结果跟着挪动即为相加，按比例挪动为相乘，其余为 a·x + b。
// 静态字段（tileRangeX 等）一并比对；依赖运行状态的效果（夜晚、血量上限、水中）由插件在运行时补算。
static partial class Program
{
    static Type _playerT;
    static List<FieldInfo> _fields;
    static FieldInfo _buffType, _buffTime;

    static object NewPlayer()
    {
        object p = Activator.CreateInstance(_playerT);
        ((Array)Get(T("Terraria.Main"), "player")).SetValue(p, 0);
        _playerT.GetField("whoAmI").SetValue(p, 0);
        try { _playerT.GetMethod("ResetEffects").Invoke(p, null); } catch { }
        return p;
    }

    static void InitEquipFields()
    {
        _playerT = T("Terraria.Player");
        _fields = new List<FieldInfo>();
        Type item = T("Terraria.Item");
        foreach (FieldInfo f in _playerT.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
        {
            if (f.Name.StartsWith("<") || (f.IsStatic && (f.IsLiteral || f.IsInitOnly))) continue;
            if (f.IsStatic && (f.FieldType == typeof(bool[]) || f.FieldType == item)) continue;
            Type t = f.FieldType;
            if (t == typeof(bool) || t == typeof(int) || t == typeof(float) || t == typeof(double) || t == typeof(byte) || t == typeof(short)
                || t == typeof(sbyte) || t == typeof(ushort) || t == typeof(bool[]) || t == item)
                _fields.Add(f);
        }
        _buffType = _playerT.GetField("buffType");
        _buffTime = _playerT.GetField("buffTime");
    }

    static Dictionary<FieldInfo, object> Snapshot(object p)
    {
        var s = new Dictionary<FieldInfo, object>();
        foreach (FieldInfo f in _fields)
        {
            object v = f.GetValue(p);
            if (v is bool[] a) v = a.Clone();
            else if (f.FieldType == _playerT.Assembly.GetType("Terraria.Item")) v = v != null;
            s[f] = v;
        }
        s[_buffType] = ((int[])_buffType.GetValue(p)).Clone();
        s[_buffTime] = ((int[])_buffTime.GetValue(p)).Clone();
        return s;
    }

    static bool IsNumber(Type t) => t != typeof(bool) && t != typeof(bool[]) && t.IsPrimitive;

    static double Offset(Type t) => t == typeof(float) || t == typeof(double) ? 0.375 : 3;

    static List<object> Diff(Action<object> setup, Action<object> effect)
    {
        object p = NewPlayer();
        setup(p);
        Dictionary<FieldInfo, object> a = Snapshot(p);
        try { effect(p); }
        catch (Exception e)
        {
            while (e.InnerException != null) e = e.InnerException;
            _diffErrors++;
            if (_diffErrors <= 400) Console.WriteLine("warn: effect failed " + _diffWhat + ": " + e.GetType().Name + " at " + FirstFrame(e.StackTrace));
        }
        Dictionary<FieldInfo, object> b = Snapshot(p);

        var changedNum = new List<FieldInfo>();
        var ops = new List<object>();
        foreach (FieldInfo f in _fields)
        {
            object va = a[f], vb = b[f];
            if (va is bool[] aa)
            {
                var ab = (bool[])vb;
                for (int i = 0; i < aa.Length; i++)
                    if (aa[i] != ab[i]) ops.Add(new object[] { f.Name, ab[i] ? "[]" : "[]-", i });
            }
            else if (va is bool ba)
            {
                if (ba != (bool)vb) ops.Add(new object[] { f.Name, "=", vb });
            }
            else if (!Equals(va, vb)) changedNum.Add(f);
        }
        var ta = (int[])a[_buffType];
        var tb = (int[])b[_buffType];
        var timeB = (int[])b[_buffTime];
        for (int i = 0; i < tb.Length; i++)
            if (tb[i] != 0 && Array.IndexOf(ta, tb[i]) < 0) ops.Add(new object[] { "addBuff", tb[i], timeB[i] });

        if (changedNum.Count == 0)
        {
            foreach (object o in ops) _used.Add((string)((object[])o)[0]);
            return ops;
        }
        object q = NewPlayer();
        setup(q);
        foreach (FieldInfo f in changedNum)
            f.SetValue(q, Convert.ChangeType(Convert.ToDouble(a[f]) + Offset(f.FieldType), f.FieldType));
        try { effect(q); } catch { }
        // 静态字段会被下一次重置覆盖，先读出
        var qv = new Dictionary<FieldInfo, double>();
        foreach (FieldInfo f in changedNum) qv[f] = Convert.ToDouble(f.GetValue(q));
        object r = NewPlayer();
        setup(r);
        foreach (FieldInfo f in changedNum)
            f.SetValue(r, Convert.ChangeType(Convert.ToDouble(a[f]) + 2 * Offset(f.FieldType), f.FieldType));
        try { effect(r); } catch { }
        foreach (FieldInfo f in changedNum)
        {
            double x0 = Convert.ToDouble(a[f]), x1 = Convert.ToDouble(b[f]), y1 = qv[f];
            double off = Offset(f.FieldType), y0 = x0 + off;
            double tol = 1e-4 * Math.Max(1, Math.Abs(x1));
            object op;
            if (Math.Abs(y1 - x1) < tol) op = new object[] { f.Name, "=", Round(x1) };
            else if (Math.Abs((y1 - y0) - (x1 - x0)) < tol) op = new object[] { f.Name, "+", Round(x1 - x0) };
            else if (x0 != 0 && Math.Abs(y1 - y0 * (x1 / x0)) < tol) op = new object[] { f.Name, "*", Round(x1 / x0) };
            else
            {
                // 先加后乘之类的组合：三点共线时拆成相乘再相加，否则（取大、随机等）为赋值
                double k = (y1 - x1) / off, z1 = Convert.ToDouble(f.GetValue(r));
                if (Math.Abs(z1 - (x1 + 2 * off * k)) < tol && Math.Abs(k) > 1e-6)
                {
                    ops.Add(new object[] { f.Name, "*", Round(k) });
                    op = new object[] { f.Name, "+", Round(x1 - k * x0) };
                }
                else op = new object[] { f.Name, "=", Round(x1) };
            }
            ops.Add(op);
        }
        foreach (object o in ops) _used.Add((string)((object[])o)[0]);
        return ops;
    }

    static int _diffErrors;
    static readonly HashSet<string> _used = new HashSet<string>();

    static object Round(double v) => Math.Abs(v - Math.Round(v)) < 1e-6 ? (object)(long)Math.Round(v) : Math.Round(v, 5);

    static object Invoke(object o, string method, params object[] args)
    {
        foreach (MethodInfo m in _playerT.GetMethods(All))
            if (m.Name == method && m.GetParameters().Length == args.Length) return m.Invoke(o, args);
        throw new MissingMethodException(method);
    }

    static object EmptyItem() => Activator.CreateInstance(T("Terraria.Item"));

    /// <summary>equips：物品 → 穿戴操作（饰品含 GrantArmorBenefits 与 ApplyEquipFunctional）；sets：泰拉套装表；buffs：增益 → UpdateBuffs 操作与标记；wings：飞行参数。</summary>
    static void DumpEquips(Dictionary<string, object> doc, object[] itemObjs, int count)
    {
        InitEquipFields();
        Type main = T("Terraria.Main");
        Try("myPlayer", () => Set(main, "myPlayer", 0));
        // 光照引擎未建，暂停时 AddLight 直接返回
        Try("paused", () => Set(main, "gamePaused", true));
        foreach (string arr in new[] { "projectile", "npc", "item" })
            Try("fill " + arr, () =>
            {
                var a = (Array)Get(main, arr);
                Type et = a.GetType().GetElementType();
                for (int i = 0; i < a.Length; i++) if (a.GetValue(i) == null) a.SetValue(Activator.CreateInstance(et), i);
            });
        Try("wing stats", () => Call(T("Terraria.Initializers.WingStatsInitializer"), "Load"));
        Try("set bonuses", () => { Call(T("Terraria.DataStructures.ArmorSetBonuses"), "Initialize"); });
        FieldInfo expertOnly = T("Terraria.Item").GetField("expertOnly");

        var equips = new Dictionary<string, object>();
        for (int id = 1; id < count; id++)
        {
            object it = itemObjs[id];
            bool acc = (bool)Get(it, "accessory");
            bool armor = Convert.ToInt32(Get(it, "headSlot")) >= 0 || Convert.ToInt32(Get(it, "bodySlot")) >= 0 || Convert.ToInt32(Get(it, "legSlot")) >= 0;
            if (!acc && !armor) continue;
            int slot = acc ? 3 : Convert.ToInt32(Get(it, "headSlot")) >= 0 ? 0 : Convert.ToInt32(Get(it, "bodySlot")) >= 0 ? 1 : 2;
            bool expert = (bool)expertOnly.GetValue(it);
            expertOnly.SetValue(it, false);
            List<object> armorOps = null, funcOps = null;
            _diffWhat = "equip " + id;
            Try("equip " + id, () => armorOps = Diff(p => ((Array)Get(p, "armor")).SetValue(it, slot), p => Invoke(p, "GrantArmorBenefits", it)));
            if (acc) Try("equip " + id, () => funcOps = Diff(p => ((Array)Get(p, "armor")).SetValue(it, slot), p => Invoke(p, "ApplyEquipFunctional", slot, it)));
            expertOnly.SetValue(it, expert);
            var row = new Dictionary<string, object>();
            if (armorOps != null && armorOps.Count > 0) row["armor"] = armorOps;
            if (funcOps != null && funcOps.Count > 0) row["func"] = funcOps;
            if (row.Count > 0) equips[id.ToString()] = row;
        }
        doc["equips"] = equips;

        var sets = new List<object>();
        var setEffects = new Dictionary<string, object>();
        Try("sets", () =>
        {
            foreach (object b in (IList)Get(T("Terraria.DataStructures.ArmorSetBonuses"), "All"))
            {
                var effect = (Delegate)Get(b, "Effect");
                string name = effect.Method.Name;
                int head = (int)Get(b, "Head"), body = (int)Get(b, "Body"), legs = (int)Get(b, "Legs");
                sets.Add(new Dictionary<string, object>
                {
                    ["head"] = head, ["body"] = body, ["legs"] = legs, ["effect"] = name,
                    ["text"] = Get(Get(b, "Description"), "Key"), ["primary"] = Convert.ToInt32(Get(b, "PrimaryPart")),
                });
                if (setEffects.ContainsKey(name)) continue;
                _diffWhat = "set " + name;
                List<object> ops = Diff(p =>
                {
                    var arm = (Array)Get(p, "armor");
                    arm.SetValue(head > 0 ? itemObjs[head] : EmptyItem(), 0);
                    arm.SetValue(body > 0 ? itemObjs[body] : EmptyItem(), 1);
                    arm.SetValue(legs > 0 ? itemObjs[legs] : EmptyItem(), 2);
                }, p => effect.DynamicInvoke(p));
                setEffects[name] = ops;
            }
        });
        doc["sets"] = sets;
        doc["setEffects"] = setEffects;

        int buffCount = Convert.ToInt32(Get(T("Terraria.ID.BuffID"), "Count"));
        var buffNames = new Dictionary<int, string>();
        foreach (FieldInfo f in T("Terraria.ID.BuffID").GetFields(BindingFlags.Public | BindingFlags.Static))
            if (f.IsLiteral && (f.FieldType == typeof(int) || f.FieldType == typeof(short) || f.FieldType == typeof(ushort))) buffNames[Convert.ToInt32(f.GetValue(null))] = f.Name;
        Type sets2 = T("Terraria.ID.BuffID+Sets");
        string[] mainFlags = { "debuff", "buffNoTimeDisplay", "buffNoSave", "meleeBuff", "vanityPet", "lightPet", "persistentBuff", "pvpBuff" };
        string[] setFlags = { "IsWellFed", "IsFedState", "TimeLeftDoesNotDecrease", "NurseCannotRemoveDebuff", "BuffTimeIsExtendedWithGameDifficulty", "IsATagBuff", "CanBeRemovedByNetMessage" };
        var addCap = Get(sets2, "AddBuffTimeAdditivelyToCap") as int[];
        var buffs = new Dictionary<string, object>();
        for (int id = 1; id < buffCount; id++)
        {
            int type = id;
            var row = new Dictionary<string, object> { ["key"] = buffNames.TryGetValue(id, out string n) ? n : "Buff" + id };
            foreach (string f in mainFlags)
                if (Get(main, f) is bool[] arr && arr[id]) row[f] = true;
            foreach (string f in setFlags)
                if (Get(sets2, f) is bool[] arr && arr[id]) row[f] = true;
            if (addCap != null && addCap[id] > 0) row["addCap"] = addCap[id];
            _diffWhat = "buff " + id;
            Try("buff " + id, () =>
            {
                List<object> ops = Diff(p =>
                {
                    ((int[])Get(p, "buffType"))[0] = type;
                    ((int[])Get(p, "buffTime"))[0] = 600;
                }, p => Invoke(p, "UpdateBuffs", 0));
                if (ops.Count > 0) row["effects"] = ops;
            });
            buffs[id.ToString()] = row;
        }
        doc["buffs"] = buffs;

        var wings = new List<object>();
        Try("wings", () =>
        {
            var stats = (Array)Get(T("Terraria.ID.ArmorIDs+Wing+Sets"), "Stats");
            for (int i = 0; i < stats.Length; i++)
            {
                object w = stats.GetValue(i);
                wings.Add(new Dictionary<string, object>
                {
                    ["flyTime"] = Get(w, "FlyTime"), ["speed"] = Math.Round((float)Get(w, "AccRunSpeedOverride"), 4),
                    ["accel"] = Math.Round((float)Get(w, "AccRunAccelerationMult"), 4), ["hover"] = Get(w, "HasDownHoverStats"),
                    ["hoverSpeed"] = Math.Round((float)Get(w, "DownHoverSpeedOverride"), 4), ["hoverAccel"] = Math.Round((float)Get(w, "DownHoverAccelerationMult"), 4),
                });
            }
        });
        doc["wings"] = wings;
        doc["armorSets"] = ArmorSets();

        var defaults = new Dictionary<string, object>();
        object blank = NewPlayer();
        foreach (FieldInfo f in _fields)
            if (_used.Contains(f.Name) && IsNumber(f.FieldType)) defaults[f.Name] = Round(Convert.ToDouble(f.GetValue(blank)));
        doc["fieldDefaults"] = defaults;

        var consts = new Dictionary<string, object>();
        Type itemT = T("Terraria.Item");
        foreach (string f in new[] { "potionDelay", "restorationDelay", "mushroomDelay", "eggnogDelay" }) Try(f, () => consts[f] = Get(itemT, f));
        object fresh = NewPlayer();
        foreach (string f in new[] { "manaSickTime", "manaSickTimeMax", "manaSickLessDmg", "manaSickReduction" }) Try(f, () => { object v = Get(fresh, f) ?? Get(_playerT, f); if (v != null) consts[f] = v is float fl ? Math.Round(fl, 4) : v; });
        doc["constants"] = consts;
        DumpAmmoSets(doc);
        Console.WriteLine($"equips {equips.Count} sets {sets.Count} buffs {buffs.Count} wings {wings.Count} (effect errors {_diffErrors})");
    }
}

static partial class Program
{
    static string _diffWhat;

    // ArmorIDs 各类的 Sets：bool[] 记为真的下标，int[] 记非 0、非 -1 的下标与值
    static Dictionary<string, object> ArmorSets()
    {
        var r = new Dictionary<string, object>();
        foreach (Type kind in T("Terraria.ID.ArmorIDs").GetNestedTypes(All))
        {
            Type sets = kind.GetNestedType("Sets", All);
            if (sets == null) continue;
            var row = new Dictionary<string, object>();
            Try("armor sets " + kind.Name, () =>
            {
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(sets.TypeHandle);
                foreach (FieldInfo f in sets.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    object v = f.GetValue(null);
                    if (v is bool[] b)
                    {
                        var ids = new List<int>();
                        for (int i = 0; i < b.Length; i++) if (b[i]) ids.Add(i);
                        row[f.Name] = ids;
                    }
                    else if (v is int[] n)
                    {
                        var map = new Dictionary<string, object>();
                        for (int i = 0; i < n.Length; i++) if (n[i] != 0 && n[i] != -1) map[i.ToString()] = n[i];
                        row[f.Name] = map;
                    }
                }
            });
            object count = Get(kind, "Count");
            if (count != null) row["Count"] = Convert.ToInt32(count);
            r[kind.Name] = row;
        }
        return r;
    }

    /// <summary>launcherAmmo：发射器 → {弹药物品: 弹幕}；rangedSpecialist：按特殊远程伤害结算的武器。</summary>
    static void DumpAmmoSets(Dictionary<string, object> doc)
    {
        Try("launcher ammo", () =>
        {
            var table = (IDictionary)Get(T("Terraria.ID.AmmoID+Sets"), "SpecificLauncherAmmoProjectileMatches");
            var o = new Dictionary<string, object>();
            foreach (DictionaryEntry e in table)
            {
                var row = new Dictionary<string, object>();
                foreach (DictionaryEntry a in (IDictionary)e.Value) row[a.Key.ToString()] = a.Value;
                o[e.Key.ToString()] = row;
            }
            doc["launcherAmmo"] = o;
        });
        Try("ranged specialist", () =>
        {
            var set = (bool[])Get(T("Terraria.ID.ItemID+Sets"), "IsRangedSpecialistWeapon");
            var l = new List<object>();
            for (int i = 0; i < set.Length; i++) if (set[i]) l.Add(i);
            doc["rangedSpecialist"] = l;
        });
    }

    static string FirstFrame(string trace)
    {
        if (trace == null) return "?";
        foreach (string line in trace.Split('\n'))
            if (line.Contains("Terraria.")) return line.Trim();
        return trace.Split('\n')[0].Trim();
    }
}
