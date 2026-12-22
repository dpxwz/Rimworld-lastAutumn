using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal static class ColdStressUtility
{
    internal const int CheckInterval = 150;
    internal const float HoursPerCheck = CheckInterval / (float)GenDate.TicksPerHour;

    internal const float AccumulationTempThreshold = 5f;
    internal const float RecoveryTempThreshold = 12f;
    internal const float WarmBedRecoveryTempThreshold = 16f;

    // Roughly 1/3 pacing:
    //  0°C -> ~0.11%/h, -20°C -> ~0.35%/h, -50°C -> ~0.71%/h, capped at 1.00%/h around -74°C.
    internal const float BaseAccumulationAtThreshold = 0.0005f;
    internal const float AccumulationPerDegreePerHour = 0.00012f;
    internal const float MaxAccumulationPerHour = 0.010f;
    internal const float ColdSleepAccumulationMultiplier = 1.5f;

    internal const float BaseRecoveryPerHour = 0.006f;
    internal const float WarmBedRecoveryMultiplier = 1.5f;

    internal const float HandWarmerAccumulationMultiplier = 0.4f;
    internal const float HandWarmerReductionFraction = 1f - HandWarmerAccumulationMultiplier;

    internal const float AlertSeverityThreshold = 0.35f;
    internal const float SevereThreshold = 0.60f;
    internal const float ExtremeThreshold = 0.85f;

    internal const float SevereFluMtbDays = 3.5f;
    internal const float ExtremeFluMtbDays = 1.5f;

    internal const float RemovalEpsilon = 0.00001f;

    private static StatDef cachedVacuumResistanceStat;
    private static bool vacuumResistanceLookupDone;
    private static HediffDef cachedFluDef;
    private static bool fluLookupDone;

    internal static StatDef VacuumResistanceStat
    {
        get
        {
            if (!vacuumResistanceLookupDone)
            {
                vacuumResistanceLookupDone = true;
                if (ModsConfig.OdysseyActive)
                    cachedVacuumResistanceStat = DefDatabase<StatDef>.GetNamedSilentFail("VacuumResistance");
            }

            return cachedVacuumResistanceStat;
        }
    }

    internal static HediffDef FluDef
    {
        get
        {
            if (!fluLookupDone)
            {
                fluLookupDone = true;
                cachedFluDef = DefDatabase<HediffDef>.GetNamedSilentFail("Flu");
            }

            return cachedFluDef;
        }
    }

    internal static bool IsEligiblePawn(Pawn pawn) =>
        pawn != null &&
        pawn.Spawned &&
        !pawn.Dead &&
        pawn.RaceProps?.Humanlike == true &&
        pawn.RaceProps.IsFlesh &&
        pawn.health?.hediffSet != null;

    internal static float GetApparelVacuumResistance(Pawn pawn)
    {
        if (!ModsConfig.OdysseyActive || pawn?.apparel?.WornApparel == null)
            return 0f;

        StatDef vacuumStat = VacuumResistanceStat;
        if (vacuumStat == null)
            return 0f;

        float total = 0f;
        List<Apparel> worn = pawn.apparel.WornApparel;
        for (int i = 0; i < worn.Count; i++)
        {
            Apparel apparel = worn[i];
            if (apparel == null || apparel.Destroyed)
                continue;

            float offset = StatWorker.StatOffsetFromGear(apparel, vacuumStat);
            if (offset > 0f)
                total += offset;
        }

        return Mathf.Clamp01(total);
    }

    internal static bool HasHandWarmerWarmth(Pawn pawn)
    {
        HediffDef warmthDef = LastAutumnDefs.LastAutumn_HandWarmerWarmth;
        return warmthDef != null && pawn?.health?.hediffSet?.HasHediff(warmthDef) == true;
    }

    internal static float ComputeBaseAccumulationPerHour(float ambientTemp)
    {
        if (ambientTemp >= AccumulationTempThreshold)
            return 0f;

        float delta = AccumulationTempThreshold - ambientTemp;
        return Mathf.Min(MaxAccumulationPerHour, BaseAccumulationAtThreshold + delta * AccumulationPerDegreePerHour);
    }

    internal static float ComputeAccumulationPerHour(
        Pawn pawn,
        float ambientTemp,
        out bool coldSleep,
        out float vacuumResistance,
        out bool handWarmer)
    {
        coldSleep = false;
        vacuumResistance = 0f;
        handWarmer = false;
        if (pawn?.health?.hediffSet?.HasHediff(LastAutumnDefs.LastAutumn_SniperSupplies) == true)
            return 0f;

        float rate = ComputeBaseAccumulationPerHour(ambientTemp);
        if (rate <= 0f)
            return 0f;

        if (!pawn.Awake())
        {
            coldSleep = true;
            rate *= ColdSleepAccumulationMultiplier;
        }

        vacuumResistance = GetApparelVacuumResistance(pawn);
        if (vacuumResistance >= 1f)
            return 0f;

        if (vacuumResistance > 0f)
            rate *= 1f - vacuumResistance;

        if (HasHandWarmerWarmth(pawn))
        {
            handWarmer = true;
            rate *= HandWarmerAccumulationMultiplier;
        }

        return rate;
    }

    internal static float ComputeRecoveryPerHour(Pawn pawn, float ambientTemp, out bool warmBed)
    {
        warmBed = false;
        if (ambientTemp < RecoveryTempThreshold)
            return 0f;

        float rate = BaseRecoveryPerHour;
        if (ambientTemp >= WarmBedRecoveryTempThreshold && pawn.InBed())
        {
            warmBed = true;
            rate *= WarmBedRecoveryMultiplier;
        }

        return rate;
    }
}

public sealed class HediffCompProperties_ColdStress : HediffCompProperties
{
    public HediffCompProperties_ColdStress()
    {
        compClass = typeof(HediffComp_ColdStress);
    }
}

public sealed class HediffComp_ColdStress : HediffComp
{
    public override string CompTipStringExtra
    {
        get
        {
            Pawn pawn = Pawn;
            if (!ColdStressUtility.IsEligiblePawn(pawn))
                return null;

            Map map = pawn.Map;
            if (map == null)
                return null;

            float ambientTemp = pawn.AmbientTemperature;
            string tempText = ambientTemp.ToStringTemperature("F0");
            bool iceAgeActive = GameCondition_IceAge.IsActiveOn(map);

            if (ambientTemp >= ColdStressUtility.RecoveryTempThreshold)
            {
                float recoveryRate = ColdStressUtility.ComputeRecoveryPerHour(pawn, ambientTemp, out bool warmBed);
                StringBuilder sb = new();
                sb.Append("LastAutumn_ColdStressTipRecovering".Translate(
                    tempText,
                    recoveryRate.ToStringPercent("F2")));
                if (warmBed)
                {
                    sb.AppendLine();
                    sb.Append("LastAutumn_ColdStressTipWarmBed".Translate());
                }

                return sb.ToString();
            }

            if (iceAgeActive && ambientTemp < ColdStressUtility.AccumulationTempThreshold)
            {
                float rate = ColdStressUtility.ComputeAccumulationPerHour(
                    pawn,
                    ambientTemp,
                    out bool coldSleep,
                    out float vacuumResistance,
                    out bool handWarmer);

                StringBuilder sb = new();
                if (vacuumResistance >= 1f)
                {
                    sb.Append("LastAutumn_ColdStressTipVacuumImmune".Translate());
                    return sb.ToString();
                }

                sb.Append("LastAutumn_ColdStressTipAccumulating".Translate(
                    tempText,
                    rate.ToStringPercent("F2")));
                if (coldSleep)
                {
                    sb.AppendLine();
                    sb.Append("LastAutumn_ColdStressTipColdSleep".Translate());
                }

                if (vacuumResistance > 0f)
                {
                    sb.AppendLine();
                    sb.Append("LastAutumn_ColdStressTipVacuumMitigated".Translate(
                        vacuumResistance.ToStringPercent("F0")));
                }

                if (handWarmer)
                {
                    sb.AppendLine();
                    sb.Append("LastAutumn_ColdStressTipHandWarmer".Translate(
                        ColdStressUtility.HandWarmerReductionFraction.ToStringPercent("F0")));
                }

                return sb.ToString();
            }

            return "LastAutumn_ColdStressTipStagnant".Translate(
                tempText,
                ColdStressUtility.RecoveryTempThreshold.ToStringTemperature("F0"));
        }
    }
}

public sealed class MapComponent_ColdStress : MapComponent
{
    public MapComponent_ColdStress(Map map) : base(map)
    {
    }

    public override void MapComponentTick()
    {
        if ((Find.TickManager.TicksGame + map.uniqueID) % ColdStressUtility.CheckInterval != 0)
            return;

        HediffDef coldStressDef = LastAutumnDefs.LastAutumn_ColdStress;
        if (coldStressDef == null)
            return;

        bool iceAgeActive = GameCondition_IceAge.IsActiveOn(map);
        IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = pawns.Count - 1; i >= 0; i--)
        {
            Pawn pawn = pawns[i];
            if (!ColdStressUtility.IsEligiblePawn(pawn))
                continue;

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(coldStressDef);
            if (!iceAgeActive && existing == null)
                continue;

            float ambientTemp = pawn.AmbientTemperature;
            if (ambientTemp >= ColdStressUtility.RecoveryTempThreshold)
            {
                if (existing != null)
                {
                    float recovery = ColdStressUtility.ComputeRecoveryPerHour(pawn, ambientTemp, out _) *
                                     ColdStressUtility.HoursPerCheck;
                    float nextSeverity = existing.Severity - recovery;
                    if (nextSeverity <= ColdStressUtility.RemovalEpsilon)
                        pawn.health.RemoveHediff(existing);
                    else
                        existing.Severity = nextSeverity;
                }
            }
            else if (iceAgeActive && ambientTemp < ColdStressUtility.AccumulationTempThreshold)
            {
                float gain = ColdStressUtility.ComputeAccumulationPerHour(pawn, ambientTemp, out _, out _, out _) *
                             ColdStressUtility.HoursPerCheck;
                if (gain > 0f)
                {
                    if (existing == null)
                    {
                        existing = HediffMaker.MakeHediff(coldStressDef, pawn);
                        existing.Severity = Mathf.Min(1f, gain);
                        pawn.health.AddHediff(existing);
                    }
                    else
                    {
                        existing.Severity = Mathf.Min(1f, existing.Severity + gain);
                    }
                }
            }

            if (iceAgeActive && existing != null && existing.Severity >= ColdStressUtility.SevereThreshold)
                TryTriggerColdFlu(pawn, existing.Severity);
        }
    }

    private static void TryTriggerColdFlu(Pawn pawn, float severity)
    {
        HediffDef fluDef = ColdStressUtility.FluDef;
        if (fluDef == null || pawn.health.hediffSet.HasHediff(fluDef))
            return;

        float contractFactor = pawn.health.immunity?.DiseaseContractChanceFactor(fluDef) ?? 1f;
        if (contractFactor <= 0f)
            return;

        float baseMtbDays = severity >= ColdStressUtility.ExtremeThreshold
            ? ColdStressUtility.ExtremeFluMtbDays
            : ColdStressUtility.SevereFluMtbDays;
        float effectiveMtbDays = baseMtbDays / contractFactor;

        if (!Rand.MTBEventOccurs(effectiveMtbDays, GenDate.TicksPerDay, ColdStressUtility.CheckInterval))
            return;

        pawn.health.AddHediff(fluDef);
        if (PawnUtility.ShouldSendNotificationAbout(pawn))
        {
            Messages.Message(
                "LastAutumn_ColdStressFluMessage".Translate(pawn.LabelShortCap),
                pawn,
                MessageTypeDefOf.NegativeHealthEvent);
        }
    }
}

public sealed class Alert_ColdStress : Alert
{
    private readonly List<Pawn> affectedPawns = new();

    public Alert_ColdStress()
    {
        defaultPriority = AlertPriority.Medium;
    }

    public override string GetLabel() => "LastAutumn_ColdStressAlertLabel".Translate();

    public override AlertReport GetReport()
    {
        affectedPawns.Clear();
        HediffDef coldStressDef = LastAutumnDefs.LastAutumn_ColdStress;
        if (coldStressDef == null)
            return AlertReport.Inactive;

        foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoSuspended)
        {
            Hediff hediff = pawn.health?.hediffSet?.GetFirstHediffOfDef(coldStressDef);
            if (hediff != null &&
                hediff.Severity >= ColdStressUtility.AlertSeverityThreshold &&
                hediff.Severity < ColdStressUtility.SevereThreshold)
            {
                affectedPawns.Add(pawn);
            }
        }

        return affectedPawns.Count > 0 ? AlertReport.CulpritsAre(affectedPawns) : AlertReport.Inactive;
    }

    public override TaggedString GetExplanation()
    {
        StringBuilder sb = new();
        for (int i = 0; i < affectedPawns.Count; i++)
        {
            Pawn pawn = affectedPawns[i];
            if (i > 0)
                sb.AppendLine();
            sb.Append("  - ");
            sb.Append(pawn.NameShortColored.Resolve());
        }

        return "LastAutumn_ColdStressAlertDesc".Translate(
            sb.ToString(),
            ColdStressUtility.RecoveryTempThreshold.ToStringTemperature("F0"));
    }
}

public sealed class Alert_ColdStressSevere : Alert_Critical
{
    private readonly List<Pawn> affectedPawns = new();

    public Alert_ColdStressSevere()
    {
        defaultPriority = AlertPriority.Critical;
    }

    public override string GetLabel() => "LastAutumn_ColdStressSevereAlertLabel".Translate();

    public override AlertReport GetReport()
    {
        affectedPawns.Clear();
        HediffDef coldStressDef = LastAutumnDefs.LastAutumn_ColdStress;
        if (coldStressDef == null)
            return AlertReport.Inactive;

        foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoSuspended)
        {
            Hediff hediff = pawn.health?.hediffSet?.GetFirstHediffOfDef(coldStressDef);
            if (hediff != null && hediff.Severity >= ColdStressUtility.SevereThreshold)
                affectedPawns.Add(pawn);
        }

        return affectedPawns.Count > 0 ? AlertReport.CulpritsAre(affectedPawns) : AlertReport.Inactive;
    }

    public override TaggedString GetExplanation()
    {
        StringBuilder sb = new();
        for (int i = 0; i < affectedPawns.Count; i++)
        {
            Pawn pawn = affectedPawns[i];
            if (i > 0)
                sb.AppendLine();
            sb.Append("  - ");
            sb.Append(pawn.NameShortColored.Resolve());
        }

        return "LastAutumn_ColdStressSevereAlertDesc".Translate(
            sb.ToString(),
            ColdStressUtility.RecoveryTempThreshold.ToStringTemperature("F0"));
    }
}
