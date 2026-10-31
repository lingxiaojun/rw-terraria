using System.Collections.Generic;
using System.Reflection;

namespace RwTerraria.Audio
{
    /// <summary>声音编号表，内容数据按字段名引用；可追踪声音的序号按字段声明顺序分配，须与泰拉 SoundID 的顺序一致，不能删改字段。</summary>
    internal static class TerraSoundID
    {
        private struct Defaults
        {
            internal readonly float Volume, PitchVariance;
            internal readonly TerraSoundType Type;

            internal Defaults(float volume, float pitchVariance, TerraSoundType type = TerraSoundType.Sound)
            {
                Volume = volume;
                PitchVariance = pitchVariance;
                Type = type;
            }
        }

        private static readonly Defaults ItemDefaults = new Defaults(1f, 0.06f);

        internal const int Dig = 0;
        internal const int PlayerHit = 1;
        internal const int Item = 2;
        internal const int NPCHit = 3;
        internal const int NPCKilled = 4;
        internal const int PlayerKilled = 5;
        internal const int Grass = 6;
        internal const int Grab = 7;
        internal const int DoorOpen = 8;
        internal const int DoorClosed = 9;
        internal const int MenuOpen = 10;
        internal const int MenuClose = 11;
        internal const int MenuTick = 12;
        internal const int Shatter = 13;
        internal const int ZombieMoan = 14;
        internal const int Roar = 15;
        internal const int DoubleJump = 16;
        internal const int Run = 17;
        internal const int Coins = 18;
        internal const int Splash = 19;
        internal const int FemaleHit = 20;
        internal const int Tink = 21;
        internal const int Unlock = 22;
        internal const int Drown = 23;
        internal const int Chat = 24;
        internal const int MaxMana = 25;
        internal const int Mummy = 26;
        internal const int Pixie = 27;
        internal const int Mech = 28;
        internal const int Zombie = 29;
        internal const int Duck = 30;
        internal const int Frog = 31;
        internal const int Bird = 32;
        internal const int Critter = 33;
        internal const int Waterfall = 34;
        internal const int Lavafall = 35;
        internal const int ForceRoar = 36;
        internal const int Meowmere = 37;
        internal const int CoinPickup = 38;
        internal const int Drip = 39;
        internal const int Camera = 40;
        internal const int MoonLord = 41;
        internal const int Trackable = 42;
        internal const int Thunder = 43;
        internal const int Seagull = 44;
        internal const int Dolphin = 45;
        internal const int Owl = 46;
        internal const int GuitarC = 47;
        internal const int GuitarD = 48;
        internal const int GuitarEm = 49;
        internal const int GuitarG = 50;
        internal const int GuitarBm = 51;
        internal const int GuitarAm = 52;
        internal const int DrumHiHat = 53;
        internal const int DrumTomHigh = 54;
        internal const int DrumTomLow = 55;
        internal const int DrumTomMid = 56;
        internal const int DrumClosedHiHat = 57;
        internal const int DrumCymbal1 = 58;
        internal const int DrumCymbal2 = 59;
        internal const int DrumKick = 60;
        internal const int DrumTamaSnare = 61;
        internal const int DrumFloorTom = 62;
        internal const int Research = 63;
        internal const int ResearchComplete = 64;
        internal const int QueenSlime = 65;
        internal const int Clown = 66;
        internal const int Cockatiel = 67;
        internal const int Macaw = 68;
        internal const int Toucan = 69;

        internal const int ItemSoundCount = 200, NPCHitCount = 59, NPCDeathCount = 69;

        private static TerraSoundStyle[] _item, _npcHit, _npcDeath;

        internal static TerraSoundStyle ItemN(int n) => Styles(ref _item, ItemSoundCount, Item, n, i => i == 179 ? new TerraSoundStyle(Item, i).WithVolume(0.6f) : null);
        internal static TerraSoundStyle NPCHitN(int n) => Styles(ref _npcHit, NPCHitCount, NPCHit, n, null);
        internal static TerraSoundStyle NPCDeathN(int n) => Styles(ref _npcDeath, NPCDeathCount, NPCKilled, n, null);

        private static TerraSoundStyle Styles(ref TerraSoundStyle[] arr, int count, int type, int n, System.Func<int, TerraSoundStyle> special)
        {
            if (arr == null)
            {
                arr = new TerraSoundStyle[count];
                for (int i = 1; i < count; i++) arr[i] = special?.Invoke(i) ?? new TerraSoundStyle(type, i);
            }
            return n > 0 && n < count ? arr[n] : null;
        }

        internal static readonly TerraSoundStyle DD2_GoblinBomb = new TerraSoundStyle(2, 14).WithVolume(0.5f);
        internal static readonly TerraSoundStyle AchievementComplete = CreateTrackable("achievement_complete");
        internal static readonly TerraSoundStyle BlizzardInsideBuildingLoop = CreateTrackable("blizzard_inside_building_loop", TerraSoundType.Ambient);
        internal static readonly TerraSoundStyle BlizzardStrongLoop = CreateTrackable("blizzard_strong_loop", TerraSoundType.Ambient).WithVolume(0.5f);
        internal static readonly TerraSoundStyle LiquidsHoneyWater = CreateTrackable("liquids_honey_water", 3, TerraSoundType.Ambient);
        internal static readonly TerraSoundStyle LiquidsHoneyLava = CreateTrackable("liquids_honey_lava", 3, TerraSoundType.Ambient);
        internal static readonly TerraSoundStyle LiquidsWaterLava = CreateTrackable("liquids_water_lava", 3, TerraSoundType.Ambient);
        internal static readonly TerraSoundStyle DD2_BallistaTowerShot = CreateTrackable("dd2_ballista_tower_shot", 3);
        internal static readonly TerraSoundStyle DD2_ExplosiveTrapExplode = CreateTrackable("dd2_explosive_trap_explode", 3);
        internal static readonly TerraSoundStyle DD2_FlameburstTowerShot = CreateTrackable("dd2_flameburst_tower_shot", 3, TerraSoundType.Sound, 6);
        internal static readonly TerraSoundStyle DD2_LightningAuraZap = CreateTrackable("dd2_lightning_aura_zap", 4);
        internal static readonly TerraSoundStyle DD2_DefenseTowerSpawn = CreateTrackable("dd2_defense_tower_spawn");
        internal static readonly TerraSoundStyle DD2_BetsyDeath = CreateTrackable("dd2_betsy_death", 3);
        internal static readonly TerraSoundStyle DD2_BetsyFireballShot = CreateTrackable("dd2_betsy_fireball_shot", 3);
        internal static readonly TerraSoundStyle DD2_BetsyFireballImpact = CreateTrackable("dd2_betsy_fireball_impact", 3);
        internal static readonly TerraSoundStyle DD2_BetsyFlameBreath = CreateTrackable("dd2_betsy_flame_breath");
        internal static readonly TerraSoundStyle DD2_BetsyFlyingCircleAttack = CreateTrackable("dd2_betsy_flying_circle_attack");
        internal static readonly TerraSoundStyle DD2_BetsyHurt = CreateTrackable("dd2_betsy_hurt", 3);
        internal static readonly TerraSoundStyle DD2_BetsyScream = CreateTrackable("dd2_betsy_scream");
        internal static readonly TerraSoundStyle DD2_BetsySummon = CreateTrackable("dd2_betsy_summon", 3);
        internal static readonly TerraSoundStyle DD2_BetsyWindAttack = CreateTrackable("dd2_betsy_wind_attack", 3);
        internal static readonly TerraSoundStyle DD2_DarkMageAttack = CreateTrackable("dd2_dark_mage_attack", 3);
        internal static readonly TerraSoundStyle DD2_DarkMageCastHeal = CreateTrackable("dd2_dark_mage_cast_heal", 3);
        internal static readonly TerraSoundStyle DD2_DarkMageDeath = CreateTrackable("dd2_dark_mage_death", 3);
        internal static readonly TerraSoundStyle DD2_DarkMageHealImpact = CreateTrackable("dd2_dark_mage_heal_impact", 3);
        internal static readonly TerraSoundStyle DD2_DarkMageHurt = CreateTrackable("dd2_dark_mage_hurt", 3);
        internal static readonly TerraSoundStyle DD2_DarkMageSummonSkeleton = CreateTrackable("dd2_dark_mage_summon_skeleton", 3);
        internal static readonly TerraSoundStyle DD2_DrakinBreathIn = CreateTrackable("dd2_drakin_breath_in", 3);
        internal static readonly TerraSoundStyle DD2_DrakinDeath = CreateTrackable("dd2_drakin_death", 3);
        internal static readonly TerraSoundStyle DD2_DrakinHurt = CreateTrackable("dd2_drakin_hurt", 3);
        internal static readonly TerraSoundStyle DD2_DrakinShot = CreateTrackable("dd2_drakin_shot", 3);
        internal static readonly TerraSoundStyle DD2_GoblinDeath = CreateTrackable("dd2_goblin_death", 3);
        internal static readonly TerraSoundStyle DD2_GoblinHurt = CreateTrackable("dd2_goblin_hurt", 6);
        internal static readonly TerraSoundStyle DD2_GoblinScream = CreateTrackable("dd2_goblin_scream", 3);
        internal static readonly TerraSoundStyle DD2_GoblinBomberDeath = CreateTrackable("dd2_goblin_bomber_death", 3);
        internal static readonly TerraSoundStyle DD2_GoblinBomberHurt = CreateTrackable("dd2_goblin_bomber_hurt", 3);
        internal static readonly TerraSoundStyle DD2_GoblinBomberScream = CreateTrackable("dd2_goblin_bomber_scream", 3);
        internal static readonly TerraSoundStyle DD2_GoblinBomberThrow = CreateTrackable("dd2_goblin_bomber_throw", 3);
        internal static readonly TerraSoundStyle DD2_JavelinThrowersAttack = CreateTrackable("dd2_javelin_throwers_attack", 3);
        internal static readonly TerraSoundStyle DD2_JavelinThrowersDeath = CreateTrackable("dd2_javelin_throwers_death", 3);
        internal static readonly TerraSoundStyle DD2_JavelinThrowersHurt = CreateTrackable("dd2_javelin_throwers_hurt", 3);
        internal static readonly TerraSoundStyle DD2_JavelinThrowersTaunt = CreateTrackable("dd2_javelin_throwers_taunt", 3);
        internal static readonly TerraSoundStyle DD2_KoboldDeath = CreateTrackable("dd2_kobold_death", 3);
        internal static readonly TerraSoundStyle DD2_KoboldExplosion = CreateTrackable("dd2_kobold_explosion", 3);
        internal static readonly TerraSoundStyle DD2_KoboldHurt = CreateTrackable("dd2_kobold_hurt", 3);
        internal static readonly TerraSoundStyle DD2_KoboldIgnite = CreateTrackable("dd2_kobold_ignite");
        internal static readonly TerraSoundStyle DD2_KoboldIgniteLoop = CreateTrackable("dd2_kobold_ignite_loop");
        internal static readonly TerraSoundStyle DD2_KoboldScreamChargeLoop = CreateTrackable("dd2_kobold_scream_charge_loop");
        internal static readonly TerraSoundStyle DD2_KoboldFlyerChargeScream = CreateTrackable("dd2_kobold_flyer_charge_scream", 3);
        internal static readonly TerraSoundStyle DD2_KoboldFlyerDeath = CreateTrackable("dd2_kobold_flyer_death", 3);
        internal static readonly TerraSoundStyle DD2_KoboldFlyerHurt = CreateTrackable("dd2_kobold_flyer_hurt", 3);
        internal static readonly TerraSoundStyle DD2_LightningBugDeath = CreateTrackable("dd2_lightning_bug_death", 3);
        internal static readonly TerraSoundStyle DD2_LightningBugHurt = CreateTrackable("dd2_lightning_bug_hurt", 3);
        internal static readonly TerraSoundStyle DD2_LightningBugZap = CreateTrackable("dd2_lightning_bug_zap", 3);
        internal static readonly TerraSoundStyle DD2_OgreAttack = CreateTrackable("dd2_ogre_attack", 3);
        internal static readonly TerraSoundStyle DD2_OgreDeath = CreateTrackable("dd2_ogre_death", 3);
        internal static readonly TerraSoundStyle DD2_OgreGroundPound = CreateTrackable("dd2_ogre_ground_pound");
        internal static readonly TerraSoundStyle DD2_OgreHurt = CreateTrackable("dd2_ogre_hurt", 3);
        internal static readonly TerraSoundStyle DD2_OgreRoar = CreateTrackable("dd2_ogre_roar", 3);
        internal static readonly TerraSoundStyle DD2_OgreSpit = CreateTrackable("dd2_ogre_spit");
        internal static readonly TerraSoundStyle DD2_SkeletonDeath = CreateTrackable("dd2_skeleton_death", 3);
        internal static readonly TerraSoundStyle DD2_SkeletonHurt = CreateTrackable("dd2_skeleton_hurt", 3);
        internal static readonly TerraSoundStyle DD2_SkeletonSummoned = CreateTrackable("dd2_skeleton_summoned");
        internal static readonly TerraSoundStyle DD2_WitherBeastAuraPulse = CreateTrackable("dd2_wither_beast_aura_pulse", 2);
        internal static readonly TerraSoundStyle DD2_WitherBeastCrystalImpact = CreateTrackable("dd2_wither_beast_crystal_impact", 3);
        internal static readonly TerraSoundStyle DD2_WitherBeastDeath = CreateTrackable("dd2_wither_beast_death", 3);
        internal static readonly TerraSoundStyle DD2_WitherBeastHurt = CreateTrackable("dd2_wither_beast_hurt", 3);
        internal static readonly TerraSoundStyle DD2_WyvernDeath = CreateTrackable("dd2_wyvern_death", 3);
        internal static readonly TerraSoundStyle DD2_WyvernHurt = CreateTrackable("dd2_wyvern_hurt", 3);
        internal static readonly TerraSoundStyle DD2_WyvernScream = CreateTrackable("dd2_wyvern_scream", 3);
        internal static readonly TerraSoundStyle DD2_WyvernDiveDown = CreateTrackable("dd2_wyvern_dive_down", 3);
        internal static readonly TerraSoundStyle DD2_EtherianPortalDryadTouch = CreateTrackable("dd2_etherian_portal_dryad_touch");
        internal static readonly TerraSoundStyle DD2_EtherianPortalIdleLoop = CreateTrackable("dd2_etherian_portal_idle_loop");
        internal static readonly TerraSoundStyle DD2_EtherianPortalOpen = CreateTrackable("dd2_etherian_portal_open");
        internal static readonly TerraSoundStyle DD2_EtherianPortalSpawnEnemy = CreateTrackable("dd2_etherian_portal_spawn_enemy", 3);
        internal static readonly TerraSoundStyle DD2_CrystalCartImpact = CreateTrackable("dd2_crystal_cart_impact", 3);
        internal static readonly TerraSoundStyle DD2_DefeatScene = CreateTrackable("dd2_defeat_scene");
        internal static readonly TerraSoundStyle DD2_WinScene = CreateTrackable("dd2_win_scene");
        internal static readonly TerraSoundStyle DD2_BetsysWrathShot = DD2_BetsyFireballShot.WithVolume(0.4f);
        internal static readonly TerraSoundStyle DD2_BetsysWrathImpact = DD2_BetsyFireballImpact.WithVolume(0.4f);
        internal static readonly TerraSoundStyle DD2_BookStaffCast = CreateTrackable("dd2_book_staff_cast", 3);
        internal static readonly TerraSoundStyle DD2_BookStaffTwisterLoop = CreateTrackable("dd2_book_staff_twister_loop");
        internal static readonly TerraSoundStyle DD2_GhastlyGlaiveImpactGhost = CreateTrackable("dd2_ghastly_glaive_impact_ghost", 3);
        internal static readonly TerraSoundStyle DD2_GhastlyGlaivePierce = CreateTrackable("dd2_ghastly_glaive_pierce", 3);
        internal static readonly TerraSoundStyle DD2_MonkStaffGroundImpact = CreateTrackable("dd2_monk_staff_ground_impact", 3);
        internal static readonly TerraSoundStyle DD2_MonkStaffGroundMiss = CreateTrackable("dd2_monk_staff_ground_miss", 3);
        internal static readonly TerraSoundStyle DD2_MonkStaffSwing = CreateTrackable("dd2_monk_staff_swing", 4);
        internal static readonly TerraSoundStyle DD2_PhantomPhoenixShot = CreateTrackable("dd2_phantom_phoenix_shot", 3);
        internal static readonly TerraSoundStyle DD2_SonicBoomBladeSlash = CreateTrackable("dd2_sonic_boom_blade_slash", 3, ItemDefaults).WithVolume(0.5f);
        internal static readonly TerraSoundStyle DD2_SkyDragonsFuryCircle = CreateTrackable("dd2_sky_dragons_fury_circle", 3);
        internal static readonly TerraSoundStyle DD2_SkyDragonsFuryShot = CreateTrackable("dd2_sky_dragons_fury_shot", 3);
        internal static readonly TerraSoundStyle DD2_SkyDragonsFurySwing = CreateTrackable("dd2_sky_dragons_fury_swing", 4);
        internal static readonly TerraSoundStyle PlayerHurt1 = new TerraSoundStyle(1, 1);
        internal static readonly TerraSoundStyle PlayerHurt2 = new TerraSoundStyle(20, 1);
        internal static readonly TerraSoundStyle LucyTheAxeTalk = CreateTrackable("lucyaxe_talk", 5).WithVolume(0.4f).WithPitchVariance(0.1f);
        internal static readonly TerraSoundStyle DeerclopsHit = CreateTrackable("deerclops_hit", 3).WithVolume(0.3f);
        internal static readonly TerraSoundStyle DeerclopsDeath = CreateTrackable("deerclops_death");
        internal static readonly TerraSoundStyle DeerclopsScream = CreateTrackable("deerclops_scream", 3);
        internal static readonly TerraSoundStyle DeerclopsIceAttack = CreateTrackable("deerclops_ice_attack", 3).WithVolume(0.1f);
        internal static readonly TerraSoundStyle DeerclopsRubbleAttack = CreateTrackable("deerclops_rubble_attack").WithVolume(0.5f);
        internal static readonly TerraSoundStyle DeerclopsStep = CreateTrackable("deerclops_step").WithVolume(0.2f);
        internal static readonly TerraSoundStyle ChesterOpen = CreateTrackable("chester_open", 2);
        internal static readonly TerraSoundStyle ChesterClose = CreateTrackable("chester_close", 2);
        internal static readonly TerraSoundStyle AbigailSummon = CreateTrackable("abigail_summon");
        internal static readonly TerraSoundStyle AbigailCry = CreateTrackable("abigail_cry", 3).WithVolume(0.4f);
        internal static readonly TerraSoundStyle AbigailAttack = CreateTrackable("abigail_attack").WithVolume(0.35f);
        internal static readonly TerraSoundStyle AbigailUpgrade = CreateTrackable("abigail_upgrade", 3).WithVolume(0.5f);
        internal static readonly TerraSoundStyle GlommerBounce = CreateTrackable("glommer_bounce", 2).WithVolume(0.5f);
        internal static readonly TerraSoundStyle DSTMaleHurt = CreateTrackable("dst_male_hit", 3).WithVolume(0.1f);
        internal static readonly TerraSoundStyle DSTFemaleHurt = CreateTrackable("dst_female_hit", 3).WithVolume(0.1f);
        internal static readonly TerraSoundStyle JimsDrone = CreateTrackable("Drone").WithVolume(0.1f);
        internal static readonly TerraSoundStyle RCCar = CreateTrackable("rccar").WithVolume(0.015f);
        internal static readonly TerraSoundStyle VampireSizzle = CreateTrackable("sizzle").WithVolume(1f);
        internal static readonly TerraSoundStyle RainbowBoulder = CreateTrackable("rainbow_boulder");
        internal static readonly TerraSoundStyle MenuAccept = CreateTrackable("menu_accept");
        internal static readonly TerraSoundStyle Hungry = CreateTrackable("hungry");
        internal static readonly TerraSoundStyle PalSummon = CreateTrackable("pal_summon").WithVolume(0.15f);
        internal static readonly TerraSoundStyle PalCattiva = CreateTrackable("pal_cattiva").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalCattivaPain = CreateTrackable("pal_cattiva_pain").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalCattivaJoy = CreateTrackable("pal_cattiva_joy").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalChillet = CreateTrackable("pal_chillet").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalChilletJoy = CreateTrackable("pal_chillet_joy").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalChilletAttack = CreateTrackable("pal_chillet_attack").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalFoxparks = CreateTrackable("pal_foxparks").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalFoxparksPain = CreateTrackable("pal_foxparks_pain").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalFoxparksJoy = CreateTrackable("pal_foxparks_joy").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalFoxparksAttack = CreateTrackable("pal_foxparks_attack").WithVolume(0.18f);
        internal static readonly TerraSoundStyle PalDigtoise = CreateTrackable("pal_digtoise").WithVolume(0.35f);
        internal static readonly TerraSoundStyle PalDigtoiseJoy = CreateTrackable("pal_digtoise_joy").WithVolume(0.35f);
        internal static readonly TerraSoundStyle FoxparksFlame = new TerraSoundStyle(2, 34).WithVolume(0.15f);
        internal static readonly TerraSoundStyle LeafBlower = new TerraSoundStyle(2, 34).WithVolume(0.13f);
        internal static readonly TerraSoundStyle DeadCellsBarrelLauncherFire = CreateTrackable("deadcells_barrel_launcher_fire").WithVolume(0.5f);
        internal static readonly TerraSoundStyle DeadCellsBarrelLauncherExplode = CreateTrackable("deadcells_barrel_launcher_explode").WithVolume(0.6f);
        internal static readonly TerraSoundStyle DeadCellsMushroomSummon = CreateTrackable("deadcells_mushroom_summon").WithVolume(0.35f);
        internal static readonly TerraSoundStyle DeadCellsMushroomLand = CreateTrackable("deadcells_mushroom_land").WithVolume(0.35f);
        internal static readonly TerraSoundStyle DeadCellsMushroomJump = CreateTrackable("deadcells_mushroom_jump").WithVolume(0.35f);
        internal static readonly TerraSoundStyle DeadCellsMushroomExplode = CreateTrackable("deadcells_mushroom_explode").WithVolume(0.15f);
        internal static readonly TerraSoundStyle DeadCellsFlintCharge = CreateTrackable("deadcells_flint_charge").WithVolume(0.5f);
        internal static readonly TerraSoundStyle DeadCellsFlintRelease = CreateTrackable("deadcells_flint_release").WithVolume(0.5f);
        internal static readonly TerraSoundStyle DeadCellsFlintWave = CreateTrackable("deadcells_flint_wave").WithVolume(0.1f);
        internal static readonly TerraSoundStyle MeteorShower = CreateTrackable("meteor_shower", 6).WithVolume(0.8f).WithPitchVariance(0.3f);
        internal static readonly TerraSoundStyle BestReforge = CreateTrackable("best_reforge").WithPitchVariance(0.1f);
        internal static readonly TerraSoundStyle TrashItem = CreateTrackable("trash_item", 2).WithVolume(0.55f).WithPitchVariance(0.25f);
        internal static readonly TerraSoundStyle InstantThunder = CreateTrackable("instant_thunder", 3);
        internal static readonly TerraSoundStyle SonarPotion = CreateTrackable("sonar_potion").WithVolume(0.65f).WithPitchVariance(0.03f);
        internal static readonly TerraSoundStyle StatueMimicScare = CreateTrackable("statuemimic_scare").WithVolume(0.8f).WithPitchVariance(0.1f);
        internal static readonly TerraSoundStyle StatueMimicJump = CreateTrackable("statuemimic_jump").WithVolume(0.3f).WithPitchVariance(0.1f);
        internal static readonly TerraSoundStyle StatueMimicLaugh = CreateTrackable("statuemimic_laugh", 3).WithVolume(0.8f).WithPitchVariance(0.1f);
        internal static readonly TerraSoundStyle DefaultPlayerHurt = CreateTrackable("player_hit_default").WithVolume(0.9f).WithPitchVariance(0.2f);
        internal static readonly TerraSoundStyle BellHurt = new TerraSoundStyle(2, 35).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle ChickenHurt = CreateTrackable("player_hit_chicken").WithVolume(0.8f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle ChickenHurtRare = CreateTrackable("player_hit_chicken_rare").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle FrogHurt = CreateTrackable("player_hit_frog").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle GoatHurt = CreateTrackable("player_hit_goat").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle RetroHurt = CreateTrackable("player_hit_retro").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle RetroDeath = CreateTrackable("player_death_retro").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle CatHurt = CreateTrackable("player_hit_cat").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle DogHurt = CreateTrackable("player_hit_dog").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle TurkeyHurt = CreateTrackable("player_hit_turkey").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle GoblinHurt = CreateTrackable("player_hit_goblin").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle CrowHurt = CreateTrackable("player_hit_crow").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle BalloonHurt = CreateTrackable("player_hit_balloon").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle BalloonDeath = CreateTrackable("player_hit_balloon").WithVolume(0.8f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle UndeadHurt = CreateTrackable("player_hit_undead").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle VampireHurt = CreateTrackable("player_hit_vampire").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle FairyHurt = CreateTrackable("player_hit_fairy").WithVolume(0.5f).WithPitchVariance(0.4f);
        internal static readonly TerraSoundStyle FishSplash = CreateTrackable("fish_splash").WithVolume(1f).WithPitchVariance(0.02f);
        internal static readonly TerraSoundStyle EOWDiggin = CreateTrackable("eow_dig").WithVolume(1f).WithPitchVariance(0.02f);
        internal static readonly TerraSoundStyle BombFuse = CreateTrackable("fuse").WithVolume(0.2f);

        internal const float playerVoicePitchVariance = 0.4f;

        private static List<string> _trackablePaths;
        private static Dictionary<string, int> _trackableIndex;

        internal static int TrackableLegacySoundCount => _trackablePaths.Count;

        internal static string GetTrackableLegacySoundPath(int id) => _trackablePaths[id];

        /// <summary>Sounds/Custom 下的文件名（不含扩展名）→ 序号；没有为 -1。</summary>
        internal static int TrackableIndex(string path)
        {
            if (path == null) return -1;
            if (_trackableIndex == null)
            {
                _trackableIndex = new Dictionary<string, int>();
                for (int i = 0; i < _trackablePaths.Count; i++) _trackableIndex[_trackablePaths[i]] = i;
            }
            return _trackableIndex.TryGetValue(path, out int k) ? k : -1;
        }

        private static TerraSoundStyle CreateTrackable(string name, int variations, Defaults d, int maxInstances = 0) =>
            CreateTrackable(name, variations, d.Type, maxInstances).WithPitchVariance(d.PitchVariance).WithVolume(d.Volume);

        private static TerraSoundStyle CreateTrackable(string name, TerraSoundType type = TerraSoundType.Sound, int maxInstances = 0) =>
            CreateTrackable(name, 1, type, maxInstances);

        private static TerraSoundStyle CreateTrackable(string name, int variations, TerraSoundType type = TerraSoundType.Sound, int maxInstances = 0)
        {
            if (_trackablePaths == null) _trackablePaths = new List<string>();
            int count = _trackablePaths.Count;
            if (variations == 1) _trackablePaths.Add(name);
            else for (int i = 0; i < variations; i++) _trackablePaths.Add(name + "_" + i);
            return new TerraSoundStyle(Trackable, count, variations, type, maxInstances);
        }

        /// <summary>全部静态风格（字段与 Item / NPCHit / NPCDeath 表）。</summary>
        internal static IEnumerable<TerraSoundStyle> AllStatic()
        {
            foreach (FieldInfo f in typeof(TerraSoundID).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
                if (f.FieldType == typeof(TerraSoundStyle) && f.GetValue(null) is TerraSoundStyle s) yield return s;
            for (int i = 1; i < ItemSoundCount; i++) yield return ItemN(i);
            for (int i = 1; i < NPCHitCount; i++) yield return NPCHitN(i);
            for (int i = 1; i < NPCDeathCount; i++) yield return NPCDeathN(i);
        }
    }
}
