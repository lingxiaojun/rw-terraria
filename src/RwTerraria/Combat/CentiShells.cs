using RWCustom;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>蜈蚣甲壳：玩家打中带壳节可能打落壳，红蜈蚣的壳把伤害减到 5%。</summary>
    internal static class CentiShells
    {
        // 玩家的打击当作原版投出的矛（速度 40、质量 0.07）
        private const float HitSpeed = 40f, HitMass = 0.07f, RedMult = 0.05f;

        /// <summary>电击中：原版电击从不打落壳。</summary>
        internal static bool Electric;

        /// <summary>返回伤害倍率。at、from 为房间坐标的命中点与来处；爆炸时原版 Violence 已判过掉壳，这里只减伤。</summary>
        internal static float Hit(Creature c, Vector2 at, Vector2 from, int damage)
        {
            if (!(c is Centipede cp) || cp.Small || cp.room == null || cp.CentiState.shells == null) return 1f;
            bool[] shells = cp.CentiState.shells;
            int i = HeadShield.Nearest(cp, at);
            bool judged = PlayerSys.PlayerHooks.Blasting;
            if (i >= shells.Length || !(shells[i] || judged && cp.shellJustFellOff == i)) return 1f;
            float rw = damage / CreatureFights.LifePerResist;
            Vector2 vel = Custom.DirVec(from, at) * HitSpeed;
            BodyChunk ch = cp.bodyChunks[i];
            if (!judged && !Electric && (!cp.Centiwing || Random.value < 0.85f) && KnocksOff(cp, rw)) FallOff(cp, ch, vel * HitMass);
            AutoTest.Runner.Trace($"centipede shell {i} on {c.Template.type}: rw {rw:0.##}{(cp.Red ? ", x" + RedMult : "")}{(shells[i] ? "" : ", fell off")}");
            if (!cp.Red) return 1f;
            int sparks = (int)Mathf.Min(Mathf.Max(rw * 15f / c.Template.baseStunResistance / 2f, (int)(rw / c.Template.baseDamageResistance * 15f)), 25f);
            if (!judged && sparks > 5)
            {
                Room room = cp.room;
                for (int k = 0; k < sparks; k++)
                    room.AddObject(new Spark(at + Custom.DegToVec(Random.value * 360f) * (5f * Random.value),
                        vel * -0.1f + Custom.DegToVec(Random.value * 360f) * (Mathf.Lerp(0.2f, 0.4f, Random.value) * HitSpeed), Color.white, null, 10, 170));
                room.AddObject(new StationaryEffect(at, Color.white, null, StationaryEffect.EffectType.FlashingOrb));
                room.PlaySound(SoundID.Lizard_Head_Shield_Deflect, ch);
            }
            return RedMult;
        }

        private static bool KnocksOff(Centipede c, float rw)
        {
            // 红蜈蚣：原版 ≥0.95 必掉，以下原版几乎掉不了；这里改为按伤害线性递减
            if (c.Red) return Random.value < rw / 0.95f;
            if (Random.value < Mathf.Lerp(0.9f, 0.1f, Mathf.Pow(c.size, 0.4f)) || rw < Mathf.Lerp(0.4f, 1.1f, Random.value)) return false;
            if (Random.value >= 0.85f) return true;
            int n = 0;
            foreach (bool s in c.CentiState.shells) if (s) n++;
            return (float)n / c.bodyChunks.Length > (c.dead ? 0.33f : 0.55f);
        }

        private static void FallOff(Centipede c, BodyChunk ch, Vector2 momentum)
        {
            c.CentiState.shells[ch.index] = false;
            if (c.graphicsModule is CentipedeGraphics g)
                for (int j = 0; j < (c.Red ? 3 : 1); j++)
                    c.room.AddObject(new CentipedeShell(ch.pos, momentum * Mathf.Lerp(0.7f, 1.6f, Random.value) + Custom.RNV() * (Random.value * (j == 0 ? 3f : 6f)),
                        g.hue, g.saturation, ch.rad * 1.8f / 14f * 1.2f, ch.rad * 1.3f / 11f * 1.2f) { lavaImmune = c.abstractCreature.IsVoided() });
            if (c.Red) c.room.PlaySound(SoundID.Red_Centipede_Shield_Falloff, ch);
        }
    }
}
