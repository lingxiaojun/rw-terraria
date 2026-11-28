using UnityEngine;

namespace RwTerraria.Core
{
    // 泰拉 → 雨世界的单位换算。1 泰拉格（16px）= 1 小格（10px）；泰拉 60 帧/秒，雨世界 40 tick/秒。
    internal static class TerraScale
    {
        internal const float Px = 0.625f;
        internal const float FramesPerTick = 1.5f;

        internal const int PlayerW = 20, PlayerH = 42;
        internal const float HitboxW = PlayerW * Px, HitboxH = PlayerH * Px;

        internal static Vector2 ToRoom(Vector2 t, float roomH) => new Vector2(t.x * Px, roomH - t.y * Px);
        internal static Vector2 ToTerra(Vector2 r, float roomH) => new Vector2(r.x / Px, (roomH - r.y) / Px);

        // 按精灵层 0–10 的实际变换换算（SBCameraScroll 只缩放这几层）。
        private static readonly Vector2?[] Drawn = new Vector2?[4];

        internal static void Enable()
        {
            On.RoomCamera.SpriteLeaser.Update += (orig, self, timeStacker, rCam, camPos) =>
            {
                orig(self, timeStacker, rCam, camPos);
                if (rCam.cameraNumber < Drawn.Length) Drawn[rCam.cameraNumber] = camPos;
            };
        }

        internal static Vector2 CamPos(RoomCamera cam)
        {
            if (cam.cameraNumber < Drawn.Length && Drawn[cam.cameraNumber] is Vector2 drawn) return drawn;
            Vector2 p = cam.pos;
            return new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y)) + cam.offset + cam.hardLevelGfxOffset;
        }

        internal static Vector2 ToScreen(RoomCamera cam, Vector2 layerPos) => cam.SpriteLayers[0].LocalToStage(layerPos);
        internal static Vector2 RoomToScreen(RoomCamera cam, Vector2 room) => ToScreen(cam, room - CamPos(cam));
        internal static Vector2 ScreenToRoom(RoomCamera cam, Vector2 screen) => cam.SpriteLayers[0].StageToLocal(screen) + CamPos(cam);
        internal static Rect ViewRect(RoomCamera cam)
        {
            Vector2 a = ScreenToRoom(cam, Vector2.zero), b = ScreenToRoom(cam, cam.sSize);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        internal static float Zoom(RoomCamera cam) => cam.SpriteLayers[0].scaleX;
    }
}
