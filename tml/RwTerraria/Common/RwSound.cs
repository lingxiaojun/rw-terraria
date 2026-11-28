using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using ReLogic.Utilities;
using Terraria;
using Terraria.Audio;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 播放雨世界模组导出的音效；tools/tml.ps1 按代码里 RwSound.Play/Loop 的字面名字决定导出哪些。
    public class RwSound : ModSystem
    {
        private sealed class Part
        {
            internal string[] Files;
            internal float Vol = 1f, Pitch = 1f, MinPitch = 1f, MaxPitch = 1f;
        }

        private sealed class Entry
        {
            internal bool PlayAll;
            internal float Vol = 1f, Pitch = 1f, MinPitch = 1f, MaxPitch = 1f;
            internal readonly List<Part> Parts = new();
        }

        private static readonly Dictionary<string, Entry> Entries = new();
        private static readonly Dictionary<string, (SlotId slot, int lastFrame)> Loops = new();

        public override void Load()
        {
            if (Main.dedServ) return;
            string dir = Path.Combine(RwTerrariaMod.AssetDir, "Sounds");
            if (!File.Exists(Path.Combine(dir, "sounds.txt"))) return;
            var files = new HashSet<string>(Directory.GetFiles(dir, "*.wav").Select(Path.GetFileNameWithoutExtension));
            foreach (string line in File.ReadAllLines(Path.Combine(dir, "sounds.txt")))
            {
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                var e = new Entry();
                string[] head = line[..colon].Trim().Split('/');
                Options(head, ref e.Vol, ref e.Pitch, ref e.MinPitch, ref e.MaxPitch);
                e.PlayAll = head.Contains("PLAYALL");
                foreach (string raw in line[(colon + 1)..].Split(','))
                {
                    string[] opts = raw.Trim().Split('/');
                    var p = new Part();
                    Options(opts, ref p.Vol, ref p.Pitch, ref p.MinPitch, ref p.MaxPitch);
                    p.Files = files.Contains(opts[0]) ? new[] { opts[0] } : files.Where(f => f.StartsWith(opts[0] + "_")).ToArray();
                    e.Parts.Add(p);
                }
                Entries[head[0]] = e;
            }
        }

        private static void Options(string[] opts, ref float vol, ref float pitch, ref float min, ref float max)
        {
            foreach (string o in opts.Skip(1))
            {
                string[] kv = o.Split('=');
                if (kv.Length != 2 || !float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) continue;
                switch (kv[0].ToLowerInvariant())
                {
                    case "vol": vol = v; break;
                    case "pitch": pitch = v; break;
                    case "minpitch": min = v; break;
                    case "maxpitch": max = v; break;
                }
            }
        }

        // 雨世界的音高是倍数，XNA 的是八度
        private static SoundStyle Style(Entry e, Part p, string file, float vol, float pitch) => new($"RwTerraria/Sounds/{file}")
        {
            Volume = MathHelper.Clamp(e.Vol * p.Vol * vol, 0f, 1f),
            Pitch = MathHelper.Clamp((float)Math.Log2(e.Pitch * p.Pitch * pitch * Main.rand.NextFloat(e.MinPitch, e.MaxPitch) * Main.rand.NextFloat(p.MinPitch, p.MaxPitch)), -1f, 1f),
            MaxInstances = 0,
        };

        public static void Play(string name, Vector2? at, float vol = 1f, float pitch = 1f)
        {
            if (Main.dedServ || !Entries.TryGetValue(name, out Entry e)) return;
            foreach (Part p in e.PlayAll ? e.Parts : new List<Part> { e.Parts[Main.rand.Next(e.Parts.Count)] })
                if (p.Files.Length > 0) SoundEngine.PlaySound(Style(e, p, p.Files[Main.rand.Next(p.Files.Length)], vol, pitch), at);
        }

        /// <summary>每帧调用以维持；音量为 0 或某帧不再调用就停。</summary>
        public static void Loop(string name, string key, Vector2 at, float vol, float pitch)
        {
            if (Main.dedServ || !Entries.TryGetValue(name, out Entry e) || e.Parts[0].Files.Length == 0) return;
            bool playing = Loops.TryGetValue(key, out var l) && SoundEngine.TryGetActiveSound(l.slot, out _);
            if (vol <= 0f)
            {
                if (playing && SoundEngine.TryGetActiveSound(l.slot, out ActiveSound s)) s.Stop();
                Loops.Remove(key);
                return;
            }
            if (!playing)
            {
                Part p = e.Parts[0];
                l.slot = SoundEngine.PlaySound(Style(e, p, p.Files[0], vol, pitch) with { IsLooped = true }, at);
            }
            if (SoundEngine.TryGetActiveSound(l.slot, out ActiveSound sound))
            {
                sound.Position = at;
                sound.Volume = MathHelper.Clamp(e.Vol * e.Parts[0].Vol * vol, 0f, 1f);
                sound.Pitch = MathHelper.Clamp((float)Math.Log2(e.Pitch * pitch), -1f, 1f);
            }
            Loops[key] = (l.slot, (int)Main.GameUpdateCount);
        }

        public override void PostUpdateEverything()
        {
            foreach (string key in Loops.Where(kv => kv.Value.lastFrame < Main.GameUpdateCount - 1).Select(kv => kv.Key).ToList())
            {
                if (SoundEngine.TryGetActiveSound(Loops[key].slot, out ActiveSound s)) s.Stop();
                Loops.Remove(key);
            }
        }
    }
}
