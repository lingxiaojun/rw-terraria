using RwTerraria.Audio;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>按 type（少数按 aiStyle）播的消失声，各 aiStyle 的消失效果里不再另播。</summary>
    internal static class ProjKillSound
    {
        internal static void Play(Proj p)
        {
            Vector2 pos = p.Position;
            switch (p.Type)
            {
                case 12: case 955: case 14: case 20: case 36: case 876: case 981: case 173:
                    Item(p, 10, pos); break;
                case 158: case 159: case 160: case 161:
                case 3: case 21:
                    ProjSound.Play(p, TerraSoundID.Dig, pos); break;
                case 505: case 506: case 171:
                    if (p.Ai[1] == 0f) ProjSound.Play(p, TerraSoundID.Dig, pos);
                    break;
                case 28: case 30: case 37: case 397:
                case 519: case 29: case 470:
                    Item(p, 14, pos); break;
                case 452: ProjSound.Play(p, TerraSoundID.Zombie, pos, 103); break;
                case 454: ProjSound.Play(p, TerraSoundID.NPCKilled, pos, 6); break;
                case 1037: Item(p, 89, pos); break;
                default:
                    if (p.Def.AiStyle == 29 && p.Type <= 126) ProjSound.Play(p, TerraSoundID.Dig, pos);
                    break;
            }
        }

        private static void Item(Proj p, int n, Vector2 at) => ProjSound.Item(p, n, at);
    }
}
