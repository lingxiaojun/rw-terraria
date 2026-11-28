using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Npcs;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed class EmoteBubble : UpdatableAndDeletable, IDrawable
    {
        internal const string Sheet = "Images/Extra_48";
        internal const int Rows = 2 + (151 - 1) / 4;

        internal static readonly string[] Names =
        {
            "EmotionLove", "EmotionAnger", "EmotionCry", "EmotionAlert", "WeatherRain", "WeatherLightning", "WeatherRainbow", "ItemRing", "DebuffPoison", "DebuffBurn",
            "DebuffSilence", "DebuffCurse", "CritterBee", "CritterSlime", "MiscTree", "EmoteLaugh", "EmoteFear", "EmoteNote", "EventBloodmoon", "EventEclipse",
            "EventPumpkin", "EventSnow", "BiomeSky", "BiomeOtherworld", "BiomeJungle", "BiomeCrimson", "BiomeCorruption", "BiomeHallow", "BiomeDesert", "BiomeBeach",
            "BiomeRocklayer", "BiomeLavalayer", "BiomeSnow", "RPSWinScissors", "RPSWinRock", "RPSWinPaper", "RPSScissors", "RPSRock", "RPSPaper", "BossEoC",
            "BossEoW", "BossBoC", "BossQueenBee", "BossSkeletron", "BossWoF", "BossDestroyer", "BossSkeletronPrime", "BossTwins", "BossPlantera", "BossGolem",
            "BossFishron", "BossKingSlime", "BossCultist", "BossMoonmoon", "BossMourningWood", "BossPumpking", "BossEverscream", "BossIceQueen", "BossSantank", "BossPirateship",
            "BossMartianship", "CritterZombie", "CritterBunny", "CritterButterfly", "CritterGoblin", "CritterPirate", "CritterSnowman", "CritterSpider", "CritterBird", "CritterMouse",
            "CritterGoldfish", "CritterMartian", "CritterSkeleton", "ItemLifePotion", "ItemManaPotion", "ItemSoup", "ItemCookedFish", "ItemAle", "ItemSword", "ItemFishingRod",
            "ItemBugNet", "ItemDynamite", "ItemMinishark", "ItemCog", "ItemTombstone", "ItemGoldpile", "ItemDiamondRing", "EmoteConfused", "EmoteKiss", "EmoteSleep",
            "ItemPickaxe", "EmoteRun", "EmoteKick", "EmoteFight", "EmoteEating", "WeatherSunny", "WeatherCloudy", "WeatherStorming", "WeatherSnowstorm", "EventMeteor",
            "MiscFire", "TownMerchant", "TownNurse", "TownArmsDealer", "TownDryad", "TownGuide", "TownOldman", "TownDemolitionist", "TownClothier", "TownGoblinTinkerer",
            "TownWizard", "TownMechanic", "TownSanta", "TownTruffle", "TownSteampunker", "TownDyeTrader", "TownPartyGirl", "TownCyborg", "TownPainter", "TownWitchDoctor",
            "TownPirate", "TownStylist", "TownTravellingMerchant", "TownAngler", "TownSkeletonMerchant", "TownTaxCollector", "PartyPresent", "PartyBalloons", "PartyCake", "PartyHats",
            "TownBartender", "ItemBeer", "ItemDefenderMedal", "EventOldOnesArmy", "EmoteSadness", "EmoteAnger", "EmoteHappiness", "EmoteWink", "EmoteScowl", "EmoteSilly",
            "TownGolfer", "TownBestiaryGirl", "TownBestiaryGirlFox", "BossEmpressOfLight", "BossQueenSlime", "TownPrincess", "Peckish", "Hungry", "Starving", "LucyTheAxe",
            "BossDeerclops",
        };

        private static readonly Dictionary<int, int> FaceEmote = new Dictionary<int, int>
        {
            [17] = 101, [18] = 102, [19] = 103, [20] = 104, [22] = 105, [37] = 106, [38] = 107, [54] = 108, [107] = 109, [108] = 110, [124] = 111, [142] = 112, [160] = 113, [178] = 114,
            [207] = 115, [208] = 116, [209] = 117, [227] = 118, [228] = 119, [229] = 120, [353] = 121, [368] = 122, [369] = 123, [453] = 124, [441] = 125, [588] = 140, [633] = 141, [663] = 145,
        };

        private static readonly System.Random Rand = new System.Random();

        private readonly Player _player;
        private readonly TownNpc _npc;
        private readonly int _emote, _lifeStart;
        private int _life, _frame, _frameCounter;
        private float _acc;

        private EmoteBubble(Room room, Player player, TownNpc npc, int emote, int time)
        {
            this.room = room;
            _player = player;
            _npc = npc;
            _emote = emote;
            _life = _lifeStart = time;
            room.AddObject(this);
        }

        internal static void PlayerEmote(Player p, int emote)
        {
            if (p.dead || p.room == null) return;
            if (PlayerSys.TerraPlayers.IsLocal(p)) Online.OnlineModule.SendEmote(p.abstractCreature, emote);
            foreach (UpdatableAndDeletable o in p.room.updateList)
                if (o is EmoteBubble b && b._player == p) b._life = 6;
            new EmoteBubble(p.room, p, null, emote, 360);
            NpcWorld w = NpcWorld.For(p.room.game);
            if (w == null) return;
            foreach (TownNpc n in w.Live.Values)
                if (n.room == p.room) n.ReactToEmote(p);
        }

        internal static void Npc(TownNpc n, int time)
        {
            if (n.room != null) new EmoteBubble(n.room, null, n, Pick(n), time);
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (slatedForDeletetion) return;
            if (_npc != null ? _npc.slatedForDeletetion || _npc.room != room : _player.room != room) { Destroy(); return; }
            for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f)
            {
                if (--_life <= 0) { Destroy(); return; }
                if (++_frameCounter >= 8)
                {
                    _frameCounter = 0;
                    _frame = 1 - _frame;
                }
            }
        }

        public void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[2];
            for (int i = 0; i < 2; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0.5f, anchorY = 0f };
            AddToContainer(sLeaser, rCam, null);
        }

        public void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer c = rCam.ReturnFContainer("HUD");
            foreach (FSprite s in sLeaser.sprites) c.AddChild(s);
        }

        public void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room != rCam.room) { sLeaser.CleanSpritesAndRemove(); return; }
            Vector2 top;
            int dir, width;
            if (_npc != null)
            {
                top = _npc.DrawFeet(timeStacker) + new Vector2(0f, TownNpc.H * TerraScale.Px);
                dir = _npc.Dir;
                width = TownNpc.W;
            }
            else
            {
                TerraPlayerState st = TerraPlayerState.For(_player);
                top = Vector2.Lerp(st.LastFeet, st.Feet, timeStacker) + new Vector2(0f, st.BodyH + st.StepOffsetY);
                dir = st.Direction;
                width = TerraScale.PlayerW;
            }
            Vector2 at = TerraScale.ToScreen(rCam, top + new Vector2(-dir * width * 0.75f, -2f) * TerraScale.Px - camPos);
            Vector2 size = Textures.Size(Sheet);
            int fw = (int)size.x / 8, fh = (int)size.y / Rows;
            bool small = _life < 6 || _lifeStart - _life < 6;
            float flip = dir != -1 ? -1f : 1f;
            Put(sLeaser.sprites[0], new RectInt(small ? 0 : fw, 0, fw, fh), at, flip);
            FSprite e = sLeaser.sprites[1];
            if (small) { e.isVisible = false; return; }
            if ((_emote == 87 || _emote == 89) && flip < 0f) { flip = 1f; at.x += 4f * TerraScale.Px; }
            Put(e, new RectInt((_emote * 2 % 8 + _frame) * fw, (1 + _emote / 4) * fh, fw, fh), at, flip);
        }

        private static void Put(FSprite s, RectInt frame, Vector2 at, float flip)
        {
            string el = Textures.Element(Sheet, frame);
            s.isVisible = el != null;
            if (el == null) return;
            s.element = Futile.atlasManager.GetElementWithName(el);
            s.SetPosition(new Vector2(Mathf.Floor(at.x), Mathf.Floor(at.y)));
            s.scaleX = flip * TerraScale.Px;
            s.scaleY = TerraScale.Px;
        }

        public void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette) { }

        private static int Pick(TownNpc n)
        {
            var list = new List<int>();
            Player plr = TerraPlayers.Local(n.room);
            if (Bosses.BossDirector.Showing != null)
            {
                list.AddRange(new[] { 16, 1, 2, 91, 93, 84, 84 });
                return list[Rand.Next(list.Count)];
            }
            bool night = WorldSys.FallenStars.Night(n.room.world);
            if (Rand.Next(3) == 0)
                foreach (Resident r in n.World.Residents)
                    if (r.Alive && r.Def != null && r.Def.Npc != n.Def.Npc && FaceEmote.TryGetValue(r.Def.Npc, out int face)) list.Add(face);
            if (Rand.Next(3) == 0) list.AddRange(new[] { 0, 1, 2, 3, 15, 16, 17, 87, 91, 136, 134, 135, 137, 138, 139 });
            if (Rand.Next(2) == 0)
            {
                if (!night) list.AddRange(new[] { 13, 12, 68, 62, 63, 69, 70 });
                else list.Add(61);
                if (Rand.NextDouble() <= 0.2) list.AddRange(new[] { 72, 69 });
            }
            if (Rand.Next(2) == 0)
            {
                list.AddRange(new[] { 7, 73, 74, 75, 78, 90 });
                if (plr != null && PlayerHealth.For(plr).Life < PlayerHealth.For(plr).LifeMax2 / 2) list.Add(84);
            }
            if (Rand.Next(2) == 0)
            {
                PlayerBuffs buffs = plr == null ? null : PlayerBuffs.For(plr);
                if (buffs != null && (buffs.Has(24) || buffs.Has(39))) list.Add(9);
                if (Rand.Next(2) == 0) list.Add(11);
                if (buffs != null && buffs.Has(20)) list.Add(8);
                Items.PlayerInventory inv = plr == null ? null : Items.PlayerInventory.For(plr);
                if (inv?.Slots[inv.Selected]?.Type == 215 || Rand.Next(3) == 0) list.Add(10);
            }
            if (Rand.Next(2) == 0 && night && Rand.Next(4) == 0) list.Add(18);
            if (Rand.Next(2) == 0)
            {
                if (n.room.world.rainCycle.TimeUntilRain <= 0)
                {
                    if (night) list.Add(5);
                    list.Add(4);
                }
                else list.Add(95);
            }
            Exceptions(list, n.Def.Npc, night);
            return list.Count > 0 ? list[Rand.Next(list.Count)] : 0;
        }

        private static void Exceptions(List<int> list, int type, bool night)
        {
            switch (type)
            {
                case 17: list.AddRange(new[] { 80, 85, 85, 85, 85 }); break;
                case 22:
                    list.Add(79);
                    if (night) list.AddRange(new[] { 16, 16, 16 });
                    break;
                case 38: list.AddRange(new[] { 77, 77, 81, 81, 81, 90, 90 }); break;
                case 107: list.AddRange(new[] { 91, 92, 91, 92 }); break;
                case 178: list.AddRange(new[] { 83, 83 }); break;
                case 368: list.AddRange(new[] { 85, 7, 79 }); break;
            }
        }
    }
}
