using System;
using System.Collections.Generic;
using System.Reflection;
using MonoMod.RuntimeDetour;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 蜥蜴类身体（三节：头、躯干、尾根）的接入与通用操作。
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
            // 原版只认头前 biteInFront 处一点：被咬中的猎物原版是叼走的，不会贴在头上；泰拉玩家咬一口就放开，
            // 所以从头到嘴尖整段都算嘴里，张嘴、冷却、下嘴概率照原版
            On.Lizard.AttemptBite += (orig, self, c) =>
            {
                if (CreatureBehaviors.Get(self)?.SuspendAI ?? false) return;
                if (c is Player p && PlayerSys.TerraPlayerState.For(p).DrivenByTerraMovement && self.grasps[0] == null && self.Consious
                    && self.JawReadyForBite && InSnout(self, p) is BodyChunk ch && UnityEngine.Random.value < self.lizardParams.biteChance)
                {
                    self.Bite(ch);
                    return;
                }
                orig(self, c);
            };
            _chainHook = new Hook(typeof(LizardJumpModule).GetProperty("canChainJump").GetGetMethod(),
                (Func<Func<LizardJumpModule, bool>, LizardJumpModule, bool>)((orig, self) => orig(self) || (JumpSearch(self.lizard) > 0 && self.lizard.grasps[0] == null)));
            GameplayHooks.Track(_chainHook);
            On.LizardJumpModule.JumpFinder.Update += (orig, self) =>
            {
                orig(self);
                int n = JumpSearch(self.owner.lizard);
                for (int i = 1; i < n && !self.slatedForDeletion; i++)
                    for (int k = Mathf.Max(1, 100 / Mathf.Max(1, self.owner.jumpFinders.Count)); k >= 0; k--) self.Iterate();
            };
            On.LizardGraphics.ctor += (orig, self, ow) =>
            {
                orig(self, ow);
                if (JumpSearch(self.lizard) > 0 && !self.cosmetics.Exists(c => c is LizardCosmetics.JumpRings))
                {
                    int at = self.startOfExtraSprites + self.extraSprites;
                    self.AddCosmetic(at, new LizardCosmetics.JumpRings(self, at));
                }
            };
            On.LizardSpit.Update += (orig, self, eu) =>
            {
                bool stuck = self.stickChunk != null;
                orig(self, eu);
                if (stuck || !(self.stickChunk?.owner is Player p)) return;
                Dictionary<string, object> spit = ContentDb.Obj(Combat.MonsterDefs.Of(self.lizard)?.Raw, "spit");
                int buff = ContentDb.Int(spit, "buff", 0);
                if (buff > 0) PlayerSys.PlayerBuffs.For(p).Add(buff, Mathf.RoundToInt(ContentDb.Float(spit, "seconds", 3f) * 60f));
            };
        }

        private static Hook _chainHook;

        private static BodyChunk InSnout(Lizard l, Player p)
        {
            Vector2 head = l.mainBodyChunk.pos;
            Vector2 tip = head + (head - l.bodyChunks[1].pos).normalized * l.lizardParams.biteInFront;
            foreach (BodyChunk ch in p.bodyChunks)
            {
                Vector2 seg = tip - head;
                float t = Mathf.Clamp01(Vector2.Dot(ch.pos - head, seg) / Mathf.Max(1e-4f, seg.sqrMagnitude));
                if (Vector2.Distance(head + seg * t, ch.pos) <= Mathf.Max(8f, ch.rad) + l.lizardParams.biteRadBonus) return ch;
            }
            return null;
        }

        private static int JumpSearch(Lizard l) => l == null ? 0 : Combat.MonsterDefs.Of(l)?.Body?.JumpSearch ?? 0;

        // 品种参数是同类共用的：改之前复制一份给这只
        private static LizardBreedParams Own(Lizard l) =>
            l.lizardParams = (LizardBreedParams)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(l.lizardParams, null);

        internal static void AddTongue(Lizard l)
        {
            LizardBreedParams p = Own(l);
            p.tongue = true;
            p.tongueAttackRange = 350f;
            p.tongueWarmUp = 8;
            p.tongueSegments = 10;
            p.tongueChance = 0.1f;
            l.tongue = new LizardTongue(l);
        }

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

        /// <summary>让雨世界 AI 跑向 to：冻结目的地，AI 自己的行为（游荡、回巢）改不了它；离开该状态时由 ClearMotion 解冻。</summary>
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
