using System.Reflection;
using RWCustom;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.HiVulture
{
    // 秃鹫类身体上的招式宿主：雨世界骨架照常运行，只接管 AI 目的地、翅膀与獠牙。
    internal sealed class VultureHost : MoveBehavior
    {
        internal Vector2? Dest;
        internal bool? Air;
        internal TuskShot Tusks;
        internal Vector2? TuskAimAt;
        /// <summary>雨世界獠牙射程是静态值，只对本体獠牙临时替换；0 用原值。</summary>
        internal float TuskRange;
        internal float LaserWidth;
        internal bool LaserFlash;
        internal System.Action AfterBody;

        internal Vulture V => Body as Vulture;

        internal override CreatureAttack OnGrab(Creature attacker, Player p) => CreatureAttack.Of(attacker, State == "tuskBite" ? "peck" : "bite", p);

        private static readonly MethodInfo TakeOffMethod = typeof(Vulture).GetMethod("TakeOff", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static void Enable()
        {
            On.Vulture.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Of(self)?.AfterBody?.Invoke();
            };
            On.VultureAI.Update += (orig, self) =>
            {
                VultureHost h = Of(self.vulture);
                if (h != null)
                {
                    self.timeInRoom = 0;
                    self.disencouraged = 0f;
                }
                orig(self);
                if (h?.Dest != null && self.vulture?.room != null)
                {
                    self.behavior = VultureAI.Behavior.Hunt;
                    self.creature.abstractAI.SetDestination(self.vulture.room.GetWorldCoordinate(h.Dest.Value));
                }
            };
            On.Vulture.Snap += (orig, self, at) =>
            {
                if (Of(self) != null) return;
                orig(self, at);
            };
            On.VultureTentacle.SwitchMode += (orig, self, mode) =>
            {
                VultureHost h = Of(self.vulture);
                if (h?.Air != null && (mode == VultureTentacle.Mode.Fly) != h.Air.Value) return;
                orig(self, mode);
            };
            // 雨世界獠牙射程与线长是静态值、出膛 10 帧即到线尾，所以临时换成本体射程并延长出膛。
            On.KingTusks.Tusk.Update += (orig, self) =>
            {
                VultureHost h = Of(self.vulture);
                if (h == null || h.TuskRange <= 0f) { orig(self); return; }
                if (self.mode == KingTusks.Tusk.Mode.ShootingOut && self.modeCounter >= 9 && Vector2.Distance(self.head.pos, self.chunkPoints[0, 0]) < h.TuskRange - 40f)
                    self.modeCounter = 9;
                using (h.WideTusks()) orig(self);
            };
            // Boss 獠牙对玩家的命中由招式判
            On.KingTusks.Tusk.HitThisObject += (orig, self, obj) =>
                !(Of(self.vulture) != null && (obj is Player || obj is Creature bc && PlayerSys.Riding.FriendOfAnyPlayer(bc)))
                && !(PlayerSys.Followers.Leader(self.vulture) != null && obj is Creature fc && Projectiles.Targeting.IsFriendly(fc)) && orig(self, obj);
            On.KingTusks.Tusk.AimDir += (orig, self, timeStacker) =>
            {
                VultureHost h = Of(self.vulture);
                return h?.TuskAimAt != null ? (h.TuskAimAt.Value - self.chunkPoints[0, 0]).normalized : orig(self, timeStacker);
            };
            On.KingTusks.Tusk.DrawSprites += (orig, self, vg, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, vg, sLeaser, rCam, timeStacker, camPos);
                VultureHost h = Of(self.vulture);
                if (h != null && h.LaserWidth > 0f && h.Tusks != null && sLeaser.sprites[self.LaserSprite(vg)] is CustomFSprite s && s.isVisible) h.DrawLaser(s, vg);
            };
            On.KingTusks.Update += (orig, self) =>
            {
                VultureHost h = Of(self.vulture);
                if (h != null) self.noShootDelay = Mathf.Max(self.noShootDelay, 40);
                orig(self);
                if (h != null) h.Tusks?.AfterTusks(self);
            };
        }

        internal static VultureHost Of(Vulture v) => v == null ? null : CreatureBehaviors.Get(v) as VultureHost;

        private sealed class TuskStatics : System.IDisposable
        {
            private readonly float _range, _wire;

            internal TuskStatics(float range)
            {
                _range = KingTusks.Tusk.shootRange;
                _wire = KingTusks.Tusk.maxWireLength;
                KingTusks.Tusk.shootRange = range;
                KingTusks.Tusk.maxWireLength = range * _wire / _range;
            }

            public void Dispose()
            {
                KingTusks.Tusk.shootRange = _range;
                KingTusks.Tusk.maxWireLength = _wire;
            }
        }

        internal System.IDisposable WideTusks() => TuskRange > 0f ? new TuskStatics(TuskRange) : null;

        internal float WireLength => TuskRange > 0f ? TuskRange * KingTusks.Tusk.maxWireLength / KingTusks.Tusk.shootRange : KingTusks.Tusk.maxWireLength;

        private void DrawLaser(CustomFSprite s, VultureGraphics vg)
        {
            Vector2 a = (s.vertices[0] + s.vertices[1]) * 0.5f, b = (s.vertices[2] + s.vertices[3]) * 0.5f, d = (b - a).normalized, n = new Vector2(-d.y, d.x) * (LaserWidth * 0.5f);
            s.MoveVertice(0, a + n);
            s.MoveVertice(1, a - n);
            s.MoveVertice(2, b - n);
            s.MoveVertice(3, b + n);
            Color c = Custom.HSL2RGB(vg.ColorB.hue, 1f, 0.55f);
            if (LaserFlash) c = (V.room.game.clock / 3) % 2 == 0 ? Color.white : c;
            s.alpha = 1f;
            for (int i = 0; i < 4; i++) s.verticeColors[i] = new Color(c.r, c.g, c.b, i < 2 ? 1f : 0.85f);
        }

        internal void HoldModes()
        {
            Vulture v = V;
            v.dontSwitchModesCounter = Mathf.Max(v.dontSwitchModesCounter, 20);
            float top = v.room.PixelHeight - 40f;
            foreach (BodyChunk c in v.bodyChunks)
                if (c.pos.y > top) { c.pos.y = top; c.vel.y = Mathf.Min(0f, c.vel.y); }
        }

        internal bool Airborne => V.AirBorne;

        internal void TakeOff()
        {
            Air = true;
            TakeOffMethod.Invoke(V, null);
        }

        internal void Land(int brake)
        {
            Air = false;
            foreach (VultureTentacle t in V.tentacles) t.SwitchMode(VultureTentacle.Mode.Climb);
            V.AirBrake(brake);
        }

        internal void Jets(int frames)
        {
            foreach (Vulture.VultureThruster t in V.thrusters)
                t?.Activate(frames);
        }

        private float[] _jetRest;

        /// <summary>雨世界喷口角度是相对身体轴（尾 → 头）的偏角，exhaust 是世界方向。</summary>
        internal void AimJets(Vector2 exhaust)
        {
            Vulture.VultureThruster[] ts = V.thrusters;
            if (_jetRest == null) _jetRest = new[] { ts[0].angle, ts[1].angle };
            float axis = Custom.AimFromOneVectorToAnother(V.bodyChunks[1].pos, V.bodyChunks[0].pos), want = Custom.VecToDeg(exhaust);
            ts[0].angle = Mathf.DeltaAngle(axis, want) + 6f;
            ts[1].angle = Mathf.DeltaAngle(axis, want) - 6f;
        }

        internal void ResetJets()
        {
            if (_jetRest == null) return;
            V.thrusters[0].angle = _jetRest[0];
            V.thrusters[1].angle = _jetRest[1];
        }

        internal void Push(Vector2 dv)
        {
            for (int i = 0; i < 4; i++) V.bodyChunks[i].vel += dv;
        }

        internal Vector2 NeckBase => V.bodyChunks[0].pos;

        internal BodyChunk Head => V.bodyChunks[4];

        internal float NeckLength => V.neck.idealLength;

        // 雨世界 Pull 连接缩着时为 70/75，啄时放长到伸展上限。
        private float[] _pullRest;

        internal void SetReach(float reach)
        {
            PhysicalObject.BodyChunkConnection[] cs = V.bodyChunkConnections;
            if (_pullRest == null) _pullRest = new[] { cs[6].distance, cs.Length > 7 ? cs[7].distance : 0f };
            cs[6].distance = Mathf.Max(_pullRest[0], reach);
            if (cs.Length > 7) cs[7].distance = Mathf.Max(_pullRest[1], reach + 5f);
        }

        internal void ResetReach()
        {
            if (_pullRest == null) return;
            PhysicalObject.BodyChunkConnection[] cs = V.bodyChunkConnections;
            cs[6].distance = _pullRest[0];
            if (cs.Length > 7) cs[7].distance = _pullRest[1];
        }

        internal void DriveHead(Vector2 target, float gain)
        {
            BodyChunk h = Head;
            h.vel = Vector2.Lerp(h.vel, (target - h.pos) * gain, 0.85f);
            // 软脖子会拖着头伸不出去，所以各节往基部到目标的连线上靠。
            Tentacle.TentacleChunk[] n = V.neck.tChunks;
            Vector2 b = NeckBase, dir = (target - b).normalized, perp = new Vector2(-dir.y, dir.x);
            if (perp.y < 0f) perp = -perp;
            for (int i = 0; i < n.Length; i++)
            {
                float f = (i + 1f) / (n.Length + 1f);
                Vector2 want = Vector2.Lerp(b, target, f) + perp * (Mathf.Sin(f * Mathf.PI) * Vector2.Distance(b, target) * 0.12f);
                n[i].vel = Vector2.Lerp(n[i].vel, (want - n[i].pos) * gain, 0.6f);
            }
        }

        internal bool HeadHit(Creature p, string key)
        {
            if (p == null) return false;
            Rect box = Box(p);
            BodyChunk h = Head;
            float dx = Mathf.Max(box.xMin - h.pos.x, 0f, h.pos.x - box.xMax), dy = Mathf.Max(box.yMin - h.pos.y, 0f, h.pos.y - box.yMax);
            float r = h.rad + 3f;
            if (dx * dx + dy * dy > r * r) return false;
            Hit(p, key, Center(p).x >= h.pos.x ? 1 : -1);
            return true;
        }

        internal Vector2 Beside(Vector2 c, float dist) => c + new Vector2((V.mainBodyChunk.pos.x >= c.x ? 1f : -1f) * dist, 0f);

        internal float Bottom
        {
            get
            {
                float y = float.MaxValue;
                for (int i = 0; i < 4; i++) y = Mathf.Min(y, V.bodyChunks[i].pos.y - V.bodyChunks[i].rad);
                return y;
            }
        }

        internal float Ground
        {
            get
            {
                Vector2? f = FloorBelow(V.mainBodyChunk.pos, 12);
                return f.HasValue ? f.Value.y - 10f : Bottom;
            }
        }

        internal bool Lane(Vector2 from, Vector2 to)
        {
            Room room = V.room;
            int y = room.GetTilePosition(from).y, x0 = room.GetTilePosition(from).x, x1 = room.GetTilePosition(to).x, dir = x1 >= x0 ? 1 : -1;
            for (int x = x0; x != x1 + dir; x += dir)
                if (room.GetTile(x, y).Solid && room.GetTile(x, y + 1).Solid) return false;
            return true;
        }

        internal Vector2? FloorBelow(Vector2 at, int maxTiles)
        {
            Room room = V.room;
            IntVector2 t = room.GetTilePosition(at);
            if (t.x < 2 || t.x > room.TileWidth - 3) return null;
            bool air = false;
            for (int y = Mathf.Min(t.y, room.TileHeight - 2); y > 0 && y > t.y - maxTiles; y--)
            {
                if (room.GetTile(t.x, y).Solid) { if (air) return null; continue; }
                air = true;
                Room.Tile below = room.GetTile(t.x, y - 1);
                if (below.Solid || below.Terrain == Room.Tile.TerrainType.Floor)
                    return room.MiddleOfTile(new IntVector2(t.x, y));
            }
            return null;
        }
    }
}
