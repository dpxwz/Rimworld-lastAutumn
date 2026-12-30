using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public enum WeatherProbeMode
{
    Low = 0,
    High = 1
}

public sealed class CompProperties_WeatherProbe : CompProperties
{
    public CompProperties_WeatherProbe()
    {
        compClass = typeof(CompWeatherProbe);
    }
}

public sealed class CompWeatherProbe : ThingComp
{
    internal const int CycleDays = 7;
    internal const int CycleTicks = CycleDays * GenDate.TicksPerDay;
    internal const int LowModeContribution = 10;
    internal const int HighModeContribution = 20;
    internal const float HighModeConcealmentLossPerDay = 0.08f;
    private const int TickInterval = GenTicks.TicksPerRealSecond;

    private CompPowerTrader powerComp;
    private WeatherProbeMode mode = WeatherProbeMode.Low;
    private int elapsedPoweredTicks;
    private int highModePoweredTicks;

    public WeatherProbeMode Mode => mode;
    public bool IsPowered => parent.Spawned && powerComp?.PowerOn == true;
    public bool IsOperating => IsPowered && !LastAutumnCampaign.KingdomIsHostile;
    public bool IsDrainingConcealment => IsOperating && mode == WeatherProbeMode.High;

    internal static bool HasPoweredProbe(Map map)
    {
        ThingDef def = LastAutumnDefs.LastAutumn_WeatherProbe;
        if (map == null || def == null)
            return false;

        foreach (Building building in map.listerBuildings.allBuildingsColonist)
            if (building.def == def && building.TryGetComp<CompWeatherProbe>()?.IsPowered == true)
                return true;
        return false;
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        powerComp = parent.GetComp<CompPowerTrader>();
    }

    public override void CompTick()
    {
        base.CompTick();
        if (!parent.Spawned || Find.TickManager.TicksGame % TickInterval != 0 || !IsOperating)
            return;

        elapsedPoweredTicks += TickInterval;
        if (mode == WeatherProbeMode.High)
            highModePoweredTicks += TickInterval;

        if (elapsedPoweredTicks < CycleTicks)
            return;

        int reward = CalculateCycleContribution();
        elapsedPoweredTicks -= CycleTicks;
        highModePoweredTicks = 0;

        Current.Game?.GetComponent<LastAutumnCampaign>()?.AddKingdomContribution(reward);
        Messages.Message("LastAutumn_WeatherProbeContributionReceived".Translate(reward),
            new TargetInfo(parent), MessageTypeDefOf.PositiveEvent);
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!parent.Spawned || parent.Faction != Faction.OfPlayer)
            yield break;

        bool isHigh = mode == WeatherProbeMode.High;
        yield return new Command_Action
        {
            defaultLabel = (isHigh
                ? "LastAutumn_WeatherProbeModeHighButton"
                : "LastAutumn_WeatherProbeModeLowButton").Translate(),
            defaultDesc = (isHigh
                ? "LastAutumn_WeatherProbeModeHighDesc"
                : "LastAutumn_WeatherProbeModeLowDesc").Translate(
                CycleDays, LowModeContribution, HighModeContribution,
                HighModeConcealmentLossPerDay.ToStringPercent("F0")),
            icon = parent.def.uiIcon,
            action = ToggleMode
        };
    }

    public override string CompInspectStringExtra()
    {
        string modeText = mode == WeatherProbeMode.High
            ? "LastAutumn_WeatherProbeModeHighStatus".Translate(
                CycleDays, HighModeContribution, HighModeConcealmentLossPerDay.ToStringPercent("F0"))
            : "LastAutumn_WeatherProbeModeLowStatus".Translate(CycleDays, LowModeContribution);

        if (LastAutumnCampaign.KingdomIsHostile)
            return modeText + "\n" + "LastAutumn_WeatherProbePausedHostile".Translate();

        if (!IsPowered)
            return modeText + "\n" + "LastAutumn_WeatherProbePausedUnpowered".Translate();

        float progress = Mathf.Clamp01((float)elapsedPoweredTicks / CycleTicks);
        int remainingTicks = Math.Max(0, CycleTicks - elapsedPoweredTicks);
        int projected = CalculateProjectedContribution();
        return modeText + "\n" + "LastAutumn_WeatherProbeProgress".Translate(
            progress.ToStringPercent("F0"), remainingTicks.ToStringTicksToPeriod(), projected);
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref mode, "weatherProbeMode", WeatherProbeMode.Low);
        Scribe_Values.Look(ref elapsedPoweredTicks, "elapsedPoweredTicks", 0);
        Scribe_Values.Look(ref highModePoweredTicks, "highModePoweredTicks", 0);
    }

    private void ToggleMode()
    {
        mode = mode == WeatherProbeMode.Low ? WeatherProbeMode.High : WeatherProbeMode.Low;
    }

    private int CalculateCycleContribution()
    {
        float highFraction = Mathf.Clamp01((float)highModePoweredTicks / CycleTicks);
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(LowModeContribution, HighModeContribution, highFraction)),
            LowModeContribution, HighModeContribution);
    }

    private int CalculateProjectedContribution()
    {
        int remainingTicks = Math.Max(0, CycleTicks - elapsedPoweredTicks);
        int projectedHighTicks = highModePoweredTicks + (mode == WeatherProbeMode.High ? remainingTicks : 0);
        float highFraction = Mathf.Clamp01((float)projectedHighTicks / CycleTicks);
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(LowModeContribution, HighModeContribution, highFraction)),
            LowModeContribution, HighModeContribution);
    }
}

public sealed class PlaceWorker_WeatherProbe : PlaceWorker
{
    public override bool IsBuildDesignatorVisible(BuildableDef def) =>
        DebugSettings.godMode || Current.Game?.GetComponent<LastAutumnCampaign>()?.WeatherProbeUnlocked == true;

    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null)
    {
        if (map == null)
            return AcceptanceReport.WasAccepted;

        ThingDef probeDef = LastAutumnDefs.LastAutumn_WeatherProbe;
        if (probeDef == null)
            return AcceptanceReport.WasAccepted;

        bool isInstallingExisting = thing != null;
        if (!isInstallingExisting && !DebugSettings.godMode &&
            Current.Game?.GetComponent<LastAutumnCampaign>()?.WeatherProbeUnlocked != true)
        {
            return new AcceptanceReport("LastAutumn_WeatherProbeLocked".Translate());
        }

        if (HasOtherProbe(probeDef, thingToIgnore, thing, includeMinified: !isInstallingExisting))
            return new AcceptanceReport("LastAutumn_WeatherProbeAlreadyExists".Translate());

        return AcceptanceReport.WasAccepted;
    }

    private static bool HasOtherProbe(ThingDef probeDef, Thing thingToIgnore, Thing installingThing,
        bool includeMinified)
    {
        foreach (Map map in Find.Maps)
        {
            if (HasOtherProbeOnMap(map, probeDef, thingToIgnore, installingThing, includeMinified))
                return true;
        }

        return false;
    }

    private static bool HasOtherProbeOnMap(Map map, ThingDef probeDef, Thing thingToIgnore, Thing installingThing,
        bool includeMinified)
    {
        foreach (Thing building in map.listerThings.ThingsOfDef(probeDef))
        {
            if (building != thingToIgnore && building != installingThing)
                return true;
        }

        if (probeDef.blueprintDef != null)
        {
            foreach (Thing bp in map.listerThings.ThingsOfDef(probeDef.blueprintDef))
            {
                if (bp != thingToIgnore)
                    return true;
            }
        }

        if (probeDef.installBlueprintDef != null)
        {
            foreach (Thing bp in map.listerThings.ThingsOfDef(probeDef.installBlueprintDef))
            {
                if (bp == thingToIgnore)
                    continue;
                if (installingThing != null && bp is Blueprint_Install install && install.ThingToInstall == installingThing)
                    continue;
                return true;
            }
        }

        if (probeDef.frameDef != null)
        {
            foreach (Thing frame in map.listerThings.ThingsOfDef(probeDef.frameDef))
            {
                if (frame != thingToIgnore)
                    return true;
            }
        }

        if (includeMinified && probeDef.minifiedDef != null)
        {
            foreach (Thing item in map.listerThings.ThingsOfDef(probeDef.minifiedDef))
            {
                if (item != thingToIgnore && item is MinifiedThing minified &&
                    minified.InnerThing?.def == probeDef && minified.InnerThing != installingThing)
                {
                    return true;
                }
            }
        }

        return false;
    }
}

public sealed class QuestNode_WeatherDetection : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.LastAutumn_WeatherProbe != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        slate.Set("resolvedQuestName", "LastAutumn_WeatherDetectionName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WeatherDetectionDescription".Translate(
            CompWeatherProbe.CycleDays,
            CompWeatherProbe.LowModeContribution,
            CompWeatherProbe.HighModeContribution,
            CompWeatherProbe.HighModeConcealmentLossPerDay.ToStringPercent("F0")).RawText);

        var objective = new QuestPart_WeatherDetection
        {
            kingdom = kingdom,
            inSignalEnable = quest.InitiateSignal
        };
        quest.AddPart(objective);

        if (map?.Parent != null && LastAutumnDefs.LastAutumn_WeatherProbe != null)
        {
            Thing probe = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_WeatherProbe);
            probe.SetFactionDirect(Faction.OfPlayer);
            MinifiedThing minified = probe.MakeMinified();
            QuestPart_DropPods dropPods = quest.DropPods(
                map.Parent, new[] { minified }, useTradeDropSpot: true, dropAllInSamePod: true);
            dropPods.canRetargetAnyMap = true;
        }
    }
}

public sealed class QuestPart_WeatherDetection : QuestPartActivable
{
    private const int CheckIntervalTicks = GenTicks.TicksPerRealSecond;

    internal Faction kingdom;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override string DescriptionPart => quest.EverAccepted
        ? "LastAutumn_WeatherDetectionObjective".Translate().RawText
        : null;

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        Current.Game?.GetComponent<LastAutumnCampaign>()?.UnlockWeatherProbe();
        TryComplete();
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (State == QuestPartState.Enabled && Find.TickManager.TicksGame % CheckIntervalTicks == 0)
            TryComplete();
    }

    private void TryComplete()
    {
        if (quest.State != QuestState.Ongoing)
            return;

        foreach (Map map in Find.Maps)
        {
            if (!CompWeatherProbe.HasPoweredProbe(map))
                continue;
            quest.End(QuestEndOutcome.Success, sendLetter: true, playSound: true);
            return;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
    }
}
