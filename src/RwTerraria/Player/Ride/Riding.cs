using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 骑乘：坐骑 AI 更新后把玩家方向设成目的地；钻管时挂一根抽象连接，让雨世界把玩家一起运过去。
    internal static class Riding
    {
        internal abstract class Kind
        {
            internal abstract bool Is(Creature c);
            internal abstract float Like(Creature c, Player p);
            internal abstract void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing);
            internal virtual bool Pipes => true;
            internal virtual bool Hangs => false;
            internal virtual bool Sideways => false;
            /// <summary>太近时有的生物会停下休息。</summary>
            internal virtual int Lead => 4;
            /// <summary>能当朋友（哨子会叫它、玩家不对准打不到它）；雨鹿只是谁都能骑。</summary>
            internal virtual bool Befriends => true;
            internal virtual bool Fights => false;
            internal virtual string Lost(Ride r) => null;
            internal virtual bool Fits(Room room, IntVector2 tile) => true;
        }

        internal sealed class Ride
        {
            internal Creature Steed;
            internal Kind Kind;
            internal IntVector2? Pipe, Drop;
            internal float Steady;
            internal int PipeTicks, Wander, Facing;
            /// <summary>蝉乌贼骑乘中的体力，第一拍前为空。</summary>
            internal float? Stamina;
            internal bool Supported;
            internal AbstractPhysicalObject.AbstractObjectStick Link;
        }

        private sealed class Link : AbstractPhysicalObject.AbstractObjectStick
        {
            internal Link(AbstractPhysicalObject a, AbstractPhysicalObject b) : base(a, b) { }
        }

        internal const float Threshold = 0.5f, HoverSlack = 6f;
        private const float TurnSpeed = 3f;
        private const int PipeTimeout = 400, Reach = 6, TopRows = 3;
        private const float PipeNear = 30f, Touch = 20f, Engage = 8 * 20f;
        private const float Squeeze = 50f;
        private static readonly Kind[] Kinds = { new LizardSteed.Steed(), new VultureSteed.Steed(), new JetFishSteed.Steed(), new CicadaSteed.Steed(), new DeerSteed.Steed() };
        private static readonly GameTable<Player, Ride> Rides = new GameTable<Player, Ride>();
        private static readonly GameTable<Creature, Player> Riders = new GameTable<Creature, Player>();

        internal static Ride Of(Player p) => p != null && Rides.TryGetValue(p, out Ride r) ? r : null;
        internal static Player RiderOf(Creature steed) => steed != null && Riders.TryGetValue(steed, out Player p) ? p : null;
        internal static bool Obeys(Ride r) => r.Wander == 0;

        internal static Vector2 Input()
        {
            var v = new Vector2((TerraInput.IsHeld(TerraAction.Right) ? 1f : 0f) - (TerraInput.IsHeld(TerraAction.Left) ? 1f : 0f),
                (TerraInput.IsHeld(TerraAction.Up) ? 1f : 0f) - (TerraInput.IsHeld(TerraAction.Down) ? 1f : 0f));
            return v.normalized;
        }

        internal static Creature Target(Player p) => Followers.Focus(p);

        internal static void Enable()
        {
            PlayerHealth.OnHit += h =>
            {
                if (!h.Dot) Jolt(h.Player, 0.5f);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (TerraBody.Of(self) != null) Tick(self);
            };
            // 被骑时雨世界寻路有时自己钻管，会把人丢下：只认玩家右键管口那次（挂了连接）
            On.Creature.Update += (orig, self, eu) =>
            {
                if (self.enteringShortCut.HasValue && Of(RiderOf(self)) is Ride r && r.Link == null) self.enteringShortCut = null;
                if (self.enteringShortCut is IntVector2 e && self.room != null && Followers.Leader(self) != null && RiderOf(self) == null && Followers.Barred(Followers.Through(self.room, e))) self.enteringShortCut = null;
                orig(self, eu);
            };
            On.ArtificialIntelligence.TravelPreference += (orig, self, coord, cost) =>
            {
                cost = orig(self, coord, cost);
                Creature c = self.creature.realizedCreature;
                if (c?.room == null || coord.type == MovementConnection.MovementType.ShortCut || !(Of(RiderOf(c)) is Ride r) || r.Pipe.HasValue) return cost;
                if (r.Kind.Fits(c.room, coord.DestTile)) return cost;
                return r.Kind.Fits(c.room, coord.StartTile) ? new PathCost(cost.resistance, PathCost.Legality.Unallowed) : cost + new PathCost(Squeeze, PathCost.Legality.Allowed);
            };
            On.SaveState.BringUpToDate += (orig, self, game) =>
            {
                foreach (AbstractCreature ac in game.Players)
                    if (ac.realizedCreature is Player p && Of(p) != null) Off(p, "save", Vector2.zero);
                orig(self, game);
            };
            LizardSteed.Enable();
            Eating.Enable();
            VultureSteed.Enable();
            JetFishSteed.Enable();
            CicadaSteed.Enable();
            DeerSteed.Enable();
            Followers.Enable();
        }

        private static Kind KindOf(Creature c)
        {
            foreach (Kind k in Kinds)
                if (k.Is(c)) return k;
            return null;
        }

        internal static bool Rideable(Creature c) => KindOf(c) != null;
        internal static bool Fights(Creature c) => KindOf(c)?.Fights ?? false;
        internal static float? Like(Creature c, Player p) => KindOf(c)?.Like(c, p);

        internal static void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing)
        {
            Kind k = KindOf(c);
            k.Seat(c, out feet, out up, out facing);
            if (!k.Hangs && c.room != null) Snug(c.room, ref feet, ref up);
        }

        private static void Snug(Room room, ref Vector2 feet, ref Vector2 up)
        {
            const float need = TerraBody.CrawlSize * TerraScale.Px + 2f;
            float a = Free(room, feet, up), b = Free(room, feet, -up);
            if (a < need && b > a)
            {
                up = -up;
                float t = a; a = b; b = t;
            }
            if (a < need) feet -= up * Mathf.Min(need - a, b);
        }

        private static float Free(Room room, Vector2 from, Vector2 dir)
        {
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            Vector2 side = new Vector2(dir.y, -dir.x) * (TerraBody.CrawlSize * TerraScale.Px / 2f);
            for (float d = 0f; d < 30f; d += 1f)
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 at = from + dir * d + side * k;
                    if (g.Solid(Mathf.FloorToInt(at.x / 10f), Mathf.FloorToInt(at.y / 10f))) return d;
                }
            return 30f;
        }
        internal static bool Hangs(Creature c) => KindOf(c).Hangs;

        internal static bool Befriends(AbstractCreature ac, Player p)
        {
            if (Bosses.BossDirector.Of(ac) is Bosses.Boss boss) return Bosses.BossDirector.Friendly(boss, p);
            if (ac.realizedCreature is Creature c && c.room != null)
            {
                Kind k = KindOf(c);
                return k != null && k.Befriends && k.Like(c, p) >= Threshold;
            }
            CreatureTemplate.Type t = ac.creatureTemplate.type;
            bool kind = ac.creatureTemplate.TopAncestor().type == CreatureTemplate.Type.LizardTemplate || t == CreatureTemplate.Type.CicadaA || t == CreatureTemplate.Type.CicadaB
                || t == CreatureTemplate.Type.JetFish || t == CreatureTemplate.Type.Vulture || t == CreatureTemplate.Type.KingVulture;
            if (!kind || ac.state.socialMemory == null) return false;
            return (t == CreatureTemplate.Type.JetFish ? ac.state.socialMemory.GetLike(p.abstractCreature.ID) : CommunityLike(ac, p)) >= Threshold;
        }

        /// <summary>雨世界 AI 看不见玩家时 LikeOfPlayer 直接给 0，用这个代替。</summary>
        internal static float CommunityLike(AbstractCreature ac, Player p) =>
            CommunityLike(ac.world, ac.creatureTemplate.communityID, p, ac.state.socialMemory.GetTempLike(p.abstractCreature.ID));

        internal static float CommunityLike(World world, CreatureCommunities.CommunityID community, Player p, float temp)
        {
            float a = world.game.session.creatureCommunities.LikeOfPlayer(community, world.RegionNumber, p.playerState.playerNumber);
            return Mathf.Lerp(a, temp, Mathf.Abs(temp));
        }

        internal static bool FriendOfAnyPlayer(AbstractCreature ac)
        {
            if (Followers.Follows(ac) || ac.realizedCreature is Creature c && Followers.Leader(c) != null) return true;
            foreach (AbstractCreature pa in ac.world.game.Players)
                if (pa.realizedCreature is Player p && TerraPlayers.IsTerra(p) && Befriends(ac, p)) return true;
            return false;
        }

        internal static bool FriendOfAnyPlayer(Creature c) => FriendOfAnyPlayer(c.abstractCreature);
        internal static bool Pipes(Player p) => Of(p).Kind.Pipes;

        /// <summary>返回 false 为没被骑或正自顾自走；dir 为房间坐标（y 向上）。</summary>
        internal static bool Drive(ArtificialIntelligence ai, out Player p, out Ride r, out Vector2 dir)
        {
            Creature c = ai.creature.realizedCreature;
            p = c == null ? null : RiderOf(c);
            r = Of(p);
            dir = Vector2.zero;
            if (r == null || c.room == null || r.Link != null || !Obeys(r)) return false;
            dir = Input();
            if (r.Kind.Sideways) dir = new Vector2(dir.x == 0f ? 0f : Mathf.Sign(dir.x), 0f);
            // 按身体实际所在格算：抽象位置常落后好几格，往前几格的目的地会落在它身后
            WorldCoordinate here = c.room.GetWorldCoordinate(c.mainBodyChunk.pos), dest = here;
            if (r.Pipe.HasValue)
            {
                dest = c.room.GetWorldCoordinate(r.Pipe.Value);
                if (AtMouth(r, r.Pipe.Value)) BeginPipe(p, r);
            }
            else if (dir != Vector2.zero)
            {
                dest = Ahead(c, here.Tile, dir, r.Kind.Lead);
                // 那个方向没处可去（如平地上按下）：当没按，不然原版照样往前跑
                if (dest.Tile == here.Tile) dir = Vector2.zero;
            }
            else if (r.Kind.Fights && Target(p) is Creature foe && foe.room == c.room && Custom.DistLess(c.mainBodyChunk.pos, foe.mainBodyChunk.pos, Engage))
            {
                dest = Followers.Reachable(c, c.room.GetTilePosition(foe.mainBodyChunk.pos));
                dir = Custom.DirVec(c.mainBodyChunk.pos, foe.mainBodyChunk.pos);
                if (r.Kind.Sideways) dir = new Vector2(Mathf.Sign(dir.x), 0f);
            }
            Followers.Go(c, dest);
            // 新目的地离原目标远时不排队，立即换
            if (ai.pathFinder is PathFinder pf && pf.nextDestination is WorldCoordinate next && next.room == pf.GetEffectualDestination.room
                && Custom.ManhattanDistance(next, pf.GetEffectualDestination) > r.Kind.Lead / 2)
            {
                pf.nextDestination = null;
                pf.AssignNewDestination(next);
            }
            return true;
        }

        // 免得飞行坐骑把目的地放到房间外
        private static WorldCoordinate Ahead(Creature c, IntVector2 here, Vector2 dir, int lead)
        {
            for (int i = lead; i <= lead + Reach; i++)
            {
                IntVector2 t = here + new IntVector2(Mathf.RoundToInt(dir.x * i), Mathf.RoundToInt(dir.y * i));
                for (int j = 0; j <= 8; j++)
                {
                    IntVector2 k = t + new IntVector2(0, (j + 1) / 2 * (j % 2 == 0 ? 1 : -1));
                    if (Open(c, k)) return c.room.GetWorldCoordinate(k);
                }
            }
            IntVector2 f = here + new IntVector2(Mathf.RoundToInt(dir.x * 3f), Mathf.RoundToInt(dir.y * 3f));
            f = new IntVector2(Custom.IntClamp(f.x, 0, c.room.TileWidth - 1), Custom.IntClamp(f.y, 0, c.room.TileHeight - 1));
            for (int d = 0; d <= Reach * 2; d++)
                for (int x = -d; x <= d; x++)
                    foreach (int y in new[] { d - Mathf.Abs(x), Mathf.Abs(x) - d })
                    {
                        IntVector2 k = f + new IntVector2(x, y);
                        if ((k.x - here.x) * dir.x >= 0f && Open(c, k)) return c.room.GetWorldCoordinate(k);
                    }
            return c.room.GetWorldCoordinate(here);
        }

        // 连天的顶行和管口格不当目的地：前者让飞行坐骑飞出房间，后者让坐骑顶着管口
        private static bool Open(Creature c, IntVector2 k) => k.y < c.room.TileHeight - TopRows && c.room.aimap.TileAccessibleToCreature(k, c.Template)
            && c.room.GetTile(k).Terrain != Room.Tile.TerrainType.ShortcutEntrance && KindOf(c).Fits(c.room, k);

        internal static BodyChunk Near(Creature c, Vector2 from, Creature target, out float dist)
        {
            dist = float.MaxValue;
            BodyChunk best = null;
            if (target == null) return null;
            foreach (BodyChunk ch in target.bodyChunks)
            {
                float d = Vector2.Distance(from, ch.pos) - ch.rad;
                if (d < dist) { dist = d; best = ch; }
            }
            // 贴身的不看视线：贴地的目标中心常落在地面格里，视线判定会失败
            if (dist > Touch && !c.room.VisualContact(from, target.mainBodyChunk.pos)) { dist = float.MaxValue; return null; }
            return best;
        }

        private const int KnockOut = 40;

        private static void Tick(Player p)
        {
            Ride r = Of(p);
            if (r == null)
            {
                TryCall(p);
                return;
            }
            Creature c = r.Steed;
            bool together = c.room == p.room || c.inShortcut && p.inShortcut;
            // 重伤的秃鹫、被电的蜥蜴常晕一下就醒，这种不把人甩下
            string lost = c.dead ? "steed dead" : !c.Consious && c.stun > KnockOut ? "steed stunned" : !PlayerStats.Of(p).CanInteract ? "rider dead"
                : PlayerHold.Grabbed(p) ? "rider grabbed" : c.grabbedBy.Count > 0 ? "steed grabbed" : !together ? "apart" : null;
            if (lost != null)
            {
                Off(p, lost, Vector2.zero);
                return;
            }
            if (c.inShortcut || p.inShortcut || c.enteringShortCut.HasValue)
            {
                if (r.Link == null) Off(p, "steed left alone", Vector2.zero);
                return;
            }
            if (r.Link != null)
            {
                r.Link.Deactivate();
                r.Link = null;
            }
            // 在坐骑 AI 外放下玩家，免得它这一拍还当自己被骑着
            if (r.Drop is IntVector2 drop)
            {
                Dismount(p);
                p.enteringShortCut = drop;
                return;
            }
            Followers.LetGo(c);
            float like = r.Kind.Like(c, p);
            string why = like < Threshold ? "dislike" : p.room.abstractRoom.shelter ? "shelter" : r.Kind.Lost(r);
            if (why != null)
            {
                Off(p, why, Vector2.zero);
                return;
            }
            r.Steady = Mathf.InverseLerp(Threshold, 1f, like);
            if (r.Wander > 0) r.Wander--;
            else if (Random.value < (1f - r.Steady) / 400f) r.Wander = Random.Range(40, 100);
            if (r.Pipe.HasValue && ++r.PipeTicks > PipeTimeout) r.Pipe = null;
            r.Kind.Seat(c, out _, out _, out int facing);
            if (facing != r.Facing && Mathf.Abs(c.mainBodyChunk.vel.x) > TurnSpeed) Jolt(p, 0.3f);
            r.Facing = facing;
        }

        internal static bool TakesRightClick(Player p, Vector2 mouseRoom) => Of(p) == null && Candidate(p, c => Hovered(c, mouseRoom), true) != null;

        private static void TryCall(Player p)
        {
            if (p.room == null || !TerraInput.Pressed(TerraAction.Interact) || TerraInput.UiCapturesMouse || UI.NpcUi.Hovered != null || PlayerStats.Of(p).CCed) return;
            RoomCamera cam = p.room.game.cameras[0];
            if (cam.room != p.room) return;
            Vector2 mouse = TerraInput.MouseRoom(cam);
            Creature c = Candidate(p, x => Hovered(x, mouse), true);
            if (c == null) return;
            TerraInput.Consume(TerraAction.Interact);
            Followers.Summon(p, c);
        }

        internal static void QuickMount(Player p)
        {
            if (Of(p) != null)
            {
                Dismount(p);
                return;
            }
            if (p.room == null || PlayerStats.Of(p).CCed) return;
            RoomCamera cam = p.room.game.cameras[0];
            Vector2 mouse = cam.room == p.room ? TerraInput.MouseRoom(cam) : new Vector2(-1e4f, -1e4f);
            bool Near(Creature c)
            {
                foreach (BodyChunk ch in c.bodyChunks)
                    if (PipeInteract.InReach(p, p.room.GetTilePosition(ch.pos))) return true;
                return false;
            }
            Creature pick = Candidate(p, c => Hovered(c, mouse) && Near(c), false);
            if (pick == null)
            {
                float best = float.MaxValue;
                Candidate(p, c =>
                {
                    float d = Vector2.Distance(c.mainBodyChunk.pos, p.mainBodyChunk.pos);
                    if (d >= best || !Near(c)) return false;
                    best = d;
                    pick = c;
                    return false;
                }, false);
            }
            if (pick != null) Mount(p, pick);
        }

        internal static void Mount(Player p, Creature c)
        {
            var r = new Ride { Steed = c, Kind = KindOf(c) };
            r.Kind.Seat(c, out _, out _, out r.Facing);
            Rides.Add(p, r);
            Riders.Add(c, p);
            Eating.Drop(c);
            TerraBody.Of(p).Mount(c);
        }

        private static Creature Candidate(Player p, System.Func<Creature, bool> pick, bool friend)
        {
            if (!PlayerStats.Of(p).CanInteract || PlayerHold.Grabbed(p) || p.room == null || p.inShortcut) return null;
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Creature c) || c.dead || !c.Consious || c.inShortcut || c.grabbedBy.Count > 0 || c.room != p.room || Riders.TryGetValue(c, out _) || Bosses.BossDirector.Fighting(c)) continue;
                Kind k = KindOf(c);
                if (k != null && (!friend || k.Befriends) && k.Like(c, p) >= Threshold && pick(c)) return c;
            }
            return null;
        }

        private static bool Hovered(Creature c, Vector2 mouse)
        {
            foreach (BodyChunk ch in c.bodyChunks)
                if (Vector2.Distance(ch.pos, mouse) <= ch.rad + HoverSlack) return true;
            return false;
        }

        internal static void Dismount(Player p) => Off(p, "dismount", new Vector2(0f, -3f));

        internal static void Jolt(Player p, float weight)
        {
            Ride r = Of(p);
            if (r == null || r.Link != null || Random.value >= weight * (1f - r.Steady)) return;
            Off(p, "thrown", new Vector2(-r.Facing * 3f, -4f));
        }

        private static void Off(Player p, string why, Vector2 kick)
        {
            Ride r = Of(p);
            if (r == null) return;
            r.Link?.Deactivate();
            Rides.Remove(p);
            Riders.Remove(r.Steed);
            TerraBody.Of(p)?.Unmount(kick);
        }

        internal static bool AtMouth(Ride r, IntVector2 entrance)
        {
            Creature c = r.Steed;
            r.Kind.Seat(c, out Vector2 feet, out _, out _);
            Vector2 mouth = c.room.MiddleOfTile(entrance);
            return Custom.DistLess(c.mainBodyChunk.pos, mouth, PipeNear) || Custom.DistLess(feet, mouth, PipeNear);
        }

        internal static void EnterPipe(Player p, IntVector2 entrance)
        {
            Ride r = Of(p);
            if (!r.Kind.Pipes) return;
            r.Pipe = entrance;
            r.PipeTicks = 0;
        }

        internal static void BeginPipe(Player p, Ride r)
        {
            Room room = r.Steed.room;
            IntVector2 e = r.Pipe.Value;
            r.Pipe = null;
            if (Followers.Barred(Followers.Through(room, e)))
            {
                r.Drop = e;
                return;
            }
            r.Link = new Link(r.Steed.abstractCreature, p.abstractCreature);
            r.Steed.enteringShortCut = e;
            ShortcutData sc = room.shortcutData(e);
            if (sc.shortCutType == ShortcutData.Type.RoomExit && room.abstractRoom.connections[sc.destNode] > -1)
                room.world.ActivateRoom(room.world.GetAbstractRoom(room.abstractRoom.connections[sc.destNode]));
        }
    }
}
