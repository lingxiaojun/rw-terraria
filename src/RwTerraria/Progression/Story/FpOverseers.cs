using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 五块卵石的监视者：试炼后给胚体，在通风口部署成跟随玩家的监视者，并用 HUD 对话框远程传话。
    internal static class FpOverseers
    {
        internal const string VentRoom = "UW_H01", Via = "overseer";
        private static readonly IntVector2 VentLo = new IntVector2(3, 10), VentHi = new IntVector2(13, 21), VentHover = new IntVector2(9, 13);
        private const int EmergeDelay = 120, FindInterval = 40;

        private static AbstractCreature _follower;
        private static RemoteReport _report;
        private static DialogueBranch _branch;
        private static RainWorldGame _game;
        private static int _wait = -1, _find;

        internal static bool Deployed(RainWorldGame game) => Story.Reached(FpTalk.Line, "deployed", game);

        internal static string ProgressKey(DialogueBranch b) => b.Who + "_" + b.Id;


        private static int SeedCount(PlayerInventory inv)
        {
            int n = inv.Mouse?.Type == RwItems.OverseerSeed ? inv.Mouse.Stack : 0;
            foreach (ItemStack s in inv.Slots)
                if (s?.Type == RwItems.OverseerSeed) n += s.Stack;
            return n;
        }

        private static bool SeedInWorld(World world)
        {
            if (world?.abstractRooms == null) return false;
            foreach (AbstractRoom r in world.abstractRooms)
            {
                if (r == null) continue;
                foreach (AbstractWorldEntity e in r.entities)
                    if (e is OverseerCarcass.AbstractOverseerCarcass c && c.ownerIterator == RwItems.SeedOwner && !c.slatedForDeletion) return true;
                foreach (AbstractWorldEntity e in r.entitiesInDens)
                    if (e is OverseerCarcass.AbstractOverseerCarcass c && c.ownerIterator == RwItems.SeedOwner && !c.slatedForDeletion) return true;
            }
            return false;
        }

        private static bool TakeSeed(PlayerInventory inv)
        {
            if (inv.Mouse?.Type == RwItems.OverseerSeed) { if (--inv.Mouse.Stack <= 0) inv.Mouse = null; return true; }
            for (int i = 0; i < inv.Slots.Length; i++)
                if (inv.Slots[i]?.Type == RwItems.OverseerSeed)
                {
                    if (--inv.Slots[i].Stack <= 0) inv.Slots[i] = null;
                    return true;
                }
            return false;
        }


        private static bool InVent(IntVector2 t) => t.x >= VentLo.x && t.x <= VentHi.x && t.y >= VentLo.y && t.y <= VentHi.y;

        private static bool CanDeploy(Player p) =>
            p?.room != null && p.room.abstractRoom.name == VentRoom && !p.dead && !p.inShortcut && !Deployed(p.room.game) && SeedCount(PlayerInventory.For(p)) > 0;

        /// <summary>通风口高出地面几格，泰拉交互距离够不着：离最近一格通风口 ReachPx 内即可。</summary>
        private const float ReachPx = 140f;

        private static bool NearVent(Player p)
        {
            IntVector2 pt = p.room.GetTilePosition(p.mainBodyChunk.pos);
            var near = new IntVector2(Mathf.Clamp(pt.x, VentLo.x, VentHi.x), Mathf.Clamp(pt.y, VentLo.y, VentHi.y));
            return Custom.DistLess(p.mainBodyChunk.pos, p.room.MiddleOfTile(near), ReachPx);
        }

        private static bool Hovering(Player p, Vector2 mouseRoom) => InVent(p.room.GetTilePosition(mouseRoom)) && NearVent(p);

        internal static bool RightClickDeploys(Player p, Vector2 mouseRoom) => CanDeploy(p) && Hovering(p, mouseRoom);

        internal static void UseSeed(Player p)
        {
            if (CanDeploy(p) && NearVent(p)) Deploy(p);
            else Diagnose(p, "use", null);
        }

        private static void Diagnose(Player p, string how, Vector2? mouse)
        {
            if (p?.room == null || p.room.abstractRoom.name != VentRoom || Deployed(p.room.game)) return;
            IntVector2 pt = p.room.GetTilePosition(p.mainBodyChunk.pos);
            Log.Info($"fp: {how} at vent failed: seeds {SeedCount(PlayerInventory.For(p))}, player tile {pt}, near {NearVent(p)}"
                + (mouse.HasValue ? $", mouse tile {p.room.GetTilePosition(mouse.Value)} in vent {InVent(p.room.GetTilePosition(mouse.Value))}" : "")
                + $", dead {p.dead}, shortcut {p.inShortcut}");
        }

        private static void Deploy(Player p)
        {
            Room room = p.room;
            if (!TakeSeed(PlayerInventory.For(p))) return;
            Story.SetState(FpTalk.Line, "deployed", room.game);
            Vector2 at = room.MiddleOfTile(VentHover + new IntVector2(0, 2));
            room.PlaySound(SoundID.Overseer_Withdraw, at, 1f, 0.8f);
            for (int i = 0; i < 12; i++)
                room.AddObject(new OverseerEffect(at + Custom.RNV() * (Random.value * 30f), Custom.RNV() * (Random.value * 0.5f), RwItems.FpOverseerColor, Mathf.Lerp(20f, 60f, Random.value), 1f));
            _wait = EmergeDelay;
            Log.Info("fp: overseer embryo deployed");
        }


        private static void Emerge(Room room)
        {
            // 监视者是雨世界生物，联机时只由房间控制者放出
            if (!Online.OnlineModule.OwnsRoom(room)) return;
            var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Overseer), null, room.GetWorldCoordinate(VentHover), room.game.GetNewID());
            var ai = (OverseerAbstractAI)ac.abstractAI;
            ai.ownerIterator = 0;
            ai.goToPlayer = true;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            _follower = ac;
            if (!(ac.realizedCreature is Overseer o)) return;
            IntVector2 root = o.AI.FindRootTileForHoverPos(VentHover) ?? VentHover;
            o.HardSetTile(VentHover, root);
            for (int i = 0; i < o.zipProgs.Length; i++) o.zipProgs[i] = 0f;
            o.extended = o.lastExtended = 0f;
            o.SwitchModes(Overseer.Mode.Emerging);
            Log.Info($"fp: overseer emerging at {root}");
        }

        private static bool Candidate(AbstractCreature c) =>
            c.creatureTemplate.type == CreatureTemplate.Type.Overseer && c.abstractAI is OverseerAbstractAI ai && ai.ownerIterator == 0 && c.state.alive && !c.slatedForDeletion;

        private static AbstractCreature FindFollower(World world)
        {
            AbstractCreature first = null;
            foreach (AbstractRoom r in world.abstractRooms)
            {
                if (r == null) continue;
                var all = new List<AbstractWorldEntity>(r.creatures);
                all.AddRange(r.entitiesInDens);
                foreach (AbstractWorldEntity e in all)
                {
                    if (!(e is AbstractCreature c) || !Candidate(c)) continue;
                    if (((OverseerAbstractAI)c.abstractAI).goToPlayer) return c;
                    first = first ?? c;
                }
            }
            if (first == null) return null;
            ((OverseerAbstractAI)first.abstractAI).goToPlayer = true;
            Log.Info($"fp: overseer in {first.Room?.name} now follows the player");
            return first;
        }

        private static void Tick(RainWorldGame game)
        {
            if (!game.IsStorySession || game.GamePaused) return;
            if (game != _game)
            {
                _game = game;
                _follower = null;
                _report = null;
                _wait = -1;
            }
            Player p = PlayerSys.TerraPlayers.Prefer(game, CanDeploy);
            if (CanDeploy(p) && Random.value < 0.05f)
            {
                Vector2 at = p.room.MiddleOfTile(Random.Range(VentLo.x, VentHi.x + 1), Random.Range(VentLo.y, VentHi.y + 1));
                p.room.AddObject(new OverseerEffect(at, Custom.RNV() * 0.3f, RwItems.FpOverseerColor, Mathf.Lerp(20f, 50f, Random.value), 0.8f));
            }
            if (p?.room == null || !Deployed(game)) return;
            if (_wait > 0 && --_wait == 0 && p.room.abstractRoom.name == VentRoom) Emerge(p.room);
            if (_follower != null && (_follower.world != game.world || !Candidate(_follower))) _follower = null;
            if (_follower == null && _wait <= 0 && --_find <= 0)
            {
                _find = FindInterval;
                _follower = FindFollower(game.world);
            }
            if (WorldSys.RoomWarp.Busy || WorldSys.RegionWarp.Busy)
            {
                if (_report != null) Interrupt(game);
                return;
            }
            if (_report != null)
            {
                _report.Update();
                if (_report.slatedForDeletion)
                {
                    bool finished = _report.Finished;
                    _report = null;
                    IteratorModule.Ended("fp-overseer");
                    if (finished)
                    {
                        Story.SetCount(ProgressKey(_branch), 0, game);
                        StoryActions.Run(_branch.Then, new ActionContext { Game = game, Player = p, Source = "fp/" + _branch.Id });
                    }
                }
                return;
            }
            if (!(_follower?.realizedCreature is Overseer o) || o.room != p.room || o.extended < 1f || p.dead || IteratorModule.Talking != null || game.cameras[0].hud == null) return;
            _branch = FpTalk.Script.Pick(game, Via);
            if (_branch != null) _report = new RemoteReport(game, _branch, Story.Count(ProgressKey(_branch), game));
        }

        private static void Interrupt(RainWorldGame game)
        {
            _report.Destroy();
            _report.dialogBox?.Interrupt("...", 0);
            _report = null;
            IteratorModule.Ended("fp-overseer");
            Log.Info($"fp: overseer report '{_branch.Id}' interrupted at line {Story.Count(ProgressKey(_branch), game)}");
        }

        internal static Overseer Follower => _follower?.realizedCreature as Overseer;


        private static readonly UI.RoomOutline Outline = new UI.RoomOutline();
        private static LightSource _glow;

        private static void DrawVent(RoomCamera cam, float timeStacker)
        {
            Player p = cam.followAbstractCreature?.realizedCreature as Player;
            bool can = p != null && p.room == cam.room && CanDeploy(p);
            bool hover = can && Hovering(p, TerraInput.MouseRoom(cam, timeStacker));
            Outline.Draw(cam, hover ? new Rect(VentLo.x * 20f, VentLo.y * 20f, (VentHi.x - VentLo.x + 1) * 20f, (VentHi.y - VentLo.y + 1) * 20f) : (Rect?)null, timeStacker);
            if (can && (_glow == null || _glow.slatedForDeletetion || _glow.room != cam.room))
            {
                _glow = new LightSource(cam.room.MiddleOfTile((VentLo.x + VentHi.x) / 2, (VentLo.y + VentHi.y) / 2), false, RwItems.FpOverseerColor, null) { requireUpKeep = true };
                cam.room.AddObject(_glow);
            }
            if (_glow == null) return;
            if (!can) { _glow.Destroy(); _glow = null; return; }
            _glow.stayAlive = true;
            _glow.setRad = 160f;
            _glow.setAlpha = 0.35f + 0.25f * Mathf.Sin(Time.time * 2f);
        }

        internal static void Enable()
        {
            Conditions.Extra["seedNearby"] = (v, g) => (PlayerSys.TerraPlayers.Local(g)?.room?.world is World w && SeedInWorld(w)) == System.Convert.ToBoolean(v);
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (!PlayerSys.TerraPlayers.IsLocal(self) || !TerraInput.Pressed(TerraAction.Interact) || TerraInput.UiCapturesMouse || UI.NpcUi.Hovered != null) return;
                if (self.room == null || self.room.game.cameras[0].room != self.room) return;
                Vector2 mouse = TerraInput.MouseRoom(self.room.game.cameras[0]);
                if (PlayerSys.RwPickup.TakesRightClick(self, mouse)) return;
                if (CanDeploy(self) && Hovering(self, mouse)) Deploy(self);
                else Diagnose(self, "right-click", mouse);
            };
            On.RoomCamera.DrawUpdate += (orig, self, timeStacker, timeSpeed) =>
            {
                orig(self, timeStacker, timeSpeed);
                if (self.cameraNumber == 0 && self.room != null) DrawVent(self, timeStacker);
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                try { Tick(self); }
                catch (System.Exception e) { Log.Error("fp overseers: " + e); }
            };
            On.Overseer.Update += (orig, self, eu) =>
            {
                if (self.room != null && self.abstractCreature.abstractAI is OverseerAbstractAI ai && ai.ownerIterator == 0 && self.room.game.IsStorySession && !Deployed(self.room.game))
                {
                    AbstractCreature ac = self.abstractCreature;
                    self.Destroy();
                    ac.Room?.RemoveEntity(ac);
                    ac.Destroy();
                    return;
                }
                orig(self, eu);
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                _game = null;
                _follower = null;
                _report = null;
                _branch = null;
                _glow = null;
                orig(self);
            };
        }
    }

    // 远程传话：雨世界 HUD 对话框，台词见分支的 lines；从 start 所在段落（para）开头讲起，start > 0 时先说分支的 resume
    internal sealed class RemoteReport : Conversation, Conversation.IOwnAConversation
    {
        internal bool Finished;

        internal RemoteReport(RainWorldGame game, DialogueBranch branch, int start) : base(null, ID.None, game.cameras[0].hud.InitDialogBox())
        {
            interfaceOwner = this;
            List<object> lines = branch.Lines;
            string key = FpOverseers.ProgressKey(branch);
            int from = 0;
            for (int i = 0; i < lines.Count && i <= start; i++)
                if (lines[i] is Dictionary<string, object> l && ContentDb.Bool(l, "para")) from = i;
            if (start > 0 && branch.Resume != null) events.Add(new DialogueText(this, 20, Lang.Text(branch.Resume), 20));
            for (int i = from; i < lines.Count; i++)
            {
                if (!(lines[i] is Dictionary<string, object> l)) continue;
                events.Add(new Mark(this, game, key, i));
                if (ContentDb.Has(l, "scan")) events.Add(new ScanEvent(this, game, ContentDb.Int(l, "scan", 240)));
                else if (ContentDb.Has(l, "say")) events.Add(new DialogueText(this, ContentDb.Int(l, "wait", 0), Lang.Text(l["say"]), ContentDb.Int(l, "linger", 0)));
            }
            events.Add(new Mark(this, game, key, -1));
            IteratorModule.Began("fp-overseer", branch.Id);
        }

        public string ReplaceParts(string s) => s;

        void IOwnAConversation.SpecialEvent(string eventName) { }

        private sealed class Mark : DialogueEvent
        {
            private readonly RainWorldGame _game;
            private readonly string _key;
            private readonly int _line;

            internal Mark(Conversation owner, RainWorldGame game, string key, int line) : base(owner, 0)
            {
                _game = game;
                _key = key;
                _line = line;
            }

            public override void Activate()
            {
                base.Activate();
                if (_line < 0) ((RemoteReport)owner).Finished = true;
                else Story.SetCount(_key, _line, _game);
            }
        }

        private sealed class ScanEvent : DialogueEvent
        {
            private readonly RainWorldGame _game;
            private readonly int _time;
            private bool _play;

            internal ScanEvent(Conversation owner, RainWorldGame game, int time) : base(owner, 0)
            {
                _game = game;
                _time = time;
            }

            public override bool IsOver => !_play || age >= _time;

            public override void Activate()
            {
                base.Activate();
                Overseer o = FpOverseers.Follower;
                _play = o?.room != null && o.room.abstractRoom.name == FpOverseers.VentRoom && PlayerSys.TerraPlayers.Any(_game, p => p.room == o.room);
                if (!_play) { Log.Info("fp: scan skipped (not at the deployment point)"); return; }
                o.room.AddObject(new OverseerScan(o, _time));
                Log.Info("fp: scan");
            }
        }
    }

    internal sealed class OverseerScan : UpdatableAndDeletable, IDrawable
    {
        private const int Rings = 3;
        private readonly Overseer _o;
        private readonly int _time;
        private int _age;

        internal OverseerScan(Overseer o, int time)
        {
            _o = o;
            _time = time;
        }

        private float RingRad(int i, float t) => Mathf.Max(0f, (t - i * 40f) * 14f);

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (_o.room != room || _age++ > _time) { Destroy(); return; }
            _o.AI.bringUpLens = 1f;
            if (_age == 1 || _age == 41 || _age == 81)
            {
                room.PlaySound(_age == 1 ? SoundID.Overseer_Image_Big_Flicker : SoundID.Overseer_Image_Small_Flicker, _o.mainBodyChunk);
                room.AddObject(new ShockWave(_o.mainBodyChunk.pos, 300f, 0.15f, 30));
            }
            if (Random.value < 0.3f)
                room.AddObject(new OverseerEffect(_o.mainBodyChunk.pos + Custom.RNV() * (Random.value * 40f), Custom.RNV() * 0.3f, RwItems.FpOverseerColor, Mathf.Lerp(10f, 40f, Random.value), 0.8f));
        }

        public void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Rings];
            for (int i = 0; i < Rings; i++)
                sLeaser.sprites[i] = new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["VectorCircle"], color = RwItems.FpOverseerColor };
            AddToContainer(sLeaser, rCam, null);
        }

        public void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 at = TerraScale.ToScreen(rCam, Vector2.Lerp(_o.mainBodyChunk.lastPos, _o.mainBodyChunk.pos, timeStacker) - camPos);
            float t = _age + timeStacker, zoom = TerraScale.Zoom(rCam);
            for (int i = 0; i < Rings; i++)
            {
                FSprite s = sLeaser.sprites[i];
                float r = RingRad(i, t);
                s.isVisible = r > 4f;
                s.x = at.x;
                s.y = at.y;
                s.scale = r / 8f * zoom;
                s.alpha = 3f / Mathf.Max(r, 1f) * Mathf.InverseLerp(1600f, 600f, r);
            }
            if (slatedForDeletetion || room != rCam.room) sLeaser.CleanSpritesAndRemove();
        }

        public void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette) { }

        public void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            newContatiner = newContatiner ?? rCam.ReturnFContainer("HUD");
            foreach (FSprite s in sLeaser.sprites)
            {
                s.RemoveFromContainer();
                newContatiner.AddChild(s);
            }
        }
    }
}
