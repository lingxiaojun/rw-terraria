using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 物品与箱子：摆箱子、扔地上物品、数数量。
    internal static class ItemSteps
    {
        internal static void Register()
        {










        }

        private static void Expect(bool ok, string what)
        {
            if (ok) Runner.Write("PASS " + what);
            else Runner.Fail(what);
        }
    }
}
