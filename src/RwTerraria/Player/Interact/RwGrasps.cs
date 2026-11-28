using RwTerraria.Core;

namespace RwTerraria.PlayerSys
{
    // 泰拉接管的玩家不用雨世界的手：抓取一律拦下，拾取只走右键。
    internal static class RwGrasps
    {
        internal static void Enable()
        {
            On.Player.SlugcatGrab += (orig, self, obj, graspUsed) =>
            {
                if (!Blocked(self)) orig(self, obj, graspUsed);
            };
            On.Creature.Grab += (orig, self, obj, graspUsed, chunkGrabbed, shareability, dominance, overrideEquallyDominant, pacifying) =>
                !(self is Player p && Blocked(p) && obj != RwPickup.Holding(p) && !HeldRwObject.Owns(p, obj)) && orig(self, obj, graspUsed, chunkGrabbed, shareability, dominance, overrideEquallyDominant, pacifying);
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (TerraBody.Of(self) == null) return;
                for (int i = 0; i < self.grasps.Length; i++)
                {
                    PhysicalObject held = self.grasps[i]?.grabbed;
                    if (held == null || held == RwPickup.Holding(self) || HeldRwObject.Owns(self, held)) continue;
                    Log.Info($"released vanilla grasp {i}: {held.abstractPhysicalObject.type}");
                    self.ReleaseGrasp(i);
                }
            };
        }

        private static bool Blocked(Player p) => TerraBody.Of(p) != null;
    }
}
