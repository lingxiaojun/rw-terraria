using System;
using System.Collections.Generic;
using System.Reflection;

static partial class Program
{
    /// <summary>
    /// LegacySoundStyle → { id, style 或 custom（Sounds/Custom 下首个变体名）, var, vol, pv, max, kind }，只写与缺省不同的值；null 为无声音。
    /// </summary>
    static object SoundRow(object s)
    {
        if (s == null) return null;
        Type t = s.GetType();
        int id = (int)Get(s, "SoundId"), style = (int)t.GetField("_style", All).GetValue(s), variations = (int)Get(s, "Variations");
        var row = new Dictionary<string, object> { ["id"] = id };
        if (id == 42) row["custom"] = (string)Call(T("Terraria.ID.SoundID"), "GetTrackableLegacySoundPath", style);
        else row["style"] = style;
        if (variations != 1) row["var"] = variations;
        float vol = (float)Get(s, "Volume"), pv = (float)Get(s, "PitchVariance");
        if (vol != 1f) row["vol"] = Math.Round(vol, 4);
        if (pv != 0f) row["pv"] = Math.Round(pv, 4);
        int max = (int)Get(s, "MaxTrackedInstances");
        if (max != 0) row["max"] = max;
        int kind = Convert.ToInt32(Get(s, "Type"));
        if (kind != 0) row["kind"] = kind;
        return row;
    }

    /// <summary>npcs：各 NPC（含负数 netID 变体）的 HitSound / DeathSound。</summary>
    static void DumpNpcs(Dictionary<string, object> doc)
    {
        Type npcT = T("Terraria.NPC"), ids = T("Terraria.ID.NPCID");
        int count = Convert.ToInt32(Get(ids, "Count")), neg = Convert.ToInt32(Get(ids, "NegativeIDCount"));
        MethodInfo setDefaults = null;
        foreach (MethodInfo m in npcT.GetMethods())
            if (m.Name == "SetDefaults" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(int)) setDefaults = m;
        var rows = new List<object>();
        for (int id = neg + 1; id < count; id++)
        {
            if (id == 0) continue;
            int type = id;
            Try("npc " + id, () =>
            {
                object n = Activator.CreateInstance(npcT);
                setDefaults.Invoke(n, new object[] { type, Activator.CreateInstance(setDefaults.GetParameters()[1].ParameterType) });
                var row = new Dictionary<string, object> { ["id"] = type };
                object hit = SoundRow(Get(n, "HitSound")), death = SoundRow(Get(n, "DeathSound"));
                if (hit != null) row["hitSound"] = hit;
                if (death != null) row["deathSound"] = death;
                rows.Add(row);
            });
        }
        doc["npcs"] = rows;
        Console.WriteLine($"npcs {rows.Count}");
    }
}
