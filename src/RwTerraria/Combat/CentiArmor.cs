using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    // 蜈蚣节甲：穿满一套才通电，电伤无视防御；赤甲另带按部位弹开攻击的甲片。
    internal sealed class CentiArmor
    {
        internal const int HeadPlate = 1, FrontPlate = 2, BackPlate = 4, LegPlate = 8;
        internal const int ChargeBuff = CentiItems.Mail;
        private const float CapPerSegment = 5f, ShedDamage = 150f;
        private const float FrictionPerPx = 0.03f, PiezoPerDamage = 1f, RestPerSecond = 8f, RestDelay = 30f, MusclePerSecond = 7.5f;
        private const float ConductCost = 4f, ArcCost = 3f, ArcRange = 96f, ConductInterval = 20f, CoronaRange = 48f, CoronaCost = 4f, CoronaInterval = 30f;
        private const float StartleMin = 30f, StartleRadius = 96f, RepelScale = 50f;
        private const int ConductDamage = 5, ArcDamage = 4, CoronaDamage = 4, ConductStun = 6, CoronaStun = 10, ConductDelay = 6, BlockImmune = 20;
        internal static readonly Color Blue = new Color(0.72f, 0.82f, 1f), ElectricText = new Color(0.6f, 0.85f, 1f);
        private static readonly GameTable<Player, CentiArmor> Table = new GameTable<Player, CentiArmor>();
        private static DartMaggot _dart;

        private int _plates = HeadPlate | FrontPlate | BackPlate | LegPlate, _red, _helm = -1, _legs = -1;
        private float _charge, _cap, _still;
        private readonly Dictionary<Creature, int> _next = new Dictionary<Creature, int>();
        private bool _grabbed;
        private Room _startle;
        private Creature _release;
        private LightSource _glow;

        internal static CentiArmor For(Player p) => Table.GetValue(p, _ => new CentiArmor());

        internal static void Enable()
        {
            // 松口与应激放电推迟到本帧攻击流程结束后，免得打断生物正在进行的咬击
            On.RainWorldGame.Update += (orig, game) =>
            {
                orig(game);
                if (game.GamePaused) return;
                foreach (AbstractCreature ac in game.Players)
                {
                    if (!(ac.realizedCreature is Player p) || !Table.TryGetValue(p, out CentiArmor a)) continue;
                    if (a._release != null) LetGo(a._release, p);
                    a._release = null;
                    Room room = a._startle;
                    a._startle = null;
                    if (room != null && p.room == room && !p.inShortcut && !PlayerHealth.For(p).Dead) a.Startle(p);
                }
            };
            On.SharedPhysics.TraceProjectileAgainstBodyChunks += Trace;
            On.DartMaggot.ShotUpdate += (orig, self) =>
            {
                _dart = self;
                try { orig(self); }
                finally { _dart = null; }
            };
        }

        private static SharedPhysics.CollisionResult Trace(On.SharedPhysics.orig_TraceProjectileAgainstBodyChunks orig, SharedPhysics.IProjectileTracer tracer, Room room,
            Vector2 lastPos, ref Vector2 pos, float rad, int layer, PhysicalObject exempt, bool appendages)
        {
            Vector2 to = pos;
            SharedPhysics.CollisionResult r = orig(tracer, room, lastPos, ref pos, rad, layer, exempt, appendages);
            if (!(r.obj is Player p) || p.isNPC || PlayerHealth.For(p).Dead || !Table.TryGetValue(p, out CentiArmor a) || a._helm != CentiItems.Repel) return r;
            Creature by;
            Vector2 vel;
            CreatureAttack hit;
            if (tracer is Weapon w && w.mode == Weapon.Mode.Thrown && w.thrownBy != null)
            {
                by = w.thrownBy;
                vel = w.firstChunk.vel;
                hit = CreatureBehaviors.For(by).OnThrown(by, p, w, Creature.DamageType.Stab, 1f, 0);
            }
            else if (tracer is KingTusks.Tusk t)
            {
                by = t.owner.vulture;
                vel = to - lastPos;
                hit = CreatureBehaviors.For(by).OnAttack(by, p, "tusk", false);
            }
            else if (tracer == null && _dart?.shotBy != null)
            {
                by = _dart.shotBy;
                vel = _dart.firstChunk.vel;
                hit = CreatureBehaviors.For(by).OnAttack(by, p, "dart", false);
            }
            else return r;
            // 盾牌这一下能格开的留给盾牌
            if (TerraPlayers.IsTerra(by) || hit == null || !(tracer is KingTusks.Tusk) && PlayerShield.For(p).CanParryAgainst(p, r.collisionPoint.x / TerraScale.Px, vel)) return r;
            string what = tracer is Weapon ww ? ww.abstractPhysicalObject.type.value : tracer is KingTusks.Tusk ? "tusk" : "dart";
            if (!TryRepel(p, r.collisionPoint, vel / (TerraScale.Px * TerraScale.FramesPerTick), hit.Damage, what)) return r;
            if (tracer is Weapon wb)
            {
                wb.ChangeMode(Weapon.Mode.Free);
                foreach (BodyChunk ch in wb.bodyChunks) ch.vel = -vel * 0.4f + Custom.RNV() * 3f;
            }
            else if (tracer is KingTusks.Tusk tb)
            {
                tb.SwitchMode(KingTusks.Tusk.Mode.Dangling);
                tb.chunkPoints[0, 2] = -tb.shootDir * 15f;
            }
            else
            {
                _dart.ChangeMode(DartMaggot.Mode.Free);
                _dart.firstChunk.vel = -vel * 0.4f;
            }
            return new SharedPhysics.CollisionResult(null, null, null, false, pos);
        }

        private void Read(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            int h = inv.Armor[0]?.Type ?? 0, b = inv.Armor[1]?.Type ?? 0, l = inv.Armor[2]?.Type ?? 0;
            _red = (CentiItems.IsHelm(h) && CentiItems.IsRed(h) ? HeadPlate : 0) | (b == CentiItems.RedMail ? FrontPlate | BackPlate : 0)
                | (CentiItems.IsLegs(l) && CentiItems.IsRed(l) ? LegPlate : 0);
            bool set = CentiItems.IsHelm(h) && CentiItems.IsMail(b) && CentiItems.IsLegs(l);
            _cap = set ? CentiItems.Segments(inv.Armor[1]) * CapPerSegment : 0f;
            _helm = set ? CentiItems.Form(h) : -1;
            _legs = set ? CentiItems.Form(l) : -1;
            _charge = Mathf.Min(_charge, _cap);
        }

        private float Ratio => _cap > 0f ? _charge / _cap : 0f;

        private void Gain(float x) => _charge = Mathf.Min(_cap, _charge + x);

        private bool Spend(float cost)
        {
            if (_charge < cost) return false;
            _charge -= cost;
            return true;
        }

        // 原始伤害折回经典难度，掉片与斥电耗电不随难度变化
        private static float BaseDamage(Player p, int damage) => damage / Progression.WorldOptions.Scale("damage", 1f, p.abstractCreature.world?.game);

        internal static void Tick(Player p)
        {
            CentiArmor a = For(p);
            a.Read(p);
            TerraPlayerState s = TerraPlayerState.For(p);
            s.CentiPlates = a._red & a._plates;
            s.CentiCharge = a.Ratio;
            if (a._cap > 0f) PlayerBuffs.For(p).Add(ChargeBuff, 2);
            bool live = a._cap > 0f && p.room != null && !p.dead && !p.inShortcut;
            a.Glow(p, live);
            if (!live) return;
            float frames = TerraScale.FramesPerTick;
            if (a._legs == CentiItems.Friction && s.Grounded) a.Gain(Mathf.Abs(PlayerHealth.TerraVelocity(p).x) * frames * FrictionPerPx);
            if (a._legs == CentiItems.Rest)
            {
                a._still = PlayerHealth.StandingStill(p) ? a._still + frames : 0f;
                if (a._still >= RestDelay) a.Gain(RestPerSecond * frames / 60f);
            }
            if (a._helm == CentiItems.Corona) a.Corona(p);
            // 一直咬着的（蜘蛛、水蛭等）留在 grabbedBy；一咬即松的在 Block 里由那次咬击触发
            bool grabbed = p.grabbedBy.Exists(g => g.grabber != null && !(g.grabber is Player) && !Targeting.IsFriendly(g.grabber));
            if (grabbed && !a._grabbed) a.TryStartle(p);
            a._grabbed = grabbed;
            Static(p, a.Ratio);
        }

        internal static void OnUse(Player p, ItemDef d)
        {
            if (d.Damage > 0 && Table.TryGetValue(p, out CentiArmor a) && a._legs == CentiItems.Muscle) a.Gain(MusclePerSecond * d.UseAnimation / 60f);
        }

        internal static void OnStrike(Player p, Creature c)
        {
            if (!Table.TryGetValue(p, out CentiArmor a) || a._helm != CentiItems.Conduct || c.dead) return;
            int now = p.room.game.clock;
            if (a._next.TryGetValue(c, out int at) && now < at || !a.Spend(ConductCost)) return;
            a._next[c] = now + Mathf.RoundToInt(ConductInterval / TerraScale.FramesPerTick);
            Creature next = a._charge >= a._cap * 0.5f && Nearest(p, c, ArcRange) is Creature n && a.Spend(ArcCost) ? n : null;
            p.room.AddObject(new FollowUp(p, c, next));
        }

        internal static bool TryRepel(Player p, Vector2 atRoom, Vector2 velTerra, int damage, string what)
        {
            if (!Table.TryGetValue(p, out CentiArmor a) || a._helm != CentiItems.Repel) return false;
            float cost = Mathf.Max(1f, BaseDamage(p, damage) * velTerra.magnitude / RepelScale);
            if (!a.Spend(cost)) return false;
            Room room = p.room;
            Vector2 edge = Edge(p, atRoom);
            Bolt(room, edge, atRoom, 0.07f, 0.18f, true);
            Bolt(room, edge, atRoom + Custom.RNV() * 6f, 0.04f, 0.12f, false);
            room.AddObject(new Explosion.ExplosionLight(atRoom, 40f, 0.8f, 5, Blue));
            for (int i = 0; i < 7; i++) room.AddObject(new Spark(atRoom, Custom.RNV() * Random.Range(4f, 10f), Blue, null, 5, 11));
            room.PlaySound(SoundID.Death_Lightning_Spark_Spontaneous, atRoom, 0.45f, Random.Range(1.3f, 1.6f));
            return true;
        }

        internal static bool Block(Player p, PlayerHealth h, Hurt hurt, int rolled)
        {
            CentiArmor a = For(p);
            if (a._legs == CentiItems.Piezo) a.Gain(rolled * PiezoPerDamage);
            if (hurt.Grab) a.TryStartle(p);
            if (hurt.Blast) return false;
            int spot = Spot(p, hurt, out Vector2 at);
            if ((a._red & a._plates & spot) == 0) return false;
            Room room = p.room;
            bool shed = !hurt.Electric && Random.value < BaseDamage(p, hurt.Damage) / ShedDamage;
            if (room != null)
            {
                for (int i = 0; i < 10; i++)
                    room.AddObject(new Spark(at + Custom.RNV() * Random.Range(0f, 5f), Custom.RNV() * Random.Range(3f, 8f), Color.white, null, 10, 170));
                room.AddObject(new StationaryEffect(at, Color.white, null, StationaryEffect.EffectType.FlashingOrb));
                room.PlaySound(SoundID.Lizard_Head_Shield_Deflect, at);
            }
            if (shed)
            {
                a._plates &= ~spot;
                if (room != null)
                {
                    room.PlaySound(SoundID.Red_Centipede_Shield_Falloff, at);
                    for (int i = 0; i < 3; i++)
                        room.AddObject(new CentipedeShell(at, Custom.RNV() * Random.Range(3f, 8f) + new Vector2(0f, 3f), Random.Range(-0.02f, 0.01f), 0.95f, 0.9f, 0.85f));
                }
            }
            a._release = hurt.Attacker;
            h.Immune = Mathf.Max(h.Immune, BlockImmune);
            p.cantBeGrabbedCounter = Mathf.Max(p.cantBeGrabbedCounter, BlockImmune);
            return true;
        }

        private static int Spot(Player p, Hurt hurt, out Vector2 atRoom)
        {
            PlayerBody body = PlayerBody.For(p);
            Rect r = body.Body;
            Vector2 from;
            if (hurt.From.HasValue) from = body.ToTerra(hurt.From.Value);
            else if (hurt.Attacker != null) from = Closest(hurt.Attacker, body);
            else from = r.center - new Vector2(hurt.Dir * r.width, 0f);
            float t = (from.y - r.yMin) / r.height;
            int spot = t < 0.3f ? HeadPlate : t > 0.7f ? LegPlate
                : Mathf.Sign(from.x - r.center.x) == TerraPlayerState.For(p).Direction || from.x == r.center.x ? FrontPlate : BackPlate;
            atRoom = body.ToRoom(new Vector2(Mathf.Clamp(from.x, r.xMin, r.xMax), Mathf.Clamp(from.y, r.yMin, r.yMax)));
            return spot;
        }

        private static Vector2 Closest(Creature c, PlayerBody body)
        {
            Vector2 best = body.ToTerra(c.mainBodyChunk.pos);
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 t = body.ToTerra(ch.pos);
                if ((t - body.Center).sqrMagnitude < (best - body.Center).sqrMagnitude) best = t;
            }
            return best;
        }

        private void TryStartle(Player p)
        {
            if (_helm == CentiItems.Startle && _charge >= StartleMin) _startle = p.room;
        }

        private void Corona(Player p)
        {
            int now = p.room.game.clock;
            PlayerBody body = PlayerBody.For(p);
            var tiles = new TerraTiles(FineGrid.For(p.room));
            foreach (Creature c in Enemies(p, body, tiles, CoronaRange))
            {
                if (_next.TryGetValue(c, out int next) && now < next) continue;
                if (!Spend(CoronaCost)) break;
                _next[c] = now + Mathf.RoundToInt(CoronaInterval / TerraScale.FramesPerTick);
                Vector2 at = NearestChunk(c, body.ToRoom(body.Center)), edge = Edge(p, at);
                Bolt(p.room, edge, at, 0.06f, 0.15f, true);
                Zap(p, c, CoronaDamage, CoronaStun, "centi corona");
            }
        }

        private void Startle(Player p)
        {
            float spent = _charge;
            _charge = 0f;
            PlayerBody body = PlayerBody.For(p);
            var tiles = new TerraTiles(FineGrid.For(p.room));
            int stun = Mathf.Min(150, 30 + Mathf.RoundToInt(spent * 0.6f)), damage = Mathf.Max(1, Mathf.RoundToInt(spent * 0.15f));
            Vector2 center = body.ToRoom(body.Center);
            int n = 0;
            foreach (Creature c in Enemies(p, body, tiles, StartleRadius))
            {
                bool held = LetGo(c, p);
                Vector2 at = NearestChunk(c, center);
                Bolt(p.room, Edge(p, at), at, 0.12f, 0.3f, true);
                Bolt(p.room, center, at + Custom.RNV() * 8f, 0.05f, 0.2f, false);
                Zap(p, c, held ? damage : 0, stun, "centi startle");
                n++;
            }
            for (int i = 0; i < 6; i++) Bolt(p.room, center, center + Custom.RNV() * Random.Range(20f, 45f), 0.05f, 0.2f, false);
            p.room.AddObject(new Explosion.ExplosionLight(center, StartleRadius * TerraScale.Px, 0.9f, 9, Blue));
            for (int i = 0; i < 12; i++)
            {
                var d = new Vector2(Mathf.Cos(i * Mathf.PI / 6f), Mathf.Sin(i * Mathf.PI / 6f));
                p.room.AddObject(new Spark(center + d * 5f, d * 5f, Blue, null, 8, 14));
            }
            p.room.PlaySound(SoundID.Centipede_Shock, center, 0.6f, 1.2f);
            p.room.InGameNoise(new global::Noise.InGameNoise(center, 300f, p, 1f));
        }

        private static void Zap(Player p, Creature c, int damage, int stun, string what)
        {
            Room room = c.room;
            if (room == null || c.dead) return;
            Vector2 at = c.mainBodyChunk.pos;
            room.AddObject(new Explosion.ExplosionLight(at, 34f, 0.7f, 4, Blue));
            for (int i = 0; i < 3; i++) Crawl(c);
            for (int i = 0; i < 5; i++) room.AddObject(new Spark(at + Custom.RNV() * c.mainBodyChunk.rad, Custom.RNV() * Random.Range(2f, 6f), Blue, null, 5, 10));
            room.PlaySound(SoundID.Death_Lightning_Spark_Spontaneous, at, 0.35f, Random.Range(1.3f, 1.7f));
            if (damage > 0)
            {
                CreatureHealth h = CreatureHealth.For(c);
                CreatureHealth.TextTint = ElectricText;
                CentiShells.Electric = true;
                try { PlayerHits.Direct(p, c, damage + Mathf.CeilToInt(h.Defense * 0.5f), 0f, at.x < p.mainBodyChunk.pos.x ? -1 : 1, false, what, at: at); }
                finally { CreatureHealth.TextTint = null; CentiShells.Electric = false; }
            }
            Shock(c, stun);
        }

        private sealed class FollowUp : UpdatableAndDeletable
        {
            private readonly Player _p;
            private readonly Creature _target, _next;
            private int _t;

            internal FollowUp(Player p, Creature target, Creature next)
            {
                _p = p;
                _target = target;
                _next = next;
            }

            public override void Update(bool eu)
            {
                base.Update(eu);
                if (_target.room != room || _target.inShortcut) { Destroy(); return; }
                if (++_t % 2 == 0 && _t < ConductDelay) Crawl(_target);
                if (_t < ConductDelay) return;
                Zap(_p, _target, ConductDamage, ConductStun, "centi conduct");
                if (_next != null && _next.room == room && !_next.dead)
                {
                    Vector2 to = NearestChunk(_next, _target.mainBodyChunk.pos);
                    Bolt(room, _target.mainBodyChunk.pos, to, 0.06f, 0.18f, true);
                    Zap(_p, _next, ArcDamage, ConductStun, "centi arc");
                }
                Destroy();
            }
        }

        private static bool LetGo(Creature c, Player p)
        {
            bool held = false;
            if (c.grasps != null)
                for (int i = 0; i < c.grasps.Length; i++)
                    if (c.grasps[i]?.grabbed == p)
                    {
                        c.ReleaseGrasp(i);
                        held = true;
                    }
            return held;
        }

        private static List<Creature> Enemies(Player p, PlayerBody body, in TerraTiles tiles, float radius)
        {
            var list = new List<Creature>();
            foreach (Creature c in Targeting.All(p.room, p))
            {
                CreatureHealth h = CreatureHealth.For(c);
                if (Targeting.IsFriendly(c) || h.DontTakeDamage || CreatureHealth.IsCritter(c)) continue;
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    Vector2 t = body.ToTerra(ch.pos);
                    if ((t - body.Center).sqrMagnitude > radius * radius || !TerraCollision.CanHit(tiles, body.Center, t)) continue;
                    list.Add(c);
                    break;
                }
            }
            return list;
        }

        private static Creature Nearest(Player p, Creature from, float range)
        {
            Creature best = null;
            float bestD = range * TerraScale.Px;
            foreach (Creature c in Targeting.Hittable(p.room))
            {
                if (c == from || c == p || Targeting.IsFriendly(c) || CreatureHealth.IsCritter(c)) continue;
                float d = Vector2.Distance(c.mainBodyChunk.pos, from.mainBodyChunk.pos);
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        private static Vector2 NearestChunk(Creature c, Vector2 to)
        {
            Vector2 best = c.mainBodyChunk.pos;
            foreach (BodyChunk ch in c.bodyChunks)
                if ((ch.pos - to).sqrMagnitude < (best - to).sqrMagnitude) best = ch.pos;
            return best;
        }

        private static Vector2 Edge(Player p, Vector2 toward)
        {
            PlayerBody body = PlayerBody.For(p);
            Rect r = body.Body;
            Vector2 c = body.Center, d = body.ToTerra(toward) - c;
            float k = Mathf.Min(d.x != 0f ? r.width * 0.5f / Mathf.Abs(d.x) : float.MaxValue, d.y != 0f ? r.height * 0.5f / Mathf.Abs(d.y) : float.MaxValue, 1f);
            return body.ToRoom(c + d * k);
        }

        private static void Shock(Creature c, int ticks)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (ticks <= 0 || h.Boss || h.IsImmune(CreatureBuffs.Frozen) || c.dead) return;
            c.Stun(ticks);
            if (!(c is TerraCreature) && c.room != null) c.room.AddObject(new CreatureSpasmer(c, false, ticks));
        }

        // width、life 按原版单位（×30 为像素、拍）
        private static void Bolt(Room room, Vector2 from, Vector2 to, float width, float life, bool light)
        {
            if (room == null) return;
            var b = new MoreSlugcats.LightningBolt(from, to, 0, width, life, 0.64f, 0.64f, light) { intensity = 1f };
            room.AddObject(b);
        }

        private static void Crawl(Creature c)
        {
            BodyChunk a = c.bodyChunks[Random.Range(0, c.bodyChunks.Length)];
            Vector2 from = a.pos + Custom.RNV() * a.rad, to = from + Custom.RNV() * Random.Range(6f, 14f);
            Bolt(c.room, from, to, 0.06f, 0.12f, false);
        }

        private static void Static(Player p, float ratio)
        {
            if (ratio <= 0f) return;
            PlayerBody body = PlayerBody.For(p);
            Rect r = body.Body;
            Vector2 Around() => body.ToRoom(new Vector2(Random.Range(r.xMin - 3f, r.xMax + 3f), Random.Range(r.yMin, r.yMax + 2f)));
            if (Random.value < 0.4f * Mathf.Pow(ratio, 1.3f))
            {
                Vector2 a = Around();
                Bolt(p.room, a, a + Custom.RNV() * Random.Range(6f, 14f), 0.06f, 0.1f, Random.value < 0.3f);
            }
            if (Random.value < 0.25f * ratio)
                p.room.AddObject(new Spark(Around(), new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(0.3f, 1.4f)), Blue, null, 6, 14));
        }

        private void Glow(Player p, bool live)
        {
            float k = live ? Mathf.InverseLerp(0.5f, 1f, Ratio) : 0f;
            if (k <= 0f)
            {
                if (_glow != null) _glow.stayAlive = false;
                _glow = null;
                return;
            }
            if (_glow == null || _glow.slatedForDeletetion || _glow.room != p.room)
            {
                _glow = new LightSource(p.mainBodyChunk.pos, false, Blue, p) { requireUpKeep = true };
                p.room.AddObject(_glow);
            }
            _glow.stayAlive = true;
            _glow.setPos = p.mainBodyChunk.pos;
            _glow.setRad = 60f + 40f * k;
            _glow.setAlpha = 0.45f * k * (0.85f + 0.15f * Mathf.Sin(p.room.game.clock * 0.3f));
        }

        internal static string Describe(Player p, ItemStack s)
        {
            int n = CentiItems.Segments(s);
            if (n <= 0) return null;
            string line = Lang.Get(s.Type == CentiItems.Cord ? "item.centiCord.segments" : "item.centiMail.segments", "n", n.ToString());
            if (p != null && CentiItems.IsMail(s.Type) && PlayerInventory.For(p).Armor[1] == s && ChargeLine(p) is string charge) line += "\n" + charge;
            return line;
        }

        internal static string ChargeLine(Player p) => p != null && Table.TryGetValue(p, out CentiArmor a) && a._cap > 0f
            ? Lang.Get("item.centiMail.charge", "now", Mathf.FloorToInt(a._charge).ToString(), "max", Mathf.RoundToInt(a._cap).ToString())
            : null;

        internal static string BuffText(Player p, int buff) => buff == ChargeBuff && p != null && Table.TryGetValue(p, out CentiArmor a) ? Mathf.FloorToInt(a._charge).ToString() : null;
    }
}
