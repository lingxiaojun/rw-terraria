using System;
using System.Collections.Generic;
using RainMeadow;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Online
{
    internal sealed class TerraAvatarData : OnlineEntity.EntityData
    {
        private const int EquipCount = 2 * (PlayerInventory.ArmorSlots + PlayerInventory.AccessorySlots) + PlayerInventory.MiscSlots + 1;
        private const float Follow = 0.5f, SnapDistance = 100f;

        internal TerraAppearance Look;
        private State _latest;
        private string _lookJson, _appliedLook, _appliedMasks;
        private int[] _appliedEquip;

        public override EntityDataState MakeState(OnlineEntity entity, OnlineResource inResource) =>
            ((OnlinePhysicalObject)entity).apo.realizedObject is Player p ? new State(this, p) : null;

        internal void ApplyTo(Player p)
        {
            State s = _latest;
            if (s == null) return;
            if (s.look != _appliedLook)
            {
                Look = new TerraAppearance();
                if (Json.Deserialize(s.look) is Dictionary<string, object> d) Look.Apply(d, false);
                _appliedLook = s.look;
            }
            if (_appliedEquip == null || !Same(_appliedEquip, s.equip) || _appliedMasks != s.masks)
            {
                PlayerInventory inv = PlayerInventory.For(p);
                ApplyEquip(inv, _appliedEquip = s.equip);
                string[] masks = (_appliedMasks = s.masks ?? "").Split('\n');
                if (inv.Armor[0] != null && masks.Length > 0) inv.Armor[0].Data = masks[0] == "" ? null : masks[0];
                if (inv.VanityArmor[0] != null && masks.Length > 1) inv.VanityArmor[0].Data = masks[1] == "" ? null : masks[1];
            }

            PlayerHealth h = PlayerHealth.For(p);
            h.Life = s.life;
            h.MaxLife = s.maxLife;
            EchoPowers.Remote(p, s.soul);
            TerraPlayerState t = TerraPlayerState.For(p);
            t.DrivenByTerraMovement = true;
            t.LastFeet = t.Feet;
            t.Feet = (t.Feet - s.feet).magnitude > SnapDistance ? s.feet : Vector2.Lerp(t.Feet, s.feet, Follow);
            t.Vel = s.vel;
            t.Direction = s.direction;
            t.GravDir = s.gravDir;
            t.Grounded = s.grounded;
            t.Pose = (TerraPose)s.pose;
            t.RopeSide = s.ropeSide;
            t.WalkDistance = s.walkDistance;
            t.StepOffsetY = s.stepOffsetY;
            t.SwimTime = s.swimTime;
            t.UseItemType = s.useItemType;
            t.UseStyle = s.useStyle;
            t.ItemAnimation = s.itemAnimation;
            t.ItemAnimationMax = s.itemAnimationMax;
            t.ItemLocation = s.itemLocation;
            t.ItemRotation = s.itemRotation;
            t.FrontArm = Arm(s.frontArm, s.frontArmRotation);
            t.BackArm = Arm(s.backArm, s.backArmRotation);
            t.StabType = s.stabType;
            t.StabDirection = s.stabDirection;
            t.StabOffset = s.stabOffset;
            t.StabRotation = s.stabRotation;
            t.StabOpacity = s.stabOpacity;
            t.ShieldRaised = s.shieldRaised;
            t.WingFrame = s.wingFrame;
            t.MiscCounter = s.miscCounter;
            t.Crawling = s.crawling;
            t.SeatOffset = s.seatOffset;
            t.SeatTorso = s.seatTorso;
            if (p.room == null) return;
            WorldSys.FineGrid g = WorldSys.FineGrid.For(p.room);
            PlayerBody b = PlayerBody.For(p);
            b.RoomH = g.Height * 10f;
            b.TopLeft = new TerraTiles(g).ToTerra(t.BodyFeet, Core.TerraScale.PlayerW, Core.TerraScale.PlayerH);
        }

        private static int[] Equip(PlayerInventory inv)
        {
            var e = new int[EquipCount];
            int i = 0;
            foreach (ItemStack s in inv.Armor) e[i++] = s?.Type ?? 0;
            // 眼睛开关隐藏的饰品发负号
            for (int k = 0; k < inv.Accessories.Length; k++) e[i++] = (inv.Accessories[k]?.Type ?? 0) * (inv.HideAccessory[k] ? -1 : 1);
            foreach (ItemStack s in inv.VanityArmor) e[i++] = s?.Type ?? 0;
            foreach (ItemStack s in inv.VanityAccessories) e[i++] = s?.Type ?? 0;
            foreach (ItemStack s in inv.Misc) e[i++] = s?.Type ?? 0;
            e[i] = inv.Held?.Type ?? 0;
            return e;
        }

        private static void ApplyEquip(PlayerInventory inv, int[] e)
        {
            int i = 0;
            for (int k = 0; k < inv.Armor.Length; k++) inv.Armor[k] = Stack(e[i++]);
            for (int k = 0; k < inv.Accessories.Length; k++, i++)
            {
                inv.Accessories[k] = Stack(System.Math.Abs(e[i]));
                inv.HideAccessory[k] = e[i] < 0;
            }
            for (int k = 0; k < inv.VanityArmor.Length; k++) inv.VanityArmor[k] = Stack(e[i++]);
            for (int k = 0; k < inv.VanityAccessories.Length; k++) inv.VanityAccessories[k] = Stack(e[i++]);
            for (int k = 0; k < inv.Misc.Length; k++) inv.Misc[k] = Stack(e[i++]);
            inv.Mouse = null;
            inv.Selected = 0;
            inv.Slots[0] = Stack(e[i]);
        }

        private static ItemStack Stack(int type) => type > 0 ? new ItemStack(type) : null;

        // 面具的款式与配色在物品数据里，只发头部两格
        private static string Masks(PlayerInventory inv)
        {
            string Of(ItemStack s) => s?.Type == RwItems.VultureMask ? s.Data ?? "" : "";
            return Of(inv.Armor[0]) + "\n" + Of(inv.VanityArmor[0]);
        }

        private static bool Same(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static byte Pack(CompositeArm a) => (byte)(a.Enabled ? 1 + (int)a.Stretch : 0);

        private static CompositeArm Arm(byte packed, float rotation) => packed == 0 ? default : new CompositeArm((ArmStretch)(packed - 1), rotation);

        internal sealed class State : EntityDataState
        {
            [OnlineField(group: "look")] internal string look;
            [OnlineField(group: "look")] internal int[] equip;
            [OnlineField(group: "look")] internal string masks;
            [OnlineField(group: "life")] internal int life;
            [OnlineField(group: "life")] internal int maxLife;
            [OnlineField(group: "life")] internal bool soul;

            [OnlineField] internal Vector2 feet;
            [OnlineField] internal Vector2 vel;
            [OnlineField] internal sbyte direction;
            [OnlineField] internal sbyte gravDir;
            [OnlineField] internal bool grounded;
            [OnlineField] internal byte pose;
            [OnlineField] internal bool ropeSide;
            [OnlineField] internal float walkDistance;
            [OnlineField] internal float stepOffsetY;
            [OnlineField] internal int swimTime;
            [OnlineField(group: "use")] internal int useItemType;
            [OnlineField(group: "use")] internal int useStyle;
            [OnlineField(group: "use")] internal int itemAnimation;
            [OnlineField(group: "use")] internal int itemAnimationMax;
            [OnlineField(group: "use")] internal Vector2 itemLocation;
            [OnlineField(group: "use")] internal float itemRotation;
            [OnlineField(group: "use")] internal byte frontArm;
            [OnlineField(group: "use")] internal float frontArmRotation;
            [OnlineField(group: "use")] internal byte backArm;
            [OnlineField(group: "use")] internal float backArmRotation;
            [OnlineField(group: "use")] internal int stabType;
            [OnlineField(group: "use")] internal int stabDirection;
            [OnlineField(group: "use")] internal Vector2 stabOffset;
            [OnlineField(group: "use")] internal float stabRotation;
            [OnlineField(group: "use")] internal float stabOpacity;
            [OnlineField(group: "use")] internal bool shieldRaised;
            [OnlineField(group: "move")] internal int wingFrame;
            [OnlineField(group: "move")] internal int miscCounter;
            [OnlineField(group: "move")] internal bool crawling;
            [OnlineField(group: "move")] internal Vector2 seatOffset;
            [OnlineField(group: "move")] internal int seatTorso;

            public State() { }

            internal State(TerraAvatarData data, Player p)
            {
                look = data._lookJson ?? (data._lookJson = Json.Serialize(Saves.CharacterStore.Current.Look.Template()));
                equip = Equip(PlayerInventory.For(p));
                masks = Masks(PlayerInventory.For(p));
                PlayerHealth h = PlayerHealth.For(p);
                life = h.Life;
                maxLife = h.MaxLife;
                soul = EchoPowers.Lingering(p);
                TerraPlayerState t = TerraPlayerState.For(p);
                feet = t.Feet;
                vel = t.Vel;
                direction = (sbyte)t.Direction;
                gravDir = (sbyte)t.GravDir;
                grounded = t.Grounded;
                pose = (byte)t.Pose;
                ropeSide = t.RopeSide;
                walkDistance = t.WalkDistance;
                stepOffsetY = t.StepOffsetY;
                swimTime = t.SwimTime;
                useItemType = t.UseItemType;
                useStyle = t.UseStyle;
                itemAnimation = t.ItemAnimation;
                itemAnimationMax = t.ItemAnimationMax;
                itemLocation = t.ItemLocation;
                itemRotation = t.ItemRotation;
                frontArm = Pack(t.FrontArm);
                frontArmRotation = t.FrontArm.Rotation;
                backArm = Pack(t.BackArm);
                backArmRotation = t.BackArm.Rotation;
                stabType = t.StabType;
                stabDirection = t.StabDirection;
                stabOffset = t.StabOffset;
                stabRotation = t.StabRotation;
                stabOpacity = t.StabOpacity;
                shieldRaised = t.ShieldRaised;
                wingFrame = t.WingFrame;
                miscCounter = t.MiscCounter;
                crawling = t.Crawling;
                seatOffset = t.SeatOffset;
                seatTorso = t.SeatTorso;
            }

            public override void ReadTo(OnlineEntity.EntityData data, OnlineEntity onlineEntity) => ((TerraAvatarData)data)._latest = this;

            public override Type GetDataType() => typeof(TerraAvatarData);
        }
    }
}
