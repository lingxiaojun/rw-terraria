using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>月亮领主的幻影眼：渐显，先左右摇摆上飘 45 帧、反向再飘 90 帧，之后追向最近的玩家（向下至少 6 px/帧），离目标 30 px 内爆炸。</summary>
    [AiStyle(82)]
    internal sealed class Ai082PhantasmalEye : ProjAi
    {
        internal override void AI(Proj p)
        {
            p.Alpha = Mathf.Max(0, p.Alpha - 40);
            if (p.Ai[0] == 0f || p.Ai[0] == 1f)
            {
                p.LocalAi[0]++;
                if (p.LocalAi[0] >= (p.Ai[0] == 0f ? 45f : 90f))
                {
                    p.LocalAi[0] = 0f;
                    if (p.Ai[0] == 0f) p.Ai[1] = -p.Ai[1];
                    p.Ai[0]++;
                }
                p.Velocity.x = Mathf.Clamp(Geom.Rotate(p.Velocity, p.Ai[1]).x, -6f, 6f);
                p.Velocity.y -= 0.08f;
                if (p.Velocity.y > 0f) p.Velocity.y -= 0.2f;
                if (p.Velocity.y < -7f) p.Velocity.y = -7f;
            }
            else if (p.Ai[0] == 2f)
            {
                Vector2 d = p.OwnerBody.Center - p.Center;
                if (d.magnitude < 30f)
                {
                    p.Kill();
                    return;
                }
                Vector2 want = Vector2.Lerp(p.Velocity, d.normalized * 14f, 0.6f);
                if (want.y < 6f) want.y = 6f;
                Steer(ref p.Velocity, want, 0.4f);
            }
            if (p.Alpha < 40)
            {
                TerraDust d = TileFeedback.For(p.Room).NewDustDirect(p.Center - Vector2.one * 5f, 10, 10, 229, -p.Velocity.x / 3f, -p.Velocity.y / 3f, 150, Color.clear, 1.2f);
                d.NoGravity = true;
            }
            p.Rotation = Geom.Angle(p.Velocity) + Mathf.PI / 2f;
        }

        internal static void Steer(ref Vector2 v, Vector2 want, float acc)
        {
            if (v.x < want.x) { v.x += acc; if (v.x < 0f && want.x > 0f) v.x += acc; }
            else if (v.x > want.x) { v.x -= acc; if (v.x > 0f && want.x < 0f) v.x -= acc; }
            if (v.y < want.y) { v.y += acc; if (v.y < 0f && want.y > 0f) v.y += acc; }
            else if (v.y > want.y) { v.y -= acc; if (v.y > 0f && want.y < 0f) v.y -= acc; }
        }

        internal override void OnKill(Proj p)
        {
            p.Resize(144, 144);
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 4; i++) fx.NewDustDirect(p.Position, p.Width, p.Height, 31, 0f, 0f, 100, default, 1.5f);
            for (int i = 0; i < 40; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 229, 0f, 0f, 0, default, 2.5f);
                d.NoGravity = true;
                d.Velocity *= 3f;
                d = fx.NewDustDirect(p.Position, p.Width, p.Height, 229, 0f, 0f, 100, default, 1.5f);
                d.Velocity *= 2f;
                d.NoGravity = true;
            }
            p.ExplodeHostile(p.Box);
        }

        internal override void Draw(Proj p, ProjDraw g) => MoonLordShotDraw.WithTrail(p, g, 10, 3, 0.5f, 0);
    }

    [AiStyle(83)]
    internal sealed class Ai083PhantasmalSphere : ProjAi
    {
        internal override void AI(Proj p)
        {
            if (p.Alpha > 200) p.Alpha = 200;
            p.Alpha = Mathf.Max(0, p.Alpha - 5);
            p.Scale = 1f - p.Alpha / 255f;
            if (p.Ai[0] >= 0f) p.Ai[0]++;
            if (p.Ai[0] == -1f)
            {
                p.Frame = 1;
                p.ExtraUpdates = 1;
            }
            else if (p.Ai[0] < 30f)
            {
                TerraCreature by = MoonLordParts.ShooterOf(p);
                if (by != null && MoonLordParts.Alive(by)) p.Position = by.Center - new Vector2(p.Width, p.Height) / 2f - p.Velocity;
            }
            else
            {
                p.Velocity *= 0.96f;
                if (++p.FrameCounter >= 6)
                {
                    p.FrameCounter = 0;
                    if (++p.Frame >= 2) p.Frame = 0;
                }
            }
            if (p.Alpha >= 40) return;
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 2; i++)
            {
                float a = Mathf.Clamp(Random.value - 0.5f, -0.5f, 0.5f);
                Vector2 off = Geom.Rotate(Geom.Rotate(new Vector2(-p.Width * 0.65f * p.Scale, 0f), a * Mathf.PI * 2f), Geom.Angle(p.Velocity));
                TerraDust d = fx.NewDustDirect(p.Center - Vector2.one * 5f, 10, 10, 229, -p.Velocity.x / 3f, -p.Velocity.y / 3f, 150, Color.clear, 0.7f);
                d.Velocity = Vector2.zero;
                d.Position = p.Center + off;
                d.NoGravity = true;
            }
        }

        internal override void OnKill(Proj p)
        {
            Vector2 c = p.Center;
            TileFeedback fx = TileFeedback.For(p.Room);
            const float r = 104f;
            for (int i = 0; i < 7; i++)
            {
                TerraDust d = fx.NewDustDirect(c - Vector2.one * r, 208, 208, 31, 0f, 0f, 100, default, 1.5f);
                d.Position = Geom.Rotate(new Vector2(r, 0f), Random.value * Mathf.PI * 2f) * Random.value + c;
            }
            for (int i = 0; i < 60; i++)
            {
                TerraDust d = fx.NewDustDirect(c - Vector2.one * r, 208, 208, 229, 0f, 0f, 0, default, 2.5f);
                d.Position = Geom.Rotate(new Vector2(r, 0f), Random.value * Mathf.PI * 2f) * Random.value + c;
                d.NoGravity = true;
                d.Velocity *= 1f;
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => MoonLordShotDraw.WithTrail(p, g, 5, 1, 0.2f, p.Frame);
    }

    /// <summary>幻影死光：贴在发射者（头或真眼）的瞳孔上，每帧方向转 ai[0]，180 帧内粗细按正弦升到 1（真眼 0.4）后消失。</summary>
    [AiType(MoonLordParts.Deathray)]
    internal sealed class PhantasmalDeathray : ProjAi
    {
        internal override bool Anchored(Proj p) => true;

        internal override void AI(Proj p)
        {
            if (p.Velocity.sqrMagnitude < 1e-8f || float.IsNaN(p.Velocity.x)) p.Velocity = Vector2.down;
            TerraCreature by = MoonLordParts.ShooterOf(p);
            if (!MoonLordParts.Alive(by)) { p.Kill(); return; }
            bool eye = by.Spec.AiStyle == MoonLordParts.FreeEye;
            if (!eye && by.AiState[0] == -2f) { p.Kill(); return; }
            Vector2 at = MoonLordParts.Elipse(by.LocalAi[0], (eye ? new Vector2(30f, 30f) : new Vector2(27f, 59f)) * by.LocalAi[1]);
            p.Center = by.Center + at;
            if (p.LocalAi[0] == 0f) ProjSound.Play(p, Audio.TerraSoundID.Zombie, p.Position, 104);
            float mult = eye ? 0.4f : 1f;
            p.LocalAi[0]++;
            if (p.LocalAi[0] >= 180f) { p.Kill(); return; }
            p.Scale = Mathf.Min(mult, Mathf.Sin(p.LocalAi[0] * Mathf.PI / 180f) * 10f * mult);
            float rot = Geom.Angle(p.Velocity) + p.Ai[0];
            p.Rotation = rot - Mathf.PI / 2f;
            p.Velocity = Geom.Dir(rot);
            float len = 0f;
            Vector2 side = Geom.Rotate(p.Velocity, Mathf.PI / 2f) * p.Width * p.Scale;
            for (int i = 0; i < 3; i++) len += HeldMath.LaserScan(p, p.Center + side * (i / 2f - 0.5f), p.Velocity, 2400f);
            len /= 3f;
            float k = 0.5f;
            if (!eye && by.Target != null)
            {
                Vector2 pc = PlayerSys.PlayerBody.For(by.Target).Center;
                if (!TerraCollision.CanHit(by.Tiles, by.Center, pc))
                {
                    len = Mathf.Min(2400f, Vector2.Distance(by.Center, pc) + 150f);
                    k = 0.75f;
                }
            }
            p.LocalAi[1] = Mathf.Lerp(p.LocalAi[1], len, k);
            Vector2 end = p.Center + p.Velocity * (p.LocalAi[1] - 14f);
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 2; i++)
            {
                float a = rot + (Random.Range(0, 2) == 1 ? -1f : 1f) * Mathf.PI / 2f, s = Random.value * 2f + 2f;
                TerraDust d = fx.NewDustDirect(end, 0, 0, 229, Mathf.Cos(a) * s, Mathf.Sin(a) * s);
                d.NoGravity = true;
                d.Scale = 1.7f;
            }
            if (Random.Range(0, 5) == 0)
            {
                Vector2 off = Geom.Rotate(p.Velocity, Mathf.PI / 2f) * (Random.value - 0.5f) * p.Width;
                TerraDust d = fx.NewDustDirect(end + off - Vector2.one * 4f, 8, 8, 31, 0f, 0f, 100, default, 1.5f);
                d.Velocity *= 0.5f;
                d.Velocity.y = -Mathf.Abs(d.Velocity.y);
            }
            for (float d = 0f; d < p.LocalAi[1]; d += 32f) TerraLights.Add(p.Room, p.Center + p.Velocity * d, 0.3f, 0.65f, 0.7f);
        }

        internal override bool? CollidingPlayer(Proj p, Rect body) => Geom.LineHits(body, p.Center, p.Center + p.Velocity * p.LocalAi[1], 36f * p.Scale);

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (p.Velocity == Vector2.zero) return;
            Color c = new Color(1f, 1f, 1f, 0.9f);
            string headTex = p.Def.Texture;
            Vector2 hs = Core.Textures.Size(headTex);
            g.Sprite(Core.Textures.Element(headTex), p.Center, hs, hs / 2f, p.Rotation, p.Scale, false, c, true);
            const string body = "Images/Extra_21", tail = "Images/Extra_22";
            Vector2 bs = Core.Textures.Size(body), ts = Core.Textures.Size(tail);
            float left = p.LocalAi[1] - (hs.y / 2f + ts.y) * p.Scale;
            Vector2 at = p.Center + p.Velocity * p.Scale * hs.y / 2f;
            int frameY = 16 * (p.TimeLeft / 3 % 5);
            for (float done = 0f; left > 0f && done + 1f < left; )
            {
                int h = (int)Mathf.Min(16f, left - done);
                if (h <= 0) break;
                string el = Core.Textures.Element(body, new RectInt(0, frameY, (int)bs.x, h));
                g.Sprite(el, at, new Vector2(bs.x, h), new Vector2(bs.x / 2f, 0f), p.Rotation, p.Scale, false, c, true);
                done += h * p.Scale;
                at += p.Velocity * h * p.Scale;
                frameY += 16;
                if (frameY + 16 > bs.y) frameY = 0;
            }
            g.Sprite(Core.Textures.Element(tail), at, ts, new Vector2(ts.x / 2f, 0f), p.Rotation, p.Scale, false, c, true);
        }
    }

    /// <summary>月蛭舌：从头的嘴（头中心下方 216 px）伸向宿主玩家（至多 16 px/帧），碰到时给月噬 840（专家以上 960）帧。</summary>
    [AiStyle(85)]
    internal sealed class Ai085MoonLeech : ProjAi
    {
        private const int Duration = 840, ExpertDuration = 960;
        private static readonly Vector2 Mouth = new Vector2(0f, 216f);

        internal override bool CanDamage(Proj p) => false;

        internal override void AI(Proj p)
        {
            p.Alpha = Mathf.Max(0, p.Alpha - 15);
            TerraCreature head = MoonLordParts.ShooterOf(p);
            if (!MoonLordParts.Alive(head)) { p.Kill(); return; }
            Player pl = p.Host.Player;
            p.LocalAi[0]++;
            bool back = p.LocalAi[0] >= 330f || pl.dead || PlayerHealth.For(pl).Dead || pl.room != p.Room;
            Vector2 pc = p.OwnerBody.Center, mouth = head.Center + Mouth;
            p.Rotation = Geom.Angle(head.Center - pc + Mouth) + Mathf.PI / 2f;
            Vector2 d = (back ? mouth : pc) - p.Center;
            p.Velocity = d == Vector2.zero ? Vector2.zero : d.normalized * Mathf.Min(16f, d.magnitude);
            if (back)
            {
                if (d.magnitude < 20f) p.Kill();
                return;
            }
            if (d.magnitude >= 20f || p.LocalAi[1] != 0f) return;
            p.LocalAi[1] = 1f;
            bool expert = Progression.WorldOptions.Difficulty != Progression.Difficulty.Classic;
            PlayerBuffs.For(pl).Add(MoonLordParts.MoonBite, expert ? ExpertDuration : Duration);
            AutoTest.Runner.Trace("moon lord: leech bit the player");
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            TerraCreature head = MoonLordParts.ShooterOf(p);
            if (head == null) return;
            Color c = ProjDraw.Opacity(p);
            string tex = p.Def.Texture;
            string el = ProjDraw.FrameElement(tex, p.Frame, p.Def.Frames, out Vector2 fs);
            g.Sprite(el, p.Center, fs, fs / 2f, p.Rotation, p.Scale, false, c);
            Vector2 to = head.Center - p.Center + Mouth;
            float left = to.magnitude;
            Vector2 n = left > 0f ? to / left : Vector2.zero;
            const string chain = "Images/Extra_23", root = "Images/Extra_24";
            Vector2 cs = Core.Textures.Size(chain), rs = Core.Textures.Size(root);
            left -= (fs.y / 2f + rs.y) * p.Scale;
            Vector2 at = p.Center + n * p.Scale * fs.y / 2f;
            for (float done = 0f; left > 0f && done + 1f < left; )
            {
                int h = (int)Mathf.Min(cs.y, left - done);
                if (h <= 0) break;
                string ce = Core.Textures.Element(chain, new RectInt(0, 0, (int)cs.x, h));
                g.Sprite(ce, at, new Vector2(cs.x, h), new Vector2(cs.x / 2f, h), p.Rotation, p.Scale, false, c);
                done += h * p.Scale;
                at += n * h * p.Scale;
            }
            int rh = left < 0f ? Mathf.Max(1, (int)(rs.y + left)) : (int)rs.y;
            string re = Core.Textures.Element(root, new RectInt(0, 0, (int)rs.x, rh));
            g.Sprite(re, at, new Vector2(rs.x, rh), new Vector2(rs.x / 2f, rh), p.Rotation, p.Scale, false, c);
        }
    }

    [ProjTypes(MoonLordParts.Bolt)]
    internal sealed class PhantasmalBolt : ProjType
    {
        internal override void PostAI(Proj p)
        {
            TerraDust d = TileFeedback.For(p.Room).NewDustDirect(p.Center, 0, 0, 229, 0f, 0f, 100);
            d.NoLight = true;
            d.NoGravity = true;
            d.Velocity = p.Velocity;
            d.Position -= Vector2.one * 4f;
            d.Scale = 0.8f;
            if (++p.FrameCounter < 9) return;
            p.FrameCounter = 0;
            if (++p.Frame >= 5) p.Frame = 0;
        }

        internal override bool OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            int n = Random.Range(5, 10);
            for (int i = 0; i < n; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Center, 0, 0, 229, 0f, 0f, 100, default, 0.5f);
                d.Velocity *= 1.6f;
                d.Velocity.y -= 1f;
                d.Position -= Vector2.one * 4f;
                d.Position = Vector2.Lerp(d.Position, p.Center, 0.5f);
                d.NoGravity = true;
            }
            return false;
        }

        internal override bool Draw(Proj p, ProjDraw g)
        {
            MoonLordShotDraw.WithTrail(p, g, 7, 1, 0.2f, p.Frame, 0.5f);
            return true;
        }
    }

    internal static class MoonLordShotDraw
    {
        internal static void WithTrail(Proj p, ProjDraw g, int count, int step, float endScale, int frame, float alpha = 1f)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, frame, p.Def.Frames, out Vector2 size);
            if (el == null) return;
            float opacity = (1f - p.Alpha / 255f) * alpha;
            float trail = Mathf.Max(1, p.OldPos.Length);
            for (int i = 1; i < count && i < p.OldPos.Length; i += step)
            {
                if (p.OldPos[i] == Vector2.zero) continue;
                float k = (count - i) / (trail * 1.5f);
                Vector2 at = p.OldPos[i] + new Vector2(p.Width, p.Height) / 2f;
                g.Sprite(el, at, size, size / 2f, p.Rotation, Mathf.Lerp(p.Scale, endScale, i / (float)count), false, new Color(1f, 1f, 1f, opacity * k), true);
            }
            g.Sprite(el, p.Center, size, size / 2f, p.Rotation, p.Scale, false, new Color(1f, 1f, 1f, opacity), true);
        }
    }
}
