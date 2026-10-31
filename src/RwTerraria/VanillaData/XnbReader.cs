using System;
using System.IO;
using System.Text;
using Microsoft.Xna.Framework.Content;

namespace RwTerraria.VanillaDataSys
{
    public sealed class XnbTexture
    {
        public int Width, Height;
        public byte[] Premultiplied;

        public byte[] ToStraightAlpha()
        {
            var o = (byte[])Premultiplied.Clone();
            for (int i = 0; i < o.Length; i += 4)
            {
                int a = o[i + 3];
                if (a == 0 || a == 255) continue;
                o[i] = (byte)Math.Min(255, (o[i] * 255 + a / 2) / a);
                o[i + 1] = (byte)Math.Min(255, (o[i + 1] * 255 + a / 2) / a);
                o[i + 2] = (byte)Math.Min(255, (o[i + 2] * 255 + a / 2) / a);
            }
            return o;
        }
    }

    public static class XnbReader
    {
        private const int FlagCompressed = 0x80;
        private const int LzxWindowBits = 16;

        public static XnbTexture ReadTexture(string path) => ReadTexture(File.ReadAllBytes(path));

        public static XnbTexture ReadTexture(byte[] file)
        {
            byte[] body = Unpack(file);
            using (var r = new BinaryReader(new MemoryStream(body)))
            {
                int readerCount = Read7Bit(r);
                string first = null;
                for (int i = 0; i < readerCount; i++)
                {
                    string name = ReadString(r);
                    r.ReadInt32();
                    if (i == 0) first = name;
                }
                Read7Bit(r);
                if (first == null || !first.StartsWith("Microsoft.Xna.Framework.Content.Texture2DReader"))
                    throw new InvalidDataException("not a Texture2D xnb: " + first);
                int typeId = Read7Bit(r);
                if (typeId != 1) throw new InvalidDataException("unexpected primary type id " + typeId);

                int format = r.ReadInt32();
                int w = r.ReadInt32(), h = r.ReadInt32(), mips = r.ReadInt32();
                if (mips < 1) throw new InvalidDataException("no mip levels");
                int size = r.ReadInt32();
                var data = DecodeSurface(format, w, h, r.ReadBytes(size));
                return new XnbTexture { Width = w, Height = h, Premultiplied = data };
            }
        }

        public static byte[] Unpack(byte[] file)
        {
            if (file.Length < 10 || file[0] != 'X' || file[1] != 'N' || file[2] != 'B')
                throw new InvalidDataException("bad XNB magic");
            if (file[4] != 5) throw new NotSupportedException("XNB version " + file[4]);
            int flags = file[5];
            int fileSize = BitConverter.ToInt32(file, 6);
            if ((flags & FlagCompressed) == 0)
            {
                var plain = new byte[fileSize - 10];
                Buffer.BlockCopy(file, 10, plain, 0, plain.Length);
                return plain;
            }

            int decompressedSize = BitConverter.ToInt32(file, 10);
            var output = new byte[decompressedSize];
            var dec = new LzxDecoder(LzxWindowBits);
            var src = new MemoryStream(file, 14, fileSize - 14, false);
            var dst = new MemoryStream(output);
            int pos = 14;
            while (pos < fileSize && dst.Position < decompressedSize)
            {
                int frame = 0x8000, block;
                int hi = file[pos], lo = file[pos + 1];
                if (hi == 0xFF)
                {
                    frame = (file[pos + 1] << 8) | file[pos + 2];
                    block = (file[pos + 3] << 8) | file[pos + 4];
                    pos += 5;
                }
                else
                {
                    block = (hi << 8) | lo;
                    pos += 2;
                }
                if (block == 0 || frame == 0) break;
                src.Position = pos - 14;
                dec.Decompress(src, block, dst, frame);
                pos += block;
            }
            return output;
        }

        public const int SurfaceColor = 0, SurfaceDxt3 = 5;

        public static byte[] DecodeSurface(int format, int w, int h, byte[] data)
        {
            switch (format)
            {
                case SurfaceColor:
                    if (data.Length != w * h * 4) throw new InvalidDataException("size mismatch");
                    return data;
                case SurfaceDxt3:
                    return DecodeDxt3(data, w, h);
                default:
                    throw new NotSupportedException("SurfaceFormat " + format + " (only Color=0, Dxt3=5)");
            }
        }

        /// <summary>DXT3 块：8 字节 4 位显式 alpha + 8 字节 DXT1 色块（恒为 4 色模式）。</summary>
        public static byte[] DecodeDxt3(byte[] src, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            if (src.Length < bw * bh * 16) throw new InvalidDataException("dxt3 size mismatch");
            var o = new byte[w * h * 4];
            var pal = new int[12];
            int p = 0;
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++, p += 16)
                {
                    int c0 = src[p + 8] | src[p + 9] << 8, c1 = src[p + 10] | src[p + 11] << 8;
                    Rgb565(c0, pal, 0);
                    Rgb565(c1, pal, 3);
                    for (int k = 0; k < 3; k++)
                    {
                        pal[6 + k] = (2 * pal[k] + pal[3 + k] + 1) / 3;
                        pal[9 + k] = (pal[k] + 2 * pal[3 + k] + 1) / 3;
                    }
                    uint idx = (uint)(src[p + 12] | src[p + 13] << 8 | src[p + 14] << 16 | src[p + 15] << 24);
                    for (int i = 0; i < 16; i++)
                    {
                        int x = bx * 4 + (i & 3), y = by * 4 + (i >> 2);
                        if (x >= w || y >= h) continue;
                        int a = (src[p + (i >> 1)] >> ((i & 1) * 4)) & 0xF;
                        int c = (int)((idx >> (i * 2)) & 3) * 3;
                        int d = (y * w + x) * 4;
                        o[d] = (byte)pal[c];
                        o[d + 1] = (byte)pal[c + 1];
                        o[d + 2] = (byte)pal[c + 2];
                        o[d + 3] = (byte)(a * 17);
                    }
                }
            return o;
        }

        private static void Rgb565(int c, int[] o, int at)
        {
            int r = c >> 11 & 31, g = c >> 5 & 63, b = c & 31;
            o[at] = r << 3 | r >> 2;
            o[at + 1] = g << 2 | g >> 4;
            o[at + 2] = b << 3 | b >> 2;
        }

        internal static int Read7Bit(BinaryReader r)
        {
            int result = 0, shift = 0;
            while (true)
            {
                byte b = r.ReadByte();
                result |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
                shift += 7;
            }
        }

        internal static string ReadString(BinaryReader r)
        {
            int n = Read7Bit(r);
            return Encoding.UTF8.GetString(r.ReadBytes(n));
        }
    }
}
