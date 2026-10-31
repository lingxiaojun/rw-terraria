using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;

namespace RwTerraria.Progression
{
    // 仰望皓月的神经元：右键捡进背包后，在她房里仍算玩家抓着（她挣扎求你放下），扔回她房里就当没拿；带出房间或吃掉才扣掉。
    internal static class MoonNeurons
    {
        private static readonly List<EntityID> Taken = new List<EntityID>();
        private static OracleSwarmer _shown;
        private static RainWorldGame _game;

        internal static void Enable()
        {
            On.SLOracleBehaviorHasMark.Update += (orig, self, eu) =>
            {
                Sync(self);
                Player p = self.player;
                int slot = Taken.Count > 0 && p != null && p.room == self.oracle.room ? System.Array.IndexOf(p.grasps, null) : -1;
                if (slot >= 0) p.grasps[slot] = new Creature.Grasp(p, _shown, slot, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, false);
                try { orig(self, eu); }
                finally { if (slot >= 0) p.grasps[slot] = null; }
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (Reset(self).Count == 0) return;
                Player p = TerraPlayers.Local(self);
                if (p?.room?.abstractRoom.name != "SL_AI")
                    while (Taken.Count > 0) Lose(self, 0);
            };
        }

        private static List<EntityID> Reset(RainWorldGame game)
        {
            if (game == _game) return Taken;
            _game = game;
            Taken.Clear();
            _shown = null;
            return Taken;
        }

        private static void Sync(SLOracleBehaviorHasMark b)
        {
            RainWorldGame game = b.oracle.room.game;
            Reset(game);
            List<OracleSwarmer> mine = b.oracle.mySwarmers;
            for (int i = mine.Count - 1; i >= 0; i--)
                if (mine[i].grabbedBy.Exists(g => g.grabber is Player))
                {
                    Taken.Add(mine[i].abstractPhysicalObject.ID);
                    _shown = mine[i];
                    mine.RemoveAt(i);
                }
            if (Taken.Count == 0) return;
            foreach (AbstractWorldEntity e in b.oracle.room.abstractRoom.entities)
                if (e is AbstractPhysicalObject o && o.realizedObject is SLOracleSwarmer s && s.grabbedBy.Count == 0 && !s.slatedForDeletetion && Taken.Remove(o.ID))
                {
                    mine.Add(s);
                    Log.Info($"moon: neuron {o.ID} given back");
                }
            Player p = TerraPlayers.Local(game);
            for (int i = Taken.Count - 1; i >= 0; i--)
                if (!InBag(p, Taken[i])) Lose(game, i);
        }

        private static bool InBag(Player p, EntityID id)
        {
            if (p == null) return false;
            PlayerInventory inv = PlayerInventory.For(p);
            string key = "|" + id + "<o";
            bool Is(ItemStack s) => s != null && s.Type == RwItems.SLOracleSwarmer && s.Data != null && s.Data.Contains(key);
            return Is(inv.Mouse) || System.Array.Exists(inv.Slots, Is);
        }

        private static void Lose(RainWorldGame game, int i)
        {
            SLOrcacleState state = game.GetStorySession.saveState.miscWorldSaveData.SLOracleState;
            state.neuronsLeft = System.Math.Max(0, state.neuronsLeft - 1);
            Log.Info($"moon: neuron {Taken[i]} taken, {state.neuronsLeft} left");
            Taken.RemoveAt(i);
        }
    }
}
