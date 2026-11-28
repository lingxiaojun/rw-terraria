using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 读与雨世界模组共用的 items.json，按同一套规则（schema/items.schema.json）套到 Item 上。
    internal static class ItemData
    {
        private static Dictionary<string, JsonElement> _items, _kinds;

        internal static Dictionary<string, JsonElement> All(Mod mod)
        {
            if (_items == null)
            {
                JsonElement root = JsonDocument.Parse(mod.GetFileBytes("Data/items.json")).RootElement;
                _items = root.GetProperty("items").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
                _kinds = root.GetProperty("kinds").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
            }
            return _items;
        }

        internal static void Clear() => _items = _kinds = null;

        internal static JsonElement Get(Mod mod, string key) => All(mod)[key];

        internal static int Id(Mod mod, string key) => Get(mod, key).GetProperty("id").GetInt32();

        internal static string Sprite(Mod mod, string key) => Get(mod, key).TryGetProperty("sprite", out JsonElement s) ? s.GetString() : null;

        internal static void Apply(Item item, Mod mod, string key)
        {
            JsonElement e = Get(mod, key);
            if (e.TryGetProperty("base", out JsonElement b)) item.CloneDefaults(b.GetInt32());
            Layer(item, e);
        }

        internal static WingStats Wing(Mod mod, string key)
        {
            JsonElement w = Get(mod, key).GetProperty("wing");
            float F(string name, float fallback) => w.TryGetProperty(name, out JsonElement v) ? v.GetSingle() : fallback;
            return new WingStats(w.GetProperty("flyTime").GetInt32(), F("speed", 0f), F("accel", 1f),
                w.TryGetProperty("hover", out JsonElement h) && h.GetBoolean(), F("hoverSpeed", -1f), F("hoverAccel", 1f));
        }

        private static readonly Dictionary<string, DamageClass> Damage = new()
        {
            ["melee"] = DamageClass.Melee, ["ranged"] = DamageClass.Ranged, ["magic"] = DamageClass.Magic, ["summon"] = DamageClass.Summon,
        };

        private static void Layer(Item item, JsonElement layer)
        {
            if (layer.TryGetProperty("kind", out JsonElement kind)) Layer(item, _kinds[kind.GetString()]);
            foreach (JsonProperty p in layer.EnumerateObject())
            {
                if (Damage.TryGetValue(p.Name, out DamageClass c)) item.DamageType = p.Value.GetBoolean() ? c : DamageClass.Default;
                else if (p.Name == "useSound") item.UseSound = null;
                // 字符串（"self"）与自制编号由各物品代码设
                else if (typeof(Item).GetField(p.Name) is FieldInfo f && p.Value.ValueKind != JsonValueKind.String && !(p.Value.ValueKind == JsonValueKind.Number && p.Value.GetDouble() >= 100000))
                    f.SetValue(item, p.Value.ValueKind == JsonValueKind.Number ? System.Convert.ChangeType(p.Value.GetDouble(), f.FieldType) : p.Value.GetBoolean());
            }
            if (layer.TryGetProperty("useTime", out _) && !layer.TryGetProperty("useAnimation", out _)) item.useAnimation = item.useTime;
        }
    }
}
