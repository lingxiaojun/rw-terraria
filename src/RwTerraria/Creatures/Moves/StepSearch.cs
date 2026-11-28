using System;
using System.Collections.Generic;

namespace RwTerraria.Creatures.Moves
{
    // 分帧搜索：搜索写成迭代器（yield false 走一步，yield true 找到即停），每帧最多走 Steps 步、没走完下帧接着走，调用方期间照旧行动；某帧没推进就作废，下次从头搜。
    internal sealed class StepSearch
    {
        private const int Steps = 8;

        private IEnumerator<bool> _it;
        private int _clock;

        /// <summary>没走完返回 null，走完返回是否找到。</summary>
        internal bool? Step(int clock, Func<IEnumerable<bool>> start)
        {
            if (_it == null || clock != _clock + 1) _it = start().GetEnumerator();
            _clock = clock;
            for (int i = 0; i < Steps; i++)
            {
                if (!_it.MoveNext()) { _it = null; return false; }
                if (_it.Current) { _it = null; return true; }
            }
            return null;
        }

        internal void Stop() => _it = null;
    }
}
