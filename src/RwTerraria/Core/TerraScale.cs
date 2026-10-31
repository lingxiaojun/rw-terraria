using UnityEngine;

namespace RwTerraria.Core
{
    // 泰拉 → 雨世界的单位换算。1 泰拉格（16px）= 1 小格（10px）；泰拉 60 帧/秒，雨世界 40 tick/秒。
    internal static class TerraScale
    {
        internal const float Px = 0.625f;
        internal const float FramesPerTick = 1.5f;

        // 泰拉玩家碰撞箱（泰拉 px）
        internal const int PlayerW = 20, PlayerH = 42;
        internal const float HitboxW = PlayerW * Px, HitboxH = PlayerH * Px;

        // 泰拉 px（y 向下）与房间 px（y 向上）互换
        internal static Vector2 ToRoom(Vector2 t, float roomH) => new Vector2(t.x * Px, roomH - t.y * Px);
        internal static Vector2 ToTerra(Vector2 r, float roomH) => new Vector2(r.x / Px, (roomH - r.y) / Px);

        // 房间坐标 ↔ 屏幕坐标（y 向上，即 HUD、Bloom 层的坐标）。镜头缩放（SBCameraScroll）只变换精灵层 0–10，所以按精灵层的实际变换换算；不缩放时就是减去镜头位置。
        internal static Vector2 CamPos(RoomCamera cam, float timeStacker)
        {
            Vector2 p = Vector2.Lerp(cam.lastPos, cam.pos, timeStacker);
            return new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y)) + cam.offset + cam.hardLevelGfxOffset;
        }

        /// <summary>精灵层坐标（房间坐标减镜头位置，即 DrawSprites 里的 pos - camPos）→ 屏幕坐标。</summary>
        internal static Vector2 ToScreen(RoomCamera cam, Vector2 layerPos) => cam.SpriteLayers[0].LocalToStage(layerPos);
        internal static Vector2 RoomToScreen(RoomCamera cam, Vector2 room, float timeStacker) => ToScreen(cam, room - CamPos(cam, timeStacker));
        internal static Vector2 ScreenToRoom(RoomCamera cam, Vector2 screen, float timeStacker) => cam.SpriteLayers[0].StageToLocal(screen) + CamPos(cam, timeStacker);
        /// <summary>镜头此刻看得到的房间范围。</summary>
        internal static Rect ViewRect(RoomCamera cam, float timeStacker)
        {
            Vector2 a = ScreenToRoom(cam, Vector2.zero, timeStacker), b = ScreenToRoom(cam, cam.sSize, timeStacker);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>房间里的长度到屏幕上的倍数。</summary>
        internal static float Zoom(RoomCamera cam) => cam.SpriteLayers[0].scaleX;
    }
}
