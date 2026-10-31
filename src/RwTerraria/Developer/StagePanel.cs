using System;
using RwTerraria.Progression;

namespace RwTerraria.Developer
{
    internal sealed class StagePanel
    {
        internal void Draw(DeveloperHud h, ref float y)
        {
            RainWorldGame game = h.Owner.room.game;
            bool temporary = Stages.HasOverride(game);
            h.LineLabel("effectiveStage", Core.Lang.Get("developer.stage.effective", "stage", Stages.Tier(game)), ref y);
            var ids = new string[Stages.MaxStage + 1]; var labels = new string[ids.Length]; var actions = new Action[ids.Length];
            ids[0] = "restoreStage"; labels[0] = DeveloperHud.L("stage.auto"); actions[0] = () => StageControl.Set(game, 0);
            for (int stage = 1; stage <= Stages.MaxStage; stage++)
            {
                int value = stage;
                ids[stage] = "stage" + stage; labels[stage] = stage.ToString(); actions[stage] = () => StageControl.Set(game, value);
            }
            h.Buttons(ref y, ids, labels, actions, temporary ? Stages.Tier(game) : 0);
            if (temporary) h.LineLabel("actualStage", Core.Lang.Get("developer.stage.actual", "stage", Stages.ActualTier(game)), ref y);
        }
    }
}
