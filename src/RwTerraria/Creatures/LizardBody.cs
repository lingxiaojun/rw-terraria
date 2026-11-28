using System;
using System.Collections.Generic;
using System.Reflection;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 蜥蜴类身体（头、躯干、尾根三节）的接入与通用操作。
    internal static class LizardBody
    {
        internal static void Enable()
        {
            On.Lizard.ctor += (orig, self, ac, world) =>
            {
                orig(self, ac, world);
                Combat.MonsterDefs.Of(ac)?.Body?.Shape(self);
            };
            On.Lizard.Act += (orig, self) =>
            {
                if (CreatureBehaviors.Get(self)?.SuspendAI ?? false) { self.applyGravity = true; return; }
                orig(self);
            };
            On.LizardAI.Update += (orig, self) =>
            {
                orig(self);
                CreatureBehaviors.Get(self.lizard)?.AfterAI();
            };
            On.Lizard.AttemptBite += (orig, self, c) =>
            {
                if (CreatureBehaviors.Get(self)?.SuspendAI ?? false) return;
                if (PlayerSys.Followers.Leader(self) != null) return;
                // 顺口咬的旧目标不清的话，骑手会被咬
                if (c is Player friend && (PlayerSys.Riding.Like(self, friend) ?? -1f) >= PlayerSys.Riding.Threshold) return;
                if (c is Player p && PlayerSys.TerraPlayerState.For(p).DrivenByTerraMovement && SnoutBite(self, p)) return;
                orig(self, c);
            };
        }

        /// <summary>咬一口就放开的目标从身子到画面上的头整段都算嘴里（只认头前一点的话猎物会被叼走）。</summary>
        internal static bool SnoutBite(Lizard l, Creature c)
        {
            if (l.grasps[0] != null || !l.Consious || !l.JawReadyForBite || !(InSnout(l, c) is BodyChunk ch) || UnityEngine.Random.value >= l.lizardParams.biteChance) return false;
            l.Bite(ch);
            return true;
        }

        internal static BodyChunk InSnout(Lizard l, Creature c)
        {
            Vector2 head = l.mainBodyChunk.pos;
            Vector2 tip = PlayerSys.Catching.Mouth(l);
            float headRad = l.graphicsModule is LizardGraphics g ? g.head.rad : 0f;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 seg = tip - head;
                float t = Mathf.Clamp01(Vector2.Dot(ch.pos - head, seg) / Mathf.Max(1e-4f, seg.sqrMagnitude));
                if (Vector2.Distance(head + seg * t, ch.pos) <= Mathf.Max(8f, ch.rad) + headRad + l.lizardParams.biteRadBonus) return ch;
            }
            return null;
        }

        // 品种参数是同类共用的：改之前复制一份给这只
        private static LizardBreedParams Own(Lizard l) =>
            l.lizardParams = (LizardBreedParams)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(l.lizardParams, null);

        internal static void Rescale(Lizard l, float s, float speed)
        {
            LizardBreedParams p = Own(l);
            p.bodySizeFac *= s;
            p.headSize *= s;
            p.limbSize *= s;
            p.limbThickness *= s;
            p.tailLengthFactor *= s;
            p.bodyMass *= s * s;
            p.baseSpeed *= speed;
            for (int i = 0; i < l.bodyChunks.Length; i++)
            {
                l.bodyChunks[i].rad = 8f * p.bodySizeFac * p.bodyRadFac;
                l.bodyChunks[i].mass = p.bodyMass / 3f;
            }
            float len = 17f * p.bodyLengthFac * ((p.bodySizeFac + 1f) / 2f);
            l.bodyChunkConnections[0].distance = len;
            l.bodyChunkConnections[1].distance = len;
            l.bodyChunkConnections[2].distance = len * (1f + p.bodyStiffnes);
        }

        internal static void Chase(LizardAI ai)
        {
            Lizard l = ai.lizard;
            Player p = PlayerSys.TerraPlayers.Nearest(l.room, l.mainBodyChunk.pos);
            if (p == null) return;
            ai.hunger = 1f;
            ai.runSpeed = Mathf.Max(ai.runSpeed, 0.85f);
            if (ai.behavior != LizardAI.Behavior.Hunt) ai.creature.abstractAI.SetDestination(p.abstractCreature.pos);
        }

        // 雨世界蜥蜴血少会回巢养伤，Boss 不该逃
        internal static void NoRetreat(LizardAI ai)
        {
            foreach (UtilityComparer.UtilityTracker t in ai.utilityComparer.uTrackers)
                if (t.module.GetType().Name == "LizardInjuryTracker") t.weight = 0f;
        }

        // 房间边缘有通向界外的空隙：招式给的速度不能把身体带出房间
        internal static void KeepInRoom(Creature l)
        {
            float w = l.room.PixelWidth;
            foreach (BodyChunk c in l.bodyChunks)
            {
                if (c.pos.x < 30f) { c.pos.x = 30f; c.vel.x = Mathf.Max(0f, c.vel.x); }
                else if (c.pos.x > w - 30f) { c.pos.x = w - 30f; c.vel.x = Mathf.Min(0f, c.vel.x); }
                if (c.pos.y < 30f) { c.pos.y = 30f; c.vel.y = Mathf.Max(0f, c.vel.y); }
            }
        }

        internal static bool Grounded(Creature l)
        {
            foreach (BodyChunk c in l.bodyChunks)
            {
                if (c.ContactPoint.y < 0) return true;
                Room.Tile t = l.room.GetTile(c.pos + new Vector2(0f, -c.rad - 12f));
                if (t.Solid || t.Terrain == Room.Tile.TerrainType.Floor || t.Terrain == Room.Tile.TerrainType.Slope) return true;
            }
            return false;
        }

        internal static float Bottom(Creature l)
        {
            float y = float.MaxValue;
            foreach (BodyChunk c in l.bodyChunks) y = Mathf.Min(y, c.pos.y - c.rad);
            return y;
        }

        internal static void Bubble(Lizard l)
        {
            l.bubble = Mathf.Max(l.bubble, 3);
            l.bubbleIntensity = 1f;
        }

        /// <summary>冻结目的地，雨世界 AI 自己的行为改不了它；由 ClearMotion 解冻。</summary>
        internal static void RunTo(LizardAI ai, Vector2 to)
        {
            AbstractCreatureAI a = ai.creature.abstractAI;
            ai.hunger = 1f;
            ai.runSpeed = 1f;
            a.freezeDestination = false;
            a.SetDestination(ai.creature.Room.realizedRoom.GetWorldCoordinate(to));
            a.freezeDestination = true;
        }

        /// <summary>清掉雨世界移动残留状态，免得雨世界 AI 接手时把身体拉回旧位置。</summary>
        internal static void ClearMotion(Lizard l)
        {
            l.gripPoint = null;
            l.movementAnimation = null;
            l.postLoungeStun = 0;
            l.abstractCreature.abstractAI.freezeDestination = false;
            if (l.animation != Lizard.Animation.Standard) l.EnterAnimation(Lizard.Animation.Standard, true);
        }

        internal static void Hold(Creature l, float keep)
        {
            foreach (BodyChunk c in l.bodyChunks) c.vel.x *= keep;
        }

        internal const float FacingDeadZone = 60f;

        internal static bool Facing(Creature l, Vector2 target)
        {
            Vector2 mid = l.bodyChunks[1].pos;
            float dx = target.x - mid.x;
            return Mathf.Abs(dx) < FacingDeadZone || (l.bodyChunks[0].pos.x - mid.x) * dx > 0f;
        }

        internal static void Align(Creature l, Vector2 dir, float force)
        {
            BodyChunk mid = l.bodyChunks[1];
            float d = l.bodyChunkConnections[0].distance;
            l.bodyChunks[0].vel += Vector2.ClampMagnitude(mid.pos + dir * d - l.bodyChunks[0].pos, 10f) * 0.1f * force;
            l.bodyChunks[2].vel += Vector2.ClampMagnitude(mid.pos - dir * d - l.bodyChunks[2].pos, 10f) * 0.1f * force;
        }
    }
}
