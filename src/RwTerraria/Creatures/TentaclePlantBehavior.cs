namespace RwTerraria.Creatures
{
    // 巨藻：抓取不出伤，拖拽与吞食见 RwHolds。
    [CreatureBehavior("TentaclePlant")]
    internal sealed class TentaclePlantBehavior : CreatureBehavior
    {
        internal override CreatureAttack OnGrab(Creature attacker, Player p) => null;
    }
}
