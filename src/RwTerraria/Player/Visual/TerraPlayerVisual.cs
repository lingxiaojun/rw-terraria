using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal sealed class TerraPlayerVisual : CosmeticSprite
    {
        internal const int GroupBack = 0, GroupFront = 1, GroupCount = 2;
        private const int GhostCount = 28, EchoTrails = 12, EchoRim = 4, Base = GhostCount + EchoTrails + EchoRim,
            SpriteLive = Base + 1, SpriteHeld = Base + 2, SpriteGlow = Base + 3, SpriteStab = Base + 4, SpriteGold = Base + 6, SpriteBodyGlow = Base + 7,
            SpriteLiveGlow = Base + 8, SpriteCount = Base + 9;
        private const float HoldoutX = 10f;
        /// <summary>每张缓存画布最多留的合成结果数，一张 152×152 RGBA 约 90 KB（另有同样大的 CPU 副本）。</summary>
        private const int CacheSlots = 16;

        internal static readonly HashSet<Player> Hidden = new HashSet<Player>();
        private static readonly List<TerraPlayerVisual> Holding = new List<TerraPlayerVisual>();
        private static int SpriteOf(int group) => Base + (group == GroupBack ? 0 : 5);

        internal readonly global::Player Owner;
        internal TerraAppearance Appearance => Online.OnlineModule.LookOf(Owner) ?? Saves.CharacterStore.Current.Look;
        internal readonly TerraFrames Frames = new TerraFrames();
        internal readonly List<TerraLayer>[] Layers = { new List<TerraLayer>(), new List<TerraLayer>() };
        private readonly TerraCanvas[] _canvas = new TerraCanvas[GroupCount];
        internal readonly EquipVisuals Equip = new EquipVisuals();
        private readonly List<TerraLayer> _allLayers = new List<TerraLayer>();
        private TerraCanvas _liveCanvas, _shadowCanvas, _glowCanvas, _liveGlowCanvas, _goldCanvas;

        private float _shade = -1f;
        private float _stepLast, _step;
        private int _immuneAlpha, _immuneDir;
        private float _frameAcc;
        private int _soulTick;

        internal TerraPlayerVisual(global::Player owner)
        {
            Owner = owner;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (Owner.slatedForDeletetion || Owner.room != room)
            {
                Destroy();
                return;
            }
            TerraPlayerState s = TerraPlayerState.For(Owner);
            _soulTick++;
            _stepLast = _step;
            _step = s.StepOffsetY;
            UpdateLie(s);
            PlayerHealth health = PlayerHealth.For(Owner);
            UpdateImmunity(health.Immune > 0 && !health.ImmuneNoBlink);
            Frames.Update(s, _lie * 90f * (_lyingFlip ? -1f : 1f) + s.Tilt);
            Items.PlayerInventory inv = Items.PlayerInventory.For(Owner);
            var armor = new ArmorLook
            {
                Head = Mathf.Max(0, inv.LookArmor(0)?.Def?.HeadSlot ?? 0),
                Body = Mathf.Max(0, inv.LookArmor(1)?.Def?.BodySlot ?? 0),
                Legs = Mathf.Max(0, inv.LookArmor(2)?.Def?.LegSlot ?? 0),
                Mask = inv.LookArmor(0)?.Type == Items.RwItems.VultureMask ? VultureMaskHelmet.Of(inv.LookArmor(0)) : null,
            };
            armor = armor.Matched(Appearance.Male);
            AccessoryLook acc = AccessoryLook.From(Owner, armor, s.BackArm.Enabled, s.UseItemType != 0 ? s.UseItemType : inv.Held?.Type ?? 0);
            Equip.Update(Owner, s, armor, !Owner.inShortcut && Owner.graphicsModule != null && !Owner.dead && !health.Dead);
            TerraBodyLayers.Build(Appearance, Frames, armor, acc, _immuneAlpha > 125, Layers[GroupBack], Layers[GroupFront]);
            _allLayers.Clear();
            _allLayers.AddRange(Layers[GroupBack]);
            _allLayers.AddRange(Layers[GroupFront]);
        }

        private void UpdateImmunity(bool immune)
        {
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                if (!immune) { _immuneAlpha = 0; continue; }
                _immuneAlpha += _immuneDir * 50;
                if (_immuneAlpha <= 50) _immuneDir = 1;
                else if (_immuneAlpha >= 205) _immuneDir = -1;
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            if (_canvas[GroupBack] == null)
            {
                for (int g = 0; g < GroupCount; g++) _canvas[g] = new TerraCanvas(TerraCanvas.Mode.Normal, TerraCanvas.Part.Still, CacheSlots);
                _liveCanvas = new TerraCanvas(TerraCanvas.Mode.Normal, TerraCanvas.Part.Live);
                _shadowCanvas = new TerraCanvas(TerraCanvas.Mode.Shadow, TerraCanvas.Part.All, CacheSlots);
                _glowCanvas = new TerraCanvas(TerraCanvas.Mode.Glow, TerraCanvas.Part.Still, CacheSlots);
                _liveGlowCanvas = new TerraCanvas(TerraCanvas.Mode.Glow, TerraCanvas.Part.Live);
                _goldCanvas = new TerraCanvas(TerraCanvas.Mode.Silhouette, TerraCanvas.Part.All, CacheSlots);
                Holding.Add(this);
            }
            sLeaser.sprites = new FSprite[SpriteCount];
            for (int g = 0; g < GroupCount; g++)
                sLeaser.sprites[SpriteOf(g)] = new FSprite(_canvas[g].Element) { anchorX = 0f, anchorY = 0f, scaleY = TerraScale.Px };
            sLeaser.sprites[SpriteLive] = new FSprite(_liveCanvas.Element) { anchorX = 0f, anchorY = 0f, isVisible = false };
            for (int i = 0; i < GhostCount; i++)
                sLeaser.sprites[i] = new FSprite(_shadowCanvas.Element) { anchorX = 0f, anchorY = 0f, isVisible = false };
            for (int i = GhostCount; i < Base; i++)
                sLeaser.sprites[i] = new FSprite(_goldCanvas.Element) { anchorX = 0f, anchorY = 0f, isVisible = false };
            sLeaser.sprites[SpriteGold] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            FShader additive = rCam.game.rainWorld.Shaders["BasicAdditive"];
            sLeaser.sprites[SpriteBodyGlow] = new FSprite(_glowCanvas.Element) { anchorX = 0f, anchorY = 0f, isVisible = false, shader = additive };
            sLeaser.sprites[SpriteLiveGlow] = new FSprite(_liveGlowCanvas.Element) { anchorX = 0f, anchorY = 0f, isVisible = false, shader = additive };
            sLeaser.sprites[SpriteHeld] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            sLeaser.sprites[SpriteGlow] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            sLeaser.sprites[SpriteStab] = new FSprite("pixel") { isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        // 画在水层之上，否则水下几乎不可见；水下由 Lighting 着色
        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Water"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room != rCam.room)
            {
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
                return;
            }
            TerraPlayerState s = TerraPlayerState.For(Owner);
            bool visible = !Owner.inShortcut && Owner.graphicsModule != null && !Owner.dead && !PlayerHealth.For(Owner).Dead && !Hidden.Contains(Owner);
            Vector2 boxFeet = Vector2.Lerp(s.LastFeet, s.Feet, timeStacker) + new Vector2(0f, Mathf.Lerp(_stepLast, _step, timeStacker))
                + new Vector2(s.SeatOffset.x, -s.SeatOffset.y) * TerraScale.Px;
            Vector2 bodyLift = new Vector2(0f, s.BodyOffset * TerraScale.Px);
            Vector2 feet = boxFeet + bodyLift;
            Color tint = Lighting(rCam, feet + new Vector2(0f, s.BodyH * 0.5f));
            Color bodyTint = Equip.BuffFullBright ? Color.white : tint * Equip.BuffTint;
            float concealment = PlayerConcealment.Opacity(Owner), fade = (255 - _immuneAlpha) / 255f;
            EchoPowers.State echo = EchoPowers.Peek(Owner);
            bodyTint.a *= concealment * fade * (1f - (echo == null ? 0f : Mathf.Lerp(echo.LastSoul, echo.Soul, timeStacker)));
            feet -= camPos;
            boxFeet -= camPos;
            float lie = Mathf.Lerp(_lastLie, _lie, timeStacker);
            bool lyingFlip = _turn > TurnTicks / 2 ? !_lyingFlip : _lyingFlip;
            float squash = _turn > 0 ? Mathf.Abs(_turn - TurnTicks / 2) / (TurnTicks / 2f) : 1f;

            bool flip = s.Direction < 0;
            bool upside = s.GravDir < 0;
            float mid = feet.y + TerraScale.HitboxH * 0.5f;
            void Body(int sprite, TerraCanvas c, List<TerraLayer> layers, bool glow)
            {
                FSprite sp = sLeaser.sprites[sprite];
                sp.isVisible = visible && c.Compose(layers);
                if (!sp.isVisible) return;
                sp.element = c.Element;
                if (lie > 0f) PlaceLying(sp, boxFeet, lyingFlip, lie, squash);
                else PlaceCanvas(sp, feet, flip, upside);
                if (s.Tilt != 0f) Turn(sp, feet, s.Tilt);
                if (glow) sp.alpha = concealment;
                else sp.color = bodyTint;
            }
            Body(SpriteOf(GroupBack), _canvas[GroupBack], Layers[GroupBack], false);
            Body(SpriteLive, _liveCanvas, Layers[GroupBack], false);
            Body(SpriteOf(GroupFront), _canvas[GroupFront], Layers[GroupFront], false);
            Body(SpriteBodyGlow, _glowCanvas, _allLayers, true);
            Body(SpriteLiveGlow, _liveGlowCanvas, _allLayers, true);
            bool ghosts = visible && Equip.Ghosts.Count > 0;
            if (ghosts) _shadowCanvas.Compose(_allLayers);
            for (int i = 0; i < GhostCount; i++)
            {
                FSprite sp = sLeaser.sprites[i];
                sp.isVisible = ghosts && i < Equip.Ghosts.Count;
                if (!sp.isVisible) continue;
                EquipVisuals.Ghost gh = Equip.Ghosts[i];
                sp.element = _shadowCanvas.Element;
                Vector2 ghostBox = gh.Pos - camPos;
                if (lie > 0f) PlaceLying(sp, ghostBox, lyingFlip, lie, squash);
                else PlaceCanvas(sp, ghostBox + bodyLift, flip, upside);
                sp.color = new Color(bodyTint.r, bodyTint.g, bodyTint.b, gh.Alpha * concealment * fade);
            }
            DrawEcho(sLeaser, timeStacker, camPos, feet, bodyLift, visible, flip, upside, concealment, fade);
            DrawHeld(sLeaser.sprites[SpriteHeld], sLeaser.sprites[SpriteStab], s, feet - new Vector2(0f, s.SeatTorso * TerraScale.Px), visible, tint);
            DrawGlow(sLeaser.sprites[SpriteGlow], sLeaser.sprites[SpriteHeld], s);
            if (upside)
                foreach (FSprite sp in new[] { sLeaser.sprites[SpriteHeld], sLeaser.sprites[SpriteGlow], sLeaser.sprites[SpriteStab] })
                {
                    sp.y = 2f * mid - sp.y;
                    sp.scaleY = -sp.scaleY;
                    sp.rotation = -sp.rotation;
                }
            if (s.Tilt != 0f)
                foreach (int i in new[] { SpriteGold, SpriteHeld, SpriteGlow, SpriteStab }) Turn(sLeaser.sprites[i], feet, s.Tilt);
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        private static readonly Vector2[] RimOffsets = { new Vector2(2f, 0f), new Vector2(-2f, 0f), new Vector2(0f, 2f), new Vector2(0f, -2f) };

        private void DrawEcho(RoomCamera.SpriteLeaser sLeaser, float timeStacker, Vector2 camPos, Vector2 feet, Vector2 bodyLift, bool visible, bool flip, bool upside, float concealment, float fade)
        {
            EchoPowers.State e = EchoPowers.Peek(Owner);
            float soul = e == null ? 0f : Mathf.Lerp(e.LastSoul, e.Soul, timeStacker), rim = e == null ? 0f : Mathf.Lerp(e.LastRim, e.Rim, timeStacker);
            int trails = visible && e != null ? e.Trails.Count : 0;
            if (rim > 0f || trails > 0) _goldCanvas.Compose(_allLayers);
            FSprite gold = sLeaser.sprites[SpriteGold];
            gold.isVisible = visible && soul > 0f;
            if (gold.isVisible)
            {
                gold.element = Futile.atlasManager.GetElementWithName(SoulSprite.Frame(_soulTick));
                gold.anchorX = gold.anchorY = 0.5f;
                gold.SetPosition(feet + new Vector2(0f, TerraScale.HitboxH * 0.5f));
                gold.scaleX = flip ? -TerraScale.Px : TerraScale.Px;
                gold.scaleY = TerraScale.Px;
                gold.rotation = 0f;
                gold.color = EchoPowers.Gold;
                gold.alpha = 0.5f * soul * concealment;
            }
            for (int i = 0; i < EchoRim; i++)
            {
                FSprite sp = sLeaser.sprites[GhostCount + EchoTrails + i];
                sp.isVisible = visible && rim > 0f;
                if (!sp.isVisible) continue;
                PlaceCanvas(sp, feet + RimOffsets[i], flip, upside);
                sp.element = _goldCanvas.Element;
                sp.color = EchoPowers.Gold;
                sp.alpha = rim * concealment * fade;
            }
            for (int i = 0; i < EchoTrails; i++)
            {
                FSprite sp = sLeaser.sprites[GhostCount + i];
                sp.isVisible = i < trails;
                if (!sp.isVisible) continue;
                EchoPowers.Trail t = e.Trails[i];
                PlaceCanvas(sp, t.Feet + t.Vel * timeStacker - camPos, t.Dir < 0, upside);
                sp.element = _goldCanvas.Element;
                sp.color = EchoPowers.Gold;
                sp.alpha = t.Alpha * concealment * fade;
            }
        }

        private static void Turn(FSprite sp, Vector2 pivot, float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            Vector2 d = new Vector2(sp.x - pivot.x, sp.y - pivot.y);
            sp.x = pivot.x + d.x * Mathf.Cos(r) + d.y * Mathf.Sin(r);
            sp.y = pivot.y - d.x * Mathf.Sin(r) + d.y * Mathf.Cos(r);
            sp.rotation += deg;
        }

        private const float LeanReach = 16f, LyingCenterY = (TerraScale.PlayerH / 2f + TerraBody.CrawlBodyOffset) * TerraScale.Px;
        private const int TurnTicks = 6;
        private float _lie, _lastLie;
        private int _turn;
        private bool _lyingFlip;

        private void UpdateLie(TerraPlayerState s)
        {
            _lastLie = _lie;
            _lie = Mathf.MoveTowards(_lie, s.Crawling ? 1f : Lean(s), 0.12f);
            bool flip = s.Direction < 0;
            if (_turn > 0) _turn--;
            else if (flip != _lyingFlip)
            {
                if (_lie > 0.5f) _turn = TurnTicks;
                _lyingFlip = flip;
            }
        }

        private float Lean(TerraPlayerState s)
        {
            if (!s.Grounded || s.Crawling || s.GravDir < 0 || s.Vel.x * s.Direction <= 0.1f) return 0f;
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            bool Solid(float x, float y) => g.Solid(Mathf.FloorToInt(x / 10f), Mathf.FloorToInt(y / 10f));
            for (float dx = 0f; dx <= LeanReach; dx += 2f)
            {
                float x = s.Feet.x + s.Direction * dx;
                if (Solid(x, s.Feet.y + 5f)) return 0f;
                for (float y = s.Feet.y + 10f; y < s.Feet.y + TerraScale.HitboxH; y += 2f)
                    if (Solid(x, y)) return 1f - dx / LeanReach;
            }
            return 0f;
        }

        private static void PlaceLying(FSprite sp, Vector2 boxFeet, bool flip, float lie, float squash)
        {
            Vector2 pivot = boxFeet + new Vector2(0f, Mathf.Lerp(TerraScale.HitboxH * 0.5f, LyingCenterY, lie));
            PlaceCanvas(sp, pivot - new Vector2(0f, TerraScale.HitboxH * 0.5f), flip, false);
            sp.scaleY *= squash;
            float a = lie * 90f * (flip ? -1f : 1f), r = a * Mathf.Deg2Rad;
            Vector2 d = new Vector2(sp.x - pivot.x, (sp.y - pivot.y) * squash);
            sp.x = pivot.x + d.x * Mathf.Cos(r) + d.y * Mathf.Sin(r);
            sp.y = pivot.y - d.x * Mathf.Sin(r) + d.y * Mathf.Cos(r);
            sp.rotation = a;
        }

        private static void PlaceCanvas(FSprite sp, Vector2 feet, bool flip, bool upside)
        {
            float left = Mathf.Round(feet.x - TerraCanvas.W * 0.5f * TerraScale.Px);
            float bottom = Mathf.Round(feet.y - (4f + TerraCanvas.PadBottom) * TerraScale.Px);
            float mid = feet.y + TerraScale.HitboxH * 0.5f;
            sp.scaleX = flip ? -TerraScale.Px : TerraScale.Px;
            sp.scaleY = upside ? -TerraScale.Px : TerraScale.Px;
            sp.x = flip ? left + TerraCanvas.W * TerraScale.Px : left;
            sp.y = upside ? 2f * mid - bottom : bottom;
            sp.rotation = 0f;
        }

        private const float CarriedSize = 26f;

        /// <summary>手持物品与刺击弹幕不参与无敌闪烁；泰拉与 Futile 旋转都以屏幕顺时针为正。</summary>
        private void DrawHeld(FSprite held, FSprite stab, TerraPlayerState s, Vector2 feet, bool visible, Color tint)
        {
            VanillaDataSys.ItemDef def = VanillaDataSys.ItemDef.Get(s.UseItemType);
            // 雨世界物品画实物渲染图，不再乘泰拉像素比例
            string look = def?.Rw != null ? Items.RwItems.Look(def.Type) : null, tex = look ?? def?.Texture;
            float k = look != null ? 1f / TerraScale.Px : 1f;
            string el = def != null && !def.NoUseGraphic && s.ItemAnimation > 0 ? Textures.Element(tex) : null;
            held.isVisible = visible && el != null;
            Vector2 topLeft = feet + new Vector2(-TerraScale.HitboxW * 0.5f, TerraScale.HitboxH);
            if (held.isVisible)
            {
                held.element = Futile.atlasManager.GetElementWithName(el);
                Vector2 size = Textures.Size(tex) * k;
                float dy = 0f, fit = 1f, turn = 0f;
                if (s.UseStyle == 5 && def.Staff)
                {
                    held.anchorX = held.anchorY = 0f;
                    turn = 0.785f * s.Direction;
                }
                else if (s.UseStyle == 5)
                {
                    held.anchorX = -HoldoutX / size.x;
                    held.anchorY = 0.5f;
                    dy = Mathf.Floor(size.y / 2f);
                }
                else if (s.UseStyle == 0 && def.Rw != null)
                {
                    held.anchorX = held.anchorY = 0.5f;
                    fit = Mathf.Min(1f, CarriedSize / (Mathf.Max(size.x, size.y) * TerraScale.Px));
                }
                else held.anchorX = held.anchorY = 0f;
                float scale = PlayerSys.PlayerStats.Of(Owner).ItemScale(def) * fit;
                held.scaleX = (s.Direction < 0 ? -1f : 1f) * scale * TerraScale.Px * k;
                held.scaleY = scale * TerraScale.Px * k;
                held.x = topLeft.x + s.ItemLocation.x * TerraScale.Px;
                held.y = topLeft.y - (s.ItemLocation.y + dy) * TerraScale.Px;
                held.rotation = (s.ItemRotation + turn) * Mathf.Rad2Deg;
                held.color = tint;
            }
            VanillaDataSys.ItemDef stabber = VanillaDataSys.ItemDef.Get(s.StabType);
            string sel = stabber != null ? Textures.Element(stabber.Rw != null ? stabber.Texture : "Images/Projectile_" + stabber.Shoot) : null;
            stab.isVisible = visible && sel != null;
            if (stab.isVisible)
            {
                stab.element = Futile.atlasManager.GetElementWithName(sel);
                stab.scaleX = (s.StabDirection < 0 ? -1f : 1f) * TerraScale.Px;
                stab.scaleY = TerraScale.Px;
                Vector2 center = topLeft + new Vector2(TerraScale.HitboxW * 0.5f, -TerraScale.HitboxH * 0.5f);
                stab.x = center.x + s.StabOffset.x * TerraScale.Px;
                stab.y = center.y - s.StabOffset.y * TerraScale.Px;
                stab.rotation = (s.StabRotation - Mathf.PI / 4f * s.StabDirection) * Mathf.Rad2Deg;
                stab.color = tint;
                stab.alpha = s.StabOpacity;
            }
        }

        private static void DrawGlow(FSprite glow, FSprite held, TerraPlayerState s)
        {
            VanillaDataSys.ItemDef def = VanillaDataSys.ItemDef.Get(s.UseItemType);
            string el = held.isVisible && def != null && def.GlowMask > 0 ? Textures.Element("Images/Glow_" + def.GlowMask) : null;
            glow.isVisible = el != null;
            if (el == null) return;
            glow.element = Futile.atlasManager.GetElementWithName(el);
            glow.anchorX = held.anchorX;
            glow.anchorY = held.anchorY;
            glow.scaleX = held.scaleX;
            glow.scaleY = held.scaleY;
            glow.x = held.x;
            glow.y = held.y;
            glow.rotation = held.rotation;
            glow.color = new Color(250f / 255f, 250f / 255f, 250f / 255f, 1f);
        }

        private Color Lighting(RoomCamera rCam, Vector2 roomPos)
        {
            RoomPalette pal = rCam.currentPalette;
            float dark = TerraLight.Darkness(room, roomPos);
            float shade = BackgroundShade(rCam, roomPos);
            _shade = _shade < 0f ? shade : Mathf.Lerp(_shade, shade, 0.15f);
            float k = Mathf.Min(0.72f, 0.6f * dark + 0.25f * _shade * (1f - 0.5f * dark));
            Color c = Color.Lerp(Color.white, pal.blackColor, k);
            if (room.PointSubmerged(roomPos))
            {
                Color w = pal.waterColor1;
                float m = Mathf.Max(w.r, w.g, w.b, 0.01f);
                c = Color.Lerp(c, c * new Color(w.r / m, w.g / m, w.b / m, 1f), 0.6f);
            }
            return c;
        }

        private static float BackgroundShade(RoomCamera rCam, Vector2 roomPos)
        {
            int shaded = 0, n = 0;
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -3; dy <= 3; dy++)
                {
                    Color32? px = WorldSys.LevelPainter.ShownPixel(rCam, Mathf.RoundToInt(roomPos.x + dx * 4f), Mathf.RoundToInt(roomPos.y + dy * 5f));
                    if (px == null) continue;
                    Color32 c = px.Value;
                    n++;
                    bool sky = c.r == 255 && c.g == 255 && c.b == 255;
                    if (!sky && c.r <= 90) shaded++;
                }
            return n == 0 ? 0f : (float)shaded / n;
        }

        /// <summary>对象删除、所在房间卸载或整局结束（live 为 null）时释放画布；镜头只是离开房间时保留，回来接着用。</summary>
        internal static void Release(RainWorldGame live)
        {
            for (int i = Holding.Count - 1; i >= 0; i--)
                if (live == null || GameTable.Gone(Holding[i], live)) Holding[i].UnloadCanvases();
        }

        private void UnloadCanvases()
        {
            foreach (TerraCanvas c in new[] { _canvas[GroupBack], _canvas[GroupFront], _liveCanvas, _shadowCanvas, _glowCanvas, _liveGlowCanvas, _goldCanvas }) c.Unload();
            _canvas[GroupBack] = _canvas[GroupFront] = null;
            _liveCanvas = _shadowCanvas = _glowCanvas = _liveGlowCanvas = _goldCanvas = null;
            Holding.Remove(this);
        }
    }
}
