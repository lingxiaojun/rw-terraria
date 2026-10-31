using System;
using RainMeadow;
using RwTerraria.Combat;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Online
{
    // 打别人控制的生物：伤害与减益发给控制者结算；控制者把血量与泰拉身体的外观状态同步给其他人。
    internal static class TerraCombat
    {
        internal static void SendStrike(AbstractCreature target, int damage, float knockBack, int dir, bool crit, float mult, bool deflected)
        {
            if (target.GetOnlineObject(out OnlinePhysicalObject opo)) opo.owner.InvokeRPC(Strike, opo, damage, knockBack, dir, crit, mult, deflected);
        }

        internal static void SendBuff(AbstractCreature target, int type, int time)
        {
            if (target.GetOnlineObject(out OnlinePhysicalObject opo)) opo.owner.InvokeRPC(Buff, opo, type, time);
        }

        [RPCMethod]
        private static void Strike(OnlinePhysicalObject target, int damage, float knockBack, int dir, bool crit, float mult, bool deflected)
        {
            if (target != null && target.isMine && target.apo.realizedObject is Creature c)
                CreatureHealth.For(c).Strike(damage, knockBack, dir, crit, null, mult, deflected);
        }

        [RPCMethod]
        private static void Buff(OnlinePhysicalObject target, int type, int time)
        {
            if (target != null && target.isMine && target.apo is AbstractCreature ac) CreatureHealth.For(ac).AddBuff(type, time);
        }
    }

    internal sealed class TerraCreatureData : OnlineEntity.EntityData
    {
        private State _latest;

        internal string Boss => _latest?.boss;

        public override EntityDataState MakeState(OnlineEntity entity, OnlineResource inResource) =>
            ((OnlinePhysicalObject)entity).apo is AbstractCreature ac && ac.realizedCreature != null ? new State(ac.realizedCreature) : null;

        internal void ApplyTo(Creature c)
        {
            State s = _latest;
            if (s == null) return;
            CreatureHealth h = CreatureHealth.For(c);
            h.Life = s.life;
            h.LifeMax = s.lifeMax;
            if (!(c is TerraCreature t)) return;
            t.Frame = s.frame;
            t.Direction = s.direction;
            t.DirectionY = s.directionY;
            t.SpriteDirection = s.spriteDirection;
            t.Rotation = s.rotation;
            t.Alpha = s.alpha;
            t.Scale = s.scale;
            t.Hidden = s.hidden;
            if (t.Width != s.width || t.Height != s.height) t.Resize(s.width, s.height);
            Array.Copy(s.ai, t.AiState, Mathf.Min(s.ai.Length, t.AiState.Length));
            Array.Copy(s.localAi, t.LocalAi, Mathf.Min(s.localAi.Length, t.LocalAi.Length));
        }

        internal sealed class State : EntityDataState
        {
            [OnlineField] internal int life;
            [OnlineField] internal int lifeMax;
            [OnlineField(nullable = true)] internal string boss;
            [OnlineField(group: "terra")] internal int frame;
            [OnlineField(group: "terra")] internal int direction;
            [OnlineField(group: "terra")] internal int directionY;
            [OnlineField(group: "terra")] internal int spriteDirection;
            [OnlineField(group: "terra")] internal float rotation;
            [OnlineField(group: "terra")] internal int alpha;
            [OnlineField(group: "terra")] internal float scale;
            [OnlineField(group: "terra")] internal bool hidden;
            [OnlineField(group: "terra")] internal int width;
            [OnlineField(group: "terra")] internal int height;
            [OnlineField(group: "terra")] internal float[] ai = new float[0];
            [OnlineField(group: "terra")] internal float[] localAi = new float[0];

            public State() { }

            internal State(Creature c)
            {
                CreatureHealth h = CreatureHealth.For(c);
                life = h.Life;
                lifeMax = h.LifeMax;
                boss = Bosses.BossDirector.BossIdOf(c);
                if (!(c is TerraCreature t)) return;
                frame = t.Frame;
                direction = t.Direction;
                directionY = t.DirectionY;
                spriteDirection = t.SpriteDirection;
                rotation = t.Rotation;
                alpha = t.Alpha;
                scale = t.Scale;
                hidden = t.Hidden;
                width = t.Width;
                height = t.Height;
                ai = (float[])t.AiState.Clone();
                localAi = (float[])t.LocalAi.Clone();
            }

            public override void ReadTo(OnlineEntity.EntityData data, OnlineEntity onlineEntity) => ((TerraCreatureData)data)._latest = this;

            public override Type GetDataType() => typeof(TerraCreatureData);
        }
    }
}
