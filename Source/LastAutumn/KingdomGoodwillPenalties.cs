using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public enum KingdomGoodwillPenaltyTier
{
    None = 0,
    Tier1 = 1,   // Kingdom goodwill <= -25
    Tier2 = 2,   // Kingdom goodwill <= -50
    Hostile = 3  // Kingdom hostile (vanilla threshold <= -75)
}

public static class KingdomGoodwillPenalties
{
    public const int Tier1GoodwillThreshold = -25;
    public const int Tier2GoodwillThreshold = -50;
    public const int HostileGoodwillThreshold = -75;

    public const int Tier1ContributionSurchargePercent = 20;
    public const int Tier2ContributionSurchargePercent = 50;

    public const float Tier1TowerHeatOutputMultiplier = 0.75f;
    public const float Tier2TowerHeatOutputMultiplier = 0.50f;
    public const float HostileTowerHeatOutputMultiplier = 0.50f;

    // Category 4: Publicizing location intelligence.
    // Scaling recovery by heatMultiplier^HeatOutputExponent preserves the same concealment equilibrium when heat is capped.
    public static readonly float Tier1ConcealmentRecoveryMultiplier =
        Mathf.Pow(Tier1TowerHeatOutputMultiplier, LastAutumnConcealment.HeatOutputExponent);
    public static readonly float Tier2ConcealmentRecoveryMultiplier =
        Mathf.Pow(Tier2TowerHeatOutputMultiplier, LastAutumnConcealment.HeatOutputExponent);
    public const float HostileConcealmentRecoveryMultiplier = 0.15f;

    public static KingdomGoodwillPenaltyTier GetCurrentTier()
    {
        Faction kingdom = LastAutumnCampaign.FindKingdom();
        if (kingdom == null)
            return KingdomGoodwillPenaltyTier.None;

        if (kingdom.HostileTo(Faction.OfPlayer) || kingdom.PlayerGoodwill <= HostileGoodwillThreshold)
            return KingdomGoodwillPenaltyTier.Hostile;

        int goodwill = kingdom.PlayerGoodwill;
        if (goodwill <= Tier2GoodwillThreshold)
            return KingdomGoodwillPenaltyTier.Tier2;
        if (goodwill <= Tier1GoodwillThreshold)
            return KingdomGoodwillPenaltyTier.Tier1;

        return KingdomGoodwillPenaltyTier.None;
    }

    public static bool HasActivePenalty =>
        GetCurrentTier() != KingdomGoodwillPenaltyTier.None ||
        KingdomCommissarUtility.TryGetActiveInspectionSummary(out _, out _) ||
        IsCampaignTowerSelfDestructActive;

    public static bool IsTowerSelfDestructTriggered =>
        GetCurrentTier() == KingdomGoodwillPenaltyTier.Hostile;

    public static bool IsCampaignTowerSelfDestructActive =>
        Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.IsSelfDestructActive == true;

    public static float ConcealmentNaturalRecoveryMultiplier => GetCurrentTier() switch
    {
        KingdomGoodwillPenaltyTier.Tier1 => Tier1ConcealmentRecoveryMultiplier,
        KingdomGoodwillPenaltyTier.Tier2 => Tier2ConcealmentRecoveryMultiplier,
        KingdomGoodwillPenaltyTier.Hostile => HostileConcealmentRecoveryMultiplier,
        _ => 1f
    };

    public static float GetTowerHeatOutputMultiplier(Building_EnergyTower tower)
    {
        if (tower != null && tower.IsRemoteLockoutDisabled)
            return 1f;

        return GetCurrentTier() switch
        {
            KingdomGoodwillPenaltyTier.Tier1 => Tier1TowerHeatOutputMultiplier,
            KingdomGoodwillPenaltyTier.Tier2 => Tier2TowerHeatOutputMultiplier,
            KingdomGoodwillPenaltyTier.Hostile => HostileTowerHeatOutputMultiplier,
            _ => 1f
        };
    }

    public static int ContributionSurchargePercent => GetCurrentTier() switch
    {
        KingdomGoodwillPenaltyTier.Tier1 => Tier1ContributionSurchargePercent,
        KingdomGoodwillPenaltyTier.Tier2 => Tier2ContributionSurchargePercent,
        _ => 0
    };

    public static bool AreAllContributionExchangesBlocked =>
        GetCurrentTier() == KingdomGoodwillPenaltyTier.Hostile;

    public static bool AreTowerPartsExchangeBlocked =>
        GetCurrentTier() >= KingdomGoodwillPenaltyTier.Tier2;

    public static int AdjustContributionCost(int baseCost)
    {
        if (baseCost <= 0)
            return baseCost;

        int surchargePercent = ContributionSurchargePercent;
        if (surchargePercent <= 0)
            return baseCost;

        return (baseCost * (100 + surchargePercent) + 99) / 100;
    }

    public static bool IsTowerBlueprintOrCore(ThingDef supply)
    {
        if (supply == null)
            return false;

        if (supply == LastAutumnDefs.LastAutumn_EnergyTowerCore ||
            supply == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintFrame ||
            supply == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler ||
            supply == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore ||
            supply == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintComplete)
        {
            return true;
        }

        string defName = supply.defName;
        if (string.IsNullOrEmpty(defName))
            return false;

        return defName == "LastAutumn_EnergyTowerCore" ||
               defName.StartsWith("LastAutumn_EnergyTowerBlueprint", StringComparison.Ordinal);
    }

    public static bool IsSupplyExchangeBlocked(ThingDef supply, out string reason)
    {
        if (AreAllContributionExchangesBlocked)
        {
            reason = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return true;
        }

        if (AreTowerPartsExchangeBlocked && IsTowerBlueprintOrCore(supply))
        {
            reason = "LastAutumn_KingdomPenaltyTowerPartsBlockedShort".Translate();
            return true;
        }

        reason = null;
        return false;
    }

    public static string GetTierTitle(KingdomGoodwillPenaltyTier tier) => tier switch
    {
        KingdomGoodwillPenaltyTier.Tier1 => "LastAutumn_KingdomPenaltyTier1Title".Translate(),
        KingdomGoodwillPenaltyTier.Tier2 => "LastAutumn_KingdomPenaltyTier2Title".Translate(),
        KingdomGoodwillPenaltyTier.Hostile => "LastAutumn_KingdomPenaltyHostileTitle".Translate(),
        _ => IsCampaignTowerSelfDestructActive
            ? (string)"LastAutumn_KingdomPenaltySelfDestructOnlyTitle".Translate()
            : (KingdomCommissarUtility.TryGetActiveInspectionSummary(out _, out _)
                ? (string)"LastAutumn_KingdomPenaltyCommissarOnlyTitle".Translate()
                : string.Empty)
    };

    public static string GetTierBadgeLabel(KingdomGoodwillPenaltyTier tier) => tier switch
    {
        KingdomGoodwillPenaltyTier.Tier1 => "LastAutumn_KingdomPenaltyTier1Badge".Translate(Tier1GoodwillThreshold),
        KingdomGoodwillPenaltyTier.Tier2 => "LastAutumn_KingdomPenaltyTier2Badge".Translate(Tier2GoodwillThreshold),
        KingdomGoodwillPenaltyTier.Hostile => "LastAutumn_KingdomPenaltyHostileBadge".Translate(HostileGoodwillThreshold),
        _ => IsCampaignTowerSelfDestructActive
            ? (string)"LastAutumn_KingdomPenaltySelfDestructOnlyBadge".Translate()
            : (KingdomCommissarUtility.TryGetActiveInspectionSummary(out _, out _)
                ? (string)"LastAutumn_KingdomPenaltyCommissarOnlyBadge".Translate()
                : string.Empty)
    };

    public static List<string> GetActivePenaltyLines() => GetActivePenaltyLines(GetCurrentTier());

    public static List<string> GetActivePenaltyLines(KingdomGoodwillPenaltyTier tier) =>
        GetPenaltyLines(tier, preview: false);

    internal static string GetTierPreview(KingdomGoodwillPenaltyTier tier) =>
        tier == KingdomGoodwillPenaltyTier.None
            ? "LastAutumn_KingdomPenaltyNoTier".Translate().ToString()
            : string.Join("\n", GetPenaltyLines(tier, preview: true));

    private static List<string> GetPenaltyLines(KingdomGoodwillPenaltyTier tier, bool preview)
    {
        var lines = new List<string>();

        // Category 1: Contribution & Services
        switch (tier)
        {
            case KingdomGoodwillPenaltyTier.Tier1:
                lines.Add("LastAutumn_KingdomPenaltyEffectContributionTier1".Translate(Tier1ContributionSurchargePercent));
                break;

            case KingdomGoodwillPenaltyTier.Tier2:
                lines.Add("LastAutumn_KingdomPenaltyEffectContributionTier2".Translate(Tier2ContributionSurchargePercent));
                break;

            case KingdomGoodwillPenaltyTier.Hostile:
                lines.Add("LastAutumn_KingdomPenaltyEffectContributionHostile".Translate());
                break;
        }

        // Category 2: Kingdom Commissar Squad Oversight
        if (preview)
        {
            if (tier == KingdomGoodwillPenaltyTier.Hostile)
                lines.Add("LastAutumn_KingdomPenaltyCommissarsHostile".Translate());
            else if (tier == KingdomGoodwillPenaltyTier.Tier1 || tier == KingdomGoodwillPenaltyTier.Tier2)
                lines.Add("LastAutumn_KingdomPenaltyCommissarsPreview".Translate(
                    KingdomCommissarUtility.SquadSize, KingdomCommissarUtility.StayDurationDays));
        }
        else if (KingdomCommissarUtility.TryGetActiveInspectionSummary(out int activeCount, out int remainingTicks))
        {
            lines.Add("LastAutumn_KingdomPenaltyEffectCommissarsActive".Translate(
                activeCount,
                remainingTicks.ToStringTicksToPeriod()));
        }

        // Category 3: Royal Academy Remote Lockout
        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (preview || tower == null || !tower.IsRemoteLockoutDisabled)
        {
            if (!preview && tower?.IsSelfDestructActive == true)
            {
                lines.Add("LastAutumn_KingdomPenaltyEffectRemoteLockoutSelfDestruct".Translate(
                    tower.SelfDestructTicksRemaining.ToStringTicksToPeriod()));
            }
            else
            {
                switch (tier)
                {
                    case KingdomGoodwillPenaltyTier.Tier1:
                        lines.Add("LastAutumn_KingdomPenaltyEffectRemoteLockoutTier1".Translate(
                            Tier1TowerHeatOutputMultiplier.ToStringPercent("F0")));
                        break;

                    case KingdomGoodwillPenaltyTier.Tier2:
                        lines.Add("LastAutumn_KingdomPenaltyEffectRemoteLockoutTier2".Translate(
                            Tier2TowerHeatOutputMultiplier.ToStringPercent("F0")));
                        break;

                    case KingdomGoodwillPenaltyTier.Hostile:
                        lines.Add("LastAutumn_KingdomPenaltyEffectRemoteLockoutHostile".Translate(
                            EnergyTowerRemoteLockoutUtility.SelfDestructDurationHours));
                        break;
                }
            }
        }

        // Category 4: Publicizing Location Intelligence
        switch (tier)
        {
            case KingdomGoodwillPenaltyTier.Tier1:
                lines.Add("LastAutumn_KingdomPenaltyEffectConcealmentTier1".Translate(
                    Tier1ConcealmentRecoveryMultiplier.ToStringPercent("F1")));
                break;

            case KingdomGoodwillPenaltyTier.Tier2:
                lines.Add("LastAutumn_KingdomPenaltyEffectConcealmentTier2".Translate(
                    Tier2ConcealmentRecoveryMultiplier.ToStringPercent("F1")));
                break;

            case KingdomGoodwillPenaltyTier.Hostile:
                lines.Add("LastAutumn_KingdomPenaltyEffectConcealmentHostile".Translate(
                    HostileConcealmentRecoveryMultiplier.ToStringPercent("F0")));
                break;
        }

        return lines;
    }

    public static string BuildInspectSummary(KingdomGoodwillPenaltyTier tier)
    {
        List<string> lines = GetActivePenaltyLines(tier);
        if (lines.Count == 0)
            return null;

        var parts = new List<string>(lines.Count + 1) { GetTierTitle(tier) };
        for (int i = 0; i < lines.Count; i++)
            parts.Add("· " + lines[i]);

        return string.Join("\n", parts);
    }

    public static string BuildRadioBadgeTooltip(KingdomGoodwillPenaltyTier tier)
    {
        string summary = BuildInspectSummary(tier);
        string hint = "LastAutumn_KingdomPenaltyBadgeTooltipHint".Translate();
        return summary.NullOrEmpty() ? hint : summary + "\n\n" + hint;
    }
}
