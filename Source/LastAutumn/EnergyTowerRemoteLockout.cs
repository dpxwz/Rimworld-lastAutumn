using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public static class EnergyTowerRemoteLockoutUtility
{
    public const int SelfDestructDurationHours = 72;
    public const int SelfDestructDurationTicks = SelfDestructDurationHours * GenDate.TicksPerHour;
    public const float SelfDestructMaintenanceValue = -300f;
    public const int DecodeWorkTicks = 300;

    public static ThingDef ResolveDecoderDef() =>
        LastAutumnDefs.LastAutumn_EnergyTowerDecoder
        ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerDecoder");

    public static bool HasDecoder(Pawn pawn)
    {
        ThingDef decoderDef = ResolveDecoderDef();
        if (pawn == null || decoderDef == null)
            return false;

        if (pawn.equipment != null)
        {
            List<ThingWithComps> eq = pawn.equipment.AllEquipmentListForReading;
            for (int i = 0; i < eq.Count; i++)
            {
                if (eq[i]?.def == decoderDef)
                    return true;
            }
        }

        if (pawn.inventory?.innerContainer != null &&
            pawn.inventory.innerContainer.TotalStackCountOfDef(decoderDef) > 0)
        {
            return true;
        }

        return pawn.carryTracker?.CarriedThing?.def == decoderDef;
    }
}

public sealed class FloatMenuOptionProvider_DisableTowerRemoteControl : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_EnergyTower tower || !tower.Spawned ||
            tower.Faction != Faction.OfPlayer || pawn == null || !pawn.IsColonistPlayerControlled)
        {
            return null;
        }

        if (tower.IsRemoteControlDisabled)
            return null;

        bool hasDecoder = EnergyTowerRemoteLockoutUtility.HasDecoder(pawn);
        bool lockoutVisible = tower.IsSelfDestructActive ||
            KingdomGoodwillPenalties.GetTowerHeatOutputMultiplier(tower) < 0.999f;

        if (!hasDecoder)
        {
            if (!lockoutVisible)
                return null;

            return new FloatMenuOption("LastAutumn_TowerDecodeRequiresDecoder".Translate(), null);
        }

        string label = tower.IsSelfDestructActive
            ? "LastAutumn_TowerDecodeAbortSelfDestruct".Translate()
            : "LastAutumn_TowerDecodeDisableRemoteControl".Translate();

        if (!pawn.CanReach(tower, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
            {
                JobDef jobDef = LastAutumnDefs.LastAutumn_DisableTowerRemoteControl
                    ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_DisableTowerRemoteControl");
                if (jobDef != null)
                    pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jobDef, tower), JobTag.Misc);
            }),
            pawn,
            tower);
    }
}

public sealed class JobDriver_DisableTowerRemoteControl : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        job.targetA.Thing is Building_EnergyTower { Spawned: true, IsRemoteControlDisabled: false } tower &&
        tower.Faction == Faction.OfPlayer &&
        EnergyTowerRemoteLockoutUtility.HasDecoder(pawn) &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        if (job.targetA.Thing is not Building_EnergyTower tower)
            yield break;

        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => tower.IsRemoteControlDisabled || !EnergyTowerRemoteLockoutUtility.HasDecoder(pawn));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil decode = Toils_General.Wait(EnergyTowerRemoteLockoutUtility.DecodeWorkTicks, TargetIndex.A);
        decode.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        decode.WithProgressBarToilDelay(TargetIndex.A);
        decode.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
        decode.handlingFacing = true;
        decode.AddFinishAction(() =>
        {
            if (pawn != null && tower != null && tower.Spawned && !tower.IsRemoteControlDisabled &&
                EnergyTowerRemoteLockoutUtility.HasDecoder(pawn) &&
                pawn.Position.AdjacentTo8WayOrInside(tower))
            {
                tower.DisableRemoteControl(pawn);
            }
        });
        yield return decode;
    }
}

public sealed class Alert_EnergyTowerSelfDestruct : Alert_Critical
{
    private readonly List<GlobalTargetInfo> culprits = new();

    public Alert_EnergyTowerSelfDestruct()
    {
        defaultPriority = AlertPriority.Critical;
    }

    public override string GetLabel()
    {
        int minRemaining = int.MaxValue;
        for (int i = 0; i < culprits.Count; i++)
        {
            if (culprits[i].Thing is Building_EnergyTower tower && tower.IsSelfDestructActive)
                minRemaining = Mathf.Min(minRemaining, tower.SelfDestructTicksRemaining);
        }

        if (minRemaining == int.MaxValue)
            return "LastAutumn_AlertTowerSelfDestructLabel".Translate("--");

        return "LastAutumn_AlertTowerSelfDestructLabel".Translate(minRemaining.ToStringTicksToPeriod());
    }

    public override TaggedString GetExplanation() => "LastAutumn_AlertTowerSelfDestructDesc".Translate();

    public override AlertReport GetReport()
    {
        culprits.Clear();
        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (map == null || !map.IsPlayerHome)
                    continue;

                List<Building> buildings = map.listerBuildings.allBuildingsColonist;
                for (int j = 0; j < buildings.Count; j++)
                {
                    if (buildings[j] is Building_EnergyTower tower && tower.IsSelfDestructActive)
                        culprits.Add(tower);
                }
            }
        }

        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Inactive;
    }
}
