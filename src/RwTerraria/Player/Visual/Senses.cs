using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 感知类增益与黑蜥细须的画面效果，看的是镜头所在房间里的泰拉玩家。
    internal static class Senses
    {
        private const int GlowPool = 128;
        private static readonly Color Hostile = new Color(1f, 50f / 255f, 50f / 255f), Friendly = new Color(50f / 255f, 1f, 50f / 255f), Sensed = new Color(0.7f, 0.85f, 1f);
        private const float SensedDark = 0.25f;
        private static readonly List<FSprite> Glows = new List<FSprite>();

        internal static PlayerStats Viewer(Room room)
        {
            Player p = TerraPlayers.Local(room);
            return p != null && TerraBody.Of(p) != null ? PlayerStats.Of(p) : null;
        }

        internal static bool Spelunker(Room room) => Viewer(room)?.Flag("findTreasure") ?? false;

        internal static bool NightVision(Room room) => Viewer(room)?.Flag("nightVision") ?? false;

        internal static bool Blind(Room room) => Viewer(room)?.Flag("blind") ?? false;

        private const float BlindDim = 1f - 1f / 1.2f;
        private static FSprite _blindCover;

        internal static Color Treasure(Color c) => new Color(Mathf.Max(c.r, 200f / 255f), Mathf.Max(c.g, 170f / 255f), c.b, c.a);

        internal static void TreasureSparkle(Room room, Vector2 pos)
        {
            if (Random.Range(0, 60) != 0) return;
            Items.TerraDust d = Items.TileFeedback.For(room).NewDustDirect(pos, 16, 16, 204, 0f, 0f, 150, default, 0.3f);
            d.FadeIn = 1f;
            d.Velocity *= 0.1f;
            d.NoLight = true;
        }

        internal static void Enable()
        {
            On.RoomCamera.DrawUpdate += (orig, self, timeStacker, timeSpeed) =>
            {
                orig(self, timeStacker, timeSpeed);
                if (self.cameraNumber != 0) return;
                DrawHunter(self, timeStacker);
                DrawBlind(self);
            };
        }

        private static void DrawHunter(RoomCamera cam, float timeStacker)
        {
            int used = 0;
            Room room = cam.room;
            PlayerStats st = room != null ? Viewer(room) : null;
            bool hunter = st?.Flag("detectCreature") ?? false, whiskers = st != null && st.Flag("lizardWhiskers") && st.Flag("lizardSet");
            if (hunter || whiskers)
            {
                Vector2 camPos = TerraScale.CamPos(cam);
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || c is Player || c.dead || c.room != room || c.inShortcut) continue;
                    if (CreatureHealth.TryGet(c, out CreatureHealth h) && h.LifeMax <= 1) continue;
                    bool sensed = !hunter && TerraLight.Darkness(room, c.mainBodyChunk.pos) >= SensedDark;
                    if (!hunter && !sensed) continue;
                    Color col = sensed ? Sensed : CritterItems.ForCreature(c.Template.type) > 0 ? Friendly : Hostile;
                    foreach (BodyChunk ch in c.bodyChunks)
                    {
                        if (used >= GlowPool) break;
                        FSprite s = Glow(cam, used++);
                        s.SetPosition(Vector2.Lerp(ch.lastPos, ch.pos, timeStacker) - camPos);
                        s.scale = (ch.rad + 8f) * 1.6f / 8f;
                        s.color = col;
                        s.alpha = sensed ? 0.35f : 0.55f;
                        s.isVisible = true;
                    }
                }
            }
            for (int i = used; i < Glows.Count; i++) Glows[i].isVisible = false;
        }

        private static void DrawBlind(RoomCamera cam)
        {
            bool on = cam.room != null && TerraLight.Blind(cam.room);
            if (!on)
            {
                if (_blindCover != null) _blindCover.isVisible = false;
                return;
            }
            if (_blindCover == null || _blindCover.container == null)
            {
                _blindCover = new FSprite("pixel") { color = Color.black, anchorX = 0f, anchorY = 0f };
                cam.ReturnFContainer("Bloom").AddChild(_blindCover);
            }
            _blindCover.isVisible = true;
            _blindCover.alpha = BlindDim;
            _blindCover.scaleX = cam.sSize.x;
            _blindCover.scaleY = cam.sSize.y;
            _blindCover.MoveToFront();
        }

        private static FSprite Glow(RoomCamera cam, int i)
        {
            if (i < Glows.Count && Glows[i].container != null) return Glows[i];
            var s = new FSprite("Futile_White") { shader = cam.game.rainWorld.Shaders["FlatLight"] };
            cam.ReturnFContainer("Foreground").AddChild(s);
            if (i < Glows.Count) Glows[i] = s; else Glows.Add(s);
            return s;
        }
    }
}
