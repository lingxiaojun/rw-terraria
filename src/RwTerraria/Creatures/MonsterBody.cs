using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 怪的身体来源（monster.json 的 body）：雨世界生物模板，或 "terra"（泰拉风格实体）。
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
                Segments = ContentDb.Int(d, "segments", 0),
            };
            if (from == TerraFrom) b.Terra = TerraSpec.Parse(d, b.Scale);
            else if (ExtEnumBase.TryParse(typeof(CreatureTemplate.Type), from, false, out ExtEnumBase t)) b.Template = (CreatureTemplate.Type)t;
            float[] c = ContentDb.Floats(d, "tint");
            if (c.Length >= 3) b.Tint = new Color(c[0], c[1], c[2]);
            return b;
        }

        private static readonly GameTable<AbstractCreature, StrongBox<float>> HitScales = new GameTable<AbstractCreature, StrongBox<float>>();

        internal static float HitRadius(BodyChunk ch)
        {
            AbstractCreature ac = (ch.owner as Creature)?.abstractCreature;
            if (ac == null) return ch.rad;
            return ch.rad * HitScales.GetValue(ac, x => new StrongBox<float>(Combat.MonsterDefs.Of(x)?.Body?.HitScale ?? 1f)).Value;
        }

        private static readonly List<(Vector2 pos, float rad)> Circles = new List<(Vector2 pos, float rad)>();

        // 返回共用缓冲，调用方要当场遍历完，不能在遍历中再调用
        internal static List<(Vector2 pos, float rad)> HitCircles(Creature c)
        {
            Circles.Clear();
            foreach (BodyChunk ch in c.bodyChunks) Circles.Add((ch.pos, HitRadius(ch)));
            Tentacle stalk = c is PoleMimic m ? m.tentacle : c is TentaclePlant k ? k.tentacle : null;
            if (stalk != null)
                foreach (Tentacle.TentacleChunk tc in stalk.tChunks) Circles.Add((tc.pos, tc.rad));
            return Circles;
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
        }
    }
}
