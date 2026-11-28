using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    [BossBehavior("moon_lord")]
    internal sealed class MoonLordBoss : Boss
    {
        private bool _forced;
        private LightSource _light;
        private Room _waitRoom;
        private int _wait;

        internal override string Move
        {
            get
            {
                if (!(Body is TerraCreature n)) return null;
                if (n.LocalAi[3] == 0f) return "intro";
                switch ((int)n.AiState[0])
                {
                    case -2: return "teleport";
                    case -1: return "intro";
                    case 0: return "shielded";
                    case 1: return "exposed";
                    case 2: return "dying";
                }
                return n.AiState[0].ToString();
            }
        }

        // 画面扭曲按 60 帧/秒的拍数算。
        internal override void IdleUpdate(Player player)
        {
            Room room = player.room;
            RiftSpace.Ensure(room);
            if (_waitRoom != room)
            {
                _waitRoom = room;
                _wait = 0;
                UI.TerraChat.Add(VanillaDataSys.TerraLang.Get("LegacyMisc.52"), new Color32(50, 255, 130, 255));
            }
            bool again = Progression.Story.Get("moon_lord_seen", room.game);
            int total = Mathf.Max(1, Mathf.RoundToInt(ContentDb.Float(Def.Raw, again ? "delayAgain" : "delay", again ? 15f : 60f) * 40f));
            float left = (total - ++_wait) * 1.5f, max = total * 1.5f;
            RiftSpace s = RiftSpace.In(room);
            if (s != null) s.Shake = again && left / 120f > Mathf.PI ? 0f : Mathf.Clamp01(Mathf.Sin(left / 60f * 0.5f) * 2f) * (0.75f - 0.5f * left / max);
            if (!_forced && _wait < total) return;
            _forced = false;
            _waitRoom = null;
            Progression.Story.Set("moon_lord_seen", true, room.game);
            Trigger();
        }

        internal override void TesterRestart(RainWorldGame game) => _forced = true;

        internal override void Defeated()
        {
            RiftSpace.In(Room)?.Collapse();
        }

        internal override Creature Spawn(Room room)
        {
            float roomH = FineGrid.For(room).Height * 10f;
            Rect area = Area(room, roomH);
            TerraSpec spec = Def.MonsterDef?.Body?.Terra;
            int w = spec?.Width ?? 46, h = spec?.Height ?? 66;
            Player p = PlayerSys.TerraPlayers.Nearest(room, TerraScale.ToRoom(area.center, roomH));
            RiftSpace space = RiftSpace.In(room);
            Vector2 c = space != null ? TerraScale.ToTerra(space.Entry, roomH)
                : p != null ? PlayerSys.PlayerBody.For(p).Center - new Vector2(0f, 150f + h / 2f) : area.center;
            c = Open(room, area, Clamp(area, c), w, h);
            AbstractCreature ac = Monsters.Create(Def.Id, room.world, room.GetWorldCoordinate(TerraScale.ToRoom(c, roomH)), room.game.GetNewID());
            if (ac == null) return null;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            if (!(ac.realizedCreature is TerraCreature n)) return ac.realizedCreature;
            n.PlaceAt(c - new Vector2(w, h) * 0.5f);
            MoonLordParts.SetArea(n, area);
            MoonLordView.For(room);
            Note($"appears at {room.GetTilePosition(TerraScale.ToRoom(c, roomH))}, area {area}");
            return n;
        }

        private static Vector2 Clamp(Rect r, Vector2 c) => new Vector2(Mathf.Clamp(c.x, r.xMin, r.xMax), Mathf.Clamp(c.y, r.yMin, r.yMax));

        private static Vector2 Open(Room room, Rect area, Vector2 c, int w, int h)
        {
            var t = new PlayerSys.TerraTiles(FineGrid.For(room));
            for (int r = 0; r <= 640; r += 16)
                for (int a = 0; a < (r == 0 ? 1 : 16); a++)
                {
                    float ang = -Mathf.PI / 2f + (a + 1) / 2 * (a % 2 == 0 ? 1 : -1) * Mathf.PI / 8f;
                    Vector2 q = Clamp(area, c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r);
                    if (!PlayerSys.TerraCollision.SolidCollision(t, q - new Vector2(w, h) * 0.5f, w, h)) return q;
                }
            return c;
        }

        private Rect Area(Room room, float roomH)
        {
            int[] b = ContentDb.Ints(ContentDb.Obj(Def.Raw, "arena"), "bounds");
            if (b.Length != 4) return new Rect(0f, 0f, room.PixelWidth / TerraScale.Px, roomH / TerraScale.Px);
            Vector2 lo = TerraScale.ToTerra(new Vector2(b[0] * 20f + 10f, b[3] * 20f + 10f), roomH), hi = TerraScale.ToTerra(new Vector2(b[2] * 20f + 10f, b[1] * 20f + 10f), roomH);
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        internal override void FightUpdate(Player player)
        {
            // 心脏的血量下限由 AI 管（死亡演出结束前打不死），这里在框架清零后补回。
            CreatureHealth h = Health;
            if (h != null && Body is TerraCreature n) h.LifeFloor = n.AiState[0] == Ai077MoonLordCore.Dying && n.AiState[1] >= Ai077MoonLordCore.FadeTicks ? 0 : 1;
            Light(player);
        }

        private void Light(Player player)
        {
            float k = ContentDb.Float(Def.Raw, "light", 0f);
            if (k <= 0f || player?.room == null) return;
            if (_light == null || _light.slatedForDeletetion || _light.room != player.room)
            {
                _light = new LightSource(player.mainBodyChunk.pos, false, new Color(0.75f, 0.95f, 0.9f), player) { requireUpKeep = true };
                player.room.AddObject(_light);
            }
            _light.stayAlive = true;
            _light.setPos = player.mainBodyChunk.pos;
            _light.setRad = 900f;
            _light.setAlpha = k;
        }

        internal override void Mirror(Room room) => MoonLordView.For(room);

        internal override bool BarLife(out int life, out int max)
        {
            life = max = 0;
            if (!(Body is TerraCreature core)) return false;
            var parts = new List<TerraCreature> { core, MoonLordParts.HeadOf(core), MoonLordParts.HandOf(core, 0), MoonLordParts.HandOf(core, 1) };
            // 部件生成前不显示，免得血条只算心脏。
            if (parts.Contains(null)) return false;
            foreach (TerraCreature p in parts)
            {
                CreatureHealth h = CreatureHealth.For(p);
                max += h.LifeMax;
                bool bad = p == core ? core.AiState[0] == Ai077MoonLordCore.Dying : p.AiState[0] < 0f;
                if (!bad) life += h.Life;
            }
            return true;
        }

        internal override bool ForceMove(string key, Player player)
        {
            if (!(Body is TerraCreature core)) return false;
            TerraCreature head = MoonLordParts.HeadOf(core);
            switch (key)
            {
                case "expose":
                    foreach (TerraCreature p in new[] { head, MoonLordParts.HandOf(core, 0), MoonLordParts.HandOf(core, 1) })
                        if (p != null && p.AiState[0] != -2f) CreatureHealth.For(p).Life = 1;
                    return true;
                case "kill":
                    if (core.AiState[0] < 0f) return false;
                    CreatureHealth.For(core).Life = 1;
                    core.AiState[0] = 1f;
                    return true;
                case "deathray":
                    if (head == null || head.AiState[0] < 0f) return false;
                    head.AiState[1] = 180 + 30 + 435 + 180;
                    return true;
                case "leech":
                    if (head == null || head.AiState[0] < 0f) return false;
                    head.AiState[1] = 180 + 30;
                    return true;
            }
            return false;
        }

        internal override void Despawn()
        {
            if (Body?.room != null) MoonLordParts.KillShots(Body.room);
            base.Despawn();
        }
    }
}
