using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    [NpcAiStyle(79)]
    internal sealed class Ai079MoonLordHead : NpcAi
    {
        private static readonly Vector2 Eye = new Vector2(27f, 59f), Mouth = new Vector2(0f, 216f);

        internal override void OnSpawn(TerraCreature n)
        {
            MoonLordParts.Setup(n);
            MoonLordParts.SetEyelessDamage(n);
        }

        internal override void AI(TerraCreature n)
        {
            TerraCreature core = MoonLordParts.CoreOf(n);
            if (core == null) { n.Die(); return; }
            float[] ai = n.AiState, local = n.LocalAi;
            CreatureHealth h = CreatureHealth.For(n);
            h.LifeFloor = 1;
            if (ai[0] >= 0f && h.Life <= 1) Destroyed(n, core);
            h.DontTakeDamage = local[3] >= 15f;
            n.HitKey = ai[0] == -2f ? "eyeless" : "hit";
            n.Velocity = Vector2.zero;
            n.Position = core.Center + new Vector2(0f, -400f) - new Vector2(n.Width, n.Height) * 0.5f;
            float t = 0f, len = 0f;
            int mouth = 0, lid = 0;
            if (ai[0] >= 0f)
            {
                ai[1]++;
                ai[0] = MoonLordParts.Schedule(MoonLordParts.Moves[2], MoonLordParts.Lengths[2], ref ai[1], out t, out len);
            }
            if (ai[0] == -3f)
            {
                h.DontTakeDamage = true;
                n.Rotation = Mathf.Lerp(n.Rotation, Mathf.PI / 12f, 0.07f);
                Cycle(ai);
                if (local[2] < 14f) local[2]++;
            }
            else if (ai[0] == -2f)
            {
                if (core.AiState[0] == Ai077MoonLordCore.Dying)
                {
                    ai[0] = -3f;
                    return;
                }
                h.DontTakeDamage = true;
                Cycle(ai);
                ai[2]++;
                if (ai[2] >= 555f) ai[2] = 0f;
                if (ai[2] >= 120f)
                {
                    mouth = 2;
                    Leech(n, ai[2] - 120f);
                }
            }
            else if (ai[0] == 0f)
            {
                lid = 3;
                n.TargetClosest(false);
                if (n.Target != null)
                {
                    Vector2 v = MoonLordParts.Center(n.Target) - n.Center - new Vector2(0f, -22f);
                    local[0] = Geom.Angle(v);
                    local[1] = Mathf.Min(1f, (1f - Mathf.Min(1f, v.magnitude / 500f)) * 2f);
                }
                local[2] = Mathf.Lerp(local[2], 1f, 0.2f);
            }
            if (ai[0] == 1f) lid = Deathray(n, t, len);
            else if (ai[0] == 2f)
            {
                mouth = 2;
                lid = 3;
                Leech(n, t);
            }
            else if (ai[0] == 3f) Bolts(n, t, len);
            int want = mouth * 7;
            if (want > local[2]) local[2]++;
            if (want < local[2]) local[2]--;
            local[2] = Mathf.Clamp(local[2], 0f, 14f);
            want = lid * 5;
            if (want > local[3]) local[3]++;
            if (want < local[3]) local[3]--;
        }

        private static void Cycle(float[] ai)
        {
            ai[1]++;
            if (ai[1] >= 32f || ai[1] < 0f) ai[1] = 0f;
        }

        private static void Destroyed(TerraCreature n, TerraCreature core)
        {
            CreatureHealth h = CreatureHealth.For(n);
            n.AiState[0] = -2f;
            n.AiState[1] = 0f;
            n.AiState[2] = 0f;
            h.Life = h.LifeMax;
            h.DontTakeDamage = true;
            MoonLordParts.Spawn(n, Core.ContentDb.Str(core.AiData, "eye", ""), n.Center, core);
        }

        private static int Deathray(TerraCreature n, float t, float len)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            if (t < 180f)
            {
                local[1] = Mathf.Max(0f, local[1] - 0.05f);
                if (t >= 60f) Charge(n, t >= 120f ? 1 : 0);
                return 0;
            }
            if (t < len - 15f)
            {
                if (t == 180f)
                {
                    n.TargetClosest(false);
                    if (n.Target != null)
                    {
                        Vector2 d = (MoonLordParts.Center(n.Target) - n.Center).normalized;
                        float dir = d.x < 0f ? 1f : -1f;
                        d = Geom.Rotate(d, -dir * Mathf.PI * 2f / 6f);
                        MoonLordParts.Shoot(n, null, "deathray", MoonLordParts.Deathray, n.Center, d, 75, dir * Mathf.PI * 2f / 540f);
                        ai[2] = (Geom.Angle(d) + Mathf.PI * 3f) * dir;
                    }
                }
                local[1] = Mathf.Min(1f, local[1] + 0.05f);
                float sign = ai[2] >= 0f ? 1f : -1f, a = Mathf.Abs(ai[2]) - Mathf.PI * 3f + sign * Mathf.PI * 2f / 540f;
                local[0] = a;
                ai[2] = (a + Mathf.PI * 3f) * sign;
                return 0;
            }
            local[1] = Mathf.Max(0f, local[1] - 0.07f);
            return 3;
        }

        internal static void Charge(TerraCreature n, int extra)
        {
            TileFeedback fx = TileFeedback.For(n.room);
            Vector2 c = n.Center, size = n.Spec.AiStyle == MoonLordParts.Head ? Eye : new Vector2(30f, 30f);
            for (int i = 0; i < 1 + extra; i++)
            {
                Vector2 at = c + Vector2.Scale(Geom.Dir(Random.value * Mathf.PI * 2f), size) / 2f;
                TerraDust d = fx.NewDustDirect(at - Vector2.one * 8f, 16, 16, 229, n.Velocity.x / 2f, n.Velocity.y / 2f);
                d.Velocity = (c - at).normalized * 3.5f * (10f - extra * 2f) / 10f;
                d.NoGravity = true;
                d.Scale = i % 2 == 1 ? 1.65f : 0.8f;
            }
        }

        private static void Leech(TerraCreature n, float t)
        {
            TerraCreature core = MoonLordParts.CoreOf(n);
            Vector2 mouth = n.Center + Mouth;
            if (t == 0f)
            {
                RemoteBitten.Remove(n);
                foreach (Player pl in PlayerSys.TerraPlayers.All(n.room.game))
                {
                    if (pl.room != n.room || pl.dead || Vector2.Distance(MoonLordParts.Center(pl), mouth) > 3000f) continue;
                    // 联机时队友的舌头由队友那台放（只有那台能让它咬中、给减益）
                    if (!PlayerSys.TerraPlayers.IsLocal(pl)) { Online.OnlineModule.SendLeech(n.abstractCreature, pl.abstractCreature, false); continue; }
                    LeechAt(n, pl);
                }
            }
            if (t != 120f && t != 180f && t != 240f) return;
            foreach (Proj p in MoonLordParts.Shots(n.room, MoonLordParts.Leech))
            {
                if (MoonLordParts.ShooterOf(p) != n || !PlayerBuffs.For(p.Host.Player).Has(MoonLordParts.MoonBite)) continue;
                TerraCreature clot = MoonLordParts.Spawn(n, Core.ContentDb.Str(core?.AiData, "clot", ""), MoonLordParts.Center(p.Host.Player), core);
                if (clot != null) Ai082MoonLeechClot.Bind(clot, n, p, default);
            }
            if (!RemoteBitten.TryGetValue(n, out List<Player> bitten)) return;
            foreach (Player pl in bitten)
            {
                if (pl.room != n.room || pl.dead) continue;
                TerraCreature clot = MoonLordParts.Spawn(n, Core.ContentDb.Str(core?.AiData, "clot", ""), MoonLordParts.Center(pl), core);
                if (clot != null) Ai082MoonLeechClot.Bind(clot, n, null, MoonLordParts.Center(pl));
            }
        }

        private static readonly GameTable<TerraCreature, List<Player>> RemoteBitten = new GameTable<TerraCreature, List<Player>>();

        private static void LeechAt(TerraCreature n, Player pl)
        {
            Vector2 mouth = n.Center + Mouth, d = MoonLordParts.Center(pl) - mouth;
            MoonLordParts.Shoot(n, pl, "moonLeech", MoonLordParts.Leech, mouth, d.sqrMagnitude > 0f ? d.normalized : Vector2.zero, 0);
        }

        /// <summary>联机：bit=false 时本机是被瞄准的人，放出别人那里的头的舌头；bit=true 时本机掌管头，记下队友被咬中，到时照样生成凝块。</summary>
        internal static void RemoteLeech(TerraCreature head, Player pl, bool bit)
        {
            if (!MoonLordParts.Alive(head) || pl == null) return;
            if (!bit) { if (PlayerSys.TerraPlayers.IsLocal(pl) && pl.room == head.room) LeechAt(head, pl); return; }
            if (!RemoteBitten.TryGetValue(head, out List<Player> l)) RemoteBitten.Add(head, l = new List<Player>());
            if (!l.Contains(pl)) l.Add(pl);
        }

        private static void Bolts(TerraCreature n, float t, float len)
        {
            float[] local = n.LocalAi;
            if (t == 1f) n.TargetClosest(false);
            if (n.Target == null) return;
            Vector2 v = MoonLordParts.Lead(n.Target) - n.Center;
            local[0] = MinionMath.AngleLerp(local[0], Geom.Angle(v), 0.5f);
            local[1] = Mathf.Min(1f, local[1] + 0.05f);
            if (t == len - 35f) n.PlaySound(4, 6);
            if (t != len - 14f && t != len - 7f && t != len) return;
            Vector2 e = MoonLordParts.Elipse(local[0], Eye * local[1]);
            MoonLordParts.Shoot(n, null, "phantasmalBolt", MoonLordParts.Bolt, n.Center + e, v.normalized * 8f, 30);
        }

        internal override void FindFrame(TerraCreature n)
        {
            n.FrameCounter += 1.0;
            if (Random.Range(0, 10) == 0) n.FrameCounter += 1.0;
            if (n.FrameCounter >= 32.0) n.FrameCounter = 0.0;
            n.Frame = (int)(n.FrameCounter / 4.0);
        }

        internal override bool FellOut(TerraCreature n) => true;
    }
}
