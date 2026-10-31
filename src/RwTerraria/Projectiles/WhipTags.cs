using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>TagEffectState：同一时刻只有一种鞭子的标记效果生效，换鞭子清空所有标记与触发。</summary>
    internal sealed class WhipTags
    {
        internal class Effect
        {
            internal int TagDuration = 240, TagDamage, CritChance, PlayerBuffId, PlayerBuffTime;
            internal bool PlayerBuffAppliedManually;

            internal virtual void OnRemovedFromPlayer(Player owner) => PlayerBuffs.For(owner).Remove(PlayerBuffId);

            internal virtual void OnTagApplied(Player owner, Creature c)
            {
                if (!PlayerBuffAppliedManually && PlayerBuffId > 0) PlayerBuffs.For(owner).Add(PlayerBuffId, PlayerBuffTime);
            }

            internal virtual bool CanRunHitEffects(Proj p) => p != null && (p.Def.Minion || p.Def.MinionShot || p.Def.Sentry || p.Def.SentryShot);

            internal virtual void ModifyTaggedHit(Proj p, Creature c, ref int damage, ref int crit)
            {
                damage += (int)(TagDamage * p.Def.TagDamageScale);
                if (Random.Range(0, 100) < CritChance) crit = 100;
            }

            internal virtual void ModifyProcHit(Proj p, Creature c, ref int damage, ref int crit) { }

            internal virtual void OnTaggedHit(Proj p, Creature c, int calcDamage) { }

            internal virtual void OnProcHit(Proj p, Creature c, int calcDamage) { }
        }

        private sealed class Firecracker : Effect
        {
            private const float ProcDamageMultiplier = 1.75f;

            internal override void ModifyProcHit(Proj p, Creature c, ref int damage, ref int crit) => damage += (int)(damage * ProcDamageMultiplier);

            internal override void OnProcHit(Proj p, Creature c, int calcDamage) =>
                SpawnOn(p, c, 918, (int)(calcDamage * ProcDamageMultiplier), Vector2.zero, -1);
        }

        private sealed class Starcrash : Effect
        {
            internal override void OnProcHit(Proj p, Creature c, int calcDamage)
            {
                ProjectileHost host = p.Host;
                Vector2 tc = Minions.Center(host, c);
                const int speed = 8, steps = 35;
                Vector2 from = tc + Geom.Rotate(new Vector2(0f, -speed * steps), Random.Range(-1f, 1f) * Mathf.PI * 2f * 0.125f);
                Vector2 vel = Proj.SafeNormalize(tc - from, Vector2.zero) * speed;
                host.Spawn(1037, from, vel, (int)(calcDamage * 1.33f), p.KnockBack, 0, null, Random.Range(0, 3), host.CreatureRect(c).y);
            }
        }

        private static Proj SpawnOn(Proj p, Creature c, int type, int damage, Vector2 vel, int immune)
        {
            Proj s = p.Host.Spawn(type, Minions.Center(p.Host, c), vel, damage, 0f, 0, null);
            if (s != null) s.LocalImmune[c] = immune;
            return s;
        }

        private static Dictionary<int, Effect> _effects;
        private static readonly ConditionalWeakTable<Player, WhipTags> Table = new ConditionalWeakTable<Player, WhipTags>();

        internal static WhipTags For(Player p) => Table.GetValue(p, x => new WhipTags(x));

        internal static Effect EffectOf(int item)
        {
            if (_effects == null)
            {
                _effects = new Dictionary<int, Effect>();
                Dictionary<string, object> d = ContentDb.Read("base/items/whips.json");
                if (d != null)
                    foreach (KeyValuePair<string, object> kv in d)
                    {
                        var o = kv.Value as Dictionary<string, object>;
                        if (o == null || !int.TryParse(kv.Key, out int id)) continue;
                        Effect e = Make(ContentDb.Str(o, "effect", ""));
                        e.TagDamage = ContentDb.Int(o, "tagDamage", 0);
                        e.CritChance = ContentDb.Int(o, "crit", 0);
                        e.TagDuration = ContentDb.Int(o, "duration", 240);
                        e.PlayerBuffId = ContentDb.Int(o, "buff", 0);
                        e.PlayerBuffTime = ContentDb.Int(o, "buffTime", 0);
                        e.PlayerBuffAppliedManually = ContentDb.Bool(o, "buffManual");
                        _effects[id] = e;
                    }
            }
            return _effects.TryGetValue(item, out Effect r) ? r : null;
        }

        private static Effect Make(string name)
        {
            switch (name)
            {
                case "firecracker": return new Firecracker();
                case "starcrash": return new Starcrash();
                case "": return new Effect();
                default: Log.Error($"whips.json: unknown effect '{name}'"); return new Effect();
            }
        }

        private static readonly HashSet<int> AttackSpeedWhips = new HashSet<int> { 4672, 4679, 4678, 4913, 4912, 5074, 5473, 5474, 5476, 5688, Items.RwItems.KelpWhip };

        internal static bool ScalesWithAttackSpeed(int item) => AttackSpeedWhips.Contains(item);

        internal static int TagTypeOf(Proj p) => p.Item != null && EffectOf(p.Item.Type) != null ? p.Item.Type : 0;

        private readonly Player _owner;
        private readonly Dictionary<Creature, int> _time = new Dictionary<Creature, int>(), _proc = new Dictionary<Creature, int>();
        private Effect _effect;

        private WhipTags(Player owner) => _owner = owner;

        internal int Type { get; private set; }

        internal bool IsTagged(Creature c) => _time.TryGetValue(c, out int t) && t > 0;

        internal bool CanProc(Creature c) => _proc.TryGetValue(c, out int t) && t > 0;

        internal void TrySetActiveEffect(int type)
        {
            if (Type == type) return;
            _effect?.OnRemovedFromPlayer(_owner);
            _time.Clear();
            _proc.Clear();
            Type = type;
            _effect = EffectOf(type);
            AutoTest.Runner.Trace($"whip tag effect -> {type}");
        }

        internal void TryApplyTag(int item, Creature c)
        {
            if (EffectOf(item) == null) return;
            TrySetActiveEffect(item);
            _time[c] = _effect.TagDuration;
            _effect.OnTagApplied(_owner, c);
        }

        internal void TryEnableProc(int expectedType, Creature c)
        {
            if (Type == expectedType && _effect != null) _proc[c] = _effect.TagDuration;
        }

        internal void ModifyHit(Proj p, Creature c, ref int damage, ref int crit)
        {
            if (_effect == null || !IsTagged(c) || !_effect.CanRunHitEffects(p)) return;
            _effect.ModifyTaggedHit(p, c, ref damage, ref crit);
            if (CanProc(c)) _effect.ModifyProcHit(p, c, ref damage, ref crit);
        }

        internal void OnHit(Proj p, Creature c, int calcDamage)
        {
            int tag = TagTypeOf(p);
            if (tag > 0) TryApplyTag(tag, c);
            if (_effect == null || !IsTagged(c) || !_effect.CanRunHitEffects(p)) return;
            _effect.OnTaggedHit(p, c, calcDamage);
            if (!CanProc(c)) return;
            _proc.Remove(c);
            _effect.OnProcHit(p, c, calcDamage);
        }

        private static readonly List<Creature> Keys = new List<Creature>();

        internal void Tick()
        {
            if (_effect == null) return;
            Step(_time);
            Step(_proc);
        }

        private static void Step(Dictionary<Creature, int> d)
        {
            if (d.Count == 0) return;
            Keys.Clear();
            Keys.AddRange(d.Keys);
            foreach (Creature c in Keys)
                if (--d[c] <= 0 || c.dead || c.slatedForDeletetion) d.Remove(c);
        }
    }
}
