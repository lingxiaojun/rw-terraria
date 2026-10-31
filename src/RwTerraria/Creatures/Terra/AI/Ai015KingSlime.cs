using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 史王：轮换跳跃、够不着时传送到目标附近，随血量缩放并生成随从。
    [NpcAiStyle(15)]
    internal sealed class Ai015KingSlime : NpcAi
    {
        private const int BaseW = 98, BaseH = 92;
        private static readonly Color TeleportDust = new Color32(78, 136, 255, 80);

        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            float shrink = 1f;
            bool first = false, busy = false, hide = false;
            n.AiAction = 0;
            if (ai[3] == 0f && n.Life > 0) ai[3] = n.LifeMax;
            if (local[3] == 0f)
            {
                local[3] = 1f;
                first = true;
                ai[0] = -100f;
                n.TargetClosest();
            }
            if (n.Target == null || n.Target.room != n.room) n.TargetClosest();
            Player target = n.Target;
            Vector2 tc = target != null ? PlayerSys.PlayerBody.For(target).Center : n.Center;
            Vector2 tBottom = target != null ? PlayerSys.PlayerBody.For(target).TopLeft + new Vector2(TerraScale.PlayerW * 0.5f, TerraScale.PlayerH) : n.Center;
            if (target != null && ai[2] >= 300f && ai[1] < 5f && n.Velocity.y == 0f)
            {
                ai[2] = 0f;
                ai[0] = 0f;
                ai[1] = 5f;
                n.TargetClosest(false);
                bool antiCheese = false;
                if (local[0] >= 360f || (tc - n.Center).magnitude > 2000f)
                {
                    if (local[0] >= 360f) local[0] = 360f;
                    antiCheese = true;
                }
                Vector2 spot = FindTeleportSpot(n, antiCheese, tc, tBottom);
                local[1] = spot.x;
                local[2] = spot.y;
                AutoTest.Runner.Trace($"king slime teleport from {n.Position} to feet {spot}{(antiCheese ? " (anti-cheese)" : "")}");
            }
            if (target != null)
            {
                if (!n.CanHitLine(n.Center, tc) || Mathf.Abs(n.Position.y - tBottom.y) > 160f)
                {
                    ai[2] += 1f;
                    local[0] += 1f;
                }
                else
                {
                    local[0] -= 1f;
                    if (local[0] < 0f) local[0] = 0f;
                }
            }
            if (ai[1] == 5f)
            {
                busy = true;
                n.AiAction = 1;
                ai[0] += 1f;
                shrink = 0.5f + Mathf.Clamp01((60f - ai[0]) / 60f) * 0.5f;
                if (ai[0] >= 60f)
                {
                    hide = true;
                    n.Position = new Vector2(local[1] - n.Width * 0.5f, local[2] - n.Height);
                    n.Velocity = Vector2.zero;
                    ai[1] = 6f;
                    ai[0] = 0f;
                }
                else Dust(n, 0.5f);
            }
            else if (ai[1] == 6f)
            {
                busy = true;
                ai[0] += 1f;
                shrink = 0.5f + Mathf.Clamp01(ai[0] / 30f) * 0.5f;
                if (ai[0] >= 30f)
                {
                    ai[1] = 0f;
                    ai[0] = 0f;
                    n.TargetClosest();
                }
                Dust(n, 2f);
            }
            n.Hidden = hide;
            CreatureHealth.For(n).DontTakeDamage = hide;
            if (n.Velocity.y == 0f)
            {
                n.Velocity.x *= 0.8f;
                if (n.Velocity.x > -0.1f && n.Velocity.x < 0.1f) n.Velocity.x = 0f;
                if (!busy)
                {
                    float life = n.Life, max = n.LifeMax;
                    ai[0] += 2f;
                    if (life < max * 0.8f) ai[0] += 1f;
                    if (life < max * 0.6f) ai[0] += 1f;
                    if (life < max * 0.4f) ai[0] += 2f;
                    if (life < max * 0.2f) ai[0] += 3f;
                    if (life < max * 0.1f) ai[0] += 4f;
                    if (ai[0] >= 0f)
                    {
                        n.TargetClosest();
                        if (ai[1] == 3f)
                        {
                            n.Velocity.y = -13f;
                            n.Velocity.x += 3.5f * n.Direction;
                            ai[0] = -200f;
                            ai[1] = 0f;
                        }
                        else if (ai[1] == 2f)
                        {
                            n.Velocity.y = -6f;
                            n.Velocity.x += 4.5f * n.Direction;
                            ai[0] = -120f;
                            ai[1] += 1f;
                        }
                        else
                        {
                            n.Velocity.y = -8f;
                            n.Velocity.x += 4f * n.Direction;
                            ai[0] = -120f;
                            ai[1] += 1f;
                        }
                    }
                    else if (ai[0] >= -30f) n.AiAction = 1;
                }
            }
            else if (target != null && ((n.Direction == 1 && n.Velocity.x < 3f) || (n.Direction == -1 && n.Velocity.x > -3f)))
            {
                if ((n.Direction == -1 && n.Velocity.x < 0.1f) || (n.Direction == 1 && n.Velocity.x > -0.1f)) n.Velocity.x += 0.2f * n.Direction;
                else n.Velocity.x *= 0.93f;
            }
            if (n.Life <= 0) return;
            float scale = (n.Life / (float)n.LifeMax * 0.5f + 0.75f) * shrink;
            if (scale != n.Scale || first) Rescale(n, scale);
            int step = (int)(n.LifeMax * 0.05f);
            if (!(n.Life + step < ai[3])) return;
            ai[3] = n.Life;
            int count = Random.Range(1, 4);
            for (int k = 0; k < count; k++) SpawnMinion(n, Random.Range(-15, 16) * 0.1f, Random.Range(-30, 1) * 0.1f);
        }

        private static void Rescale(TerraCreature n, float scale)
        {
            Vector2 bottom = n.Position + new Vector2(n.Width / 2, n.Height);
            n.Scale = scale;
            n.Resize((int)(BaseW * scale), (int)(BaseH * scale));
            n.Position = bottom - new Vector2(n.Width / 2, n.Height);
        }

        private static void SpawnMinion(TerraCreature n, float vx, float vy)
        {
            string id = ContentDb.Str(n.AiData, "minion", "blue_slime");
            var at = new Vector2(n.Position.x + Random.Range(0, Mathf.Max(1, n.Width - 32)), n.Position.y + Random.Range(0, Mathf.Max(1, n.Height - 32)));
            TerraCreature m = n.SpawnNpc(id, at);
            if (m == null) return;
            m.Velocity = new Vector2(vx, vy);
            m.AiState[0] = -1000 * Random.Range(0, 3);
            m.AiState[1] = 0f;
        }

        private static void Dust(TerraCreature n, float speed)
        {
            var fx = TileFeedback.For(n.room);
            for (int i = 0; i < 10; i++)
            {
                TerraDust d = fx.NewDustDirect(n.Position + Vector2.left * 20f, n.Width + 40, n.Height, 4, n.Velocity.x, n.Velocity.y, 150, TeleportDust, 2f);
                d.NoGravity = true;
                d.Velocity *= speed;
            }
        }

        private static Vector2 FindTeleportSpot(TerraCreature n, bool antiCheese, Vector2 tc, Vector2 tBottom, bool wide = false)
        {
            if (!antiCheese)
            {
                int px = Mathf.FloorToInt(tc.x / 16f), py = Mathf.FloorToInt(tc.y / 16f);
                var spots = new System.Collections.Generic.List<Vector2>();
                if (Ring(n, px, py, 10, 7, tc, spots) || (wide && Ring(n, px, py, 25, 7, tc, spots)) || Ring(n, px, py, 6, 2, tc, spots))
                    return spots[Random.Range(0, spots.Count)];
            }
            return tBottom;
        }

        private static bool Ring(TerraCreature n, int x, int y, int outer, int inner, Vector2 tc, System.Collections.Generic.List<Vector2> into)
        {
            into.Clear();
            Band(n, x - outer, x - inner, y - outer, y + outer, tc, into);
            Band(n, x + inner, x + outer, y - outer, y + outer, tc, into);
            Band(n, x - inner, x + inner, y - outer, y - inner, tc, into);
            Band(n, x - inner, x + inner, y + inner, y + outer, tc, into);
            return into.Count > 0;
        }

        private static void Band(TerraCreature n, int x0, int x1, int y0, int y1, Vector2 tc, System.Collections.Generic.List<Vector2> into)
        {
            TerraTiles t = n.Tiles;
            int rw = t.Grid.Width, rh = t.Grid.Height;
            float full = n.Life / (float)Mathf.Max(1, n.LifeMax) * 0.5f + 0.75f;
            int w = (int)(BaseW * full), h = (int)(BaseH * full);
            for (int i = Mathf.Max(0, x0); i <= Mathf.Min(rw - 1, x1); i++)
                for (int j = Mathf.Max(1, y0); j <= Mathf.Min(rh - 1, y1); j++)
                {
                    if (!(t.Solid(i, j) || t.Platform(i, j)) || t.Solid(i, j - 1)) continue;
                    var eye = new Vector2(i * 16 + 8, j * 16 - h / 2);
                    if (!n.CanHitLine(eye, tc)) continue;
                    if (TerraCollision.SolidCollision(t, new Vector2(i * 16 + 8 - w / 2, j * 16 - h), w, h)) continue;
                    into.Add(new Vector2(i * 16 + 8, j * 16));
                }
        }

        internal override bool FallThroughPlatforms(TerraCreature n) =>
            n.Target != null && PlayerSys.PlayerBody.For(n.Target).TopLeft.y > n.Position.y + n.Height;

        internal override void OnDeath(TerraCreature n)
        {
            int count = Random.Range(0, 4) + 4;
            for (int k = 0; k < count; k++) SpawnMinion(n, Random.Range(-15, 16) * 0.1f, Random.Range(-30, 1) * 0.1f);
        }

        internal override bool FellOut(TerraCreature n)
        {
            n.TargetClosest(false);
            if (n.Target == null) return false;
            Vector2 tc = PlayerSys.PlayerBody.For(n.Target).Center;
            Vector2 spot = FindTeleportSpot(n, false, tc, PlayerSys.PlayerBody.For(n.Target).TopLeft + new Vector2(TerraScale.PlayerW * 0.5f, TerraScale.PlayerH), true);
            Appear(n, spot);
            return true;
        }

        internal override void Arrive(TerraCreature n)
        {
            n.TargetClosest(false);
            Vector2 bottom = n.Position + new Vector2(n.Width / 2, n.Height);
            if (n.Target != null)
            {
                Vector2 tc = PlayerSys.PlayerBody.For(n.Target).Center;
                bottom = FindTeleportSpot(n, false, tc, PlayerSys.PlayerBody.For(n.Target).TopLeft + new Vector2(TerraScale.PlayerW * 0.5f, TerraScale.PlayerH), true);
            }
            Appear(n, bottom);
            AutoTest.Runner.Trace($"king slime arrives at feet {bottom}, target {(n.Target != null ? PlayerSys.PlayerBody.For(n.Target).Center.ToString() : "none")}");
        }

        private static void Appear(TerraCreature n, Vector2 bottom)
        {
            float[] ai = n.AiState;
            ai[1] = 6f;
            ai[0] = 0f;
            ai[2] = 0f;
            n.LocalAi[0] = 0f;
            n.LocalAi[3] = 1f;
            if (ai[3] == 0f) ai[3] = n.LifeMax;
            Rescale(n, (n.Life / (float)n.LifeMax * 0.5f + 0.75f) * 0.5f);
            n.Position = n.FreeSpot(bottom - new Vector2(n.Width / 2, n.Height));
            n.Velocity = Vector2.zero;
        }

        internal override void FindFrame(TerraCreature n)
        {
            if (n.Velocity.y != 0f)
            {
                if (n.Frame < 4)
                {
                    n.Frame = 4;
                    n.FrameCounter = 0.0;
                }
                if ((n.FrameCounter += 1.0) >= 4.0) n.Frame = 5;
                return;
            }
            if (n.Frame >= 5)
            {
                n.Frame = 4;
                n.FrameCounter = 0.0;
            }
            int act = n.AiAction == 1 ? 4 : n.Velocity.x != 0f ? 1 : 0;
            n.FrameCounter += 1.0;
            if (act > 0) n.FrameCounter += 1.0;
            if (act == 4) n.FrameCounter += 1.0;
            if (n.FrameCounter >= 8.0)
            {
                n.Frame++;
                n.FrameCounter = 0.0;
                if (n.Frame >= 4) n.Frame = 0;
            }
        }

        internal override int OverlayCount => 2;
        internal override bool OverlayBehind(int i) => i == 0;

        internal override bool Overlay(TerraCreature n, int i, out TerraOverlay o)
        {
            o = new TerraOverlay { Scale = 1f };
            Vector2 c = n.Center;
            if (i == 0)
            {
                Vector2 off = new Vector2(-n.Velocity.x * 2f, -n.Velocity.y);
                if (n.Frame == 1) off.y += 2f;
                else if (n.Frame == 3) off.y -= 2f;
                else if (n.Frame == 4) off.y -= 6f;
                o.Sprite = "Images/Ninja";
                o.Center = c + off;
                o.Rotation = n.Velocity.x * 0.05f;
                return true;
            }
            float lift = n.Frame == 1 ? -6f : n.Frame == 3 ? 10f : n.Frame == 5 ? 0f : 2f;
            o.Sprite = "Images/Extra_39";
            o.Center = new Vector2(c.x, c.y - (70f - lift) * n.Scale);
            o.Flip = n.SpriteDirection == 1;
            return true;
        }
    }
}
