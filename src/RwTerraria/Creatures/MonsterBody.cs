using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 怪的身体来源（monster.json 的 body）：雨世界生物模板，或 "terra"（泰拉风格实体）；上层只经 Parse 与 NewAbstract 拿身体。
    internal sealed class MonsterBody
    {
        internal const string TerraFrom = "terra";

        internal string From;
        internal CreatureTemplate.Type Template;
        internal bool Available => Terra != null || (Template != null && Template.Index >= 0
            && StaticWorld.creatureTemplates != null && Template.Index < StaticWorld.creatureTemplates.Length
            && StaticWorld.GetCreatureTemplate(Template) != null);
        internal TerraSpec Terra;
        internal float Scale = 1f, Speed = 1f, HitScale = 1f;
        internal Color? Tint;
        internal float Legs, Bulk, Bristle;
        internal bool Tongue;
        internal int JumpSearch;
        internal int Segments;

        internal static MonsterBody Parse(Dictionary<string, object> d)
        {
            string from = ContentDb.Str(d, "from");
            if (string.IsNullOrEmpty(from)) return null;
            var b = new MonsterBody
            {
                From = from,
                Scale = ContentDb.Float(d, "scale", 1f),
                Speed = ContentDb.Float(d, "speed", 1f),
                HitScale = ContentDb.Float(d, "hitScale", 1f),
                Legs = ContentDb.Float(d, "legs", 0f),
                Bulk = ContentDb.Float(d, "bulk", 0f),
                Bristle = ContentDb.Float(d, "bristle", 0f),
                Tongue = ContentDb.Bool(d, "tongue"),
                Segments = ContentDb.Int(d, "segments", 0),
                JumpSearch = ContentDb.Has(d, "jump") ? Mathf.Max(1, ContentDb.Int(ContentDb.Obj(d, "jump"), "search", 1)) : 0,
            };
            if (from == TerraFrom) b.Terra = TerraSpec.Parse(d, b.Scale);
            else if (ExtEnumBase.TryParse(typeof(CreatureTemplate.Type), from, false, out ExtEnumBase t)) b.Template = (CreatureTemplate.Type)t;
            float[] c = ContentDb.Floats(d, "tint");
            if (c.Length >= 3) b.Tint = new Color(c[0], c[1], c[2]);
            return b;
        }

        private static readonly ConditionalWeakTable<AbstractCreature, StrongBox<float>> HitScales = new ConditionalWeakTable<AbstractCreature, StrongBox<float>>();

        /// <summary>命中判定用的身体节半径（房间 px）：雨世界半径 × 该怪的 hitScale。</summary>
        internal static float HitRadius(BodyChunk ch)
        {
            AbstractCreature ac = (ch.owner as Creature)?.abstractCreature;
            if (ac == null) return ch.rad;
            return ch.rad * HitScales.GetValue(ac, x => new StrongBox<float>(Combat.MonsterDefs.Of(x)?.Body?.HitScale ?? 1f)).Value;
        }

        internal bool Lizard => Template != null && StaticWorld.GetCreatureTemplate(Template)?.TopAncestor().type == CreatureTemplate.Type.LizardTemplate;

        internal bool Spider => Template == CreatureTemplate.Type.BigSpider || Template == CreatureTemplate.Type.SpitterSpider;

        internal bool Centipede => Template == CreatureTemplate.Type.Centipede || Template == CreatureTemplate.Type.Centiwing || Template == CreatureTemplate.Type.RedCentipede || Template == CreatureTemplate.Type.SmallCentipede;

        internal bool Reshaped => Scale != 1f || Speed != 1f;

        internal void Check(string monster)
        {
            if (Terra != null) { Terra.Check(monster); return; }
            if (Template == null) { Log.Warn($"monster {monster}: body.from '{From}' is not a creature type"); return; }
            if ((Reshaped || Tint.HasValue) && !Lizard && !Spider && !(Centipede && Scale == 1f && !Tint.HasValue)) Log.Warn($"monster {monster}: body scale/speed/tint only apply to lizards and wolf spiders (speed also to centipedes), ignored for {From}");
            if (Segments > 0 && !Centipede) Log.Warn($"monster {monster}: body segments only apply to centipedes, ignored for {From}");
            if ((Tongue || JumpSearch > 0) && !Lizard) Log.Warn($"monster {monster}: body tongue/jump only apply to lizards, ignored for {From}");
        }

        internal AbstractCreature NewAbstract(World world, WorldCoordinate pos, EntityID id)
        {
            if (Terra != null) return TerraTemplate.NewAbstract(world, pos, id);
            return !Available ? null : new AbstractCreature(world, StaticWorld.GetCreatureTemplate(Template), null, pos, id);
        }

        internal void Shape(Lizard l)
        {
            if (Reshaped) LizardBody.Rescale(l, Scale, Speed);
            if (Tint.HasValue) l.effectColor = Tint.Value;
            if (Tongue && l.tongue == null) LizardBody.AddTongue(l);
            if (JumpSearch > 0 && l.jumpModule == null) l.jumpModule = new LizardJumpModule(l);
        }
    }
}
