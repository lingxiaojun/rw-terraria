using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Bosses.MoonLord;
using RwTerraria.Combat;
using RwTerraria.Items;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 月亮领主心脏：出场闪光、护心 / 露心、死亡演出，并生成与带动手、头、真眼。
    [NpcAiStyle(77)]
    internal sealed class Ai077MoonLordCore : NpcAi
    {
        internal const float Dying = 2f;

        internal override void OnSpawn(TerraCreature n) => MoonLordParts.Setup(n);

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            CreatureHealth h = CreatureHealth.For(n);
            if (ai[0] != -1f && ai[0] != Dying && Random.Range(0, 200) == 0) n.PlaySound(29, Random.Range(93, 100));
            if (local[3] == 0f)
            {
                local[3] = 1f;
                ai[0] = -1f;
            }
            h.LifeFloor = ai[0] == Dying && ai[1] >= 600f ? 0 : 1;
            if ((ai[0] == 0f || ai[0] == 1f) && h.Life <= 1)
            {
                ai[0] = Dying;
                ai[1] = 0f;
                h.Life = h.LifeMax;
            }
            if (ai[0] == -2f || ai[0] == -1f) Flash(n);
            else if (ai[0] == 0f || ai[0] == 1f)
            {
                h.DontTakeDamage = ai[0] == 0f;
                Follow(n);
                if (ai[0] == 0f)
                {
                    if (!PartsPresent(n)) { n.Destroy(); return; }
                    bool all = true;
                    foreach (TerraCreature p in Parts(n))
                        if (p.AiState[0] != -2f) all = false;
                    if (all)
                    {
                        ai[0] = 1f;
                        h.DontTakeDamage = false;
                        AutoTest.Runner.Trace("moon lord: core exposed");
                    }
                }
            }
            else if (ai[0] == Dying)
            {
                Die(n);
                return;
            }
            MoonLordParts.ClampToArea(n);
            if (!(ai[0] >= 0f && ai[0] < 2f) || n.Target == null) return;
            Vector2 pc = PlayerSys.PlayerBody.For(n.Target).Center;
            if (Vector2.Distance(n.Center, pc) <= 2400f) return;
            ai[0] = -2f;
            ai[1] = 0f;
            Vector2 d = pc - Vector2.up * 150f - n.Center;
            n.Position += d;
            foreach (TerraCreature p in Parts(n)) p.Position += d;
            foreach (TerraCreature e in MoonLordParts.Of(n, MoonLordParts.FreeEye)) e.Position += d;
        }

        private static void SpawnParts(TerraCreature n)
        {
            Dictionary<string, object> data = n.AiData;
            Vector2 c = n.Center;
            for (int side = 0; side < 2; side++)
            {
                TerraCreature hand = MoonLordParts.Spawn(n, Core.ContentDb.Str(data, "hand", ""), new Vector2(c.x + side * 800 - 400, c.y - 100f), n);
                if (hand != null) hand.AiState[2] = side;
            }
            MoonLordParts.Spawn(n, Core.ContentDb.Str(data, "head", ""), new Vector2(c.x, c.y - 400f), n);
            AutoTest.Runner.Trace($"moon lord: parts spawned around {c}");
        }

        private static List<TerraCreature> Parts(TerraCreature n)
        {
            var l = new List<TerraCreature>();
            l.AddRange(MoonLordParts.Of(n, MoonLordParts.Hand));
            l.AddRange(MoonLordParts.Of(n, MoonLordParts.Head));
            return l;
        }

        private static bool PartsPresent(TerraCreature n) =>
            MoonLordParts.HandOf(n, 0) != null && MoonLordParts.HandOf(n, 1) != null && MoonLordParts.HeadOf(n) != null;

        private static void Flash(TerraCreature n)
        {
            float[] ai = n.AiState;
            CreatureHealth.For(n).DontTakeDamage = true;
            ai[1]++;
            if (ai[1] == 30f) n.PlaySound(29, 92);
            if (ai[1] < 60f) MoonLordView.RequestLight(n.room, ai[1] / 30f);
            if (ai[1] < 60f) return;
            if (ai[0] == -1f) SpawnParts(n);
            ai[1] = 0f;
            ai[0] = 0f;
            ai[2] = 0f;
        }

        private static void Follow(TerraCreature n)
        {
            n.TargetClosest(false);
            if (n.Target == null)
            {
                n.Velocity *= 0.95f;
                return;
            }
            Vector2 v = PlayerSys.PlayerBody.For(n.Target).Center - n.Center + new Vector2(0f, 130f);
            if (v.magnitude <= 20f) return;
            Vector2 old = n.Velocity;
            MoonLordParts.Fly(n, (v - n.Velocity).normalized * 8f, 0.5f);
            n.Velocity = Vector2.Lerp(n.Velocity, old, 0.5f);
        }

        private static void Die(TerraCreature n)
        {
            float[] ai = n.AiState;
            CreatureHealth h = CreatureHealth.For(n);
            h.DontTakeDamage = true;
            n.Velocity = Vector2.Lerp(n.Velocity, new Vector2(0f, -0.5f), 0.02f);
            ai[1]++;
            if (ai[1] == 1f) n.PlaySound(Audio.TerraSoundID.NPCDeathN(61));
            if (ai[1] < 60f) MoonLordView.RequestLight(n.room, ai[1] / 60f);
            if (ai[1] == 60f)
            {
                MoonLordParts.KillShots(n.room);
                foreach (TerraCreature e in MoonLordParts.Of(n, MoonLordParts.FreeEye)) e.Die();
                AutoTest.Runner.Trace("moon lord: death drama cleared shots and true eyes");
            }
            if (ai[1] % 3f == 0f && ai[1] < 580f && ai[1] > 60f) Burst(n);
            if (ai[1] >= 480f) MoonLordView.RequestLight(n.room, (ai[1] - 480f) / 120f);
            if (ai[1] < 600f) return;
            h.DontTakeDamage = false;
            h.LifeFloor = 0;
            AutoTest.Runner.Trace("moon lord: core died after death drama");
            h.Kill();
        }

        private static void Burst(TerraCreature n)
        {
            TileFeedback fx = TileFeedback.For(n.room);
            Vector2 at = n.Center + Random.insideUnitCircle.normalized * (20f + Random.value * 400f);
            float count = Random.Range(6, 19), step = Mathf.PI * 2f / count, start = Mathf.PI * 2f * Random.value;
            float speed = 1f + Random.value * 2f, scale = 1f + Random.value, fade = 0.4f + Random.value;
            int column = Random.Range(0, 2) == 0 ? 31 : 229;
            if (!n.Tiles.Solid(Mathf.FloorToInt(at.x / 16f), Mathf.FloorToInt(at.y / 16f)))
            {
                MoonLordView.AddExplosion(n.room, at);
                for (float i = 0f; i < count * 2f; i++)
                {
                    TerraDust d = fx.NewDustPerfect(at, 229, Geom.Rotate(Vector2.down, start + step * i) * speed * (Random.value * 1.6f + 1.6f), 0, default, scale);
                    d.NoGravity = true;
                    d.FadeIn = fade;
                }
            }
            for (float i = 0f; i < n.AiState[1] / 60f; i++)
            {
                Vector2 p = n.Center + Random.insideUnitCircle.normalized * (20f + Random.value * 800f);
                if (n.Tiles.Solid(Mathf.FloorToInt(p.x / 16f), Mathf.FloorToInt(p.y / 16f))) continue;
                TerraDust d = fx.NewDustPerfect(p, column, Vector2.up * speed * (Random.value * 0.9f + 1.6f), 0, default, scale);
                d.NoGravity = true;
                d.FadeIn = fade;
            }
        }

        internal override void FindFrame(TerraCreature n)
        {
            if (n.AiState[0] <= 0f)
            {
                n.Frame = 0;
                return;
            }
            n.FrameCounter += 1.0;
            if (n.FrameCounter >= 30.0) n.FrameCounter = 6.0;
            n.Frame = (int)n.FrameCounter % 30 / 6;
        }

        internal override bool FellOut(TerraCreature n) => true;
    }

    /// <summary>月亮领主的部件（手 78、头 79、真眼 81、月蛭凝块 82）共用：归属的心脏、攻击表、弹幕的发射者、活动范围与泰拉的运动工具。</summary>
    internal static class MoonLordParts
    {
        internal const int Core = 77, Hand = 78, Head = 79, FreeEye = 81, Clot = 82;
        internal const int EyeShot = 452, Sphere = 454, Deathray = 455, Leech = 456, Bolt = 462;
        internal const int MoonBite = 145;

        internal static readonly int[][] Moves = { new[] { 0, 1, 2, 0, 3 }, new[] { 1, 0, 3, 0, 2 }, new[] { 3, 0, 2, 3, 1 } };
        internal static readonly int[][] Lengths = { new[] { 50, 70, 330, 60, 90 }, new[] { 70, 50, 90, 60, 330 }, new[] { 180, 30, 435, 180, 375 } };
        internal static readonly int[] EyeMoves = { 0, 1, 0, 2, 0, 3, 0, 4, 0, 2 };
        internal static readonly int[] EyeLengths = { 90, 90, 90, 135, 90, 200, 90, 375, 90, 135 };

        private sealed class Link { internal TerraCreature Core; }
        private sealed class Area { internal Rect Box; }

        private static readonly ConditionalWeakTable<TerraCreature, Link> Cores = new ConditionalWeakTable<TerraCreature, Link>();
        private static readonly ConditionalWeakTable<TerraCreature, Area> Areas = new ConditionalWeakTable<TerraCreature, Area>();
        private static readonly ConditionalWeakTable<Proj, TerraCreature> Shooters = new ConditionalWeakTable<Proj, TerraCreature>();
        private static readonly HashSet<int> ShotTypes = new HashSet<int> { EyeShot, Sphere, Deathray, Leech, Bolt };

        internal static bool Alive(TerraCreature t) => t != null && !t.dead && !t.slatedForDeletetion && t.room != null;

        /// <summary>部件不绘制（由 MoonLordView 统一画）、算作 Boss（不画小血条）。</summary>
        internal static void Setup(TerraCreature n)
        {
            n.Hidden = true;
            CreatureHealth.For(n).Boss = true;
        }

        internal static TerraCreature CoreOf(TerraCreature n) => Cores.TryGetValue(n, out Link l) && Alive(l.Core) ? l.Core : null;

        internal static TerraCreature Spawn(TerraCreature from, string monster, Vector2 bottom, TerraCreature core)
        {
            if (string.IsNullOrEmpty(monster)) return null;
            TerraSpec s = MonsterDefs.Get(monster, from.room.world.region?.name)?.Body?.Terra;
            TerraCreature t = from.SpawnNpc(monster, new Vector2(bottom.x - (s?.Width ?? 0) / 2, bottom.y - (s?.Height ?? 0)));
            if (t != null && core != null) Cores.Add(t, new Link { Core = core });
            return t;
        }

        internal static List<TerraCreature> Of(TerraCreature core, int aiStyle)
        {
            var r = new List<TerraCreature>();
            if (core?.room == null) return r;
            foreach (AbstractCreature ac in core.room.abstractRoom.creatures)
                if (ac.realizedCreature is TerraCreature t && t.Spec.AiStyle == aiStyle && Alive(t) && CoreOf(t) == core) r.Add(t);
            return r;
        }

        internal static TerraCreature HandOf(TerraCreature core, int side) => Of(core, Hand).Find(t => (int)t.AiState[2] == side);

        internal static TerraCreature HeadOf(TerraCreature core)
        {
            List<TerraCreature> l = Of(core, Head);
            return l.Count > 0 ? l[0] : null;
        }

        internal static List<TerraCreature> CoresIn(Room room)
        {
            var r = new List<TerraCreature>();
            if (room == null) return r;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is TerraCreature t && t.Spec.AiStyle == Core && Alive(t)) r.Add(t);
            return r;
        }

        internal static void SetArea(TerraCreature core, Rect box)
        {
            Areas.Remove(core);
            Areas.Add(core, new Area { Box = box });
        }

        internal static Vector2 Clamp(TerraCreature core, Vector2 c) =>
            Areas.TryGetValue(core, out Area a) ? new Vector2(Mathf.Clamp(c.x, a.Box.xMin, a.Box.xMax), Mathf.Clamp(c.y, a.Box.yMin, a.Box.yMax)) : c;

        internal static void ClampToArea(TerraCreature core)
        {
            Vector2 c = core.Center, to = Clamp(core, c);
            if (to == c) return;
            core.Position += to - c;
            if (to.x != c.x) core.Velocity.x = 0f;
            if (to.y != c.y) core.Velocity.y = 0f;
        }

        /// <summary>攻击表查表：ai[1] 累计帧落在第几段，t 为段内帧、len 为段长；走完一轮 ai[1] 归零。</summary>
        internal static int Schedule(int[] moves, int[] lengths, ref float timer, out float t, out float len)
        {
            int i = 0, sum = 0;
            len = 0f;
            for (; i < moves.Length; i++)
            {
                len = lengths[i];
                if (!(len + sum <= timer)) break;
                sum += (int)len;
            }
            if (i == moves.Length)
            {
                i = 0;
                timer = 0f;
                len = lengths[0];
                sum = 0;
            }
            t = (int)timer - sum;
            return moves[i];
        }

        internal static Proj Shoot(TerraCreature n, Player target, string key, int type, Vector2 at, Vector2 v, int dmg, float ai0 = 0f, float ai1 = 0f)
        {
            Proj p = HostileShots.Fire(target ?? n.Target, n, key, type, at, v, Mathf.RoundToInt(dmg * DamageScale(n)), ai0, ai1);
            if (p != null) Shooters.Add(p, n);
            return p;
        }

        // 心脏的 ai.damageScale：弹幕与无眼接触伤害的统一倍率（残影数值档）
        private static float DamageScale(TerraCreature n) => RwTerraria.Core.ContentDb.Float((CoreOf(n) ?? n).AiData, "damageScale", 1f);

        internal static TerraCreature ShooterOf(Proj p) => Shooters.TryGetValue(p, out TerraCreature n) ? n : null;

        internal static IEnumerable<Proj> Shots(Room room, int type)
        {
            if (room == null) yield break;
            foreach (AbstractCreature pa in room.game.Players)
            {
                if (!(pa.realizedCreature is Player pl) || pl.room != room || !ProjectileHost.TryGet(pl, out ProjectileHost host)) continue;
                foreach (Proj p in host.All.ToArray())
                    if (p.Active && p.Type == type) yield return p;
            }
        }

        internal static void KillShots(Room room)
        {
            foreach (int type in ShotTypes)
                foreach (Proj p in Shots(room, type)) p.Kill();
        }

        internal static void Fly(TerraCreature n, Vector2 want, float acc)
        {
            ref Vector2 v = ref n.Velocity;
            if (v.x < want.x) { v.x += acc; if (v.x < 0f && want.x > 0f) v.x += acc; }
            else if (v.x > want.x) { v.x -= acc; if (v.x > 0f && want.x < 0f) v.x -= acc; }
            if (v.y < want.y) { v.y += acc; if (v.y < 0f && want.y > 0f) v.y += acc; }
            else if (v.y > want.y) { v.y -= acc; if (v.y > 0f && want.y < 0f) v.y -= acc; }
        }

        internal static Vector2 Elipse(float angle, Vector2 size)
        {
            if (size == Vector2.zero) return Vector2.zero;
            Vector2 a = Geom.Dir(angle), k = size.normalized;
            a = new Vector2(a.x / k.x, a.y / k.y).normalized;
            return Vector2.Scale(a, size) / 2f;
        }

        internal static Vector2 SmoothStep(Vector2 a, Vector2 b, float t)
        {
            t = Mathf.Clamp01(t);
            t = t * t * (3f - 2f * t);
            return a + (b - a) * t;
        }

        internal static Vector2 Center(Player p) => PlayerSys.PlayerBody.For(p).Center;

        internal static Vector2 Lead(Player p)
        {
            ItemUser u = ItemUser.For(p);
            return u.Center + u.Velocity * 20f;
        }

        /// <summary>眼睛毁掉后的接触伤害（泰拉直接 damage = 80，不随难度变；乘 damageScale）：按怪的难度伤害倍率反推伤害键 eyeless。</summary>
        internal static void SetEyelessDamage(TerraCreature n)
        {
            CreatureHealth h = CreatureHealth.For(n);
            if (h.Damage == null) return;
            float scale = MonsterDefs.DifficultyScale(MonsterDefs.Of(n), "damage", h.Boss, n.room?.game) * MonsterDefs.DamageGrowth(n);
            h.Damage["eyeless"] = Mathf.Max(1, Mathf.RoundToInt(80f * DamageScale(n) / Mathf.Max(0.01f, scale)));
        }

        internal static void HealText(TerraCreature n, int amount)
        {
            if (n.room == null || amount <= 0) return;
            Vector2 at = RwTerraria.Core.TerraScale.ToRoom(n.Center + new Vector2(Random.Range(-25, 26), Random.Range(-25, 0)), n.RoomH);
            n.room.AddObject(new DamageNumber(at, amount.ToString(), new Color32(100, 255, 100, 255)));
        }
    }
}
