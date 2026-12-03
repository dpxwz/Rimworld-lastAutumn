using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class IncidentWorker_RebelDelivery : IncidentWorker, IDebugForceExecutableIncident
{
    // This incident is only triggered by LastAutumnCampaign 1 day after RebelContactChoice.Accepted.
    protected override bool CanFireNowSub(IncidentParms parms) => false;

    protected override bool TryExecuteWorker(IncidentParms parms) => false;

    internal bool TryDeliverFromCampaign(IncidentParms parms) => DeliverRadio(parms);

    public bool ForceExecuteForDebug(IncidentParms parms) => DeliverRadio(parms);

    private bool DeliverRadio(IncidentParms parms)
    {
        if (parms?.target is not Map map || LastAutumnDefs.LastAutumn_RebelRadio == null)
            return false;

        LastAutumnCampaign.GetOrCreateRebelFaction();

        IntVec3 landingCell = DropCellFinder.TradeDropSpot(map);
        if (!landingCell.IsValid)
            landingCell = DropCellFinder.RandomDropSpot(map);
        if (!landingCell.IsValid)
            return false;

        Thing radio = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_RebelRadio);
        radio.SetFactionDirect(Faction.OfPlayer);
        MinifiedThing cargo = radio.MakeMinified();

        var pod = new ActiveTransporterInfo();
        pod.innerContainer.TryAdd(cargo, canMergeWithExistingStacks: false);
        DropPodUtility.MakeDropPodAt(landingCell, map, pod);

        SendStandardLetter(parms, new TargetInfo(landingCell, map));
        return true;
    }
}
