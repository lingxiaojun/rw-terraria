using RwTerraria.Combat;
using RwTerraria.PlayerSys;

namespace RwTerraria.Creatures
{
    /// <summary>生物对玩家的一次命中：伤害键对应生物数据 `damage` 里的项，按阶段与难度缩放。</summary>
    internal sealed class CreatureAttack
    {
        internal string Key;
        /// <summary>首词决定死亡消息。</summary>
        internal string Source;
        internal int Damage, Dir;
        internal float Knockback = 1f;
        /// <summary>接触伤害的生物（触发荆棘反伤）；投掷、爆炸为 null。</summary>
        internal Creature Contact;

        internal static CreatureAttack Of(Creature attacker, string key, Player target) => new CreatureAttack
        {
            Key = key,
            Source = key + " " + Monsters.Of(attacker),
            Damage = DamageTable.ForCreature(attacker, key),
            Dir = DirAway(target, attacker.mainBodyChunk.pos),
            Contact = attacker,
        };

        internal static int DirAway(Player p, UnityEngine.Vector2 from) => p.mainBodyChunk.pos.x >= from.x ? 1 : -1;

        internal bool Apply(Player p)
        {
            if (!PlayerHealth.For(p).Hit(new Hurt { Source = Source, Damage = Damage, Dir = Dir, KnockbackScale = Knockback, Attacker = Contact })) return false;
            object raw = null;
            if (Contact != null) MonsterDefs.Of(Contact)?.Raw?.TryGetValue("hitBuff", out raw);
            foreach (object o in raw is System.Collections.Generic.List<object> l ? l : new System.Collections.Generic.List<object> { raw })
            {
                if (!(o is System.Collections.Generic.Dictionary<string, object> buff)) continue;
                if (UnityEngine.Random.value >= Items.DropTable.ParseChance(Core.ContentDb.Str(buff, "chance", "1"))) continue;
                PlayerBuffs.For(p).Add(Core.ContentDb.Int(buff, "buff", 0), Core.ContentDb.Int(buff, "time", 0));
                break;
            }
            return true;
        }
    }
}
