using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Bosses.SpiderQueen
{
    // 蛛女王的卵囊（怪 spider_egg，泰拉身体，aiStyle 900）：贴在天花板、墙或地面上不动，计时满即孵化出 localAI[0] 只小蜘蛛和 1 只大蜘蛛后消失（Limit 按孵化时的余量截断），被打死则不孵化。
    // ai[0] 大蜘蛛是吐刺蜘蛛（1）还是狼蛛（0）、ai[1] 孵化所需泰拉帧、ai[2] 贴附方向（Mount）、ai[3] 已过帧数。外观由 EggView 画，主贴图透明。
    [NpcAiStyle(900)]
    internal sealed class SpiderEgg : NpcAi
    {
        internal enum Mount { Ceiling, WallLeft, WallRight, Floor }

        internal const string Monster = "spider_egg";

        internal static event Action<TerraCreature, List<AbstractCreature>> Hatched;

        /// <summary>孵化前截断要孵的小蜘蛛与大蜘蛛数；null 不截断。</summary>
        internal static Limiter Limit;
        internal delegate void Limiter(TerraCreature egg, ref int small, ref int big);

        internal static TerraCreature Lay(Room room, Vector2 center, Mount mount, bool spitter, int hatchFrames, int swarm)
        {
            AbstractCreature ac = Monsters.Create(Monster, room.world, room.GetWorldCoordinate(center), room.game.GetNewID());
            if (ac == null) return null;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            if (!(ac.realizedCreature is TerraCreature n)) return null;
            n.PlaceAt(TerraScale.ToTerra(center, WorldSys.FineGrid.For(room).Height * 10f) - new Vector2(n.Width * 0.5f, n.Height * 0.5f));
            n.AiState[0] = spitter ? 1f : 0f;
            n.AiState[1] = hatchFrames;
            n.AiState[2] = (float)mount;
            n.LocalAi[0] = swarm;
            room.AddObject(new EggView(n));
            return n;
        }

        internal override void AI(TerraCreature n)
        {
            n.Velocity = Vector2.zero;
            if (++n.AiState[3] < n.AiState[1]) return;
            Hatch(n);
        }

        private static void Hatch(TerraCreature n)
        {
            Room room = n.room;
            string big = n.AiState[0] > 0f ? "SpitterSpider" : "BigSpider";
            var mount = (Mount)(int)n.AiState[2];
            Vector2 c = TerraScale.ToRoom(n.Center, n.RoomH), dir = Outward(mount);
            var born = new List<AbstractCreature>();
            int swarm = (int)n.LocalAi[0], bigs = 1;
            Limit?.Invoke(n, ref swarm, ref bigs);
            for (int i = 0; i < swarm + bigs; i++)
            {
                AbstractCreature ac = Monsters.Create(i < swarm ? "Spider" : big, room.world, room.GetWorldCoordinate(c), room.game.GetNewID());
                if (ac == null) continue;
                room.abstractRoom.AddEntity(ac);
                ac.RealizeInRoom();
                if (ac.realizedCreature == null) continue;
                Vector2 v = (dir + Custom.RNV() * 0.6f).normalized * UnityEngine.Random.Range(3f, 7f);
                foreach (BodyChunk ch in ac.realizedCreature.bodyChunks)
                {
                    ch.HardSetPosition(c + dir * 6f);
                    ch.vel = v;
                }
                born.Add(ac);
            }
            Items.TileFeedback fx = Items.TileFeedback.For(room);
            for (int i = 0; i < 14; i++) fx.NewDust(n.Position, n.Width, n.Height, 30, new Vector2(dir.x, -dir.y) * 2f);
            room.PlaySound(SoundID.Spear_Fragment_Bounce, c, 1.2f, 0.6f);
            AutoTest.Runner.Trace($"spider egg hatched {swarm} Spider + {bigs} {big}, {born.Count} born at {room.GetTilePosition(c)}");
            Hatched?.Invoke(n, born);
            room.abstractRoom.RemoveEntity(n.abstractCreature);
            n.Destroy();
            n.abstractCreature.Destroy();
        }

        internal static Vector2 Outward(Mount m) =>
            m == Mount.Ceiling ? Vector2.down : m == Mount.Floor ? Vector2.up : m == Mount.WallLeft ? Vector2.right : Vector2.left;

        private sealed class EggView : CosmeticSprite
        {
            private const int Strands = 4, Eggs = 7;
            private static readonly Color Spot = new Color(0.55f, 0.6f, 0.5f);
            private readonly TerraCreature _n;
            private readonly Vector2[] _eggs = new Vector2[Eggs];
            private readonly float[] _eggR = new float[Eggs];
            private readonly Vector2 _anchor;
            private readonly Mount _mount;
            private Color _black, _silk;
            private float _swing;

            internal EggView(TerraCreature n)
            {
                _n = n;
                _mount = (Mount)(int)n.AiState[2];
                pos = lastPos = TerraScale.ToRoom(n.Center, n.RoomH);
                _anchor = pos - Outward(_mount) * (_mount == Mount.Ceiling ? 26f : 12f);
                var rng = new System.Random(n.abstractCreature.ID.RandomSeed);
                for (int i = 0; i < Eggs; i++)
                {
                    float a = i * 2.4f, d = Mathf.Sqrt(i / (float)Eggs) * 11f;
                    _eggs[i] = new Vector2(Mathf.Cos(a) * d * 0.9f, Mathf.Sin(a) * d * 1.2f);
                    _eggR[i] = 5.5f + (float)rng.NextDouble() * 2.5f;
                }
            }

            public override void Update(bool eu)
            {
                base.Update(eu);
                if (_n.slatedForDeletetion || _n.room != room) { Destroy(); return; }
                if (_mount == Mount.Ceiling) _swing = Mathf.Sin(Time.time * 1.3f + _n.abstractCreature.ID.RandomSeed) * 3f;
            }

            private float Pulse(out Vector2 shake)
            {
                float age = _n.AiState[3], len = Mathf.Max(1f, _n.AiState[1]), warn = 1.5f * 60f;
                float grow = Mathf.Clamp01(age / 24f);
                float left = len - age, k = Mathf.Clamp01(1f - left / warn);
                float rate = Mathf.Lerp(2f, 14f, k), amp = Mathf.Lerp(0.04f, 0.14f, k);
                shake = k > 0f ? Custom.RNV() * k * 1.5f : Vector2.zero;
                return Mathf.Lerp(0.3f, 1f, grow) * (1f + Mathf.Sin(Time.time * rate) * amp + k * 0.12f);
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new FSprite[Strands + 2 + Eggs * 2];
                for (int i = 0; i < Strands; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorY = 0f };
                for (int i = Strands; i < sLeaser.sprites.Length; i++) sLeaser.sprites[i] = new FSprite("Circle20");
                AddToContainer(sLeaser, rCam, null);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                float s = Pulse(out Vector2 shake);
                Vector2 o = Outward(_mount), side = new Vector2(-o.y, o.x);
                Vector2 c = pos + shake + side * _swing - camPos, top = _anchor - camPos;
                bool flat = _mount != Mount.Ceiling;
                Vector2 stretch = flat ? new Vector2(Mathf.Abs(side.x) * 1.25f + Mathf.Abs(o.x) * 0.8f, Mathf.Abs(side.y) * 1.25f + Mathf.Abs(o.y) * 0.8f) : new Vector2(1f, 1.2f);
                for (int i = 0; i < Strands; i++)
                {
                    float f = i - 1.5f;
                    Vector2 from = c - o * 8f * s + side * f * 6f * s, to = top + side * f * (flat ? 10f : 12f);
                    FSprite st = sLeaser.sprites[i];
                    st.SetPosition(from);
                    st.rotation = Custom.AimFromOneVectorToAnother(from, to);
                    st.scaleY = Vector2.Distance(from, to);
                    st.color = _silk;
                    st.alpha = 0.7f;
                }
                FSprite back = sLeaser.sprites[Strands];
                back.SetPosition(c);
                back.scaleX = 1.25f * s * stretch.x;
                back.scaleY = 1.3f * s * stretch.y;
                back.color = _silk;
                back.alpha = 0.35f;
                for (int i = 0; i < Eggs; i++)
                {
                    Vector2 e = new Vector2(_eggs[i].x * stretch.x, _eggs[i].y * stretch.y) * s;
                    FSprite egg = sLeaser.sprites[Strands + 1 + i], sp = sLeaser.sprites[Strands + 1 + Eggs + i];
                    egg.SetPosition(c + e);
                    egg.scaleX = _eggR[i] / 10f * s;
                    egg.scaleY = _eggR[i] / 10f * s * 1.2f;
                    egg.color = _black;
                    sp.SetPosition(c + e + new Vector2(-_eggR[i] * 0.3f, _eggR[i] * 0.35f) * s);
                    sp.scale = _eggR[i] / 32f * s;
                    sp.color = Spot;
                    sp.alpha = 0.75f;
                }
                sLeaser.sprites[sLeaser.sprites.Length - 1].isVisible = false;
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }

            public override void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
            {
                _black = palette.blackColor;
                _silk = Color.Lerp(palette.fogColor, new Color(0.85f, 0.85f, 0.8f), 0.5f);
            }

            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContainer)
            {
                FContainer c = newContainer ?? rCam.ReturnFContainer("Midground");
                foreach (FSprite sp in sLeaser.sprites) c.AddChild(sp);
            }
        }
    }
}
