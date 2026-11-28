using RwTerraria.Combat;
using RwTerraria.PlayerSys;

namespace RwTerraria.Creatures
{
    /// <summary>生物对玩家的一次命中：伤害键对应生物数据 `damage` 里的项。</summary>
    internal sealed class CreatureAttack
    {
        internal string Key;
        /// <summary>首词决定死亡消息。</summary>
        internal string Source;
        internal int Damage, Dir;
        internal float Knockback = 1f;
        internal Creature Contact;
        internal UnityEngine.Vector2? From;
        internal bool Electric;

        internal static CreatureAttack Of(Creature attacker, string key, Player target) => new CreatureAttack
        {
            Key = key,
            Source = key + " " + Monsters.Of(attacker),
            Damage = DamageTable.ForCreature(attacker, key),
            Dir = DirAway(target, attacker.mainBodyChunk.pos),
            Contact = attacker,
        };

        /// <summary>雨世界伤害低于这个值的命中只算轻伤；Boss 和数据里写明这项伤害的生物照写的算。</summary>
        internal const float LightBelow = 0.3f;

        internal CreatureAttack Graded(Creature by, float rwDamage)
        {
            if (rwDamage >= LightBelow || by != null && (Combat.CreatureHealth.For(by).Boss || Written(by))) return this;
            Damage = UnityEngine.Random.Range(1, 3);
            return this;
        }

        private bool Written(Creature by) =>
            Combat.MonsterDefs.Of(by)?.Raw is System.Collections.Generic.Dictionary<string, object> raw && raw.TryGetValue("damage", out object d)
            && d is System.Collections.Generic.Dictionary<string, object> keys && keys.ContainsKey(Key);

        internal static bool Hostile(CreatureTemplate.Relationship.Type t) => t == CreatureTemplate.Relationship.Type.Eats || t == CreatureTemplate.Relationship.Type.Attacks;

        internal static int DirAway(Player p, UnityEngine.Vector2 from) => p.mainBodyChunk.pos.x >= from.x ? 1 : -1;

        internal bool Apply(Player p)
        {
            if (p.isNPC ? !Tribes.SlugcatCombat.Hurt(p, this) : !PlayerHealth.For(p).Hit(new Hurt { Source = Source, Damage = Damage, Dir = Dir, KnockbackScale = Knockback, Attacker = Contact, From = From, Electric = Electric, Grab = Key == "grab", Blast = Key == "explosion" })) return false;
            object raw = null;
            if (Contact != null) MonsterDefs.Of(Contact)?.Raw?.TryGetValue("hitBuff", out raw);
            foreach (object o in raw is System.Collections.Generic.List<object> l ? l : new System.Collections.Generic.List<object> { raw })
            {
                if (!(o is System.Collections.Generic.Dictionary<string, object> buff)) continue;
                if (UnityEngine.Random.value >= Items.DropTable.ParseChance(Core.ContentDb.Str(buff, "chance", "1"))) continue;
                int type = Core.ContentDb.Int(buff, "buff", 0), time = Core.ContentDb.Int(buff, "time", 0);
                if (p.isNPC) CreatureHealth.For(p).AddBuff(type, time);
                else PlayerBuffs.For(p).Add(type, time);
                break;
            }
            return true;
        }
    }
}
