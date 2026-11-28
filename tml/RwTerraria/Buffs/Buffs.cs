using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace RwTerraria.Buffs
{
    // 雨世界物品带来的增益与减益。
    public abstract class RwBuff(int id, int icon) : ModBuff
    {
        protected int Id => id;
        public override string Texture => $"Terraria/Images/Buff_{icon}";
        public override LocalizedText DisplayName => Text($"buff.{id}", $"item.{id}");
        public override LocalizedText Description => Text($"buff.{id}.tmltip", $"buff.{id}.tip", $"item.{id}.tmltip");

        private static LocalizedText Text(params string[] keys) => Language.GetText("Mods.RwTerraria." + (System.Array.Find(keys, k => Language.Exists("Mods.RwTerraria." + k)) ?? keys[^1]));

        protected virtual string IconText(Player player) => null;

        public override void PostDraw(SpriteBatch spriteBatch, int buffIndex, BuffDrawParams drawParams)
        {
            if (IconText(Main.LocalPlayer) is string text)
                spriteBatch.DrawString(FontAssets.ItemStack.Value, text, drawParams.TextPosition, drawParams.DrawColor, 0f, Vector2.Zero, 0.8f, SpriteEffects.None, 0f);
        }
    }

    public class Paralyzed() : RwBuff(100003, BuffID.Electrified)
    {
        public override void SetStaticDefaults() => Main.debuff[Type] = true;
    }

    public class DebuffNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        public uint WebImmuneUntil;

        public override bool PreAI(NPC npc)
        {
            if (npc.HasBuff<Paralyzed>())
            {
                npc.velocity = Vector2.Zero;
                if (Main.rand.NextBool(4)) Dust.NewDust(npc.position, npc.width, npc.height, DustID.Electric, 0f, 0f, 0, default, 0.6f);
                return false;
            }
            if (!npc.HasBuff(BuffID.Webbed)) return true;
            npc.velocity.X *= 0.2f;
            if (npc.velocity.Y < 0f) npc.velocity.Y *= 0.5f;
            if (!npc.noGravity) npc.velocity.Y = System.Math.Min(npc.velocity.Y + 0.3f, 10f);
            if (Main.rand.NextBool(20)) Dust.NewDustDirect(npc.position, npc.width, npc.height, DustID.Web, 0f, 0f, 0, default, 0.8f).velocity *= 0.2f;
            return false;
        }

        public override void PostAI(NPC npc)
        {
            if (!npc.HasBuff(BuffID.Slow)) return;
            npc.velocity.X *= 0.85f;
            if (npc.velocity.Y < 0f) npc.velocity.Y *= 0.85f;
        }
    }

    public class MushroomBuff() : RwBuff(100016, BuffID.Swiftness)
    {
        private const int Fade = 60;
        public const int Frames = 480 + Fade;

        public override void Update(Player player, ref int buffIndex)
        {
            float k = System.Math.Min(1f, player.buffTime[buffIndex] / (float)Fade);
            player.moveSpeed += 0.2f * k;
            player.GetAttackSpeed(DamageClass.Melee) += 0.2f * k;
        }

        public override bool ReApply(Player player, int time, int buffIndex)
        {
            player.buffTime[buffIndex] = System.Math.Max(0, player.buffTime[buffIndex] - Fade) + time;
            return true;
        }
    }

    public class MushroomBrewBuff() : RwBuff(100192, 0)
    {
        public override string Texture => $"RwTerraria/Assets/buff_{Id}";

        public override void Update(Player player, ref int buffIndex)
        {
            player.moveSpeed += 0.5f;
            player.GetAttackSpeed(DamageClass.Melee) += 0.2f;
        }
    }

    // 泰拉里没有蛇草，只留增益以便存档对应
    public class WormGrassWardBuff() : RwBuff(100193, 0)
    {
        public override string Texture => $"RwTerraria/Assets/buff_{Id}";
    }
}
