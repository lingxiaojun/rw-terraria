using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>弹幕（玩家与敌方共用）：泰拉 px、帧，y 向下，原点房间左上角，Position 为碰撞箱左上角。</summary>
    internal sealed class Proj
    {
        internal RotRope Rope;
        internal KingTusk Tusk;
        internal PhysicalObject Carried;
        internal ProjDef Def { get; private set; }
        internal readonly ProjectileHost Host;
        internal readonly ProjAi Behavior;
        internal readonly ProjType Rule;
        internal readonly ItemDef Item;
        internal Room Room;
        internal readonly int Serial = ++_serials;
        private static int _serials;

        internal Vector2 Position, Velocity, OldVelocity, OldPosition;
        internal int Width, Height, TimeLeft, Penetrate, MaxPenetrate, Damage, OriginalDamage, Alpha, Frame, FrameCounter;
        internal int Direction = 1, SpriteDirection = 1, SoundDelay, NumUpdates, ExtraUpdates, LocalCooldown, ArmorPenetration;
        internal int MinionPos;
        internal float KnockBack, Rotation, Scale, Light;
        internal readonly float[] Ai = new float[3], LocalAi = new float[3];
        internal bool Active = true, TileCollide, Friendly, Hostile, Melee, Ranged, Magic, OwnerHitCheck, Wet;
        internal string HostileSource;
        internal AbstractCreature HostileOwner;
        internal bool Deflected;
        internal bool NpcProj;
        internal Creature[] Aimed = new Creature[0];
        internal readonly Dictionary<Creature, int> LocalImmune = new Dictionary<Creature, int>();
        internal readonly Vector2[] OldPos;
        internal readonly float[] OldRot;
        internal int Age;
        internal int RemoteSerial;

        internal Proj(ProjectileHost host, ProjDef def, ItemDef item)
        {
            Host = host;
            Def = def;
            Item = item;
            Behavior = ProjAi.For(def.AiStyle, def.Type);
            Rule = ProjType.For(def.Type);
            Width = def.Width;
            Height = def.Height;
            TimeLeft = def.TimeLeft;
            Penetrate = MaxPenetrate = def.Penetrate;
            ExtraUpdates = def.ExtraUpdates;
            Alpha = def.Alpha;
            Scale = def.Scale;
            TileCollide = def.TileCollide;
            Friendly = def.Friendly;
            Hostile = def.Hostile;
            Melee = def.Melee;
            Ranged = def.Ranged;
            Magic = def.Magic;
            Light = def.Light;
            ArmorPenetration = def.ArmorPenetration + (item?.ArmorPenetration ?? 0);
            OwnerHitCheck = def.OwnerHitCheck;
            LocalCooldown = def.LocalCooldown;
            OldPos = new Vector2[Mathf.Max(1, def.TrailLength)];
            OldRot = new float[OldPos.Length];
        }

        internal int Type => Def.Type;
        internal bool Summoned => Def.Minion || Def.Sentry || Def.MinionShot || Def.SentryShot;

        internal void ChangeType(int type)
        {
            ProjDef d = ProjDef.Get(type);
            if (d != null && d.AiStyle == Def.AiStyle) Def = d;
        }
        internal int MaxUpdates => ExtraUpdates + 1;
        internal ItemUser Owner => Host.Owner;
        internal PlayerSys.PlayerBody OwnerBody => Host.OwnerBody;

        internal Vector2 Center
        {
            get => Position + new Vector2(Width * 0.5f, Height * 0.5f);
            set => Position = value - new Vector2(Width * 0.5f, Height * 0.5f);
        }

        internal Rect Box => new Rect(Position.x, Position.y, Width, Height);

        internal float Distance(Vector2 p) => Vector2.Distance(Center, p);
        internal Vector2 DirectionTo(Vector2 p) => SafeNormalize(p - Center, Vector2.zero);

        internal static Vector2 SafeNormalize(Vector2 v, Vector2 fallback) => v.sqrMagnitude < 1e-12f || float.IsNaN(v.x) || float.IsNaN(v.y) ? fallback : v.normalized;

        private bool _killing;

        internal void Kill()
        {
            if (!Active || _killing) return;
            _killing = true;
            TimeLeft = 0;
            Owner.TryCancelChannel(this);
            if (!Host.SilentKills) ProjKillSound.Play(this);
            if (Rule == null || !Rule.OnKill(this)) Behavior.OnKill(this);
            Active = false;
        }

        // 钻管时拴在手上的、换房时留在原房间的弹幕直接收走，不走 OnKill
        internal void Vanish()
        {
            if (!Active) return;
            TimeLeft = 0;
            Owner.TryCancelChannel(this);
            Active = false;
        }

        internal void Resize(int w, int h)
        {
            Vector2 c = Center;
            Width = w;
            Height = h;
            Center = c;
        }

        internal void Update()
        {
            if (!Active) return;
            Tick(LocalImmune);
            for (NumUpdates = ExtraUpdates; NumUpdates >= 0 && Active; )
            {
                NumUpdates--;
                Age++;
                if (NumUpdates == -1 && (Def.Minion || Def.Sentry)) Damage = (int)(OriginalDamage * Owner.Stats.MinionDamage + 5E-06f);
                Rect bounds = Host.RoomBounds;
                if (Def.AiStyle != 3 && !Def.Minion && !bounds.Contains(Center)) { Kill(); return; }
                OldVelocity = Velocity;
                if (SoundDelay > 0) SoundDelay--;
                Vector2 wetVelocity = Velocity;
                Behavior.AI(this);
                if (Active) Rule?.PostAI(this);
                if (!Active) return;
                bool submerged = Room.PointSubmerged(Host.ToRoom(Center));
                Wet = !Def.IgnoreWater && submerged;
                Splash(submerged);
                if (submerged && Def.DestroyedByWater) { Kill(); return; }
                OldPosition = Position;
                HandleMovement(wetVelocity);
                if (!Active) return;
                if (Behavior.AutoDirection ?? AutoDirection()) Direction = Velocity.x < 0f ? -1 : 1;
                ProjLight.Emit(this);
                Behavior.AfterMove(this);
                DealDamage();
                UpdateTrail();
                if (--TimeLeft <= 0) Kill();
                if (Penetrate == 0) Kill();
            }
        }

        private bool _splashWet;
        private int _wetCount;

        private void Splash(bool submerged)
        {
            if (!Def.IgnoreWater)
            {
                if (submerged)
                {
                    if (_wetCount == 0 && !_splashWet) ProjSound.Play(this, Audio.TerraSoundID.Splash, Position);
                    _splashWet = true;
                }
                else if (_splashWet)
                {
                    _splashWet = false;
                    if (_wetCount == 0)
                    {
                        _wetCount = 10;
                        ProjSound.Play(this, Audio.TerraSoundID.Splash, Position);
                    }
                }
            }
            if (_wetCount > 0) _wetCount--;
        }

        private void UpdateTrail()
        {
            int mode = Def.TrailingMode;
            if (mode == 1 && FrameCounter != 0 && OldPos[0] != Vector2.zero) return;
            Vector2 follow = mode == 4 && NumUpdates == 0 ? OwnerBody.Velocity : Vector2.zero;
            for (int i = OldPos.Length - 1; i > 0; i--)
            {
                OldPos[i] = OldPos[i - 1] + (OldPos[i - 1] != Vector2.zero ? follow : Vector2.zero);
                OldRot[i] = OldRot[i - 1];
            }
            OldPos[0] = Position;
            OldRot[0] = mode == 5 ? Mathf.Atan2(Velocity.y, Velocity.x) : Rotation;
            if (mode != 3) return;
            for (int i = OldPos.Length - 1; i > 0; i--)
            {
                if (OldPos[i] == Vector2.zero) continue;
                if (Vector2.Distance(OldPos[i], OldPos[i - 1]) > 2f) OldPos[i] = Vector2.Lerp(OldPos[i], OldPos[i - 1], 0.65f);
                Vector2 d = SafeNormalize(OldPos[i - 1] - OldPos[i], Vector2.zero);
                OldRot[i] = Mathf.Atan2(d.y, d.x);
            }
        }

        private static readonly List<Creature> Keys = new List<Creature>();

        private static void Tick(Dictionary<Creature, int> d)
        {
            if (d.Count == 0) return;
            Keys.Clear();
            Keys.AddRange(d.Keys);
            foreach (Creature c in Keys)
                if (d[c] > 0) d[c]--;
        }

        private void HandleMovement(Vector2 wetVelocity)
        {
            bool hit = false;
            Vector2 last = Velocity;
            if (TileCollide)
            {
                Behavior.CollisionSize(this, out int cw, out int ch);
                Vector2 off = new Vector2((Width - cw) * 0.5f, (Height - ch) * 0.5f);
                Vector2 at = Position + off;
                bool fall = Behavior.FallThrough(this);
                var t = new TerraTiles(FineGrid.For(Room));
                int step = Mathf.Clamp(Mathf.Min(cw, ch), 3, 16);
                if (Velocity.magnitude > step)
                {
                    Vector2 dir = Velocity.normalized, total = Vector2.zero;
                    if (TerraCollision.TileCollision(t, at, Velocity, cw, ch, fall, fall, out _, out _, out _).y == 0f) dir.y = 0f;
                    float left = Velocity.magnitude;
                    for (int n = 0; left > 0f && n < 300; n++)
                    {
                        float seg = Mathf.Min(left, step);
                        left -= seg;
                        Vector2 v = TerraCollision.TileCollision(t, at, dir * seg, cw, ch, fall, fall, out _, out _, out _);
                        at += v;
                        Vector4 sl = TerraCollision.SlopeCollision(t, at, v, cw, ch, true, out _, out _);
                        if (sl.x != at.x || sl.y != at.y) { Position += new Vector2(sl.x, sl.y) - at; hit = true; }
                        at = new Vector2(sl.x, sl.y);
                        total += new Vector2(sl.z, sl.w);
                    }
                    if (Mathf.Abs(total.x - last.x) < 1e-4f) total.x = last.x;
                    if (Mathf.Abs(total.y - last.y) < 1e-4f) total.y = last.y;
                    Velocity = total;
                }
                else
                {
                    Velocity = TerraCollision.TileCollision(t, at, Velocity, cw, ch, fall, fall, out _, out _, out _);
                    Vector4 sl = TerraCollision.SlopeCollision(t, at, Velocity, cw, ch, true, out _, out _);
                    if (sl.x != at.x || sl.y != at.y) hit = true;
                    Position = new Vector2(sl.x, sl.y) - off;
                    Velocity = new Vector2(sl.z, sl.w);
                }
                if (last != Velocity) hit = true;
                if (Wet)
                {
                    wetVelocity = Velocity * 0.5f;
                    if (Velocity.x != last.x) wetVelocity.x = Velocity.x;
                    if (Velocity.y != last.y) wetVelocity.y = Velocity.y;
                }
            }
            if (hit && (Rule?.OnTileCollide(this, last) ?? Behavior.OnTileCollide(this, last)))
            {
                Position += Velocity;
                Kill();
                return;
            }
            if (Behavior.Anchored(this)) return;
            Position += Wet && !Def.IgnoreWater ? wetVelocity : Velocity;
        }

        private void DealDamage()
        {
            if (Damage <= 0 || !Behavior.CanDamage(this)) return;
            Rect box = Behavior.DamageHitbox(this);
            if (Friendly)
            {
                WorldSys.Cobwebs.Cut(Room, box);
                DamageCreatures(box, Position - OldPosition);
            }
            if (Hostile && Active) DamagePlayer(box, Host.Player, Position - OldPosition);
        }

        internal void MirrorFrame(Player local)
        {
            OldPosition = Position;
            Position += Velocity;
            Age++;
            UpdateTrail();
            if (Hostile && Damage > 0 && local != null && local.room == Room) DamagePlayer(Behavior.DamageHitbox(this), local, Position - OldPosition);
        }

        internal void ExplodeHostile(Rect box)
        {
            if (Damage <= 0) return;
            bool active = Active;
            Active = true;
            DamagePlayer(box, Host.Player, Vector2.zero);
            Active = active;
        }

        internal void Explode(Rect box)
        {
            if (Damage <= 0) return;
            bool active = Active;
            Active = true;
            DamageCreatures(box, Vector2.zero);
            Active = active;
        }

        private void DamageCreatures(Rect box, Vector2 sweep)
        {
            bool local = Def.LocalImmunity, stat = Def.StaticImmunity, direct = !Summoned;
            foreach (Creature c in ItemUser.Targets(Room, Aimed))
            {
                if (!Active || Damage <= 0) return;
                if (!direct && Targeting.IsFriendly(c)) continue;
                bool ready = (!local && !stat) || (local && (!LocalImmune.TryGetValue(c, out int li) || li == 0)) || (stat && ProjectileHost.StaticReady(Type, c));
                if (!ready) continue;
                bool single = MaxPenetrate == 1 && !local && !stat;
                if (Host.NpcImmune(c) > 0 && !single) continue;
                if (OwnerHitCheck && !Host.CanHitWithMelee(c)) continue;
                bool? custom = Behavior.Colliding(this, c, box);
                if (!(custom ?? Host.Overlaps(c, box, sweep))) continue;
                Hit(c, out bool stop);
                if (stop) return;
            }
        }

        private void DamagePlayer(Rect box, Player pl, Vector2 sweep)
        {
            if (pl.dead || pl.inShortcut) return;
            PlayerSys.PlayerHealth h = PlayerSys.PlayerHealth.For(pl);
            if (h.Dead || h.Immune > 0) return;
            PlayerSys.PlayerBody pb = PlayerSys.PlayerBody.For(pl);
            Rect body = pb.Body;
            if (!(Behavior.CollidingPlayer(this, body) ?? Geom.LineHits(Geom.Inflate(body, box.width * 0.5f, box.height * 0.5f), box.center - sweep, box.center, 0f))) return;
            if (Combat.PlayerShield.TryParryShot(pl, Center.x, Velocity, "proj " + Type)) return;
            if (Combat.CentiArmor.TryRepel(pl, Host.ToRoom(Center), Velocity, Damage * 2, "proj " + Type))
            {
                Velocity = -Velocity;
                return;
            }
            int dir = pb.Center.x < Center.x ? -1 : 1;
            if (h.Hit(new PlayerSys.Hurt { Source = HostileSource ?? "proj " + Type, Damage = Damage * 2, Dir = dir, From = Host.ToRoom(Center) })) Rule?.OnHitPlayer(this, pl);
        }

        internal int CritChance()
        {
            PlayerSys.PlayerStats st = Owner.Stats;
            if (NpcProj) return 0;
            if (Melee) return st.MeleeCrit;
            if (Ranged) return st.RangedCrit;
            if (Magic) return st.MagicCrit;
            return 0;
        }

        private void Hit(Creature c, out bool stop)
        {
            stop = false;
            int damage = Damage;
            float kb = KnockBack;
            int dir = Direction;
            Behavior.ModifyHit(this, c, ref damage, ref kb, ref dir);
            int crit = CritChance(), calc = damage;
            WhipTags.For(Host.Player).ModifyHit(this, c, ref damage);
            bool isCrit = Behavior.ForceCrit(this, c) || Random.Range(1, 101) <= crit;
            Combat.PlayerHits.Projectile(this, c, damage, kb, dir, isCrit);
            if (Deflected)
            {
                Deflected = false;
                if (StopsOnShield())
                {
                    Kill();
                    stop = true;
                    return;
                }
            }
            WhipTags.For(Host.Player).OnHit(this, c, calc);
            Behavior.OnHit(this, c);
            bool keepsImmunity = Penetrate != 1 || Def.SingleHitImmunity;
            if (Def.StaticImmunity)
            {
                if (keepsImmunity)
                {
                    Host.SetNpcImmune(c, 0);
                    ProjectileHost.SetStatic(Type, c, Def.StaticCooldown);
                }
            }
            else if (Def.LocalImmunity && LocalCooldown != -2)
            {
                Host.SetNpcImmune(c, 0);
                LocalImmune[c] = LocalCooldown;
            }
            else if (keepsImmunity) Host.SetNpcImmune(c, 10);
            if (Penetrate > 0)
            {
                Penetrate--;
                if (Penetrate == 0)
                {
                    if (Def.StopsAfterPenetrate)
                    {
                        Penetrate = -1;
                        Damage = 0;
                    }
                    stop = true;
                }
            }
        }

        internal bool SolidAt(Vector2 p) => Host.SolidAt(p);

        private bool AutoDirection()
        {
            int s = Def.AiStyle;
            if ((s == 3 || s == 7 || s == 13) && Ai[0] == 1f) return false;
            return s != 65 && s != 69 && s != 114 && s != 123 && s != 112 && s != 67 && s != 26 && s != 15 && s != 150;
        }

        private bool StopsOnShield()
        {
            if (Def.Whip || Def.Minion || Def.Sentry) return false;
            switch (Def.AiStyle)
            {
                case 3: case 15: case 19: case 20: case 161: return false;
                default: return true;
            }
        }
    }
}
