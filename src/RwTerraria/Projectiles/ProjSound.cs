using RwTerraria.Audio;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class ProjSound
    {
        internal static SoundInstance Play(Proj p, TerraSoundStyle style, Vector2 at, float pitchOffset = 0f, float volumeScale = 1f) =>
            p.Room == null ? null : TerraSound.Play(style, p.Room, p.Host.ToRoom(at), pitchOffset, volumeScale);

        internal static SoundInstance Play(Proj p, int type, Vector2 at, int style = 1, float volumeScale = 1f, float pitchOffset = 0f) =>
            p.Room == null ? null : TerraSound.Play(type, p.Room, p.Host.ToRoom(at), style, volumeScale, pitchOffset);

        internal static SoundInstance Item(Proj p, int n, Vector2 at) => Play(p, TerraSoundID.ItemN(n), at);
    }
}
