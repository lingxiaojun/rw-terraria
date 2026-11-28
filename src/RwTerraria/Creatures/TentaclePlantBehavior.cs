namespace RwTerraria.Creatures
{
    [CreatureBehavior("TentaclePlant")]
    internal sealed class TentaclePlantBehavior : CreatureBehavior
    {
        internal override CreatureAttack OnGrab(Creature attacker, Player p) => null;
    }
}
