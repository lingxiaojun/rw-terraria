using System;
using System.IO;
using System.Linq;
using ReLogic.Content.Sources;
using Terraria;
using Terraria.ModLoader;

namespace RwTerraria
{
    // 雨世界原版素材不随本模组发布：雨世界模组导出时写到 tML 存档目录的 RwTerraria/，这里并进模组资源。
    public class RwTerrariaMod : Mod
    {
        public static string AssetDir => Path.Combine(Main.SavePath, "RwTerraria");

        public override IContentSource CreateDefaultContentSource() => new DiskAndTmod(base.CreateDefaultContentSource(), AssetDir);

        public override void Load()
        {
            if (!Main.dedServ && !Directory.Exists(AssetDir))
                throw new Exception($"缺雨世界素材（{AssetDir}）：先在雨世界里用 RW Terraria 模组通关、离开裂隙。\nRain World assets missing: finish RW Terraria in Rain World and leave through the rift first.");
        }

        private sealed class DiskAndTmod : ContentSource
        {
            private readonly IContentSource _tmod;
            private readonly string _dir;

            public DiskAndTmod(IContentSource tmod, string dir)
            {
                _tmod = tmod;
                _dir = dir;
                var disk = Directory.Exists(dir)
                    ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".png") || f.EndsWith(".wav")).Select(f => Path.GetRelativePath(dir, f).Replace(Path.DirectorySeparatorChar, '/'))
                    : Enumerable.Empty<string>();
                SetAssetNames(tmod.EnumerateAssets().Concat(disk).Distinct());
            }

            public override Stream OpenStream(string name)
            {
                string file = Path.Combine(_dir, name);
                return File.Exists(file) ? File.OpenRead(file) : _tmod.OpenStream(name);
            }
        }
    }
}
