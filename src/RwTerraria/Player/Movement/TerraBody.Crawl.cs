using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 匍匐：站着钻不进的矮通道自动趴下钻，放得下人物就自动站起。
    internal sealed partial class TerraBody
    {
        internal const int CrawlSize = 14;
        /// <summary>匍匐时身体框比碰撞箱底边高出的泰拉 px，使框中心落在躺着的身体中线上。</summary>
        internal const int CrawlBodyOffset = -11;
        private static readonly Vector2[] StandOffsets = BuildStandOffsets();
        private float[] _chunkRad;

        internal bool Crawling { get; private set; }

        private int W => Crawling ? CrawlSize : TerraScale.PlayerW;
        private int H => Crawling ? CrawlSize : TerraScale.PlayerH;

        private void Crawl(in Controls c)
        {
            int d = c.Right == c.Left ? 0 : c.Right ? 1 : -1;
            if (Crawling)
            {
                if (!(d != 0 && LowAhead(_pos, d)) && StandSpot(d, out Vector2 at)) SetCrawl(false, at);
            }
            else if (d != 0 && CrawlSpot(_pos, d, out Vector2 at)) SetCrawl(true, at);
        }

        private bool CrawlSpot(Vector2 pos, int d, out Vector2 at)
        {
            at = default;
            if (_gravDir != 1 || _pulley || Projectiles.Grapples.Latched(_p, out _, out _)) return false;
            float x = pos.x + (TerraScale.PlayerW - CrawlSize) / 2f, bottom = pos.y + TerraScale.PlayerH;
            for (int k = CrawlSize; k >= CrawlSize - TerraScale.PlayerH; k--)
            {
                at = new Vector2(x, bottom + k - CrawlSize);
                if (!LowAhead(at, d) || TerraCollision.SolidCollision(_t, at, CrawlSize, CrawlSize)) continue;
                if (!TerraCollision.SolidCollision(_t, at + new Vector2(0f, 1f), CrawlSize, CrawlSize)) at.x += d * CrawlSize;
                return true;
            }
            return false;
        }

        private bool LowAhead(Vector2 at, int d)
        {
            Vector2 a = at + new Vector2(d * CrawlSize, 0f);
            if (TerraCollision.SolidCollision(_t, a, CrawlSize, CrawlSize) || !TerraCollision.SolidCollision(_t, a + new Vector2(0f, 1f), CrawlSize, CrawlSize)) return false;
            return TerraCollision.SolidCollision(_t, a + new Vector2(0f, CrawlSize - TerraScale.PlayerH), CrawlSize, TerraScale.PlayerH - CrawlSize);
        }

        private bool StandSpot(int d, out Vector2 at)
        {
            Vector2 basePos = _pos + new Vector2((CrawlSize - TerraScale.PlayerW) / 2f, CrawlSize - TerraScale.PlayerH);
            foreach (Vector2 o in StandOffsets)
            {
                at = basePos + o;
                if (!TerraCollision.SolidCollision(_t, at, TerraScale.PlayerW, TerraScale.PlayerH) && !(d != 0 && CrawlSpot(at, d, out _))) return true;
            }
            at = default;
            return false;
        }

        private void SetCrawl(bool on, Vector2 at)
        {
            float bottom = _pos.y + H;
            if (on)
            {
                Projectiles.Grapples.ReleaseAll(_p);
                _vel = new Vector2(Mathf.Clamp(_vel.x, -PlayerStats.BaseMaxRunSpeed, PlayerStats.BaseMaxRunSpeed), 0f);
                _jump = 0;
            }
            ApplyCrawl(on);
            _pos = _prevPos = at;
            _gfxOffY = Mathf.Clamp(_gfxOffY + bottom - (_pos.y + H), -32f, 32f);
        }

        private void ApplyCrawl(bool on)
        {
            Crawling = on;
        }

        private void ScaleChunks() => ScaleChunks((float)W / TerraScale.PlayerW);

        private void ScaleChunks(float k)
        {
            BodyChunk[] chunks = _p.bodyChunks;
            if (_chunkRad == null)
            {
                _chunkRad = new float[chunks.Length];
                for (int i = 0; i < chunks.Length; i++) _chunkRad[i] = chunks[i].rad;
            }
            for (int i = 0; i < chunks.Length; i++) chunks[i].rad = _chunkRad[i] * k;
        }

        private static void CrawlRunSpeeds(ref float max, ref float acc, ref float a)
        {
            max = Mathf.Min(max, PlayerStats.BaseMaxRunSpeed);
            acc = Mathf.Min(acc, max);
            a = Mathf.Min(a, PlayerStats.BaseRunAcceleration);
        }

        private static Vector2[] BuildStandOffsets()
        {
            var list = new List<Vector2>();
            for (int x = -8; x <= 8; x++)
                for (int y = 0; y >= -12; y -= 2) list.Add(new Vector2(x, y));
            list.Sort((a, b) => a.sqrMagnitude != b.sqrMagnitude ? a.sqrMagnitude.CompareTo(b.sqrMagnitude) : b.y.CompareTo(a.y));
            return list.ToArray();
        }
    }
}
