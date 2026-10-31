using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal sealed class TerraPlayerVisual : CosmeticSprite
    {
        internal const int GroupBack = 0, GroupFront = 1, GroupCount = 2;
        // 精灵顺序：残影（每个依次为坐骑后两层、身体、坐骑前两层）、坐骑后两层、后组画布（手持物品之下）、手持物品、手持物品发光层、刺击弹幕、
        // 前组画布（前臂）、身体发光画布、坐骑前两层
        private const int GhostCount = 28, GhostStride = 5, GhostBody = 2, Base = GhostCount * GhostStride,
            SpriteMountBack = Base, SpriteHeld = Base + 3, SpriteGlow = Base + 4, SpriteStab = Base + 5,
            SpriteBodyGlow = Base + 7, SpriteMountFront = Base + 8, SpriteCount = Base + 10;
        // 持枪类贴图左缘在握点前方的距离（泰拉 px）
        private const float HoldoutX = 10f;
        private static int SpriteOf(int group) => Base + (group == GroupBack ? 2 : 6);
        private static int GhostMountSprite(int ghost, int layer) => ghost * GhostStride + (layer < 2 ? layer : layer + 1);
        private static int MainMountSprite(int layer) => layer < 2 ? SpriteMountBack + layer : SpriteMountFront + layer - 2;

        internal readonly global::Player Owner;
        internal TerraAppearance Appearance => Online.OnlineModule.LookOf(Owner) ?? Saves.CharacterStore.Current.Look;
        internal readonly TerraFrames Frames = new TerraFrames();
        internal readonly List<TerraLayer>[] Layers = { new List<TerraLayer>(), new List<TerraLayer>() };
        private readonly TerraCanvas[] _canvas = new TerraCanvas[GroupCount];
        internal readonly EquipVisuals Equip = new EquipVisuals();
        private readonly List<TerraLayer> _allLayers = new List<TerraLayer>();
        private TerraCanvas _shadowCanvas, _glowCanvas;
        private bool _hasGlow;
        private float _brightness = 1f;

        private float _shade = -1f;
        private float _stepLast, _step;
        private int _immuneAlpha, _immuneDir;
        private float _frameAcc;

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
            _stepLast = _step;
            _step = s.StepOffsetY;
            UpdateLie(s);
            PlayerHealth health = PlayerHealth.For(Owner);
            UpdateImmunity(health.Immune > 0 && !health.ImmuneNoBlink);
            Frames.Update(s);
            Items.PlayerInventory inv = Items.PlayerInventory.For(Owner);
            var armor = new ArmorLook
            {
                Head = Mathf.Max(0, inv.Armor[0]?.Def?.HeadSlot ?? 0),
                Body = Mathf.Max(0, inv.Armor[1]?.Def?.BodySlot ?? 0),
                Legs = Mathf.Max(0, inv.Armor[2]?.Def?.LegSlot ?? 0),
                Mask = inv.Armor[0]?.Type == Items.RwItems.VultureMask ? HeldRwObject.WornMask(Owner) : null,
            };
            PlayerStats st = PlayerStats.Of(Owner);
            if (st.Flag("wereWolf")) armor = new ArmorLook { Head = 38, Body = 21, Legs = 20 };
            if (st.Merman) armor = new ArmorLook { Head = 39, Body = 22, Legs = 21 };
            armor = armor.Matched(Appearance.Male);
            AccessoryLook acc = AccessoryLook.From(Owner, armor, s.BackArm.Enabled, s.UseItemType != 0 ? s.UseItemType : inv.Held?.Type ?? 0);
            Equip.Update(Owner, s, armor, !Owner.inShortcut && Owner.graphicsModule != null && !Owner.dead && !health.Dead);
            ArmorFx fx = Equip.Fx(armor, acc, _brightness, (255 - _immuneAlpha) / 255f);
            TerraBodyLayers.Build(Appearance, Frames, armor, acc, fx, _immuneAlpha, Layers[GroupBack], Layers[GroupFront]);
            _allLayers.Clear();
            _allLayers.AddRange(Layers[GroupBack]);
            _allLayers.AddRange(Layers[GroupFront]);
            _hasGlow = _allLayers.Exists(l => l.Kind == TerraLayer.Kinds.Glow);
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
            sLeaser.sprites = new FSprite[SpriteCount];
            for (int g = 0; g < GroupCount; g++)
            {
                _canvas[g] = _canvas[g] ?? new TerraCanvas();
                sLeaser.sprites[SpriteOf(g)] = new FSprite(_canvas[g].ElementName) { anchorX = 0f, anchorY = 0f, scaleY = TerraScale.Px };
            }
            _shadowCanvas = _shadowCanvas ?? new TerraCanvas(TerraCanvas.Mode.Shadow);
            _glowCanvas = _glowCanvas ?? new TerraCanvas(TerraCanvas.Mode.Glow);
            for (int i = 0; i < GhostCount; i++)
            {
                sLeaser.sprites[i * GhostStride + GhostBody] = new FSprite(_shadowCanvas.ElementName) { anchorX = 0f, anchorY = 0f, isVisible = false };
                for (int k = 0; k < 4; k++) sLeaser.sprites[GhostMountSprite(i, k)] = new FSprite("pixel") { isVisible = false };
            }
            sLeaser.sprites[SpriteBodyGlow] = new FSprite(_glowCanvas.ElementName) { anchorX = 0f, anchorY = 0f, isVisible = false, shader = rCam.game.rainWorld.Shaders["BasicAdditive"] };
            sLeaser.sprites[SpriteHeld] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            sLeaser.sprites[SpriteGlow] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            sLeaser.sprites[SpriteStab] = new FSprite("pixel") { isVisible = false };
            for (int k = 0; k < 2; k++)
            {
                sLeaser.sprites[SpriteMountBack + k] = new FSprite("pixel") { isVisible = false };
                sLeaser.sprites[SpriteMountFront + k] = new FSprite("pixel") { isVisible = false };
            }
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
                if (slatedForDeletetion) UnloadCanvases();
                return;
            }
            TerraPlayerState s = TerraPlayerState.For(Owner);
            bool visible = !Owner.inShortcut && Owner.graphicsModule != null && !Owner.dead && !PlayerHealth.For(Owner).Dead;
            bool body = visible && (s.Crawling || !(s.MountType >= 0 && (MountDef.Get(s.MountType)?.HidesPlayer ?? false)));
            Vector2 boxFeet = Vector2.Lerp(s.LastFeet, s.Feet, timeStacker) + new Vector2(0f, Mathf.Lerp(_stepLast, _step, timeStacker));
            Vector2 feet = boxFeet + new Vector2(0f, s.MountOffset * TerraScale.Px);
            Color tint = Lighting(rCam, feet + new Vector2(0f, s.BodyH * 0.5f));
            _brightness = (tint.r + tint.g + tint.b) / 3f;
            Color bodyTint = Equip.BuffFullBright ? Color.white : tint * Equip.BuffTint;
            float concealment = PlayerConcealment.Opacity(Owner);
            bodyTint.a *= concealment;
            Vector2 mountLift = new Vector2(0f, s.MountOffset * TerraScale.Px);
            feet -= camPos;
            boxFeet -= camPos;
            float mountAlpha = (255 - _immuneAlpha) / 255f;
            for (int k = 0; k < 4; k++) DrawMount(sLeaser.sprites[MainMountSprite(k)], k, s, boxFeet, visible && !s.Crawling, tint, mountAlpha);
            float lie = Mathf.Lerp(_lastLie, _lie, timeStacker);
            bool lyingFlip = _turn > TurnTicks / 2 ? !_lyingFlip : _lyingFlip;
            float squash = _turn > 0 ? Mathf.Abs(_turn - TurnTicks / 2) / (TurnTicks / 2f) : 1f;

            bool flip = s.Direction < 0;
            bool upside = s.GravDir < 0;
            float mid = feet.y + TerraScale.HitboxH * 0.5f;
            for (int g = 0; g < GroupCount; g++)
            {
                _canvas[g].Compose(Layers[g]);
                FSprite sp = sLeaser.sprites[SpriteOf(g)];
                sp.isVisible = body;
                if (lie > 0f) PlaceLying(sp, boxFeet, lyingFlip, lie, squash);
                else PlaceCanvas(sp, feet, flip, upside);
                sp.color = bodyTint;
            }
            bool ghosts = visible && Equip.Ghosts.Count > 0;
            if (ghosts) _shadowCanvas.Compose(_allLayers);
            for (int i = 0; i < GhostCount; i++)
            {
                FSprite sp = sLeaser.sprites[i * GhostStride + GhostBody];
                bool on = ghosts && i < Equip.Ghosts.Count;
                sp.isVisible = on && body;
                EquipVisuals.Ghost gh = on ? Equip.Ghosts[i] : default;
                Vector2 ghostBox = gh.Absolute ? gh.Pos - camPos : boxFeet + gh.Pos;
                for (int k = 0; k < 4; k++) DrawMount(sLeaser.sprites[GhostMountSprite(i, k)], k, s, ghostBox, on, tint, gh.Alpha * mountAlpha);
                if (!sp.isVisible) continue;
                if (lie > 0f) PlaceLying(sp, ghostBox, lyingFlip, lie, squash);
                else PlaceCanvas(sp, ghostBox + mountLift, flip, upside);
                sp.color = new Color(bodyTint.r, bodyTint.g, bodyTint.b, gh.Alpha * concealment);
            }
            FSprite glow = sLeaser.sprites[SpriteBodyGlow];
            glow.isVisible = body && _hasGlow;
            glow.alpha = concealment;
            if (glow.isVisible)
            {
                _glowCanvas.Compose(_allLayers);
                if (lie > 0f) PlaceLying(glow, boxFeet, lyingFlip, lie, squash);
                else PlaceCanvas(glow, feet, flip, upside);
            }
            DrawHeld(sLeaser.sprites[SpriteHeld], sLeaser.sprites[SpriteStab], s, feet, body, tint);
            DrawGlow(sLeaser.sprites[SpriteGlow], sLeaser.sprites[SpriteHeld], s);
            if (upside)
                foreach (FSprite sp in new[] { sLeaser.sprites[SpriteHeld], sLeaser.sprites[SpriteGlow], sLeaser.sprites[SpriteStab] })
                {
                    sp.y = 2f * mid - sp.y;
                    sp.scaleY = -sp.scaleY;
                    sp.rotation = -sp.rotation;
                }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        // 匍匐时绕身体中心转平（头朝前、面朝下）；站着朝矮洞口走时提前前倾；躺着掉头时沿身长压扁再翻过去
        private const float LeanReach = 16f, LyingCenterY = (TerraScale.PlayerH / 2f + MountDef.CrawlBodyOffset) * TerraScale.Px;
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
            if (!s.Grounded || s.MountType >= 0 || s.GravDir < 0 || s.Vel.x * s.Direction <= 0.1f) return 0f;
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

        /// <summary>帧水平居中，帧底边比脚低 4 泰拉 px；画布在帧外留边；重力反转时绕碰撞箱中线上下翻。</summary>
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

        /// <summary>
        /// 第 layer 层：贴图按帧竖排，每帧底部 2 px 不画；帧中心对准碰撞箱中心加 (xOffset × 朝向, yOffset)，随玩家朝向翻转。
        /// </summary>
        private static void DrawMount(FSprite sp, int layer, TerraPlayerState s, Vector2 boxFeet, bool visible, Color tint, float alpha)
        {
            MountDef d = s.MountType >= 0 ? MountDef.Get(s.MountType) : null;
            string tex = visible ? d?.Textures[layer] : null;
            Vector2 size = tex != null ? Textures.Size(tex) : Vector2.zero;
            int frameH = tex != null && d.TotalFrames > 0 ? (int)size.y / d.TotalFrames : 0;
            string el = frameH > 2 ? Textures.Element(tex, new RectInt(0, frameH * d.DrawFrame(layer, s.MountFrame, s.MountFrameExtra), (int)size.x, frameH - 2)) : null;
            sp.isVisible = el != null;
            if (!sp.isVisible) return;
            sp.element = Futile.atlasManager.GetElementWithName(el);
            sp.anchorX = 0.5f;
            sp.anchorY = (frameH - 2 - frameH / 2f) / (frameH - 2);
            sp.scaleX = (s.Direction < 0 ? -1f : 1f) * TerraScale.Px;
            sp.scaleY = TerraScale.Px;
            sp.x = Mathf.Round(boxFeet.x + d.XOffset * s.Direction * TerraScale.Px);
            sp.y = Mathf.Round(boxFeet.y + (s.Height * 0.5f - d.YOffset) * TerraScale.Px);
            sp.color = tint;
            sp.alpha = alpha;
        }

        /// <summary>手持物品与刺击弹幕不参与无敌闪烁；泰拉与 Futile 旋转都以屏幕顺时针为正。</summary>
        private void DrawHeld(FSprite held, FSprite stab, TerraPlayerState s, Vector2 feet, bool visible, Color tint)
        {
            VanillaDataSys.ItemDef def = VanillaDataSys.ItemDef.Get(s.UseItemType);
            string el = def != null && !def.NoUseGraphic && s.ItemAnimation > 0 ? Textures.Element(def.Texture) : null;
            held.isVisible = visible && el != null;
            Vector2 topLeft = feet + new Vector2(-TerraScale.HitboxW * 0.5f, TerraScale.HitboxH);
            if (held.isVisible)
            {
                held.element = Futile.atlasManager.GetElementWithName(el);
                Vector2 size = Textures.Size(def.Texture);
                float dy = 0f;
                if (s.UseStyle == 5)
                {
                    held.anchorX = -HoldoutX / size.x;
                    held.anchorY = 0.5f;
                    dy = Mathf.Floor(size.y / 2f);
                }
                else held.anchorX = held.anchorY = 0f;
                float scale = PlayerSys.PlayerStats.Of(Owner).ItemScale(def);
                held.scaleX = (s.Direction < 0 ? -1f : 1f) * scale * TerraScale.Px;
                held.scaleY = scale * TerraScale.Px;
                held.x = topLeft.x + s.ItemLocation.x * TerraScale.Px;
                held.y = topLeft.y - (s.ItemLocation.y + dy) * TerraScale.Px;
                held.rotation = s.ItemRotation * Mathf.Rad2Deg;
                held.color = tint;
            }
            string sel = s.StabType != 0 ? Textures.Element("Images/Projectile_" + s.StabType) : null;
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

        /// <summary>泰拉贴图满亮度，按房间暗度与背后关卡图阴影向调色板黑色压暗。</summary>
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

        private void UnloadCanvases()
        {
            for (int g = 0; g < GroupCount; g++)
            {
                _canvas[g]?.Unload();
                _canvas[g] = null;
            }
            _shadowCanvas?.Unload();
            _glowCanvas?.Unload();
            _shadowCanvas = _glowCanvas = null;
        }
    }
}
