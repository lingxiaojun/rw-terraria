namespace RwTerraria.UI
{
    /// <summary>
    /// 按住连续拿取、购买、合成的间隔。
    /// 每 60Hz 帧 Step 一次；每次成功拿取后 Refresh。间隔 30 帧起，按住越久越短，最短 2 帧后每轮多拿 SuperFast 件。
    /// </summary>
    internal static class StackSplit
    {
        internal static int Split, Delay = 7, SuperFast;
        private static int _counter, _tries;

        internal static bool Ready => Split <= 1;

        internal static void Step(bool left, bool right)
        {
            if (!left && !right) Split = 0;
            if (Split > 0) Split--;
            if (Split == 0) { _tries = 0; _counter = 0; Delay = 7; SuperFast = 0; return; }
            _counter++;
            int thr = Delay == 7 ? 30 : Delay == 6 ? 25 : Delay == 5 ? 20 : Delay == 4 ? 15 : Delay == 3 ? 10 : 5;
            if (_counter < thr) return;
            Delay--;
            if (Delay < 2) { Delay = 2; SuperFast++; }
            if (_tries < 10) SuperFast = 0;
            _tries++;
            _counter = 0;
        }

        internal static void Refresh() => Split = Split == 0 ? 30 : Delay;

        internal static void Lock() => Split = 9999;
    }
}
