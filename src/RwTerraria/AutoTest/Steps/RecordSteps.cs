using System.IO;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 录像与无敌：record 之后的 ticks 个 tick 每 tick 截一张屏到 dir（f0000.png 起，渲染跟不上时会缺号，合成时按号补时长），后续步骤照常进行。
    internal static class RecordSteps
    {
        private static string _dir;
        private static int _left, _frame;

        internal static void Register()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (_left <= 0 || self.GamePaused) return;
                _left--;
                ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"f{_frame++:0000}.png"));
            };

            // record ticks [dir]：dir 缺省为测试输出目录下的 frames
            Steps.Register("record", a =>
            {
                _dir = a.Str("dir", Path.Combine(Runner.OutputDir, "frames"));
                Directory.CreateDirectory(_dir);
                foreach (string f in Directory.GetFiles(_dir, "*.png")) File.Delete(f);
                _left = a.Int("ticks", 400);
                _frame = 0;
                Runner.Write($"record: {_left} ticks to {_dir}");
                return () => true;
            });

            // invulnerable [off]：开发者无敌（玩家不受伤、不掉出房间，抓取、击退照常）；off 时关闭
            Steps.Register("invulnerable", a =>
            {
                Core.TerraSettings.DeveloperEnabled = true;
                Developer.DeveloperModule.SetInvincible(!a.Bool("off"));
                return () => true;
            });
        }
    }
}
