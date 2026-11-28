using System.IO;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    internal static class DeathSteps
    {
        internal static void Register()
        {



        }

        private static void Save(string name, Texture2D tex)
        {
            File.WriteAllBytes(Path.Combine(Runner.OutputDir, name), tex.EncodeToPNG());
            Runner.Write("saved " + name);
        }
    }
}
