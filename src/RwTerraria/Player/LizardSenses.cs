using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 黄蜥触角与黑蜥细须两种感知饰品的效果。
    internal static class LizardSenses
    {
        private const float HeatRange = 1000f, OtherRoom = 600f, Dark = 0.5f;
        private static readonly GameTable<Creature, StrongBox<int>> NextPulse = new GameTable<Creature, StrongBox<int>>();

        internal static void Enable()
        {
            On.Room.InGameNoise += (orig, self, noise) =>
            {
                orig(self, noise);
                if (noise.sourceObject is Creature c && !(c is Player) && Listener(self) is Player p && Hidden(c)) Pulse(c, Mathf.Clamp01(noise.strength / 800f), Faint(p));
            };
        }

        internal static void Tick(Player p)
        {
            TerraPlayerState s = TerraPlayerState.For(p);
            PlayerStats st = PlayerStats.Of(p);
            if (s.WhiskerTwitch > 0) s.WhiskerTwitch--;
            if (s.GasFlame > 0) s.GasFlame--;
            if (p.room == null || p.room.game.clock % 5 != 0) return;
            s.Hunters = 0;
            s.HunterA = s.HunterB = Vector2.zero;
            s.HunterHeat = 0f;
            if (st.Flag("lizardAntennae") && st.Flag("lizardSet")) Hunt(p, s);
            if (st.Flag("lizardWhiskers")) Listen(p);
        }

        private static void Hunt(Player p, TerraPlayerState s)
        {
            var found = new List<KeyValuePair<float, Vector2>>();
            Vector2 head = p.mainBodyChunk.pos;
            foreach (Room room in p.room.world.activeRooms)
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || c.dead || c is Player || !Targets(ac.abstractAI?.RealAI, p)) continue;
                    s.Hunters++;
                    Vector2 at;
                    float dist;
                    if (room == p.room)
                    {
                        at = c.mainBodyChunk.pos;
                        dist = Vector2.Distance(at, head);
                    }
                    else if (Tribes.CatHunt.ExitTo(p.room, room.abstractRoom) is RWCustom.IntVector2 exit)
                    {
                        at = p.room.MiddleOfTile(exit);
                        dist = Vector2.Distance(at, head) + OtherRoom;
                    }
                    else continue;
                    found.Add(new KeyValuePair<float, Vector2>(dist, (at - head).normalized));
                }
            if (found.Count == 0) return;
            found.Sort((a, b) => a.Key.CompareTo(b.Key));
            s.HunterA = found[0].Value;
            s.HunterB = found.Count > 1 ? found[1].Value : Vector2.zero;
            s.HunterHeat = Mathf.Clamp01(1f - found[0].Key / HeatRange);
        }

        private static bool Targets(ArtificialIntelligence ai, Player p) =>
            ai?.utilityComparer != null && ai.utilityComparer.HighestUtilityModule() is PreyTracker prey
            && prey.MostAttractivePrey?.representedCreature == p.abstractCreature;

        private static Player Listener(Room room)
        {
            Player p = TerraPlayers.Local(room);
            return p != null && p.room == room && PlayerStats.Of(p).Flag("lizardWhiskers") ? p : null;
        }

        private static bool Hidden(Creature c) => c.room != null && TerraLight.Darkness(c.room, c.mainBodyChunk.pos) >= Dark;

        private static bool Faint(Player p) => PlayerStats.Of(p).Flag("lizardSet");

        private static void Listen(Player p)
        {
            int now = p.room.game.clock, slow = Faint(p) ? 2 : 1;
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Creature c) || c.dead || c is Player || c.room != p.room || !Hidden(c)) continue;
                StrongBox<int> next = NextPulse.GetValue(c, _ => new StrongBox<int>(now + Random.Range(0, 60)));
                if (now < next.Value) continue;
                float speed = c.mainBodyChunk.vel.magnitude;
                next.Value = now + slow * (speed < 0.3f ? Random.Range(300, 500) : Mathf.RoundToInt(Mathf.Lerp(90f, 20f, Mathf.Clamp01(speed / 8f))));
                Pulse(c, Mathf.Clamp01(speed / 8f), slow > 1);
            }
        }

        private static void Pulse(Creature c, float loud, bool faint)
        {
            c.room.AddObject(new Ripple(c.mainBodyChunk.pos, Mathf.Lerp(10f, 26f, loud), faint ? 0.35f : 0.6f));
            Player p = Listener(c.room);
            if (p != null) TerraPlayerState.For(p).WhiskerTwitch = 8;
        }

        private sealed class Ripple : CosmeticSprite
        {
            private const int Life = 32;
            private const float Thick = 1.5f;
            private readonly float _from, _to, _alpha;
            private int _age;
            private float _rad, _lastRad, _fade, _lastFade;

            internal Ripple(Vector2 at, float spread, float alpha)
            {
                _alpha = alpha;
                pos = lastPos = at;
                _from = 6f;
                _to = _from + spread;
                _rad = _lastRad = _from;
                _fade = _lastFade = alpha;
            }

            public override void Update(bool eu)
            {
                base.Update(eu);
                _lastRad = _rad;
                _lastFade = _fade;
                float t = (float)++_age / Life;
                _rad = Mathf.Lerp(_from, _to, Mathf.Sqrt(t));
                _fade = _alpha * (1f - t);
                if (_age >= Life) Destroy();
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new[] { new FSprite("Futile_White") { shader = rCam.room.game.rainWorld.Shaders["VectorCircleFadable"] } };
                AddToContainer(sLeaser, rCam, null);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                FSprite sp = sLeaser.sprites[0];
                float r = Mathf.Lerp(_lastRad, _rad, timeStacker);
                sp.SetPosition(pos - camPos);
                sp.scale = r / 8f;
                sp.alpha = Thick / r;
                // VectorCircleFadable：r 为色表序号（0 白），b 为不透明度
                sp.color = new Color(0f, 0f, Mathf.Lerp(_lastFade, _fade, timeStacker));
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }

            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContainer)
            {
                foreach (FSprite sp in sLeaser.sprites) rCam.ReturnFContainer("Foreground").AddChild(sp);
            }
        }
    }
}
