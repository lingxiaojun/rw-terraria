using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.Bosses.SpiderQueen
{
    [BossBehavior("spider_queen")]
    internal sealed class SpiderQueenBoss : Boss
    {
        private readonly QueenHost _host = new QueenHost();
        private readonly LayEgg _egg;
        private readonly SpitWeb _web;
        private readonly Pounce _pounce;
        private int _eggCd, _webCd, _pounceCd;
        private bool _hold;

        internal override string Move => _host.State;
        internal override CreatureBehavior Behavior => _host;

        internal SpiderQueenBoss()
        {
            _egg = new LayEgg(_host, this);
            _web = new SpitWeb(_host, this);
            _pounce = new Pounce(_host, this);
            _host.Ended = Ended;
        }

        internal static void Enable()
        {
            On.BigSpider.Act += (orig, self) =>
            {
                if (QueenHost.Of(self)?.SuspendAI ?? false) return;
                orig(self);
            };
            On.BigSpiderAI.Update += (orig, self) =>
            {
                bool mine = QueenHost.Of(self.bug) != null || BossDirector.IsMinion(self.creature);
                if (mine) Accustom(self);
                orig(self);
                Player p = mine ? Prey(self.bug.room) : null;
                if (p == null || self.behavior == BigSpiderAI.Behavior.GetUnstuck) return;
                self.behavior = BigSpiderAI.Behavior.Hunt;
                self.reviveBuddy = null;
                if (self.bug.spitter && (self.spitModule.goToSpitPos || self.bug.spitPos.HasValue)) return;
                self.bug.runSpeed = 1f;
                self.bug.sitting = false;
                self.creature.abstractAI.SetDestination(self.bug.room.GetWorldCoordinate(p.mainBodyChunk.pos));
            };
            On.Spider.Centipede.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Spider first = self.FirstSpider;
                Player p = first != null && BossDirector.IsMinion(first.abstractCreature) ? Prey(first.room) : null;
                if (p == null) return;
                self.prey = p;
                self.preyPos = p.mainBodyChunk.pos;
                self.preyVisualCounter = 0;
                self.hunt = 1f;
            };
            On.BigSpiderAI.TryAddReviveBuddy += (orig, self, candidate) =>
            {
                if (Monsters.Of(candidate?.representedCreature) == "spider_queen") return;
                orig(self, candidate);
            };
            SpiderEgg.Limit = (SpiderEgg.Limiter)((TerraCreature egg, ref int small, ref int big) =>
            {
                if (!(BossDirector.Get("spider_queen") is SpiderQueenBoss q) || !q.Minions.Contains(egg.abstractCreature)) return;
                q.Count(false, out int s, out int b);
                small = Mathf.Clamp(q.Cap("smallCap", 15, 30) - s, 0, small);
                big = Mathf.Clamp(q.Cap("bigCap", 3, 6) - b, 0, big);
            });
            SpiderEgg.Hatched += (egg, born) =>
            {
                if (BossDirector.Get("spider_queen") is SpiderQueenBoss q && q.Minions.Contains(egg.abstractCreature)) q.Minions.AddRange(born);
            };
        }

        // 狼蛛初见生物会先怕、看够一阵才当猎物：直接记成看习惯了。
        private static void Accustom(BigSpiderAI ai)
        {
            for (int i = 0; i < ai.tracker.CreaturesCount; i++)
            {
                Tracker.CreatureRepresentation r = ai.tracker.GetRep(i);
                if (PlayerSys.TerraPlayers.IsTerra(r.representedCreature.realizedCreature) && r.dynamicRelationship?.state is BigSpiderAI.SpiderTrackState st) st.accustomed = 1800;
            }
        }

        private static Player Prey(Room room)
        {
            if (room == null) return null;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Player p && p.AI == null && !p.dead) return p;
            return null;
        }

        internal override Creature Spawn(Room room)
        {
            _host.Root = MonsterData;
            _host.Source = Def.Id;
            _host.Noter = Note;
            _host.SmashPlaced = true;
            Creature c = SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
            _host.Reset();
            _host.Frozen = false;
            _eggCd = Ticks(1.5f);
            _webCd = Ticks(2f);
            _pounceCd = Ticks(2.5f);
            return c;
        }

        internal override void Despawn()
        {
            _host.Reset();
            base.Despawn();
        }

        internal override void Defeated()
        {
            foreach (AbstractCreature ac in Minions)
                if (Monsters.Of(ac) == SpiderEgg.Monster && ac.realizedCreature is TerraCreature n && !n.slatedForDeletetion) n.Die();
            Minions.Clear();
        }

        internal override void FightUpdate(Player player)
        {
            if (!(Body is BigSpider b) || b.room == null) return;
            Minions.RemoveAll(ac => ac.slatedForDeletion || (ac.state?.dead ?? false));
            if (_eggCd > 0) _eggCd--;
            if (_webCd > 0) _webCd--;
            if (_pounceCd > 0) _pounceCd--;
            Creature target = FightTarget(player);
            if (_host.Update(target) && b.Consious && target != null && !_hold) Decide(target, player);
        }

        internal override bool ForceMove(string key, Player p)
        {
            if (key == "hold" || key == "free" || key == "freeze") { _hold = key != "free"; _host.Frozen = key == "freeze"; return true; }
            if (key == _egg.Key) { _egg.Begin(p); return true; }
            if (key == _web.Key) { _web.Begin(p); return true; }
            if (key == _pounce.Key) { _pounce.Begin(p); return true; }
            return false;
        }

        private void Decide(Creature t, Player player)
        {
            if (_eggCd == 0 && _egg.CanLay(t)) { _egg.Begin(t); return; }
            if (_pounceCd == 0 && _pounce.CanPounce(t)) { _pounce.Begin(t); return; }
            if (_webCd == 0 && t == player && _web.CanSpit(player)) _web.Begin(player);
        }

        private void Ended(Move m, Move.Result r)
        {
            if (m == _egg) _eggCd = Ticks(Expert ? _egg.Num("intervalExpert", 4.5f) : _egg.Num("interval", 6f));
            else if (m == _web) _webCd = Ticks(_web.Num("cooldown", 3.5f));
            else if (m == _pounce) _pounceCd = r == Creatures.Moves.Move.Result.Cancelled ? Ticks(0.5f) : Ticks(Expert ? _pounce.Num("cooldownExpert", 3f) : _pounce.Num("cooldown", 4f));
            _host.Rest(0);
        }

        internal bool Expert => WorldOptions.Difficulty != Difficulty.Classic;

        internal int Tier => Mathf.Clamp(Phase, 0, 2);

        internal bool RollSpitter() => _egg.RollSpitter();

        internal float LifeFrac => Health != null ? (float)Health.Life / Health.LifeMax : 1f;

        internal int SacCount
        {
            get
            {
                int n = 0;
                foreach (AbstractCreature ac in Minions) if (Monsters.Of(ac) == SpiderEgg.Monster) n++;
                return n;
            }
        }

        internal int Cap(string key, int classic, int expert)
        {
            float[] r = ContentDb.Floats(ContentDb.Obj(MonsterData, "egg"), key);
            return Mathf.RoundToInt(Expert ? (r.Length > 1 ? r[1] : expert) : (r.Length > 0 ? r[0] : classic));
        }

        internal void Count(bool sacs, out int small, out int big)
        {
            small = big = 0;
            foreach (AbstractCreature ac in Minions)
            {
                if (ac.slatedForDeletion || (ac.state?.dead ?? false)) continue;
                if (Monsters.Of(ac) == SpiderEgg.Monster)
                {
                    if (sacs && ac.realizedCreature is TerraCreature n) { small += (int)n.LocalAi[0]; big++; }
                    continue;
                }
                if (ac.creatureTemplate.type == CreatureTemplate.Type.Spider) small++;
                else big++;
            }
        }
    }

    // 狼蛛身体上的招式宿主：抓住即命中后松开，落地为 bite、空中扑来为 lunge。
    internal sealed class QueenHost : MoveBehavior
    {
        internal BigSpider Spider => Body as BigSpider;

        internal bool Frozen;

        internal override bool SuspendAI => Frozen || base.SuspendAI;

        internal static QueenHost Of(BigSpider b) => b == null ? null : CreatureBehaviors.Get(b) as QueenHost;

        internal override CreatureAttack OnGrab(Creature attacker, Player p) =>
            CreatureAttack.Of(attacker, attacker is BigSpider b && !b.Footing ? "lunge" : "bite", p);
    }

    internal sealed class LayEgg : Move
    {
        private static readonly Vector2[] Sides = { Vector2.down, Vector2.up, Vector2.left, Vector2.right };

        private readonly SpiderQueenBoss _boss;
        private Vector2 _at;
        private SpiderEgg.Mount _mount;
        private bool _spitter;
        private string _why;
        private readonly Vector2[] _stay = new Vector2[2];

        internal LayEgg(QueenHost host, SpiderQueenBoss boss) : base(host, "egg") => _boss = boss;

        internal new float Num(string key, float def) => base.Num(key, def);

        private BigSpider B => ((QueenHost)Host).Spider;

        private int Swarm => Mathf.RoundToInt(Num("swarm", 4f));

        private int SacCap()
        {
            float[] r = ContentDb.Floats(Parameters, _boss.Expert ? "sacsExpert" : "sacs");
            if (r.Length < 2) r = new float[] { 2, 3 };
            return Mathf.RoundToInt(_boss.Tier == 0 ? r[0] : r[1]);
        }

        internal bool CanLay(Creature p)
        {
            _why = "sacs or spiders at cap";
            if (_boss.SacCount >= SacCap()) return false;
            _boss.Count(true, out int small, out int big);
            if (small >= _boss.Cap("smallCap", 15, 30) && big >= _boss.Cap("bigCap", 3, 6)) return false;
            return FindSpot(p, out _at, out _mount);
        }

        internal bool RollSpitter()
        {
            float[] c = ContentDb.Floats(Parameters, "spitterChance");
            return c.Length > 0 && Random.value < c[Mathf.Min(_boss.Tier, c.Length - 1)];
        }

        internal static bool Surface(BigSpider b, float reach, out Vector2 side)
        {
            side = Vector2.zero;
            float best = float.MaxValue;
            foreach (BodyChunk c in b.bodyChunks)
                foreach (Vector2 s in Sides)
                    for (float d = 0f; d <= c.rad + reach && d < best; d += 2f)
                        if (b.room.GetTile(c.pos + s * d).Solid) { best = d; side = s; break; }
            return side != Vector2.zero;
        }

        internal static SpiderEgg.Mount MountOf(Vector2 side) =>
            side.y < 0f ? SpiderEgg.Mount.Floor : side.y > 0f ? SpiderEgg.Mount.Ceiling : side.x < 0f ? SpiderEgg.Mount.WallLeft : SpiderEgg.Mount.WallRight;

        private bool FindSpot(Creature p, out Vector2 at, out SpiderEgg.Mount mount)
        {
            at = Vector2.zero;
            mount = SpiderEgg.Mount.Floor;
            _why = "no surface by the body";
            if (!Surface(B, Num("reach", 20f), out Vector2 side)) return false;
            mount = MountOf(side);
            Room room = B.room;
            BodyChunk a = B.bodyChunks[1];
            Vector2 along = new Vector2(-side.y, side.x);
            if (Vector2.Dot(along, a.pos - B.bodyChunks[0].pos) < 0f) along = -along;
            IntVector2? tile = null;
            foreach (Vector2 from in new[] { a.pos + along * (MonsterBody.HitRadius(a) + 20f), a.pos })
            {
                IntVector2 t = room.GetTilePosition(from);
                if (!Air(room, t)) continue;
                IntVector2 s = new IntVector2((int)side.x, (int)side.y);
                for (int k = 0; k < 3 && Air(room, t + s); k++) t += s;
                if (room.GetTile(t + s).Solid) { tile = t; break; }
            }
            _why = $"no open tile by the abdomen against {mount}";
            if (!tile.HasValue) return false;
            IntVector2 c = tile.Value;
            if (p != null && room.GetTilePosition(p.mainBodyChunk.pos).FloatDist(c) < Num("playerGap", 3f) || TooClose(c, Num("sacGap", 3f))) { _why = "too close to the player or a sac"; return false; }
            Vector2 off = mount == SpiderEgg.Mount.Ceiling ? new Vector2(0f, -6f) : mount == SpiderEgg.Mount.Floor ? new Vector2(0f, 4f) : mount == SpiderEgg.Mount.WallLeft ? new Vector2(4f, 0f) : new Vector2(-4f, 0f);
            at = room.MiddleOfTile(c) + off;
            return true;
        }

        private static bool Air(Room room, IntVector2 t) => room.GetTile(t).Terrain == Room.Tile.TerrainType.Air;

        private bool TooClose(IntVector2 t, float gap)
        {
            Room room = B.room;
            foreach (AbstractCreature ac in _boss.Minions)
                if (Monsters.Of(ac) == SpiderEgg.Monster && ac.realizedCreature != null && room.GetTilePosition(ac.realizedCreature.mainBodyChunk.pos).FloatDist(t) < gap) return true;
            return false;
        }

        internal override void Begin(Creature p)
        {
            if (p != null && !CanLay(p)) { Cancel($"egg: {_why}"); return; }
            _stay[0] = B.bodyChunks[0].pos;
            _stay[1] = B.bodyChunks[1].pos;
            Enter("eggLay", Ticks(Num("telegraph", 0.8f)));
        }

        internal override void Tick(Creature p)
        {
            switch (State)
            {
                case "eggLay":
                    // 雨世界行动暂停时没东西把身体按在表面上，所以钉在原处。
                    for (int i = 0; i < 2; i++) B.bodyChunks[i].vel = (_stay[i] - B.bodyChunks[i].pos) * 0.3f;
                    B.bodyChunks[1].vel += Custom.RNV() * 1.5f;
                    if (T < Len) return;
                    if (!FindSpot(p ?? Host.Target, out _at, out _mount)) { Cancel($"egg: {_why} after telegraph"); return; }
                    Lay();
                    Enter("eggRecover", Ticks(Num("recovery", 0.5f)));
                    return;
                case "eggRecover":
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }

        private void Lay()
        {
            CreatureHealth h = _boss.Health;
            if (h != null && _boss.LifeFrac > Num("freeBelow", 0.1f)) h.Life = Mathf.Max(1, h.Life - Mathf.RoundToInt(h.LifeMax * Num("cost", 0.03f)));
            int hatch = Mathf.RoundToInt((_boss.Expert ? Num("hatchExpert", 6f) : Num("hatch", 7f)) * 60f);
            _spitter = RollSpitter();
            TerraCreature n = SpiderEgg.Lay(B.room, _at, _mount, _spitter, hatch, Swarm);
            if (n == null) return;
            _boss.Minions.Add(n.abstractCreature);
            B.room.PlaySound(SoundID.Big_Spider_Spit, _at, 1f, 0.6f);
            Note($"egg: sac ({Swarm} Spider + {(_spitter ? "SpitterSpider" : "BigSpider")}) on {_mount} at {B.room.GetTilePosition(_at)} ({Vector2.Distance(_at, B.bodyChunks[1].pos):0} px from abdomen), life {h?.Life}/{h?.LifeMax}, sacs {_boss.SacCount}");
        }
    }

    internal sealed class Pounce : Move
    {
        private readonly SpiderQueenBoss _boss;
        private int _left;
        private bool _hit;
        private Vector2 _v;

        internal Pounce(QueenHost host, SpiderQueenBoss boss) : base(host, "pounce") => _boss = boss;

        internal new float Num(string key, float def) => base.Num(key, def);

        private BigSpider B => ((QueenHost)Host).Spider;

        internal bool CanPounce(Creature p)
        {
            if (p == null || !B.Footing) return false;
            float[] r = ContentDb.Floats(Parameters, "range");
            float d = Vector2.Distance(B.mainBodyChunk.pos, MoveBehavior.Center(p));
            return (r.Length < 2 || (d >= r[0] && d <= r[1])) && Solve(p, out _);
        }

        private bool Solve(Creature p, out Vector2 v)
        {
            v = Vector2.zero;
            Vector2 from = B.mainBodyChunk.pos, to = MoveBehavior.Center(p) + new Vector2(0f, Num("aimUp", 12f)), d = to - from;
            if (!B.room.VisualContact(from, to)) return false;
            float rise = Mathf.Max(0f, d.y) + Num("arcHeight", 40f);
            float g = B.gravity * B.room.gravity, maxVx = Num("maxSpeedX", 14f), maxVy = Num("maxSpeedY", 22f);
            int maxT = Ticks(Num("maxAir", 1.5f));
            for (int t = Mathf.Max(6, Mathf.CeilToInt(Mathf.Abs(d.x) / maxVx)); t <= maxT; t++)
            {
                var c = new Vector2(d.x / t, d.y / t + 0.5f * g * t);
                if (c.y > maxVy) continue;
                if (c.y <= 0f || c.y * c.y / (2f * g) < rise) continue;
                if (Clear(from, c, g, t)) { v = c; return true; }
            }
            return false;
        }

        private bool Clear(Vector2 from, Vector2 v, float g, int time)
        {
            Room room = B.room;
            float rad = B.mainBodyChunk.rad + 4f;
            Vector2 pos = from;
            for (int t = 1; t <= time; t++)
            {
                pos += v;
                v.y -= g;
                if (room.GetTile(pos).Solid || room.GetTile(pos + new Vector2(0f, rad)).Solid || room.GetTile(pos + new Vector2(rad, 0f)).Solid || room.GetTile(pos - new Vector2(rad, 0f)).Solid) return false;
                if (t > 3 && t < time && room.GetTile(pos - new Vector2(0f, rad)).Solid) return false;
            }
            return true;
        }

        internal override void Begin(Creature p)
        {
            int[] n = ContentDb.Ints(Parameters, "count");
            _left = Mathf.Max(1, n.Length > _boss.Tier ? n[_boss.Tier] : 1);
            Crouch(Num("telegraph", 0.7f));
        }

        private void Crouch(float sec)
        {
            if (Host.Target == null || !Solve(Host.Target, out _v)) _v = Vector2.zero;
            B.room.PlaySound(SoundID.Big_Spider_Jump_Warning_Rustle, B.mainBodyChunk, false, 1.2f, 0.8f);
            Enter("pounceCrouch", Ticks(sec));
        }

        internal override void Tick(Creature p)
        {
            switch (State)
            {
                case "pounceCrouch":
                    if (p != null)
                    {
                        Vector2 dir = (MoveBehavior.Center(p) - B.mainBodyChunk.pos).normalized;
                        float k = (float)T / Len;
                        B.bodyChunks[0].vel += dir * (k * k) + Custom.RNV() * 0.6f;
                        B.bodyChunks[1].vel -= dir * Mathf.Lerp(0.7f, 2f, k);
                    }
                    if (T < Len) return;
                    Vector2 v = Vector2.zero;
                    if (p == null || !Solve(p, out v)) v = _v;
                    if (v == Vector2.zero) { Cancel("pounce: no arc to player"); return; }
                    _v = v;
                    Launch();
                    return;
                case "pounce":
                    B.footingCounter = 0;
                    B.outOfWaterFooting = 0;
                    Host.SmashBody(Num("smashPad", 6f));
                    if (!_hit && p != null && Host.ContactHit(p, "lunge", _v.x >= 0f ? 1 : -1)) _hit = true;
                    bool head = Touching(B.bodyChunks[0]), tail = Touching(B.bodyChunks[1]);
                    bool landed = T > 3 && (head || tail && B.bodyChunks[0].vel.y <= 0f && Mathf.Abs(B.bodyChunks[0].vel.x) < 2f);
                    if (!landed && T < Len) return;
                    Land();
                    return;
                case "pounceLand":
                    if (T < Len) return;
                    if (--_left > 0 && p != null && Solve(p, out _)) { Crouch(Num("again", 0.4f)); return; }
                    End(Result.Done);
                    return;
            }
        }

        private static bool Touching(BodyChunk c) => c.ContactPoint.x != 0 || c.ContactPoint.y != 0;

        private void Launch()
        {
            B.footingCounter = 0;
            B.outOfWaterFooting = 0;
            B.charging = 0f;
            B.jumping = true;
            B.canBite = 40;
            B.mandiblesCharged = 1f;
            Vector2 dir = _v.normalized;
            Vector2 mid = (B.bodyChunks[0].pos + B.bodyChunks[1].pos) * 0.5f, half = dir * (B.bodyChunkConnections[0].distance * 0.5f);
            B.bodyChunks[0].pos = mid + half;
            B.bodyChunks[1].pos = mid - half;
            foreach (BodyChunk c in B.bodyChunks) c.vel = _v;
            _hit = false;
            B.room.PlaySound(SoundID.Big_Spider_Jump, B.mainBodyChunk, false, 1.3f, 0.8f);
            Note($"pounce: launched {_v.x:0.#},{_v.y:0.#}, {_left - 1} more after");
            Enter("pounce", Ticks(Num("maxAir", 1.5f)));
        }

        private void Land()
        {
            B.jumping = false;
            Host.SmashBody(Num("landPad", 20f));
            foreach (BodyChunk c in B.bodyChunks) c.vel.x *= 0.3f;
            B.room.PlaySound(SoundID.Big_Spider_Jump, B.mainBodyChunk, false, 0.6f, 0.6f);
            Note($"pounce {(_hit ? "hit" : "miss")}, landed after {T} ticks at {B.room.GetTilePosition(B.mainBodyChunk.pos)}");
            Enter("pounceLand", Ticks(_left > 1 ? Num("between", 0.35f) : Num("recovery", 0.8f)));
        }
    }

    internal sealed class SpitWeb : Move
    {
        private readonly SpiderQueenBoss _boss;
        private int _left;

        internal SpitWeb(QueenHost host, SpiderQueenBoss boss) : base(host, "web") => _boss = boss;

        internal new float Num(string key, float def) => base.Num(key, def);

        private BigSpider B => ((QueenHost)Host).Spider;

        internal bool CanSpit(Player p)
        {
            float[] r = ContentDb.Floats(Parameters, "range");
            float d = Vector2.Distance(B.mainBodyChunk.pos, p.mainBodyChunk.pos);
            return (r.Length < 2 || (d >= r[0] && d <= r[1])) && B.room.VisualContact(B.mainBodyChunk.pos, p.mainBodyChunk.pos);
        }

        internal override void Begin(Creature p)
        {
            _left = _boss.Tier >= 1 ? 2 : 1;
            Enter("webAim", Ticks(Num("telegraph", 0.6f)));
        }

        internal override void Tick(Creature p)
        {
            switch (State)
            {
                case "webAim":
                    B.bodyChunks[0].vel.y += 1.1f;
                    if (T < Len) return;
                    Enter("webSpit", Ticks(Num("second", 0.25f)));
                    Fire(p);
                    return;
                case "webSpit":
                    if (T < Len) return;
                    if (--_left > 0) { Enter("webSpit", Ticks(Num("second", 0.25f))); Fire(p); return; }
                    Enter("webRecover", Ticks(Num("recovery", 0.4f)));
                    return;
                case "webRecover":
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }

        private void Fire(Creature t)
        {
            if (!(t is Player p) || p.room == null) return;
            float roomH = WorldSys.FineGrid.For(B.room).Height * 10f;
            Vector2 from = TerraScale.ToTerra(B.mainBodyChunk.pos, roomH), to = TerraScale.ToTerra(MoveBehavior.Center(p), roomH);
            Vector2 v = (to - from).normalized * Num("speed", 10f);
            Projectiles.HostileShots.Fire(p, B, Key, 472, from, v, Mathf.RoundToInt(Num("damage", 10f)));
            B.room.PlaySound(SoundID.Big_Spider_Spit, B.mainBodyChunk.pos, 1f, 0.8f);
            Note($"web: spat at player {Vector2.Distance(B.mainBodyChunk.pos, p.mainBodyChunk.pos):0} px away");
        }
    }
}
