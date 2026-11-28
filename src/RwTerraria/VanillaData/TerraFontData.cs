using System;
using System.Collections.Generic;
using System.IO;

namespace RwTerraria.VanillaDataSys
{
    public struct TerraGlyph
    {
        public int Page;
        public int X, Y, W, H;
        public int PadX, PadY, PadH;
        public float KernL, KernW, KernR;
    }

    public sealed class TerraFontData
    {
        public float Spacing;
        public int LineSpacing;
        public char DefaultChar;

        private struct PageInfo { public int Format, Width, Height, DataOffset, DataSize; }

        private string _cache;
        private byte[] _body;
        private PageInfo[] _pages;
        private readonly Dictionary<char, TerraGlyph> _glyphs = new Dictionary<char, TerraGlyph>();
        private TerraGlyph _default;

        public int PageCount => _pages.Length;
        public int PageHeight(int page) => _pages[page].Height;

        public static TerraFontData Load(string path, string cacheDir)
        {
            var src = new FileInfo(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string cache = Path.Combine(cacheDir, $"{name}-{src.Length}-{src.LastWriteTimeUtc.Ticks}.bin");
            var f = new TerraFontData { _cache = cache };
            byte[] body = null;
            if (!File.Exists(cache))
            {
                body = XnbReader.Unpack(File.ReadAllBytes(path));
                try
                {
                    Directory.CreateDirectory(cacheDir);
                    foreach (string old in Directory.GetFiles(cacheDir, name + "-*.bin")) File.Delete(old);
                    File.WriteAllBytes(cache + ".tmp", body);
                    File.Move(cache + ".tmp", cache);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { f._cache = null; f._body = body; }
            }
            using (var r = body != null ? new BinaryReader(new MemoryStream(body)) : f.Open()) f.Parse(r);
            return f;
        }

        private BinaryReader Open() => _cache != null
            ? new BinaryReader(new FileStream(_cache, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            : new BinaryReader(new MemoryStream(_body));

        private void Parse(BinaryReader r)
        {
            int readerCount = XnbReader.Read7Bit(r);
            for (int i = 0; i < readerCount; i++)
            {
                string name = XnbReader.ReadString(r);
                r.ReadInt32();
                if (i == 0 && !name.StartsWith("ReLogic.Graphics.DynamicSpriteFontReader"))
                    throw new InvalidDataException("not a DynamicSpriteFont xnb: " + name);
            }
            XnbReader.Read7Bit(r);
            XnbReader.Read7Bit(r);

            Spacing = r.ReadSingle();
            LineSpacing = r.ReadInt32();
            DefaultChar = r.ReadChar();
            int pageCount = r.ReadInt32();
            _pages = new PageInfo[pageCount];
            bool hasDefault = false;
            for (int p = 0; p < pageCount; p++)
            {
                XnbReader.Read7Bit(r);
                var pi = new PageInfo { Format = r.ReadInt32(), Width = r.ReadInt32(), Height = r.ReadInt32() };
                int mips = r.ReadInt32();
                for (int m = 0; m < mips; m++)
                {
                    int size = r.ReadInt32();
                    if (m == 0) { pi.DataOffset = (int)r.BaseStream.Position; pi.DataSize = size; }
                    r.BaseStream.Position += size;
                }
                _pages[p] = pi;

                var glyphs = ReadRects(r);
                var padding = ReadRects(r);
                XnbReader.Read7Bit(r);
                int n = r.ReadInt32();
                var chars = new char[n];
                for (int i = 0; i < n; i++) chars[i] = r.ReadChar();
                XnbReader.Read7Bit(r);
                int nk = r.ReadInt32();
                if (glyphs.Length != n || padding.Length != n || nk != n)
                    throw new InvalidDataException("page " + p + " list length mismatch");
                for (int i = 0; i < n; i++)
                {
                    var g = new TerraGlyph
                    {
                        Page = p,
                        X = glyphs[i][0], Y = glyphs[i][1], W = glyphs[i][2], H = glyphs[i][3],
                        PadX = padding[i][0], PadY = padding[i][1], PadH = padding[i][3],
                        KernL = r.ReadSingle(), KernW = r.ReadSingle(), KernR = r.ReadSingle()
                    };
                    _glyphs[chars[i]] = g;
                    if (chars[i] == DefaultChar) { _default = g; hasDefault = true; }
                }
            }
            if (!hasDefault) throw new InvalidDataException("default char missing");
        }

        private static int[][] ReadRects(BinaryReader r)
        {
            XnbReader.Read7Bit(r);
            int n = r.ReadInt32();
            var a = new int[n][];
            for (int i = 0; i < n; i++) a[i] = new[] { r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32() };
            return a;
        }

        public TerraGlyph Get(char c) => _glyphs.TryGetValue(c, out var g) ? g : _default;

        public XnbTexture DecodePage(int page)
        {
            var pi = _pages[page];
            byte[] raw;
            using (var r = Open())
            {
                r.BaseStream.Position = pi.DataOffset;
                raw = r.ReadBytes(pi.DataSize);
            }
            return new XnbTexture { Width = pi.Width, Height = pi.Height, Premultiplied = XnbReader.DecodeSurface(pi.Format, pi.Width, pi.Height, raw) };
        }

        public void Layout(string text, Action<TerraGlyph, float, float> emit)
        {
            float x = 0f, y = 0f;
            bool lineStart = true;
            foreach (char c in text)
            {
                if (c == '\n') { x = 0f; y += LineSpacing; lineStart = true; continue; }
                if (c == '\r') continue;
                var g = Get(c);
                float kl = g.KernL;
                if (lineStart) kl = Math.Max(kl, 0f);
                else x += Spacing;
                x += kl;
                emit(g, x + g.PadX, y + g.PadY);
                x += g.KernW + g.KernR;
                lineStart = false;
            }
        }

        public static readonly float[] OutlineDirs = { -1f, 0f, 1f, 0f, 0f, -1f, 0f, 1f };

        public void Draw(string text, bool outline, float spread, Action<TerraGlyph, float, float, float, float, bool> emit)
        {
            if (outline)
                for (int d = 0; d < OutlineDirs.Length; d += 2)
                {
                    float ox = OutlineDirs[d] * spread, oy = OutlineDirs[d + 1] * spread;
                    Layout(text, (g, x, y) => emit(g, x, y, ox, oy, true));
                }
            Layout(text, (g, x, y) => emit(g, x, y, 0f, 0f, false));
        }

        public void Measure(string text, out float width, out float height)
        {
            width = height = 0f;
            if (string.IsNullOrEmpty(text)) return;
            float x = 0f, y = LineSpacing, maxW = 0f, pendingR = 0f;
            int lines = 0;
            bool lineStart = true;
            foreach (char c in text)
            {
                if (c == '\n')
                {
                    maxW = Math.Max(x + Math.Max(pendingR, 0f), maxW);
                    pendingR = 0f; x = 0f; y = LineSpacing; lineStart = true; lines++;
                    continue;
                }
                if (c == '\r') continue;
                var g = Get(c);
                float kl = g.KernL;
                if (lineStart) kl = Math.Max(kl, 0f);
                else x += Spacing + pendingR;
                x += kl + g.KernW;
                pendingR = g.KernR;
                y = Math.Max(y, g.PadH);
                lineStart = false;
            }
            x += Math.Max(pendingR, 0f);
            width = Math.Max(x, maxW);
            height = y + lines * LineSpacing;
        }
    }
}
