using System;
using System.Collections.Generic;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.Projectiles;
using UnityEngine;
using Random = UnityEngine.Random;

namespace RwTerraria.Bosses.LcKing
{
    [BossBehavior("lc_king")]
    internal sealed class LcKingBoss : Boss
    {
        private const string RouteKey = "lcKing:route", SinceKey = "lcKing:since", MaskKey = "lcKing:mask", Throne = "LC_FINAL";
        internal const string Fear = "fear", Respect = "respect";

        private static LcKingBoss _cur;

        private AbstractCreature _seat;
        private readonly List<AbstractCreature> _attackers = new List<AbstractCreature>();
        private bool _awake, _conceded, _withdrawn, _retired, _returning;
        private int _approach, _rolled = -1, _rearm, _throw, _leap = -1, _leapCd, _phaseSeen, _hall, _ceremony = -1, _baseDefense, _hunt, _homeTicks, _homeJump, _flight;
        private VultureMask _handed;

        internal LcKingBoss() => _cur = this;

        private Dictionary<string, object> Cfg => ContentDb.Obj(Def.Raw, "throne");
        private Scavenger King => _seat?.realizedCreature as Scavenger;
        private float Sec(string key, float fallback) => Ticks(ContentDb.Float(Cfg, key, fallback));

        internal static void Enable()
        {
            On.Scavenger.PlayerHasImmunity += (orig, self, player) =>
                self.room?.abstractRoom.name == Throne ? player.scavengerImmunity > 0 : orig(self, player);
            // 王座房自带的收费标杆只当装饰，不拉拾荒者去站岗
            On.ScavengerOutpost.ScavToBeTracked += (orig, self, scav) =>
                orig(self, scav) && (_cur == null || self.room?.abstractRoom.name != Throne);
            // 切磋和仪式中打中酋长或观众不算攻击事件，不掉好感
            On.SocialEventRecognizer.SocialEvent += (orig, self, id, subject, target, item) =>
            {
                if (_cur == null || !_cur.Ritual(target)) orig(self, id, subject, target, item);
            };
            On.ScavengerAI.IUseARelationshipTracker_UpdateDynamicRelationship += (orig, self, rel) =>
            {
                CreatureTemplate.Relationship r = orig(self, rel);
                return rel.trackerRep.representedCreature.realizedCreature is Player p && _cur != null ? _cur.Relation(self, rel, p, r) : r;
            };
            // 甲只按阶段碎：非王战时雨世界命中不扣血、只当挑衅信号；王战中只留泰拉伤害
            On.Scavenger.Violence += (orig, self, source, dir, chunk, app, type, damage, stun) =>
            {
                // 精英死时从图形模块取面具贴图，房间没被看着时模块是空的
                if (self.Elite && self.graphicsModule == null && self.room?.abstractRoom.name == Throne) self.readyToReleaseMask = true;
                if (!IsKing(self)) { orig(self, source, dir, chunk, app, type, damage, stun); return; }
                if (!BossDirector.IsBody(self)) { CreatureHealth.For(self).Deflected = true; return; }
                int armor = self.armorPieces;
                self.armorPieces = 0;
                orig(self, source, dir, chunk, app, type, PlayerHooks.CurrentExplosion?.killTagHolder is Player ? damage : 0f, stun);
                self.armorPieces = armor;
            };
            // 只有收费中的守卫和切磋中的酋长限制活动范围
            IL.ScavengerAI.Update += il =>
            {
                var c = new ILCursor(il);
                if (!c.TryGotoNext(MoveType.After, i => i.MatchLdstr(Throne))) { Log.Warn("lc_king: no throne check in ScavengerAI.Update"); return; }
                c.Emit(OpCodes.Ldarg_0);
                c.EmitDelegate<Func<string, ScavengerAI, string>>((name, ai) => _cur == null || _cur.Clamped(ai) ? name : "");
            };
            On.MoreSlugcats.ElectricSpear.Electrocute += (orig, self, target) =>
            {
                orig(self, target);
                if (target is Player p && self.thrownBy is Scavenger s && s.King && TerraBody.Of(p) != null && _cur != null)
                    foreach (int buff in ContentDb.Ints(_cur.Cfg, "shockBuffs")) PlayerBuffs.For(p).Add(buff, ContentDb.Int(_cur.Cfg, "shockFrames", 90));
            };
        }

        internal static string Route(RainWorldGame game) => SaveFlags.Value(game, RouteKey);
        internal static void ForceRoute(RainWorldGame game, string route, int ago = 0)
        {
            SaveFlags.SetValue(game, RouteKey, route);
            SaveFlags.SetValue(game, SinceKey, (Stages.Cycle(game) - ago).ToString());
        }

        // 没记的旧存档当作很早以前定下的
        internal static int RouteSince(RainWorldGame game) => int.TryParse(SaveFlags.Value(game, SinceKey), out int since) ? since : int.MinValue / 2;

        internal static int CyclesInFear(RainWorldGame game) => Route(game) == Fear && int.TryParse(SaveFlags.Value(game, SinceKey), out int since) ? Stages.Cycle(game) - since : 0;

        internal static bool IsKing(Creature c) => c is Scavenger s && s.King && s.room?.abstractRoom.name == Throne && _cur?._retired != true;

        private bool Ritual(Creature target)
        {
            if (target == null) return false;
            if (IsKing(target)) return true;
            return CreatureHealth.TryGet(target, out CreatureHealth h) && h.Parry;
        }

        private bool Clamped(ScavengerAI ai) => ai.scavenger.King;

        private CreatureTemplate.Relationship Relation(ScavengerAI ai, RelationshipTracker.DynamicRelationship rel, Player p, CreatureTemplate.Relationship r)
        {
            AbstractCreature me = ai.creature;
            CreatureTemplate.Relationship Attack()
            {
                if (rel.state is ScavengerAI.ScavengerTrackState st) st.taggedViolenceType = ScavengerAI.ViolenceType.Lethal;
                return new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Attacks, 1f);
            }
            // 酋长本不看面具、隔一阵就攻击玩家，退位后只在记仇时还手
            if (_retired && ai.scavenger.King)
                return !Targeting.Masked(p.abstractCreature, ai.scavenger) && Targeting.Grudge(ai.scavenger, p.abstractCreature) ? Attack() : new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f);
            if (me == _seat) return _awake ? Attack() : new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f);
            if (_attackers.Contains(me)) return Attack();
            return p.scavengerImmunity > 0 && Route(me.world.game) == Fear ? new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Afraid, 1f) : r;
        }

        internal override bool Conceded => _conceded;
        internal override bool Withdrawn => _withdrawn;

        internal override Creature Spawn(Room room)
        {
            if (King == null && !Seat(room, SeatTile())) return null;
            CreatureHealth h = CreatureHealth.For(King);
            h.Parry = false;
            h.Deflected = false;
            h.LifeFloor = 0;
            _phaseSeen = 0;
            _hall = 0;
            return King;
        }

        internal override void TesterRestart(RainWorldGame game)
        {
            SaveFlags.SetValue(game, RouteKey, null);
            SaveFlags.SetValue(game, SinceKey, null);
            SaveFlags.SetValue(game, MaskKey, null);
            _seat?.realizedCreature?.Destroy();
            _seat?.Destroy();
            _seat = null;
            _ceremony = -1;
            _retired = false;
        }

        private bool InHall(Player p) => p.room.GetTilePosition(p.mainBodyChunk.pos).x < ContentDb.Int(Cfg, "hallX", 52);

        internal override void IdleUpdate(Player player)
        {
            Room room = player.room;
            if (!Seat(room, SeatTile())) return;
            CreatureHealth h = CreatureHealth.For(King);
            if (_withdrawn)
            {
                _withdrawn = false;
                StartHome("duel called off: player stayed in the hall");
                return;
            }
            if (_returning)
            {
                if (GoHome(King)) Note("back on the throne");
                return;
            }
            if (_awake)
            {
                Approach(player, h);
                return;
            }
            King.kingWaiting = true;
            if (h.Deflected) Wake();
        }

        private void Wake()
        {
            _awake = true;
            _approach = 0;
            King.kingWaiting = false;
            CreatureHealth.For(King).Deflected = false;
            Note("challenged");
        }

        private void Approach(Player player, CreatureHealth h)
        {
            Scavenger k = King;
            _approach++;
            Arm(k);
            Hunt(k, player);
            if (_approach == Ticks(0.5f)) Jump(k, player.mainBodyChunk.pos);
            if (_approach == Sec("grace", 3f) && InHall(player))
            {
                StartHome("player walked away");
                return;
            }
            float dist = Vector2.Distance(k.mainBodyChunk.pos, player.mainBodyChunk.pos);
            bool stands = k.bodyChunks[0].ContactPoint.y < 0 && k.room.GetTilePosition(k.mainBodyChunk.pos).y < ContentDb.Int(Cfg, "groundBelow", 18);
            bool settled = _approach >= Sec("grace", 3f) && (stands || dist < 200f);
            if (!settled && _approach < Sec("maxApproach", 8f)) return;
            Body = k;
            Trigger();
        }

        private void StartHome(string why)
        {
            _awake = false;
            _returning = true;
            _homeTicks = _homeJump = _flight = 0;
            Note($"{why}, returning to the throne");
        }

        // 回王座：站稳或攀着时蓄力，一跳从上方落回座位；腾空时收起它自己的操控，免得被跑动抵掉。
        // 没落到座位就歇一下再跳；到座位才复位，迟迟回不去时趁没人看见放回去。
        private bool GoHome(Scavenger k)
        {
            if (k?.room == null) return true;
            Vector2 seat = k.room.MiddleOfTile(SeatTile());
            int late = Ticks(ContentDb.Float(Def.Raw, "retreatSeconds", 12f));
            // 座位在王座平台上方几格的半空，落到平台上座位下方就算到
            Vector2 d = k.mainBodyChunk.pos - seat;
            bool arrived = Mathf.Abs(d.x) < 40f && d.y > -140f && d.y < 30f;
            if (!arrived && (++_homeTicks < late || InView(k) && _homeTicks < late * 3))
            {
                bool grounded = k.bodyChunks[0].ContactPoint.y < 0 || k.bodyChunks[1].ContactPoint.y < 0;
                if (_flight > 0)
                {
                    if (--_flight > 0 && !(grounded && _flight < Ticks(2.5f) - 5)) return false;
                    _flight = 0;
                    _homeJump = -Ticks(1f);
                }
                k.kingWaiting = false;
                if (_homeJump < 0) _homeJump++;
                else if (_homeJump > 0)
                {
                    if (--_homeJump > 0 || !Vault(k, seat, true)) return false;
                    k.kingWaiting = true;
                    _flight = Ticks(2.5f);
                    Note($"leaps back to the throne from {k.room.GetTilePosition(k.mainBodyChunk.pos)}");
                }
                else if (k.Consious && (grounded || k.movMode == Scavenger.MovementMode.Climb) && Vault(k, seat, false))
                {
                    _homeJump = 16;
                    (k.graphicsModule as ScavengerGraphics)?.ShockReaction(1f);
                }
                return false;
            }
            if (!arrived) Note("could not reach the throne in time");
            Reseat(CreatureHealth.For(k));
            _returning = false;
            return true;
        }

        private void Reseat(CreatureHealth h)
        {
            _awake = false;
            h.Parry = true;
            h.Deflected = false;
            h.Life = h.LifeMax;
            if (_baseDefense > 0) h.Defense = _baseDefense;
            _baseDefense = 0;
            Phase = 0;
            Scavenger k = King;
            k.LoseAllGrasps();
            k.armorPieces = 3;
            foreach (BodyChunk ch in k.bodyChunks) ch.HardSetPosition(k.room.MiddleOfTile(SeatTile()));
            k.kingWaiting = true;
        }

        private RWCustom.IntVector2 SeatTile() => Def.Spawn ?? new RWCustom.IntVector2(135, 27);

        private bool Seat(Room room, RWCustom.IntVector2 tile)
        {
            if (_seat != null && !_seat.slatedForDeletion && !_seat.state.dead && _seat.realizedCreature?.room == room) return true;
            if (!room.readyForAI) return false;
            _seat = null;
            _awake = _conceded = _retired = _returning = false;
            AbstractCreature ac = Monsters.Create(Def.Id, room.world, room.GetWorldCoordinate(tile), room.game.GetNewID());
            if (ac == null) return false;
            ac.ID.setAltSeed(8875);
            ac.ignoreCycle = true;
            ac.saveCreature = false;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            _seat = ac;
            if (King == null) return false;
            CreatureHealth.For(King).Parry = true;
            Note("chief seated");
            return true;
        }

        private static AbstractCreature Elite(Room room, WorldCoordinate pos)
        {
            AbstractCreature g = Monsters.Create("ScavengerElite", room.world, pos, room.game.GetNewID());
            if (g == null) return null;
            g.ignoreCycle = true;
            g.saveCreature = false;
            (g.abstractAI as ScavengerAbstractAI)?.InitGearUp();
            return g;
        }

        private void FromPipes(Room room, int count)
        {
            int[] exits = room.abstractRoom.connections;
            if (exits.Length == 0) return;
            int node = Random.Range(0, exits.Length);
            for (int i = 0; i < count; i++)
            {
                AbstractCreature e = Elite(room, new WorldCoordinate(room.abstractRoom.index, -1, -1, node));
                if (e == null) return;
                room.abstractRoom.AddEntity(e);
                e.RealizeInRoom();
                _attackers.Add(e);
            }
        }

        private static int Ground(Room room, int x)
        {
            for (int y = 1; y < room.TileHeight; y++)
                if (!room.GetTile(x, y).Solid && room.GetTile(x, y - 1).Solid) return y;
            return 1;
        }

        private void Arm(Scavenger k)
        {
            if (--_rearm > 0 || !k.Consious) return;
            _rearm = (int)Sec("rearmSeconds", 1.5f);
            string[] gear = ContentDb.Strs(PhaseData, "gear");
            if (gear.Length == 0) gear = new[] { "spear" };
            int want = ContentDb.Int(Cfg, "carried", 2), held = 0;
            foreach (Creature.Grasp g in k.grasps) if (g?.grabbed is Weapon) held++;
            for (int i = 0; i < k.grasps.Length && held < want; i++)
            {
                if (k.grasps[i] != null) continue;
                PhysicalObject item = NewGear(k, gear[Random.Range(0, gear.Length)]);
                if (item != null && k.Grab(item, i, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, true, false)) held++;
            }
        }

        private static PhysicalObject NewGear(Scavenger k, string kind)
        {
            Room room = k.room;
            switch (kind)
            {
                case "bomb": return RwItems.SpawnObject(room, RwItems.Get(RwItems.ScavengerBomb), k.mainBodyChunk.pos);
                case "flare": return RwItems.SpawnObject(room, RwItems.Get(RwItems.FlareBomb), k.mainBodyChunk.pos);
            }
            var spear = kind == "electric"
                ? new AbstractSpear(room.world, null, k.abstractCreature.pos, room.game.GetNewID(), false, true)
                : new AbstractSpear(room.world, null, k.abstractCreature.pos, room.game.GetNewID(), kind == "explosive");
            room.abstractRoom.AddEntity(spear);
            spear.RealizeInRoom();
            // 不标掉的话同一拍被投出扎中人，下一拍会清空扎着的对象、之后每帧报错
            spear.realizedObject.sticksRespawned = true;
            return spear.realizedObject;
        }

        private void Throw(Scavenger k, Player player)
        {
            if (--_throw > 0 || !k.Consious || player == null || k.room != player.room) return;
            k.CycleItemIntoPrimaryHand();
            Vector2 from = k.mainBodyChunk.pos, at = player.mainBodyChunk.pos;
            if (!(k.grasps[0]?.grabbed is Weapon w) || !k.room.VisualContact(from, at) || Vector2.Distance(from, at) > ContentDb.Float(Cfg, "throwRange", 70f) * 20f)
            {
                _throw = 10;
                return;
            }
            float dist = Vector2.Distance(from, at);
            if (!(w is Spear) && dist < ContentDb.Float(Cfg, "bombMin", 8f) * 20f)
            {
                _throw = 10;
                return;
            }
            at += (player.mainBodyChunk.pos - player.mainBodyChunk.lastPos) * (dist / 30f);
            if (!(w is Spear)) at.y += dist * 0.2f;
            k.Throw((at - from).normalized);
            _throw = (int)Ticks(ContentDb.Float(PhaseData, "throw", 1.6f));
        }

        private void Leap(Scavenger k, Player player)
        {
            float every = ContentDb.Float(PhaseData, "leapEvery", 0f);
            if (every <= 0f || !k.Consious || player == null) return;
            Vector2 d = player.mainBodyChunk.pos - k.mainBodyChunk.pos;
            if (_leap < 0)
            {
                if (--_leapCd > 0 || d.magnitude < 200f) return;
                _leap = 16;
                (k.graphicsModule as ScavengerGraphics)?.ShockReaction(1f);
                return;
            }
            if (--_leap > 0) return;
            _leap = -1;
            _leapCd = Ticks(every);
            Jump(k, player.mainBodyChunk.pos);
        }

        // 抛物线落到 to，往上跳时过了顶点再落下；横向不超过 18、起跳不超过 32，且一路不撞墙才跳
        private static bool Vault(Scavenger k, Vector2 to, bool go)
        {
            Vector2 d = to - k.mainBodyChunk.pos;
            float time = Mathf.Max(30f, Mathf.Abs(d.x) / 18f, d.y > 0f ? 1.3f * Mathf.Sqrt(2f * d.y / k.gravity) : 0f);
            var v = new Vector2(d.x / time, d.y / time + 0.5f * k.gravity * time);
            if (v.y > 32f) return false;
            Vector2 p = k.mainBodyChunk.pos, step = v;
            for (int t = 0; t < time; t++)
            {
                p += step;
                step.y -= k.gravity;
                if (k.room.GetTile(p).Solid || k.room.GetTile(p + new Vector2(0f, 20f)).Solid) return false;
            }
            if (go) foreach (BodyChunk ch in k.bodyChunks) ch.vel = v;
            return true;
        }

        private static void Jump(Scavenger k, Vector2 to)
        {
            Vector2 d = to - k.mainBodyChunk.pos;
            const float time = 32f;
            var v = new Vector2(Mathf.Clamp(d.x / time, -18f, 18f), Mathf.Clamp(d.y / time + 0.5f * k.gravity * time, 8f, 26f));
            foreach (BodyChunk ch in k.bodyChunks) ch.vel = v;
        }

        private void Hunt(Scavenger k, Player player)
        {
            if (--_hunt > 0 || player?.room != k.room) return;
            _hunt = 40;
            k.AI.tracker.SeeCreature(player.abstractCreature);
            if (Vector2.Distance(k.mainBodyChunk.pos, player.mainBodyChunk.pos) > ContentDb.Float(Cfg, "huntBeyond", 25f) * 20f)
                k.abstractCreature.abstractAI.SetDestination(k.room.GetWorldCoordinate(player.mainBodyChunk.pos));
        }

        private void Rescue(Scavenger k)
        {
            RWCustom.IntVector2 t = k.room.GetTilePosition(k.mainBodyChunk.pos);
            if (t.y < k.room.TileHeight + 5 && t.x >= -5 && t.x < k.room.TileWidth + 5) return;
            Vector2 at = k.room.MiddleOfTile(FootTile(k.room));
            foreach (BodyChunk ch in k.bodyChunks)
            {
                ch.HardSetPosition(at);
                ch.vel = Vector2.zero;
            }
            Note($"rescued from {t}");
        }

        private void BreakShell(Scavenger k)
        {
            k.room.PlaySound(SoundID.Spear_Fragment_Bounce, k.firstChunk);
            k.armorPieces = Mathf.Max(0, k.armorPieces - 1);
            if (k.graphicsModule is ScavengerGraphics g)
            {
                var shell = g.shells[Mathf.Clamp(k.armorPieces, 0, g.shells.Length - 1)];
                k.room.AddObject(new CentipedeShell(k.mainBodyChunk.pos, RWCustom.Custom.RNV() * 8f, g.shells[0].hue, g.shells[0].saturation, shell.scaleX, shell.scaleY));
            }
            k.Stun(ContentDb.Int(Cfg, "breakStun", 80));
            CreatureHealth h = Health;
            if (h != null)
            {
                if (_baseDefense == 0) _baseDefense = h.Defense;
                h.Defense = _baseDefense + ContentDb.Int(PhaseData, "defense", 0);
            }
            Note($"shell broke, {k.armorPieces} left");
        }

        internal override void FightUpdate(Player player)
        {
            CreatureHealth h = Health;
            Scavenger k = King;
            if (h == null || k == null) return;
            if (_phaseSeen != Phase)
            {
                _phaseSeen = Phase;
                BreakShell(k);
            }
            Rescue(k);
            Arm(k);
            Hunt(k, player);
            Throw(k, player);
            Leap(k, player);
            Flares(k.room);
            _hall = InHall(player) ? _hall + 1 : 0;
            if (_hall >= Sec("hallSeconds", 5f))
            {
                _withdrawn = true;
                return;
            }
            if (Phase < Def.Phases.Count - 1) return;
            h.LifeFloor = Mathf.RoundToInt(h.LifeMax * ContentDb.Float(Cfg, "yieldLife", 0.15f));
            if (h.Life <= h.LifeFloor) _conceded = true;
        }

        private void Flares(Room room)
        {
            int buff = ContentDb.Int(Cfg, "flareBuff", 0);
            if (buff <= 0) return;
            foreach (PhysicalObject o in room.physicalObjects[1])
            {
                if (!(o is FlareBomb f) || f.burning <= 0f) continue;
                foreach (AbstractCreature pa in room.game.Players)
                    if (pa.realizedCreature is Player p && p.room == room && TerraBody.Of(p) != null && room.VisualContact(f.firstChunk.pos, p.mainBodyChunk.pos)
                        && Vector2.Distance(f.firstChunk.pos, p.mainBodyChunk.pos) < ContentDb.Float(Cfg, "flareRange", 20f) * 20f)
                        PlayerBuffs.For(p).Add(buff, ContentDb.Int(Cfg, "flareFrames", 150));
            }
        }

        internal override void Despawn()
        {
            _seat = null;
            _awake = _withdrawn = _returning = false;
            _baseDefense = 0;
            base.Despawn();
        }

        internal override void BeginRetreat()
        {
            base.BeginRetreat();
            StartHome("player fell");
        }

        internal override bool Retreat() => GoHome(King);

        internal override void Rejoin()
        {
            _returning = false;
            _awake = true;
            if (King is Scavenger k) k.kingWaiting = false;
            base.Rejoin();
        }

        // 坐回王座的酋长留在场上，下次挑战还是这一只
        internal override void Rest()
        {
            if (King == null) base.Rest();
            else Body = null;
        }

        internal override void Defeated()
        {
            Scavenger k = Body as Scavenger;
            Room room = k?.room ?? Room;
            RainWorldGame game = room.game;
            SetRoute(game, _conceded ? Respect : Fear);
            _awake = false;
            if (!_conceded || k == null)
            {
                if (k == null || !k.readyToReleaseMask) ChiefMask.Spawn(room, k != null ? k.mainBodyChunk.pos : room.MiddleOfTile(SeatTile()));
                _seat = null;
                return;
            }
            _conceded = false;
            _ceremony = 0;
            CreatureHealth h = CreatureHealth.For(k);
            h.Parry = true;
            h.Deflected = false;
            k.LoseAllGrasps();
            k.kingWaiting = true;
        }

        private void SetRoute(RainWorldGame game, string route)
        {
            ForceRoute(game, route);
            Note($"route {route}");
        }

        internal override void DownUpdate(Player player)
        {
            Room room = player?.room;
            if (room == null || player.inShortcut) return;
            RainWorldGame game = room.game;
            string route = Route(game);
            if (route == Fear) Usurp(room);
            if (room.abstractRoom.name != Throne) { MaskTaken(game); return; }
            if (route == Respect) Attend(player, room);
            if (_ceremony < 0 && !MaskTaken(game) && !MaskInRoom(room)) ChiefMask.Spawn(room, room.MiddleOfTile(FootTile(room)));
        }

        private bool MaskTaken(RainWorldGame game)
        {
            if (SaveFlags.Value(game, MaskKey) != null) return true;
            foreach (AbstractCreature pa in game.Players)
            {
                if (!(pa.realizedCreature is Player p) || TerraBody.Of(p) == null) continue;
                PlayerInventory inv = PlayerInventory.For(p);
                bool has = ChiefMask.Is(inv.Armor[0]) || ChiefMask.Is(inv.VanityArmor[0]) || ChiefMask.Is(inv.Mouse) || Array.Exists(inv.Slots, ChiefMask.Is);
                if (!has) continue;
                SaveFlags.SetValue(game, MaskKey, "taken");
                return true;
            }
            return false;
        }

        private static bool MaskInRoom(Room room)
        {
            foreach (List<PhysicalObject> layer in room.physicalObjects)
                foreach (PhysicalObject o in layer)
                    if (o is VultureMask m && m.maskGfx.ScavKing) return true;
            return false;
        }

        private RWCustom.IntVector2 FootTile(Room room)
        {
            int x = ContentDb.Int(Cfg, "footAt", 128);
            return new RWCustom.IntVector2(x, Ground(room, x));
        }

        // 认输仪式只走一次：交出面具后酋长不再回来
        private void Attend(Player player, Room room)
        {
            if (_ceremony < 0) return;
            Scavenger k = King;
            if (k != null && k.room == room && !k.dead) Ceremony(k, player);
            else _ceremony = -1;
        }

        private void Ceremony(Scavenger k, Player player)
        {
            int t = _ceremony++;
            k.kingWaiting = true;
            if (t == Ticks(1f))
            {
                k.readyToReleaseMask = true;
                _handed = ChiefMask.Spawn(k.room, k.mainBodyChunk.pos);
                if (_handed != null) k.Grab(_handed, 0, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, true, false);
            }
            if (t == Ticks(2.5f) && _handed != null)
            {
                k.ReleaseGrasp(0);
                Vector2 d = player.mainBodyChunk.pos - _handed.firstChunk.pos;
                const float time = 24f;
                _handed.firstChunk.vel = new Vector2(Mathf.Clamp(d.x / time, -20f, 20f), Mathf.Clamp(d.y / time + 0.5f * _handed.gravity * time, 4f, 20f));
                _handed = null;
            }
            if (t >= Ticks(2.5f) && k.animation is Scavenger.DirectAwayThroneAnimation && k.AI.tracker.RepresentationForCreature(player.abstractCreature, true) is Tracker.CreatureRepresentation rep)
                k.animation = new Scavenger.GeneralPointAnimation(k, rep, k.room.MiddleOfTile(SeatTile()), new List<Tracker.CreatureRepresentation>());
            if (t < Ticks(ContentDb.Float(Cfg, "ceremony", 4f))) return;
            _ceremony = -1;
            k.kingWaiting = false;
            CreatureHealth h = CreatureHealth.For(k);
            h.Parry = false;
            h.LifeFloor = 0;
            _retired = true;
            Note("ceremony done");
        }

        private void Usurp(Room room)
        {
            int cycle = Stages.Cycle(room.game);
            if (_rolled == cycle || room.abstractRoom.shelter || room.abstractRoom.gate || !room.readyForAI) return;
            if (CyclesInFear(room.game) < ContentDb.Int(Cfg, "usurperAfter", 3)) return;
            _rolled = cycle;
            if (Random.value >= ContentDb.Float(Cfg, "usurperChance", 0.25f)) return;
            FromPipes(room, ContentDb.Int(Cfg, "usurpers", 2));
            Note($"usurpers arrive in {room.abstractRoom.name}");
        }
    }
}
