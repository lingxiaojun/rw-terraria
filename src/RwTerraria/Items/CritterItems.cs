using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 右键抓的小动物与朋友吃的尸体：都不能吃，只放到当前周期。
    internal static class CritterItems
    {
        internal const int BatFly = 100020, Hazer = 100082, InkSac = 100084, TubeWorm = 100085, VultureGrub = 100086, Corpse = 100127;
        internal const string Dead = "dead";
        private static readonly GameTable<AbstractCreature, object> FromItems = new GameTable<AbstractCreature, object>();

        /// <summary>从背包放出的生物死了不算击杀、不掉落，免得反复刷。</summary>
        internal static bool FromItem(AbstractCreature ac) => FromItems.TryGetValue(ac, out _);

        private static readonly List<(int item, CreatureTemplate.Type creature)> Map = new List<(int, CreatureTemplate.Type)>
        {
            (BatFly, CreatureTemplate.Type.Fly),
            (Hazer, CreatureTemplate.Type.Hazer),
            (TubeWorm, CreatureTemplate.Type.TubeWorm),
            (VultureGrub, CreatureTemplate.Type.VultureGrub),
        };

        internal static void Enable()
        {
            On.RegionState.AdaptRegionStateToWorld += (orig, self, playerShelter, activeGate) =>
            {
                foreach (AbstractRoom r in self.world.abstractRooms)
                    if (r.shelter)
                        foreach (AbstractCreature c in r.creatures)
                            if (c.state.dead) c.saveCreature = false;
                orig(self, playerShelter, activeGate);
            };
        }

        internal static void AddObjects()
        {
            Put(BatFly, CreatureTemplate.Type.Fly);
            Put(Hazer, CreatureTemplate.Type.Hazer);
            Put(TubeWorm, CreatureTemplate.Type.TubeWorm);
            Put(VultureGrub, CreatureTemplate.Type.VultureGrub);
            RwItems.All[Corpse] = new RwItem { Type = Corpse };
            RwItems.All[InkSac] = new RwItem { Type = InkSac, Throw = ThrowAi.Toss };
        }

        internal static (string, Color) Symbol(CreatureTemplate.Type t, Color? tint)
        {
            var d = new IconSymbol.IconSymbolData(t, AbstractPhysicalObject.AbstractObjectType.Creature, 0);
            return (CreatureSymbol.SpriteNameOfCreature(d), tint ?? CreatureSymbol.ColorOfCreature(d));
        }

        private static void Put(int type, CreatureTemplate.Type creature) =>
            RwItems.All[type] = new RwItem { Type = type, Layers = new[] { Symbol(creature, null) }, HeldEffect = type == TubeWorm };

        internal static int ForCreature(CreatureTemplate.Type t)
        {
            foreach (var m in Map) if (m.creature == t) return m.item;
            return 0;
        }

        internal static bool Is(int item) => item == Corpse || CreatureOf(item) != null;

        internal static RwItem For(Creature c)
        {
            int item = ForCreature(c.Template.type);
            if (PlayerSys.Eating.Bitten(c) || c is global::Hazer h && h.hasSprayed) return null;
            if (item != 0) return RwItems.Get(item);
            return c.dead && (c.State.meatLeft > 0 || c.Template.type == CreatureTemplate.Type.SmallCentipede) && FriendsEat(c.Template) ? RwItems.Get(Corpse) : null;
        }

        internal static CreatureTemplate.Type CreatureOf(int item)
        {
            foreach (var m in Map) if (m.item == item) return m.creature;
            return null;
        }

        private static readonly Dictionary<CreatureTemplate.Type, bool> Eaten = new Dictionary<CreatureTemplate.Type, bool>();

        private static bool FriendsEat(CreatureTemplate food)
        {
            if (Eaten.TryGetValue(food.type, out bool eats)) return eats;
            foreach (CreatureTemplate t in StaticWorld.creatureTemplates)
                if (t != null && (t.TopAncestor().type == CreatureTemplate.Type.LizardTemplate || t.TopAncestor().type == CreatureTemplate.Type.Vulture)
                    && t.CreatureRelationship(food).type == CreatureTemplate.Relationship.Type.Eats) eats = true;
            return Eaten[food.type] = eats;
        }

        /// <summary>背包数据 "种类@捡到时的周期"。</summary>
        internal static string Stamp(string kind) => kind + "@" + Progression.Stages.Cycle();

        internal static string Kind(string data)
        {
            int at = data?.IndexOf('@') ?? -1;
            return at >= 0 ? data.Substring(0, at) : data;
        }

        internal static bool Spoiled(ItemStack s)
        {
            int at = s?.Data?.IndexOf('@') ?? -1;
            return at >= 0 && Is(s.Type) && int.TryParse(s.Data.Substring(at + 1), out int cycle) && cycle < Progression.Stages.Cycle();
        }

        internal static void Spoil(ItemStack[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
                if (Spoiled(slots[i]))
                {
                    slots[i] = null;
                }
        }

        internal static void Spoil(PlayerInventory inv)
        {
            Spoil(inv.Slots);
            if (Spoiled(inv.Mouse)) inv.Mouse = null;
            if (Spoiled(inv.Trash)) inv.Trash = null;
        }

        internal static int CorpseIcon(string data) => new CreatureTemplate.Type(Kind(data) ?? "").Index;

        internal static Creature Spawn(Room room, int item, Vector2 pos, string data)
        {
            CreatureTemplate.Type type = item == Corpse ? new CreatureTemplate.Type(Kind(data) ?? "") : CreatureOf(item);
            if (type.Index < 0) return null;
            var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(type), null, room.GetWorldCoordinate(pos), room.game.GetNewID()) { saveCreature = false };
            // 生成前就设成死的，不走 Creature.Die
            if (item == Corpse || Kind(data) == Dead) ac.state.Die();
            FromItems.Add(ac, Dead);
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            Creature c = ac.realizedCreature;
            foreach (BodyChunk ch in c.bodyChunks) ch.HardSetPosition(pos);
            return c;
        }
    }
}
