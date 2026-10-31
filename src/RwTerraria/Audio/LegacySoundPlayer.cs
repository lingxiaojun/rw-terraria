using System;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>按 type 选文件、乘各自音量、定随机音调，并按每个文件一个实例槽决定打断（Stop 后重播）或在播时放弃。</summary>
    internal static class LegacySoundPlayer
    {
        internal const float SoundAttenuationDistance = 2500f;
        internal const float MaxWorldViewWidth = 1920f;

        private static readonly System.Random Rand = new System.Random();

        private static readonly string[] DigN = Names("Dig_", 0, 3), ThunderN = Names("Thunder_", 0, 6), ResearchN = Names("Research_", 0, 4),
            TinkN = Names("Tink_", 0, 3), PlayerHitN = Names("Player_Hit_", 0, 3), FemaleHitN = Names("Female_Hit_", 0, 3), CoinN = Names("Coin_", 0, 5),
            DripN = Names("Drip_", 0, 3), ZombieN = Names("Zombie_", 0, 131), LiquidN = Names("Liquid_", 0, 2), RoarN = Names("Roar_", 0, 3),
            SplashN = Names("Splash_", 0, 6), MechN = Names("Mech_", 0, 1), ItemN = Names("Item_", 1, TerraSoundID.ItemSoundCount),
            NpcHitN = Names("NPC_Hit_", 1, TerraSoundID.NPCHitCount), NpcKilledN = Names("NPC_Killed_", 1, TerraSoundID.NPCDeathCount);

        private static readonly SoundInstance[] Dig = new SoundInstance[3], Thunder = new SoundInstance[6], Research = new SoundInstance[4],
            Tink = new SoundInstance[3], PlayerHit = new SoundInstance[3], FemaleHit = new SoundInstance[3], Coin = new SoundInstance[5],
            Drip = new SoundInstance[3], Zombie = new SoundInstance[131], Liquid = new SoundInstance[2], Roar = new SoundInstance[3],
            Splash = new SoundInstance[6], Mech = new SoundInstance[1], Item = new SoundInstance[TerraSoundID.ItemSoundCount],
            NpcHit = new SoundInstance[TerraSoundID.NPCHitCount], NpcKilled = new SoundInstance[TerraSoundID.NPCDeathCount];

        private static SoundInstance _playerKilled, _grass, _grab, _pixie, _doorOpen, _doorClosed, _menuOpen, _menuClose, _menuTick, _shatter, _camera,
            _doubleJump, _run, _unlock, _drown;

        private static SoundInstance[] _trackable;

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

        /// <summary>
        /// global 为界面声（不衰减不偏移）；否则 delta 为声源减屏幕中心（泰拉 px），
        /// toPlayer 为声源到玩家的距离（仅 MoonLord 用）。
        /// </summary>
        internal static SoundInstance PlaySound(int type, bool global, Vector2 delta, float toPlayer, int Style = 1, float volumeScale = 1f, float pitchOffset = 0f)
        {
            int num = Style;
            try
            {
                float soundVolume = TerraSound.SoundVolume;
                if (soundVolume == 0f && (type < 30 || type > 35)) return null;
                bool flag = false;
                float num2 = 1f, num3 = 0f;
                if (global) flag = true;
                else
                {
                    float num4 = delta.magnitude;
                    if (num4 < SoundAttenuationDistance)
                    {
                        flag = true;
                        num3 = Mathf.Clamp(delta.x / (MaxWorldViewWidth * 0.5f), -1f, 1f);
                        num2 = 1f - num4 / SoundAttenuationDistance;
                    }
                }
                if (num2 > 1f) num2 = 1f;
                if (num2 <= 0f && (type < 34 || type > 35 || type > 39)) return null;
                if (!flag) return null;
                if (DoesSoundScaleWithAmbientVolume(type))
                {
                    num2 *= TerraSound.AmbientVolume;
                    if (TerraSound.GameMenu) num2 = 0f;
                }
                else num2 *= soundVolume;
                if (num2 > 1f) num2 = 1f;
                if (num2 <= 0f && (type < 30 || type > 35) && type != 39) return null;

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
                    case 43:
                    {
                        int i = Next(0, Thunder.Length);
                        for (int j = 0; j < Thunder.Length; j++)
                        {
                            if (Thunder[i] == null || Thunder[i].State != SoundState.Playing) break;
                            i = Next(0, Thunder.Length);
                        }
                        Thunder[i]?.Stop();
                        s = Thunder[i] = New(ThunderN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    }
                    case 63:
                    {
                        int i = Next(1, 4);
                        Research[i]?.Stop();
                        s = Research[i] = New(ResearchN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    }
                    case 64:
                        Research[0]?.Stop();
                        s = Research[0] = New(ResearchN[0]);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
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
                            // 这些可叠播：不打断上一个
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
                    case 13: s = Restart(ref _shatter, "Sounds/Shatter", num2, num3); break;
                    case 14:
                    {
                        int i = Style == 542 ? 7 : Style == 489 || Style == 586 ? Next(21, 24) : Next(0, 3);
                        s = Zombie[i] = New(ZombieN[i]);
                        s.Volume = num2 * 0.4f;
                        s.Pan = num3;
                        break;
                    }
                    case 15:
                    {
                        float scale = 1f;
                        if (num == 4)
                        {
                            num = 1;
                            scale = 0.25f;
                        }
                        if (Stopped(Roar[num]))
                        {
                            s = Roar[num] = New(RoarN[num]);
                            s.Volume = num2 * scale;
                            s.Pan = num3;
                        }
                        break;
                    }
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
                        // 4 与 5 互斥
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
                    case 26:
                    {
                        int i = Next(3, 5);
                        s = Zombie[i] = New(ZombieN[i]);
                        s.Volume = num2 * 0.9f;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    }
                    case 27:
                        if (Playing(_pixie))
                        {
                            _pixie.Volume = num2;
                            _pixie.Pan = num3;
                            _pixie.Pitch = Next(-10, 11) * 0.01f;
                            return null;
                        }
                        s = Restart(ref _pixie, "Sounds/Pixie", num2, num3);
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 28:
                        if (Playing(Mech[num])) return null;
                        s = Mech[num] = New(MechN[num]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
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
                        s = ZombieAt(num, num2, num3, Next(-10, 11) * 0.01f);
                        break;
                    case 44:
                        num = Next(106, 109);
                        s = ZombieAt(num, num2 * 0.2f, num3, Next(-70, 1) * 0.01f);
                        break;
                    case 45:
                        num = 109;
                        if (Playing(Zombie[num])) return null;
                        s = ZombieAt(num, num2 * 0.3f, num3, Next(-10, 11) * 0.01f);
                        break;
                    case 46:
                        if (Playing(Zombie[110]) || Playing(Zombie[111])) return null;
                        num = Next(110, 112);
                        if (Next(0, 300) == 0) num = Next(0, 3) == 0 ? 114 : Next(0, 2) != 0 ? 112 : 113;
                        s = ZombieAt(num, num2 * 0.9f, num3, Next(-10, 11) * 0.01f);
                        break;
                    case 30:
                        num = Next(10, 12);
                        if (Next(0, 300) == 0)
                        {
                            num = 12;
                            if (Playing(Zombie[num])) return null;
                        }
                        s = ZombieAt(num, num2 * 0.75f, num3, num != 12 ? Next(-70, 1) * 0.01f : Next(-40, 21) * 0.01f);
                        break;
                    case 31:
                        num = 13;
                        s = ZombieAt(num, num2 * 0.35f, num3, Next(-40, 21) * 0.01f);
                        break;
                    case 32:
                        if (Playing(Zombie[num])) return null;
                        s = ZombieAt(num, num2 * 0.15f, num3, Next(-70, 26) * 0.01f);
                        break;
                    case 67:
                        num = Next(118, 121);
                        if (Playing(Zombie[num])) return null;
                        s = ZombieAt(num, num2 * 0.3f, num3, Next(-5, 6) * 0.01f);
                        break;
                    case 68:
                        num = Next(126, 129);
                        if (Playing(Zombie[num])) return null;
                        s = ZombieAt(num, num2 * 0.22f, num3, Next(-5, 6) * 0.01f);
                        break;
                    case 69:
                        num = Next(129, 131);
                        if (Playing(Zombie[num])) return null;
                        s = ZombieAt(num, num2 * 0.2f, num3, Next(-5, 6) * 0.01f);
                        break;
                    case 66:
                        num = Next(121, 124);
                        if (Playing(Zombie[121]) || Playing(Zombie[122]) || Playing(Zombie[123])) return null;
                        s = ZombieAt(num, num2 * 0.45f, num3, Next(-15, 16) * 0.01f);
                        break;
                    case 33:
                        num = 15;
                        if (Playing(Zombie[num])) return null;
                        s = ZombieAt(num, num2 * 0.2f, num3, Next(-10, 31) * 0.01f);
                        break;
                    case 47:
                    case 48:
                    case 49:
                    case 50:
                    case 51:
                    case 52:
                        num = 133 + type - 47;
                        for (int i = 133; i <= 138; i++)
                            if (Playing(Item[i])) Item[i].Stop();
                        s = Item[num] = New(ItemN[num]);
                        s.Volume = num2 * 0.45f;
                        s.Pan = num3;
                        break;
                    case 34:
                    case 35:
                    {
                        int k = type - 34;
                        float level = Mathf.Min(1f, num / 50f);
                        num2 *= level * (k == 0 ? 0.2f : 0.65f);
                        if (num2 <= 0f || global) { if (Playing(Liquid[k])) Liquid[k].Stop(); }
                        else if (Playing(Liquid[k]))
                        {
                            Liquid[k].Volume = num2;
                            Liquid[k].Pan = num3;
                            Liquid[k].Pitch = k == 0 ? -0.2f : 0f;
                        }
                        else
                        {
                            s = Liquid[k] = New(LiquidN[k]);
                            s.Volume = num2;
                            s.Pan = num3;
                        }
                        break;
                    }
                    case 36:
                    {
                        int i = Style == -1 ? 0 : Style;
                        s = Roar[i] = New(RoarN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        if (Style == -1) s.Pitch += 0.6f;
                        break;
                    }
                    case 37:
                    {
                        int i = Next(57, 59);
                        num2 *= Style * 0.05f;
                        s = Item[i] = New(ItemN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-40, 41) * 0.01f;
                        break;
                    }
                    case 38:
                    {
                        int i = Next(0, 5);
                        s = Coin[i] = New(CoinN[i]);
                        s.Volume = num2;
                        s.Pan = num3;
                        s.Pitch = Next(-40, 41) * 0.002f;
                        break;
                    }
                    case 39:
                        num = Style;
                        s = Drip[num] = New(DripN[num]);
                        s.Volume = num2 * 0.5f;
                        s.Pan = num3;
                        s.Pitch = Next(-30, 31) * 0.01f;
                        break;
                    case 40: s = Restart(ref _camera, "Sounds/Camera", num2, num3); break;
                    case 41:
                        s = New(NpcKilledN[10]);
                        s.Volume = 1f / (1f + toPlayer);
                        s.Pan = num3;
                        s.Pitch = Next(-10, 11) * 0.01f;
                        break;
                    case 42:
                    {
                        AudioClip clip = SoundBank.Trackable(num);
                        if (clip == null) return null;
                        if (_trackable == null) _trackable = new SoundInstance[TerraSoundID.TrackableLegacySoundCount];
                        s = _trackable[num] = new SoundInstance(clip);
                        s.Volume = num2;
                        s.Pan = num3;
                        break;
                    }
                    case 65:
                    {
                        if (Playing(Zombie[115]) || Playing(Zombie[116]) || Playing(Zombie[117])) return null;
                        int i = Next(115, 118);
                        s = Zombie[i] = New(ZombieN[i]);
                        s.Volume = num2 * 0.5f;
                        s.Pan = num3;
                        break;
                    }
                    default:
                        if (type >= 53 && type <= 62)
                        {
                            num = 139 + type - 53;
                            if (Playing(Item[num])) Item[num].Stop();
                            s = Item[num] = New(ItemN[num]);
                            s.Volume = num2 * 0.7f;
                            s.Pan = num3;
                        }
                        break;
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

        private static SoundInstance ZombieAt(int i, float volume, float pan, float pitch)
        {
            SoundInstance s = Zombie[i] = New(ZombieN[i]);
            s.Volume = volume;
            s.Pan = pan;
            s.Pitch = pitch;
            return s;
        }

        internal static bool DoesSoundScaleWithAmbientVolume(int type)
        {
            switch (type)
            {
                case 30: case 31: case 32: case 33: case 34: case 35: case 39: case 43:
                case 44: case 45: case 46: case 67: case 68: case 69:
                    return true;
                default:
                    return false;
            }
        }
    }
}
