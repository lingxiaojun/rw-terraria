using System;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>每个文件一个实例槽，重播时打断或放弃。</summary>
    internal static class LegacySoundPlayer
    {
        internal const float SoundAttenuationDistance = 2500f;
        internal const float MaxWorldViewWidth = 1920f;

        private static readonly System.Random Rand = new System.Random();

        private static readonly string[] DigN = Names("Dig_", 0, 3), TinkN = Names("Tink_", 0, 3), PlayerHitN = Names("Player_Hit_", 0, 3),
            FemaleHitN = Names("Female_Hit_", 0, 3), CoinN = Names("Coin_", 0, 5), ZombieN = Names("Zombie_", 0, 131), SplashN = Names("Splash_", 0, 6),
            ItemN = Names("Item_", 1, TerraSoundID.ItemSoundCount), NpcHitN = Names("NPC_Hit_", 1, TerraSoundID.NPCHitCount),
            NpcKilledN = Names("NPC_Killed_", 1, TerraSoundID.NPCDeathCount);

        private static readonly SoundInstance[] Dig = new SoundInstance[3], Tink = new SoundInstance[3], PlayerHit = new SoundInstance[3],
            FemaleHit = new SoundInstance[3], Coin = new SoundInstance[5], Zombie = new SoundInstance[131], Splash = new SoundInstance[6],
            Item = new SoundInstance[TerraSoundID.ItemSoundCount], NpcHit = new SoundInstance[TerraSoundID.NPCHitCount],
            NpcKilled = new SoundInstance[TerraSoundID.NPCDeathCount];

        private static SoundInstance _playerKilled, _grass, _grab, _doorOpen, _doorClosed, _menuOpen, _menuClose, _menuTick, _doubleJump, _run, _unlock, _drown;

        private static string[] Names(string prefix, int from, int count)
        {
            var a = new string[count];
            for (int i = from; i < count; i++) a[i] = "Sounds/" + prefix + i;
            return a;
        }

        private static int Next(int min, int max) => Rand.Next(min, max);

        private static SoundInstance New(string asset)
        {
            AudioClip clip = SoundBank.Get(asset);
            if (clip == null) throw new MissingSoundException();
            return new SoundInstance(clip);
        }

        private sealed class MissingSoundException : Exception { }

        private static bool Playing(SoundInstance s) => s != null && s.State == SoundState.Playing;
        private static bool Stopped(SoundInstance s) => s == null || s.State == SoundState.Stopped;

        private static bool Hear(Vector2 delta, out float volume, out float pan)
        {
            float dist = delta.magnitude;
            volume = 1f - dist / SoundAttenuationDistance;
            pan = Mathf.Clamp(delta.x / (MaxWorldViewWidth * 0.5f), -1f, 1f);
            return dist < SoundAttenuationDistance;
        }

        internal static SoundInstance PlayClip(AudioClip clip, Vector2 delta, float volumeScale)
        {
            if (clip == null || !Hear(delta, out float volume, out float pan)) return null;
            var s = new SoundInstance(clip) { Volume = Mathf.Min(1f, volume) * TerraSound.SoundVolume * volumeScale, Pan = pan };
            if (s.Volume <= 0f) return null;
            s.Play();
            return s;
        }

        /// <summary>global 为界面声；否则 delta 为声源减屏幕中心（泰拉 px）。</summary>
        internal static SoundInstance PlaySound(int type, bool global, Vector2 delta, int Style = 1, float volumeScale = 1f, float pitchOffset = 0f)
        {
            int num = Style;
            try
            {
                float num2 = 1f, num3 = 0f;
                if (!global && !Hear(delta, out num2, out num3)) return null;
                num2 = Mathf.Min(num2, 1f) * TerraSound.SoundVolume;
                if (num2 <= 0f) return null;

                SoundInstance s = null;
                switch (type)
                {
                    case 0:
                    {
                        int i = Next(0, 3);
                        Dig[i]?.Stop();
                        s = Dig[i] = New(DigN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    }
                    case 1:
                    {
                        int i = Next(0, 3);
                        PlayerHit[i]?.Stop();
                        s = PlayerHit[i] = New(PlayerHitN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    }
                    case 2:
                        if (num == 176) num2 *= 0.9f;
                        if (num == 129) num2 *= 0.6f;
                        if (num == 123) num2 *= 0.5f;
                        if (num == 124 || num == 125) num2 *= 0.65f;
                        if (num == 116) num2 *= 0.5f;
                        switch (num)
                        {
                            case 1:
                            {
                                int r = Next(0, 3);
                                if (r == 1) num = 18;
                                if (r == 2) num = 19;
                                break;
                            }
                            case 53:
                            case 55:
                                num2 *= 0.75f;
                                if (num == 55) num2 *= 0.75f;
                                if (Playing(Item[num])) return null;
                                break;
                            case 37: num2 *= 0.5f; break;
                            case 52: num2 *= 0.35f; break;
                            case 157: num2 *= 0.7f; break;
                            case 158: num2 *= 0.8f; break;
                        }
                        switch (num)
                        {
                            case 159:
                                if (Playing(Item[num])) return null;
                                num2 *= 0.75f;
                                break;
                            case 9:
                            case 10:
                            case 24:
                            case 26:
                            case 34:
                            case 43:
                            case 103:
                            case 156:
                            case 162:
                                break;
                            default:
                                Item[num]?.Stop();
                                break;
                        }
                        s = Item[num] = New(ItemN[num]);
                        s.Volume = num2;
                        s.Pan = num3;
                        switch (num)
                        {
                            case 53: s.Pitch = Next(-20, -11) * 0.02f; break;
                            case 55: s.Pitch = -Next(-20, -11) * 0.02f; break;
                            case 132: s.Pitch = Next(-20, 21) * 0.001f; break;
                            case 153: s.Pitch = Next(-50, 51) * 0.003f; break;
                            case 156:
                                s.Pitch = Next(-50, 51) * 0.002f;
                                s.Volume *= 0.6f;
                                break;
                            case 192: s.Pitch = 0f; break;
                            default: s.Pitch = Next(-6, 7) * 0.01f; break;
                        }
                        if (num == 26 || num == 35 || num == 47)
                        {
                            s.Volume = num2 * 0.75f;
                            s.Pitch = 0f;
                        }
                        if (num == 169) s.Pitch -= 0.8f;
                        break;
                    case 3:
                        if (num >= 20 && num <= 54) num2 *= 0.5f;
                        if (num == 57 && Playing(NpcHit[num])) return null;
                        if (num == 57) num2 *= 0.6f;
                        if (num == 55 || num == 56) num2 *= 0.5f;
                        NpcHit[num]?.Stop();
                        s = NpcHit[num] = New(NpcHitN[num]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 4:
                        if (num >= 23 && num <= 57) num2 *= 0.5f;
                        if (num == 61) num2 *= 0.6f;
                        if (num == 62) num2 *= 0.6f;
                        if (num == 10 && Playing(NpcKilled[num])) return null;
                        s = NpcKilled[num] = New(NpcKilledN[num]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 5: s = Restart(ref _playerKilled, "Sounds/Player_Killed", num2, num3); break;
                    case 6:
                        s = Restart(ref _grass, "Sounds/Grass", num2, num3);
                        s.Pitch = Next(-30, 31) * 0.01f;
                        break;
                    case 7:
                        s = Restart(ref _grab, "Sounds/Grab", num2, num3);
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 8:
                        s = Restart(ref _doorOpen, "Sounds/Door_Opened", num2, num3);
                        s.Pitch = Next(-20, 21) * 0.01f;
                        break;
                    case 9:
                        s = Restart(ref _doorClosed, "Sounds/Door_Closed", num2, num3);
                        s.Pitch = Next(-20, 21) * 0.01f;
                        break;
                    case 10: s = Restart(ref _menuOpen, "Sounds/Menu_Open", num2, num3); break;
                    case 11: s = Restart(ref _menuClose, "Sounds/Menu_Close", num2, num3); break;
                    case 12:
                        if (Application.isFocused) s = Restart(ref _menuTick, "Sounds/Menu_Tick", num2, num3);
                        break;
                    case 16:
                        s = Restart(ref _doubleJump, "Sounds/Double_Jump", num2, num3);
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 17:
                        s = Restart(ref _run, "Sounds/Run", num2, num3);
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 18:
                        s = New("Sounds/Coins");
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    case 19:
                    {
                        if (!Stopped(Splash[num])) break;
                        SoundInstance sp = Splash[num] = New(SplashN[num]);
                        if (num == 2 || num == 3) num2 *= 0.75f;
                        if (num == 4 || num == 5)
                        {
                            num2 *= 0.75f;
                            sp.Pitch = Next(-20, 1) * 0.01f;
                        }
                        else sp.Pitch = Next(-10, 11) * 0.01f;
                        sp.Volume = num2;
                        sp.Pan = num3;
                        if (num == 4 ? Stopped(Splash[5]) : num != 5 || Stopped(Splash[4])) s = sp;
                        break;
                    }
                    case 20:
                    {
                        int i = Next(0, 3);
                        FemaleHit[i]?.Stop();
                        s = FemaleHit[i] = New(FemaleHitN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    }
                    case 21:
                    {
                        int i = Next(0, 3);
                        Tink[i]?.Stop();
                        s = Tink[i] = New(TinkN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    }
                    case 22: s = Restart(ref _unlock, "Sounds/Unlock", num2, num3); break;
                    case 23: s = Restart(ref _drown, "Sounds/Drown", num2, num3); break;
                    case 24:
                        s = New("Sounds/Chat");
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    case 25:
                        s = New("Sounds/MaxMana");
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    case 29:
                        if (num >= 24 && num <= 87) num2 *= 0.5f;
                        if (num >= 88 && num <= 91) num2 *= 0.7f;
                        if (num >= 93 && num <= 99) num2 *= 0.4f;
                        if (num == 92) num2 *= 0.5f;
                        if (num == 103) num2 *= 0.4f;
                        if (num == 104) num2 *= 0.55f;
                        if (num == 100 || num == 101) num2 *= 0.25f;
                        if (num == 102) num2 *= 0.4f;
                        if (Playing(Zombie[num])) return null;
                        s = Zombie[num] = New(ZombieN[num]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 38:
                    {
                        int i = Next(0, 5);
                        s = Coin[i] = New(CoinN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-40, 41) * 0.002f;
                        break;
                    }
                    case 42:
                    {
                        AudioClip clip = SoundBank.Trackable(num);
                        if (clip == null) return null;
                        s = new SoundInstance(clip);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    }
                }
                if (s != null)
                {
                    s.Pitch = Mathf.Clamp(s.Pitch + pitchOffset, -1f, 1f);
                    s.Volume *= volumeScale;
                    s.Play();
                }
                return s;
            }
            catch (Exception) { }
            return null;
        }

        private static SoundInstance Restart(ref SoundInstance slot, string asset, float volume, float pan)
        {
            slot?.Stop();
            slot = New(asset);
            slot.Volume = volume;
            slot.Pan = pan;
            return slot;
        }
    }
}
