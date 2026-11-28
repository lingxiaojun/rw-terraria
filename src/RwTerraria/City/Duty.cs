using System;
using RWCustom;
using UnityEngine;

namespace RwTerraria.City
{
    // 当值：给岗位上的人和工人挂效用模块，离当值处越远越想过去。
    internal static class Duty
    {
        internal struct Spot
        {
            internal WorldCoordinate At;
            internal float Rad;
            // 到了也不交回闲逛（盖房）
            internal bool Stay;
        }

        private const float Weight = 0.9f, Fade = 200f, Pull = 300f;

        private static readonly GameTable<AbstractCreature, Func<Spot?>> Spots = new GameTable<AbstractCreature, Func<Spot?>>();

        internal static void Assign(AbstractCreature ac, Func<Spot?> spot)
        {
            Spots.Remove(ac);
            Spots.Add(ac, spot);
        }

        internal static void Release(AbstractCreature ac) => Spots.Remove(ac);

        private static Spot? Of(AbstractCreature ac) => Spots.TryGetValue(ac, out Func<Spot?> f) ? f() : null;

        internal static void Enable()
        {
            On.ScavengerAI.ctor += (orig, self, creature, world) =>
            {
                orig(self, creature, world);
                var m = new Module(self);
                self.AddModule(m);
                self.utilityComparer.AddComparedModule(m, new FloatTweener.FloatTweenBasic(FloatTweener.TweenType.Tick, 0.0125f), Weight, 1.1f);
            };
            On.ScavengerAI.IdleScore += (orig, self, pos) =>
            {
                float score = orig(self, pos);
                if (score == float.MinValue || !(Of(self.creature) is Spot s) || s.At.room != pos.room) return score;
                Room room = self.scavenger.room;
                return score - Custom.LerpMap(Vector2.Distance(room.MiddleOfTile(pos), room.MiddleOfTile(s.At)), s.Rad, s.Rad + Pull, 0f, 1000f);
            };
            On.ScavengerAI.PackLeader += (orig, self) => Spots.TryGetValue(self.creature, out _) ? null : orig(self);
        }

        // 守哨站模块胜出时行为判为 GuardOutpost（跑速 0.85），目的地由本模块定
        private sealed class Module : ScavengerOutpost.GuardOutpostModule
        {
            internal Module(ArtificialIntelligence ai) : base(ai) { }

            private Spot? Here(out Scavenger s)
            {
                s = scavAI.scavenger;
                return s.room == null ? null : Of(scavAI.creature);
            }

            public override float Utility()
            {
                if (!(Here(out Scavenger s) is Spot spot)) return 0f;
                if (spot.At.room != s.room.abstractRoom.index || spot.Stay) return 1f;
                return Custom.LerpMap(Vector2.Distance(s.mainBodyChunk.pos, s.room.MiddleOfTile(spot.At)), spot.Rad, spot.Rad + Fade, 0f, 1f);
            }

            public override void Update()
            {
                if (!(Here(out Scavenger s) is Spot spot) || scavAI.behavior != ScavengerAI.Behavior.GuardOutpost || AI.utilityComparer.HighestUtilityModule() != this) return;
                if (AI.pathFinder.GetDestination != spot.At) scavAI.creature.abstractAI.SetDestination(spot.At);
            }
        }
    }
}
