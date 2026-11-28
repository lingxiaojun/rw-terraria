using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RwTerraria.Buffs;
using RwTerraria.Common;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace RwTerraria.Players
{
    // 业力与回响能力，数值与雨世界共用 game.json。
    public class EchoPlayer : ModPlayer
    {
        public static readonly Color Gold = new(1f, 0.73f, 0.37f);
        private const float Tick = 1f / 1.5f, RoomPx = 1f / 0.625f;
        private const int MaxTrails = 12;

        public int Karma, KarmaCap, Echoes;
        public bool Flower;

        public bool Stance, Lingering, Aiming, Holding;
        public float Charge, LastCharge, Soul, LastSoul, Rim, LastRim;
        public Vector2 Aim;
        public int StillLeft, SoulFrames;

        public struct Trail
        {
            public Vector2 Center, Vel;
            public float Alpha;
            public int Dir;
        }

        public readonly List<Trail> Trails = new();
        private float _trailWait, _still;
        private int _soulTicks, _burst = -1;
        private bool _givingUp, _wasNight, _quickHeal, _jumpHeld, _wasFloating;
        private Vector2 _floatVel;
        private PlayerDeathReason _fatal;
        private readonly Vector2[] _piecePos = new Vector2[3], _pieceVel = new Vector2[3];
        private readonly float[] _pieceRot = new float[3];
        private FxStance _fx;

        private static JsonElement? _cfg;

        public static float WorldSpeed { get; private set; } = 1f;

        private static float Num(string key, float fallback)
        {
            _cfg ??= JsonDocument.Parse(ModContent.GetInstance<RwTerrariaMod>().GetFileBytes("Data/game.json")).RootElement.GetProperty("echoPowers").Clone();
            return _cfg.Value.TryGetProperty(key, out JsonElement v) ? v.GetSingle() : fallback;
        }

        private static int Seconds(string key, float fallback) => (int)System.Math.Round(Num(key, fallback) * 60f);

        public static int Needs(string key, int fallback) => (int)Num(key, fallback);

        private bool Has(string key, int fallback) => Echoes >= Needs(key, fallback);

        public static float Radius => Num("ascendRadius", 60f) * RoomPx;

        public bool CanAscend => Has("ascendEchoes", 6) && KarmaCap >= 9 && Karma >= KarmaCap;

        public bool Floating => Stance || Lingering;

        private bool Local => Main.myPlayer == Player.whoAmI;

        private bool CanLevitate => !Player.mount.Active && !Player.sitting.isSitting && !Player.sleeping.isSleeping && !Player.wet;

        private bool CanBlink => !Player.mount.Active && !Player.sitting.isSitting && !Player.sleeping.isSleeping;

        public static string KeyName(ModKeybind k) => k?.GetAssignedKeys() is { Count: > 0 } keys ? keys[0] : "";


        public override void SaveData(TagCompound tag)
        {
            tag["karma"] = Karma;
            tag["karmaCap"] = KarmaCap;
            tag["flower"] = Flower;
            tag["echoes"] = Echoes;
        }

        public override void LoadData(TagCompound tag)
        {
            Karma = tag.GetInt("karma");
            KarmaCap = tag.GetInt("karmaCap");
            Flower = tag.GetBool("flower");
            Echoes = tag.GetInt("echoes");
        }

        public override void OnEnterWorld()
        {
            EchoKeys.DefaultOnce();
            _wasNight = !Main.dayTime;
            StillLeft = 0;
            _still = 0f;
            WorldSpeed = 1f;
        }

        public override void UpdateLifeRegen() => Player.lifeRegen += Echoes;

        public override void ProcessTriggers(TriggersSet triggers)
        {
            _quickHeal = PlayerInput.Triggers.JustPressed.QuickHeal;
            if (Lingering || Player.dead) return;
            bool busy = Player.CCed;
            if (EchoKeys.Stance.JustPressed)
            {
                if (Stance) EndStance();
                else if (Has("stanceEchoes", 2) && !Player.HasBuff<StanceCooldown>() && CanLevitate && !busy) BeginStance();
            }
            if (EchoKeys.Blink.JustPressed && Has("blinkEchoes", 1) && !Player.HasBuff<BlinkCooldown>() && CanBlink && !busy) Blink();
            if (EchoKeys.Still.JustPressed && Has("stillEchoes", 4) && !Player.HasBuff<StillCooldown>() && StillLeft <= 0 && !busy) Still();
        }

        public override void SetControls()
        {
            _jumpHeld = Player.controlJump;
            if (!Floating) return;
            Player.controlJump = false;
            if (!Lingering) return;
            if (Local && ++_soulTicks >= (int)(Num("soulDelay", 1f) * 60f) && !Main.ingameOptionsWindow && !Main.inFancyUI)
            {
                if (Player.controlInv && Player.releaseInventory && !Main.playerInventory) { GiveUp(); return; }
                if (Main.mouseLeft && Main.mouseLeftRelease && !Main.playerInventory && !Player.mouseInterface && !Main.mapFullscreen) { Revive(); return; }
            }
            Player.controlUseItem = Player.controlUseTile = Player.controlHook = Player.controlMount = Player.controlInv = false;
            Player.controlQuickHeal = Player.controlQuickMana = Player.controlThrow = false;
        }

        public override void PostUpdateBuffs()
        {
            if (!Local) return;
            if (_quickHeal && !Lingering && Has("offerEchoes", 3) && Player.potionDelay > 0 && !Player.HasBuff<OfferCooldown>()) Offer();
            _quickHeal = false;
            if (CanAscend) Player.AddBuff(ModContent.BuffType<Transcendent>(), 3);
            if (Stance && (!Player.HasBuff<StancePower>() || !CanLevitate || Player.CCed)) EndStance();
            if (StillLeft > 0) StillLeft--;
            _still = MathHelper.Clamp(_still + (StillLeft > 0 ? 4f : -4f) / 60f, 0f, 1f);
            WorldSpeed = MathHelper.Lerp(1f, Num("stillSpeed", 0.1875f), _still);
            if (StillLeft > 0) Player.AddBuff(ModContent.BuffType<StillTime>(), StillLeft + 2);
            else Player.ClearBuff(ModContent.BuffType<StillTime>());
            if (Lingering)
            {
                Player.AddBuff(ModContent.BuffType<Linger>(), 3);
                Player.statLife = 1;
                Player.immune = true;
                Player.immuneNoBlink = true;
                Player.immuneTime = System.Math.Max(Player.immuneTime, 2);
                Player.aggro = -100000;
            }
            Dawn();
        }

        private void Dawn()
        {
            bool night = !Main.dayTime;
            if (_wasNight && !night && Karma < KarmaCap)
            {
                Karma++;
                ShowKarma(new Color(255, 220, 120));
            }
            _wasNight = night;
        }

        public void ShowKarma(Color c) => CombatText.NewText(Player.Hitbox, c, KarmaInfo.Line(this), true);

        public override bool CanUseItem(Item item) => !Floating;

        public override void PreUpdateMovement()
        {
            if (!Floating) { _wasFloating = false; return; }
            if (!_wasFloating) _floatVel = Player.velocity;
            _wasFloating = true;
            float x = (Player.controlRight ? 1 : 0) - (Player.controlLeft ? 1 : 0), y = (Player.controlDown ? 1 : 0) - (Player.controlUp || _jumpHeld ? 1 : 0);
            Vector2 v = _floatVel;
            if (Lingering)
            {
                v.X = Glide(v.X, x);
                v.Y = Glide(v.Y, y);
            }
            else
            {
                Vector2 want = Holding || x == 0f && y == 0f ? Vector2.Zero : Vector2.Normalize(new Vector2(x, y)) * 3f * Num("stanceSpeed", 0.5f);
                Vector2 d = want - v;
                v = d.Length() <= 0.15f ? want : v + Vector2.Normalize(d) * 0.15f;
            }
            if (x != 0f) Player.direction = x > 0f ? 1 : -1;
            Player.velocity = v;
            Player.fallStart = (int)(Player.position.Y / 16f);
        }

        private static float Glide(float v, float want) => want != 0f
            ? MathHelper.Clamp((want * v < 0f ? v * 0.9f : v) + want * 0.2f, -7f, 7f)
            : System.Math.Abs(v) > 0.2f ? v * 0.9f : 0f;

        public override void PostUpdate()
        {
            if (Floating) _floatVel = Player.velocity;
            LastSoul = Soul;
            Soul = MathHelper.Clamp(Soul + (Lingering ? 0.1f : -0.1f) * Tick, 0f, 1f);
            LastRim = Rim;
            Rim = MathHelper.Clamp(Rim + (Aiming ? 0.07f : -0.07f) * Tick, 0f, 1f);
            for (int i = Trails.Count - 1; i >= 0; i--)
            {
                Trail t = Trails[i];
                t.Center += t.Vel;
                t.Alpha -= 0.035f * Tick;
                if (t.Alpha <= 0f) Trails.RemoveAt(i);
                else Trails[i] = t;
            }
            if ((Aiming || StillLeft > 0) && (_trailWait -= Tick) <= 0f)
            {
                _trailWait = 5f;
                AddTrail(Vector2.Zero, new Vector2(0f, -1.4f * RoomPx * Tick), 0.2f);
            }
            if (Lingering) SoulFrames++;
            Pieces();
            if (Stance && (_fx == null || _fx.Dead)) RwFxSystem.Add(_fx = new FxStance(this));
            if (Stance) Lighting.AddLight(Player.Center, Color.Lerp(Gold, Color.White, 0.5f).ToVector3() * 0.35f * 1.6f);
            Aiming = Stance && CanAscend;
            if (Local) AimTick();
        }

        private void AddTrail(Vector2 offset, Vector2 vel, float alpha)
        {
            if (Trails.Count >= MaxTrails) Trails.RemoveAt(0);
            Trails.Add(new Trail { Center = Player.Center + offset, Vel = vel, Alpha = alpha, Dir = Player.direction });
        }

        private void AimTick()
        {
            LastCharge = Charge;
            Aim = Main.MouseWorld;
            Holding = Aiming && !Player.mouseInterface && Main.mouseLeft;
            if (!Holding) { Charge = 0f; return; }
            Charge += 1f / (Num("chargeSeconds", 1.5f) * 60f);
            if (Charge < 1f) return;
            Charge = 0f;
            Burst(Aim);
        }

        private void BeginStance()
        {
            Stance = true;
            Player.AddBuff(ModContent.BuffType<StancePower>(), Seconds("stanceSeconds", 10f));
            Player.RemoveAllGrapplingHooks();
            RwSound.Play("SS_AI_Give_The_Mark_Boom", Player.Center, 1f, 1f);
            RwFx.ShockWave(Player.Bottom - new Vector2(0f, 14f), 100f, 0.07f, 6);
        }

        private void EndStance()
        {
            Stance = Aiming = Holding = false;
            Charge = 0f;
            Player.ClearBuff(ModContent.BuffType<StancePower>());
            Player.AddBuff(ModContent.BuffType<StanceCooldown>(), Seconds("stanceCooldown", 5f));
            RwSound.Play("HUD_Pause_Game", Player.Center, 1f, 0.5f);
        }

        private void Blink()
        {
            Vector2 from = Player.Center, to = Main.MouseWorld - from;
            if (to.Length() < 10f * RoomPx) return;
            Vector2 dir = Vector2.Normalize(to), start = Player.position;
            bool moved = false;
            for (float k = System.Math.Min(Num("blinkTiles", 12f) * 20f * RoomPx, to.Length()); k > 0f; k -= 4f)
            {
                Vector2 at = start + dir * k;
                if (at.X < Main.leftWorld + 640f || at.Y < Main.topWorld + 640f || at.X > Main.rightWorld - 640f - Player.width || at.Y > Main.bottomWorld - 640f - Player.height
                    || Collision.SolidCollision(at, Player.width, Player.height)) continue;
                Player.RemoveAllGrapplingHooks();
                Player.Teleport(at, TeleportationStyleID.DebugTeleport);
                moved = true;
                break;
            }
            if (!moved) return;
            Player.velocity = Vector2.Zero;
            Player.fallStart = (int)(Player.position.Y / 16f);
            Vector2 shift = Player.Center - from;
            for (int i = 0; i < 5; i++) Trails.Add(new Trail { Center = from + shift * (i / 5f), Vel = new Vector2(0f, -0.5f * RoomPx * Tick), Alpha = 0.15f + 0.05f * i, Dir = Player.direction });
            while (Trails.Count > MaxTrails) Trails.RemoveAt(0);
            Player.AddBuff(ModContent.BuffType<BlinkCooldown>(), Seconds("blinkCooldown", 4f));
            Player.immune = true;
            Player.immuneNoBlink = true;
            Player.immuneTime = System.Math.Max(Player.immuneTime, Seconds("blinkImmune", 0.5f));
            foreach (Vector2 at in new[] { from, Player.Center })
            {
                RwFx.ShockWave(at, 70f, 0.06f, 5);
                RwFxSystem.Add(new FxEchoPulse(at, 3.5f, null, null));
            }
            RwSound.Play("SS_AI_Give_The_Mark_Boom", Player.Center, 0.5f, 1.7f);
        }

        private void Offer()
        {
            if (Karma < 1 || Player.dead) return;
            string before = KarmaInfo.Symbol(Karma, KarmaCap);
            SpendKarma(false);
            Player.statLife = Player.statLifeMax2;
            ClearDebuffs();
            Player.AddBuff(ModContent.BuffType<OfferCooldown>(), Seconds("offerCooldown", 10f));
            RwFxSystem.Add(new FxEchoPulse(Player.Center, 6f, before, KarmaInfo.Symbol(Karma, KarmaCap)));
            RwSound.Play("SS_AI_Give_The_Mark_Boom", Player.Center, 0.8f, 1.3f);
        }

        private void Still()
        {
            StillLeft = Seconds("stillSeconds", 5f);
            Player.AddBuff(ModContent.BuffType<StillCooldown>(), Seconds("stillCooldown", 30f));
            RwFxSystem.Add(new FxEchoPulse(Player.Center, 9f, null, null));
            RwSound.Play("SS_AI_Give_The_Mark_Boom", Player.Center, 0.7f, 0.6f);
        }

        private void ClearDebuffs()
        {
            for (int i = Player.buffType.Length - 1; i >= 0; i--)
            {
                int t = Player.buffType[i];
                if (t > 0 && Main.debuff[t] && t != BuffID.PotionSickness && t != BuffID.ManaSickness && BuffLoader.GetBuff(t) is not EchoBuff) Player.DelBuff(i);
            }
        }

        private void SpendKarma(bool flowerFirst)
        {
            if (flowerFirst && Flower) Flower = false;
            else Karma = System.Math.Max(0, Karma - 1);
        }

        public override bool PreKill(double damage, int hitDirection, bool pvp, ref bool playSound, ref bool genDust, ref PlayerDeathReason damageSource)
        {
            if (_givingUp) return true;
            if (Lingering) return false;
            if (!Local || !Has("reviveEchoes", 5) || !Flower && Karma < 1 || Player.position.Y > Main.bottomWorld - 640f) return true;
            if (Stance) EndStance();
            Lingering = true;
            _fatal = damageSource;
            _soulTicks = 0;
            SoulFrames = 0;
            Player.statLife = 1;
            Player.RemoveAllGrapplingHooks();
            Burst(hitDirection == 0 ? -Player.direction : hitDirection);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.PlayerKilled, Player.Center);
            return false;
        }

        public static string SoulHint => Language.GetTextValueWith("Mods.RwTerraria.ui.echo.soulHint", new { revive = Key("MouseLeft"), quit = Key("Inventory") });

        private static string Key(string trigger) =>
            PlayerInput.CurrentProfile.InputModes[InputMode.Keyboard].KeyStatus.TryGetValue(trigger, out List<string> keys) && keys.Count > 0 ? keys[0] : trigger;

        private void Burst(int dir)
        {
            for (int i = 0; i < 3; i++)
            {
                _piecePos[i] = Vector2.Zero;
                _pieceRot[i] = 0f;
                _pieceVel[i] = new Vector2(Main.rand.Next(-20, 21) * 0.1f + 2 * dir, Main.rand.Next(-40, -10) * 0.1f);
            }
            _burst = 0;
            for (int i = 0; i < 100; i++) Dust.NewDust(Player.position, Player.width, Player.height, DustID.Blood, 2 * dir, -2f);
        }

        private void Pieces()
        {
            if (_burst < 0) return;
            if (_burst < 128)
            {
                _burst++;
                for (int i = 0; i < 3; i++)
                {
                    _piecePos[i] += _pieceVel[i];
                    _pieceRot[i] += _pieceVel[i].X * 0.1f;
                    _pieceVel[i].Y += 0.1f;
                    _pieceVel[i].X *= 0.99f;
                }
            }
            (Player.headPosition, Player.bodyPosition, Player.legPosition) = (_piecePos[0], _piecePos[1], _piecePos[2]);
            (Player.headRotation, Player.bodyRotation, Player.legRotation) = (_pieceRot[0], _pieceRot[1], _pieceRot[2]);
        }

        private void EndPieces()
        {
            if (_burst < 0) return;
            _burst = -1;
            Player.headPosition = Player.bodyPosition = Player.legPosition = Vector2.Zero;
            Player.headRotation = Player.bodyRotation = Player.legRotation = 0f;
        }

        public override void Kill(double damage, int hitDirection, bool pvp, PlayerDeathReason damageSource)
        {
            if (Flower) Flower = false;
            else if (Karma > 0) Karma--;
        }

        private void Revive()
        {
            Lingering = false;
            EndPieces();
            SpendKarma(true);
            Player.statLife = System.Math.Max(1, (int)System.Math.Round(Player.statLifeMax2 * Num("reviveLife", 0.5f)));
            Player.immuneTime = (int)(Num("reviveImmune", 3f) * 60f);
            RwFx.ShockWave(Player.Center, 160f, 0.12f, 9);
            RwFxSystem.Add(new FxEchoPulse(Player.Center, 12f, null, null));
            RwSound.Play("SS_AI_Give_The_Mark_Boom", Player.Center, 1f, 0.8f);
        }

        private void GiveUp()
        {
            Lingering = false;
            EndPieces();
            _givingUp = true;
            Player.statLife = 0;
            Player.KillMe(_fatal ?? PlayerDeathReason.LegacyDefault(), 9999, 0);
            _givingUp = false;
        }

        public override void OnRespawn()
        {
            Lingering = Stance = Aiming = false;
            EndPieces();
        }

        public override void HideDrawLayers(PlayerDrawSet drawInfo)
        {
            if (Soul <= 0f) return;
            foreach (PlayerDrawLayer l in PlayerDrawLayerLoader.Layers)
                if (l.Mod == Mod) l.Hide();
        }

        public override void ModifyDrawInfo(ref PlayerDrawSet drawInfo)
        {
            if (Aiming)
            {
                drawInfo.colorEyes = drawInfo.colorEyeWhites = Color.White;
            }
            float body = 1f - Soul;
            if (_burst >= 0) body = System.Math.Max(body, (255f - _burst * 2f) / 255f);
            if (body >= 1f) return;
            drawInfo.colorArmorHead *= body; drawInfo.colorArmorBody *= body; drawInfo.colorArmorLegs *= body;
            drawInfo.colorHair *= body; drawInfo.colorHead *= body; drawInfo.colorBodySkin *= body; drawInfo.colorLegs *= body;
            drawInfo.colorEyes *= body; drawInfo.colorEyeWhites *= body; drawInfo.colorShirt *= body; drawInfo.colorUnderShirt *= body;
            drawInfo.colorPants *= body; drawInfo.colorShoes *= body; drawInfo.colorElectricity *= body; drawInfo.ArkhalisColor *= body;
            drawInfo.headGlowColor *= body; drawInfo.bodyGlowColor *= body; drawInfo.armGlowColor *= body; drawInfo.legsGlowColor *= body;
        }

        private void Burst(Vector2 at)
        {
            float rad = Radius;
            int killed = 0;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.townNPC || AscendNPC.Immune(n.type)) continue;
                Vector2 near = Vector2.Clamp(at, n.TopLeft, n.BottomRight);
                if (Vector2.Distance(near, at) > rad || !Collision.CanHitLine(at, 1, 1, n.position, n.width, n.height)) continue;
                n.velocity += Main.rand.NextVector2Unit() * 36f * RoomPx * Tick;
                NPC root = n.realLife >= 0 ? Main.npc[n.realLife] : n;
                if (!root.active || root.dontTakeDamage || root.immortal) continue;
                root.GetGlobalNPC<AscendNPC>().Voided = true;
                root.StrikeInstantKill();
                killed++;
            }
            if (killed > 0)
            {
                RwSound.Play("Firecracker_Bang", at, 1f, 0.75f + Main.rand.NextFloat());
                RwSound.Play("SS_AI_Give_The_Mark_Boom", at, 1f, 0.5f + Main.rand.NextFloat() * 0.5f);
            }
            else RwSound.Play("Snail_Pop", at, 1f, 1.5f + Main.rand.NextFloat());
            RwFx.ShockWave(at, Num("ascendRadius", 60f) * 2.5f, 0.1f, 8);
            RwFxSystem.Add(new FxEchoPulse(at, Num("ascendRadius", 60f) / 6f, null, null));
            for (int i = 0; i < 20; i++) RwFx.Spark(at, Main.rand.NextVector2Unit() * (Main.rand.NextFloat() * 40f), Gold, 30, 120);
        }
    }

    public class EchoKeys : ModSystem
    {
        public static ModKeybind Stance, Blink, Still;
        private static readonly (string name, Keys key)[] Defaults = { ("EchoStance", Keys.F), ("EchoBlink", Keys.C), ("EchoStill", Keys.G) };

        public override void Load()
        {
            Stance = KeybindLoader.RegisterKeybind(Mod, "EchoStance", Keys.F);
            Blink = KeybindLoader.RegisterKeybind(Mod, "EchoBlink", Keys.C);
            Still = KeybindLoader.RegisterKeybind(Mod, "EchoStill", Keys.G);
        }

        public override void Unload() => Stance = Blink = Still = null;

        internal static void DefaultOnce()
        {
            string mark = System.IO.Path.Combine(RwTerrariaMod.AssetDir, "keys-defaulted.txt");
            if (System.IO.File.Exists(mark)) return;
            var keys = PlayerInput.CurrentProfile.InputModes[InputMode.Keyboard].KeyStatus;
            foreach ((string name, Keys key) in Defaults)
                if (keys.TryGetValue("RwTerraria/" + name, out List<string> bound) && bound.Count == 0) bound.Add(key.ToString());
            PlayerInput.Save();
            System.IO.File.WriteAllText(mark, "");
        }
    }

    public class AscendNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        public bool Voided;
        private Vector2 _drawn;

        internal static bool Immune(int type) => type is NPCID.MoonLordCore or NPCID.MoonLordHand or NPCID.MoonLordHead or NPCID.MoonLordFreeEye or NPCID.MoonLordLeechBlob;

        public override bool PreKill(NPC npc) => !Voided;

        public override bool PreDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            _drawn = npc.position;
            if (EchoWorld.Slowed(npc)) npc.position = Vector2.Lerp(npc.oldPosition, npc.position, EchoWorld.Between);
            return true;
        }

        public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor) => npc.position = _drawn;
    }

    public class StillProjectile : GlobalProjectile
    {
        public override bool InstancePerEntity => true;

        private Vector2 _drawn;

        public override bool PreDraw(Projectile p, ref Color lightColor)
        {
            _drawn = p.position;
            if (EchoWorld.Slowed(p)) p.position = Vector2.Lerp(p.oldPosition, p.position, EchoWorld.Between);
            return true;
        }

        public override void PostDraw(Projectile p, Color lightColor) => p.position = _drawn;
    }

    public class EchoWorld : ModSystem
    {
        private static float _acc;
        private static bool _run = true;
        private static readonly System.Collections.Generic.List<Player> Souls = new();

        public static float Between => EchoPlayer.WorldSpeed < 1f ? _acc : 1f;

        internal static bool Slowed(NPC n) => EchoPlayer.WorldSpeed < 1f && n.active && !n.townNPC;

        internal static bool Slowed(Projectile p) => EchoPlayer.WorldSpeed < 1f && p.active && (p.hostile || p.npcProj);

        public override void Load()
        {
            On_NPC.UpdateNPC += (orig, self, i) => { if (_run || !Slowed(self)) orig(self, i); };
            On_Projectile.Update += (orig, self, i) => { if (_run || !Slowed(self)) orig(self, i); };
            On_Dust.UpdateDust += orig => { if (_run) orig(); };
            On_Gore.Update += (orig, self) => { if (_run) orig(self); };
        }

        public override void PreUpdateNPCs()
        {
            float s = EchoPlayer.WorldSpeed;
            if (s >= 1f) { _run = true; _acc = 0f; }
            else
            {
                _acc += s;
                _run = _acc >= 1f;
                if (_run) _acc -= 1f;
            }
            Bury();
        }

        public override void PostUpdateNPCs() => Unbury();

        public override void PreUpdateProjectiles() => Bury();

        public override void PostUpdateProjectiles() => Unbury();

        private static void Bury()
        {
            foreach (Player p in Main.ActivePlayers)
                if (!p.dead && p.GetModPlayer<EchoPlayer>().Lingering) { p.dead = true; Souls.Add(p); }
        }

        private static void Unbury()
        {
            foreach (Player p in Souls) p.dead = false;
            Souls.Clear();
        }
    }
}
