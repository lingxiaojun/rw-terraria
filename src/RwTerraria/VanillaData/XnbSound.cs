using System;
using System.IO;

namespace RwTerraria.VanillaDataSys
{
    public sealed class XnbSound
    {
        public int Channels, SampleRate, LoopStart, LoopLength, DurationMs;
        public float[] Samples;

        public int Frames => Samples.Length / Channels;
    }

    /// <summary>XNB SoundEffectReader：支持 PCM 8/16/24/32 位、IEEE float、MS-ADPCM、IMA ADPCM。</summary>
    public static class XnbSoundReader
    {
        private const int TagPcm = 1, TagMsAdpcm = 2, TagFloat = 3, TagImaAdpcm = 0x11, TagExtensible = 0xFFFE;

        public static XnbSound Read(string path) => Read(File.ReadAllBytes(path));

        public static XnbSound Read(byte[] file)
        {
            byte[] body = XnbReader.Unpack(file);
            using (var r = new BinaryReader(new MemoryStream(body)))
            {
                int readerCount = XnbReader.Read7Bit(r);
                string first = null;
                for (int i = 0; i < readerCount; i++)
                {
                    string name = XnbReader.ReadString(r);
                    r.ReadInt32();
                    if (i == 0) first = name;
                }
                XnbReader.Read7Bit(r);
                if (first == null || !first.StartsWith("Microsoft.Xna.Framework.Content.SoundEffectReader"))
                    throw new InvalidDataException("not a SoundEffect xnb: " + first);
                if (XnbReader.Read7Bit(r) != 1) throw new InvalidDataException("unexpected primary type id");

                byte[] fmt = r.ReadBytes(r.ReadInt32());
                byte[] data = r.ReadBytes(r.ReadInt32());
                var s = new XnbSound { LoopStart = r.ReadInt32(), LoopLength = r.ReadInt32(), DurationMs = r.ReadInt32() };
                Decode(fmt, data, s);
                return s;
            }
        }

        public static void Decode(byte[] fmt, byte[] data, XnbSound s)
        {
            if (fmt.Length < 16) throw new InvalidDataException("short WAVEFORMATEX");
            int tag = BitConverter.ToUInt16(fmt, 0);
            s.Channels = BitConverter.ToUInt16(fmt, 2);
            s.SampleRate = BitConverter.ToInt32(fmt, 4);
            int align = BitConverter.ToUInt16(fmt, 12), bits = BitConverter.ToUInt16(fmt, 14);
            if (tag == TagExtensible && fmt.Length >= 26) tag = BitConverter.ToUInt16(fmt, 24); // SubFormat GUID 的前两字节即格式号
            if (s.Channels < 1) throw new InvalidDataException("no channels");
            switch (tag)
            {
                case TagPcm: s.Samples = Pcm(data, bits); break;
                case TagFloat:
                    if (bits != 32) throw new NotSupportedException("float bits " + bits);
                    s.Samples = new float[data.Length / 4];
                    Buffer.BlockCopy(data, 0, s.Samples, 0, s.Samples.Length * 4);
                    break;
                case TagMsAdpcm: s.Samples = MsAdpcm(fmt, data, s.Channels, align); break;
                case TagImaAdpcm: s.Samples = ImaAdpcm(data, s.Channels, align); break;
                default: throw new NotSupportedException("wave format tag 0x" + tag.ToString("x"));
            }
            int frames = s.Samples.Length / s.Channels;
            if (frames * s.Channels != s.Samples.Length) Array.Resize(ref s.Samples, frames * s.Channels);
        }

        private static float[] Pcm(byte[] d, int bits)
        {
            int bytes = bits / 8;
            if (bytes < 1 || bytes > 4 || bits % 8 != 0) throw new NotSupportedException("pcm bits " + bits);
            var o = new float[d.Length / bytes];
            for (int i = 0, p = 0; i < o.Length; i++, p += bytes)
                switch (bytes)
                {
                    case 1: o[i] = (d[p] - 128) / 128f; break; // 8 位为无符号
                    case 2: o[i] = (short)(d[p] | d[p + 1] << 8) / 32768f; break;
                    case 3: o[i] = (d[p] << 8 | d[p + 1] << 16 | d[p + 2] << 24) / 2147483648f; break;
                    default: o[i] = (d[p] | d[p + 1] << 8 | d[p + 2] << 16 | d[p + 3] << 24) / 2147483648f; break;
                }
            return o;
        }

        private static readonly int[] MsAdaptation = { 230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230 };
        private static readonly int[] MsCoef1 = { 256, 512, 0, 192, 240, 460, 392 }, MsCoef2 = { 0, -256, 0, 64, 0, -208, -232 };

        // 块头按声道交错：预测器号、delta、sample1、sample2；先输出 sample2 再 sample1；之后每字节高半字节在前（立体声时高为左、低为右）
        private static float[] MsAdpcm(byte[] fmt, byte[] d, int ch, int align)
        {
            int[] c1 = MsCoef1, c2 = MsCoef2;
            if (fmt.Length >= 22)
            {
                int n = BitConverter.ToUInt16(fmt, 20);
                if (n > 0 && fmt.Length >= 22 + n * 4)
                {
                    c1 = new int[n];
                    c2 = new int[n];
                    for (int i = 0; i < n; i++) { c1[i] = BitConverter.ToInt16(fmt, 22 + i * 4); c2[i] = BitConverter.ToInt16(fmt, 24 + i * 4); }
                }
            }
            int header = 7 * ch;
            if (align <= header) throw new InvalidDataException("bad adpcm block align");
            var o = new float[Count(d.Length, align, header, b => (b - header) * 2 / ch + 2) * ch];
            int w = 0;
            var pred = new int[ch];
            var delta = new int[ch];
            var s1 = new int[ch];
            var s2 = new int[ch];
            for (int start = 0; start + header <= d.Length; start += align)
            {
                int end = Math.Min(start + align, d.Length), p = start;
                for (int c = 0; c < ch; c++) pred[c] = Math.Min(d[p++], c1.Length - 1);
                for (int c = 0; c < ch; c++, p += 2) delta[c] = BitConverter.ToInt16(d, p);
                for (int c = 0; c < ch; c++, p += 2) s1[c] = BitConverter.ToInt16(d, p);
                for (int c = 0; c < ch; c++, p += 2) s2[c] = BitConverter.ToInt16(d, p);
                for (int c = 0; c < ch; c++) o[w++] = s2[c] / 32768f;
                for (int c = 0; c < ch; c++) o[w++] = s1[c] / 32768f;
                int k = 0;
                for (; p < end; p++)
                    for (int half = 0; half < 2; half++, k++)
                    {
                        int c = k % ch, nib = half == 0 ? d[p] >> 4 : d[p] & 15;
                        int signed = nib >= 8 ? nib - 16 : nib;
                        int v = (s1[c] * c1[pred[c]] + s2[c] * c2[pred[c]]) / 256 + signed * delta[c];
                        v = v < -32768 ? -32768 : v > 32767 ? 32767 : v;
                        s2[c] = s1[c];
                        s1[c] = v;
                        delta[c] = Math.Max(16, MsAdaptation[nib] * delta[c] / 256);
                        o[w++] = v / 32768f;
                    }
            }
            if (w != o.Length) Array.Resize(ref o, w);
            return o;
        }

        private static readonly int[] ImaIndex = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };
        private static readonly int[] ImaStep =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143,
            157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552,
            1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487,
            12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
        };

        // 块头每声道：sample、步长序号、保留；单声道之后逐字节，多声道各声道轮流 4 字节（8 个采样）；低半字节在前
        private static float[] ImaAdpcm(byte[] d, int ch, int align)
        {
            int header = 4 * ch;
            if (align <= header) throw new InvalidDataException("bad adpcm block align");
            var o = new float[Count(d.Length, align, header, b => (b - header) * 2 / ch + 1) * ch];
            var smp = new int[ch];
            var idx = new int[ch];
            int w = 0;
            for (int start = 0; start + header <= d.Length; start += align)
            {
                int end = Math.Min(start + align, d.Length), p = start;
                for (int c = 0; c < ch; c++, p += 4)
                {
                    smp[c] = BitConverter.ToInt16(d, p);
                    idx[c] = Math.Min((int)d[p + 2], 88);
                    o[w * ch + c] = smp[c] / 32768f;
                }
                w++;
                int run = ch == 1 ? 1 : 4;
                for (; p + run * ch <= end; p += run * ch)
                {
                    for (int c = 0; c < ch; c++)
                        for (int b = 0; b < run * 2; b++)
                        {
                            int nib = (d[p + c * run + b / 2] >> (b % 2 * 4)) & 15;
                            o[(w + b) * ch + c] = ImaNibble(nib, ref smp[c], ref idx[c]) / 32768f;
                        }
                    w += run * 2;
                }
            }
            if (w * ch < o.Length) Array.Resize(ref o, w * ch);
            return o;
        }

        private static int ImaNibble(int nib, ref int smp, ref int idx)
        {
            int step = ImaStep[idx], diff = step >> 3;
            if ((nib & 4) != 0) diff += step;
            if ((nib & 2) != 0) diff += step >> 1;
            if ((nib & 1) != 0) diff += step >> 2;
            smp += (nib & 8) != 0 ? -diff : diff;
            smp = smp < -32768 ? -32768 : smp > 32767 ? 32767 : smp;
            idx = Math.Min(88, Math.Max(0, idx + ImaIndex[nib]));
            return smp;
        }

        private static int Count(int bytes, int align, int header, Func<int, int> perBlock)
        {
            int n = 0;
            for (int start = 0; start + header <= bytes; start += align) n += perBlock(Math.Min(align, bytes - start));
            return n;
        }
    }
}
