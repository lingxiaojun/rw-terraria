using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 右键抓的雨世界小动物：背包物品，左键吃（管虫左键射舌头，选中时真拿在手上）；蝠蝇可作鱼饵。
    internal static class CritterItems
    {
        internal const int BatFly = 100020, NeedleWorm = 100024, Hazer = 100082, EmptyHazer = 100083, InkSac = 100084, TubeWorm = 100085, VultureGrub = 100086;

        internal static readonly Dictionary<string, int> Keys = new Dictionary<string, int>
        {
            ["BatFly"] = BatFly, ["NeedleWorm"] = NeedleWorm, ["Hazer"] = Hazer, ["EmptyHazer"] = EmptyHazer, ["InkSac"] = InkSac,
            ["TubeWorm"] = TubeWorm, ["VultureGrub"] = VultureGrub,
        };

        // 空墨鱼是喷过墨的墨鱼尸体
        private static readonly List<(int item, CreatureTemplate.Type creature)> Map = new List<(int, CreatureTemplate.Type)>
        {
            (BatFly, CreatureTemplate.Type.Fly),
            (NeedleWorm, CreatureTemplate.Type.SmallNeedleWorm),
            (Hazer, CreatureTemplate.Type.Hazer),
            (EmptyHazer, CreatureTemplate.Type.Hazer),
            (TubeWorm, CreatureTemplate.Type.TubeWorm),
            (VultureGrub, CreatureTemplate.Type.VultureGrub),
        };

        private static Dictionary<string, object> _bait;

        /// <summary>须在 RwItems.Register 末尾调用。</summary>
        internal static void Register(Action<ItemDef> add)
        {
            Color dark = new Color(0.16f, 0.16f, 0.22f);
            Put(add, BatFly, 1, ("FlyWing", dark), ("FlyBody", new Color(0.3f, 0.3f, 0.4f)), ("FlyEyes", new Color(0.2f, 0.4f, 1f)));
            Put(add, NeedleWorm, 2, ("Circle20", new Color(1f, 0.55f, 0.65f)), ("JetFishEyeB", dark));
            Put(add, Hazer, 1, Symbol(CreatureTemplate.Type.Hazer, null));
            Put(add, EmptyHazer, 1, Symbol(CreatureTemplate.Type.Hazer, new Color(0.45f, 0.45f, 0.45f)));
            Put(add, TubeWorm, 0, Symbol(CreatureTemplate.Type.TubeWorm, null));
            Put(add, VultureGrub, 1, Symbol(CreatureTemplate.Type.VultureGrub, null));
            var sac = new RwItem { Type = InkSac, Throw = ThrowAi.Toss, IconAsset = "base/items/sprites/ink_sac.png" };
            RwItems.All[InkSac] = sac;
            add(new ItemDef { Type = InkSac, DisplayName = sac.NameKey, Rw = sac, MaxStack = 20, UseStyle = 1, UseAnimation = 15, UseTime = 15, ShootSpeed = 7f,
                Consumable = true, NoMelee = true, NoUseGraphic = true, Width = 20, Height = 20 });
        }

        private static (string, Color) Symbol(CreatureTemplate.Type t, Color? tint)
        {
            var d = new IconSymbol.IconSymbolData(t, AbstractPhysicalObject.AbstractObjectType.Creature, 0);
            return (CreatureSymbol.SpriteNameOfCreature(d), tint ?? CreatureSymbol.ColorOfCreature(d));
        }

        private static void Put(Action<ItemDef> add, int type, int food, params (string, Color)[] layers)
        {
            var r = new RwItem { Type = type, Layers = layers, FoodPoints = food, HeldEffect = type == TubeWorm };
            RwItems.All[type] = r;
            var d = new ItemDef { Type = type, DisplayName = r.NameKey, Rw = r, MaxStack = 20, Consumable = food > 0, Width = 20, Height = 20, Bait = BaitPower(type) };
            if (food > 0)
            {
                d.UseStyle = 2;
                d.UseAnimation = d.UseTime = 17;
                d.UseTurn = true;
            }
            else
            {
                d.UseStyle = 1;
                d.UseAnimation = d.UseTime = 15;
                d.NoMelee = d.NoUseGraphic = true;
            }
            add(d);
        }

        internal static int ForCreature(CreatureTemplate.Type t)
        {
            foreach (var m in Map) if (m.creature == t) return m.item;
            return 0;
        }

        internal static RwItem For(Creature c)
        {
            int item = ForCreature(c.Template.type);
            if (item == Hazer && ((global::Hazer)c).hasSprayed) item = EmptyHazer;
            RwItem r = RwItems.Get(item);
            return item == 0 || (c.dead && r.FoodPoints == 0) ? null : r;
        }

        internal static CreatureTemplate.Type CreatureOf(int item)
        {
            foreach (var m in Map) if (m.item == item) return m.creature;
            return null;
        }

        internal const string Dead = "dead";

        internal static Creature Spawn(Room room, int item, Vector2 pos, bool dead = false)
        {
            var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(CreatureOf(item)), null, room.GetWorldCoordinate(pos), room.game.GetNewID());
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            Creature c = ac.realizedCreature;
            foreach (BodyChunk ch in c.bodyChunks) ch.HardSetPosition(pos);
            if (item == EmptyHazer && c is global::Hazer h)
            {
                h.inkLeft = 0f;
                h.hasSprayed = true;
                h.Die();
            }
            else if (dead) c.Die();
            return c;
        }

        internal static int BaitPower(int item)
        {
            if (_bait == null) _bait = ContentDb.Read("base/items/bait.json") ?? new Dictionary<string, object>();
            return ContentDb.Int(_bait, item.ToString(), 0);
        }
    }
}
