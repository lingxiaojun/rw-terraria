using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using SBCameraScroll;
using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    // 裂隙空间的横向回环：玩家走出中段时房内物体连同镜头平移一个周期，家具复制到各周期。
    internal static class RiftLoop
    {
        private static bool _mirroring;

        internal static void Enable() => Stations.Edited += Mirror;

        internal static bool Of(Room room, out float margin, out float period)
        {
            margin = period = 0f;
            if (!RiftSpace.IsRiftRoom(room)) return false;
            int[] l = ContentDb.Ints(ContentDb.Obj(BossDirector.Get("moon_lord").Def.Raw, "arena"), "loop");
            if (l.Length != 2) return false;
            margin = l[0] * 20f;
            period = l[1] * 20f;
            return true;
        }

        internal static void Update(Room room, RiftSpace space)
        {
            if (!Of(room, out float m, out float period)) return;
            Player p = TerraPlayers.Local(room);
            if (p == null || p.inShortcut) return;
            float x = p.mainBodyChunk.pos.x;
            if (x < m) Shift(room, period, space);
            else if (x > m + period) Shift(room, -period, space);
        }

        private static void Shift(Room room, float dx, RiftSpace space)
        {
            var v = new Vector2(dx, 0f);
            foreach (UpdatableAndDeletable u in room.updateList)
                switch (u)
                {
                    case PhysicalObject o: Move(o, v); break;
                    case WorldItem w: w.Shift(dx); break;
                    case ThrownObject t: t.Shift(dx); break;
                    case TerraGore g: g.Shift(dx); break;
                    case TileFeedback f: f.Shift(dx); break;
                    case KingTuskView k: k.Shift(dx); break;
                    case MirosBeakView b: b.Shift(dx); break;
                    case DamageNumber _:
                    case PopupText _:
                        var c = (CosmeticSprite)u;
                        c.pos += v;
                        c.lastPos += v;
                        break;
                }
            var tv = new Vector2(dx / TerraScale.Px, 0f);
            foreach (AbstractCreature ac in room.game.Players)
            {
                if (!(ac.realizedCreature is Player pl) || pl.room != room || !ProjectileHost.TryGet(pl, out ProjectileHost host)) continue;
                foreach (Proj pr in host.All)
                {
                    pr.Position += tv;
                    pr.OldPosition += tv;
                    for (int i = 0; i < pr.OldPos.Length; i++)
                        if (pr.OldPos[i] != Vector2.zero) pr.OldPos[i] += tv;
                }
            }
            TrackedSoundPlayer.Shift(room, dx);
            foreach (RoomCamera cam in room.game.cameras)
            {
                if (cam.room != room) continue;
                cam.pos += v;
                cam.lastPos += v;
                RoomCameraMod.RoomCameraFields f = cam.GetFields();
                f.on_screen_position += v;
                f.last_on_screen_position += v;
                if (f.type_camera is VanillaTypeCamera vc)
                {
                    vc.seek_position += v;
                    vc.vanilla_type_position += v;
                }
            }
            space.Wrap -= dx;
            AutoTest.Runner.Trace($"rift loop: shifted room by {dx}");
        }

        private static void Move(PhysicalObject o, Vector2 v)
        {
            foreach (BodyChunk ch in o.bodyChunks)
            {
                ch.pos += v;
                ch.lastPos += v;
                ch.lastLastPos += v;
                if (ch.setPos.HasValue) ch.setPos += v;
            }
            if (o.graphicsModule != null)
            {
                if (o.graphicsModule.bodyParts != null)
                    foreach (BodyPart b in o.graphicsModule.bodyParts)
                    {
                        b.pos += v;
                        b.lastPos += v;
                    }
                if (o.graphicsModule is PlayerGraphics pg)
                    for (int i = 0; i < pg.drawPositions.GetLength(0); i++)
                        for (int k = 0; k < pg.drawPositions.GetLength(1); k++) pg.drawPositions[i, k] += v;
            }
            if (o is TerraCreature n) n.Shift(v.x);
            if (o is Player p)
            {
                TerraBody.Of(p)?.Shift(v.x);
                PlayerBody.For(p).TopLeft += new Vector2(v.x / TerraScale.Px, 0f);
                TerraPlayerState s = TerraPlayerState.For(p);
                s.Feet += v;
                s.LastFeet += v;
                VisualModule.For(p)?.Equip.Shift(v.x);
            }
        }

        // 放不下的位置不复制，免得复制品失去支撑被拆时连带删掉原件。
        private static void Mirror(Room room, Items.PlacedObject o, bool placed)
        {
            if (_mirroring || !Of(room, out _, out float period)) return;
            FurnitureGrid f = FurnitureGrid.For(WorldSys.FineGrid.For(room));
            int step = Mathf.RoundToInt(period / 10f), width = f.Grid.Width;
            _mirroring = true;
            try
            {
                for (int x = o.X % step; x + o.W <= width; x += step)
                {
                    if (x == o.X) continue;
                    Items.PlacedObject there = Stations.At(room, x, o.Y);
                    if (placed && there == null && f.Fits(o, x, o.Y)) Stations.Restore(room, o.Item, x, o.Y, o.FrameX, o.FrameY, 0);
                    else if (!placed && there != null && there.X == x && there.Y == o.Y && there.Item == o.Item) Stations.Remove(room, there);
                    else continue;
                    AutoTest.Runner.Trace($"rift loop: {(placed ? "copied" : "removed copy of")} furniture {o.Item} at ({x},{o.Y})");
                }
            }
            finally { _mirroring = false; }
        }
    }
}
