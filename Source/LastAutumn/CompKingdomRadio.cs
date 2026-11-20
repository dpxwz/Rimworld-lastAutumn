using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompKingdomRadio : ThingComp
{
    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!parent.Spawned)
            yield break;

        yield return new Command_Action
        {
            defaultLabel = "LastAutumn_KingdomRadioOpen".Translate(),
            defaultDesc = "LastAutumn_KingdomRadioOpenDesc".Translate(),
            icon = parent.def.uiIcon,
            alsoClickIfOtherInGroupClicked = false,
            action = OpenComms
        };
    }

    private void OpenComms()
    {
        if (!parent.Spawned)
            return;

        Find.WindowStack.Add(new Dialog_NodeTree(CreateCommsNode(parent.Map), radioMode: true,
            title: "LastAutumn_KingdomRadioTitle".Translate())
        {
            closeOnCancel = true
        });
    }

    private static DiaNode CreateCommsNode(Map map)
    {
        bool iceAgeActive = GameCondition_IceAge.IsActiveOn(map);
        float temperatureOffset = iceAgeActive ? Current.Game.GetComponent<IceAgeClimate>().TemperatureOffset : 0f;
        float skyLightLoss = iceAgeActive ? 1f - IceAgeClimate.SkyGlowMultiplier : 0f;
        FactionDef kingdomDef = LastAutumnDefs.Rakinia;
        Faction kingdom = kingdomDef == null ? null : Find.FactionManager.FirstFactionOfDef(kingdomDef);
        string goodwill = kingdom?.PlayerGoodwill.ToString()
            ?? (string)"LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
        int contribution = Current.Game.GetComponent<LastAutumnCampaign>().KingdomContribution;

        var node = new DiaNode("LastAutumn_KingdomRadioStatus".Translate(
            temperatureOffset.ToStringTemperatureOffset("F0"), skyLightLoss.ToStringPercent("F1"), goodwill, contribution));
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioExchangeSupplies".Translate()));
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioAcceptQuest".Translate()));
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioEnd".Translate()) { resolveTree = true });
        return node;
    }
}
