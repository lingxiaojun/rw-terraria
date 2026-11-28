using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Buffs
{
    // 回响能力的状态与冷却增益。
    public abstract class EchoBuff(int id, bool debuff) : RwBuff(id, 0)
    {
        public override string Texture => $"RwTerraria/Assets/buff_{Id}";

        public override void SetStaticDefaults()
        {
            Main.debuff[Type] = debuff;
            Main.buffNoSave[Type] = true;
            BuffID.Sets.NurseCannotRemoveDebuff[Type] = true;
        }
    }

    public class StancePower() : EchoBuff(100900, false);

    public class StanceCooldown() : EchoBuff(100901, true);

    public class Transcendent() : EchoBuff(100903, false)
    {
        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
            Main.buffNoTimeDisplay[Type] = true;
        }
    }

    public class BlinkCooldown() : EchoBuff(100904, true);

    public class OfferCooldown() : EchoBuff(100905, true);

    public class StillTime() : EchoBuff(100906, false);

    public class StillCooldown() : EchoBuff(100907, true);

    public class Linger() : EchoBuff(100908, false)
    {
        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
            Main.buffNoTimeDisplay[Type] = true;
        }
    }
}
