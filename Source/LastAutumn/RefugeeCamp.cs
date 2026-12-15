using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public enum RefugeeCampCivilianProduct
{
    RawRice = 0,
    RawCorn = 1,
    Cloth = 2,
    PsychoidLeaves = 3,
    Steel = 4,
    Plasteel = 5,
    Uranium = 6,
    Coal = 7
}

public enum RefugeeCampNobleProduct
{
    Sculpture = 0,
    ResearchManual = 1
}

internal readonly struct RefugeeCampUpgradeCost
{
    internal readonly string DefName;
    internal readonly int Count;

    internal RefugeeCampUpgradeCost(string defName, int count)
    {
        DefName = defName;
        Count = count;
    }

    internal ThingDef ResolveDef() => DefDatabase<ThingDef>.GetNamedSilentFail(DefName);
}

internal sealed class RefugeeCampTierSpec
{
    internal readonly int Level;
    internal readonly string NameKey;
    internal readonly int MaxCapacity;
    internal readonly float MinAcceptableTemp;
    internal readonly float OutputMultiplier;
    internal readonly RefugeeCampUpgradeCost[] UpgradeToNextCosts;

    internal RefugeeCampTierSpec(
        int level,
        string nameKey,
        int maxCapacity,
        float minAcceptableTemp,
        float outputMultiplier,
        RefugeeCampUpgradeCost[] upgradeToNextCosts)
    {
        Level = level;
        NameKey = nameKey;
        MaxCapacity = maxCapacity;
        MinAcceptableTemp = minAcceptableTemp;
        OutputMultiplier = outputMultiplier;
        UpgradeToNextCosts = upgradeToNextCosts;
    }
}

internal static class RefugeeCampUtility
{
    // VOE default production interval: 1 quadrum = 15 days = 360 hours.
    internal const int ProductionCycleDays = 15;
    internal const int ProductionCycleHours = ProductionCycleDays * GenDate.HoursPerDay;
    internal const int SimulationIntervalTicks = GenDate.TicksPerHour;

    // Resource consumption (same for civilians and nobles).
    internal const float NutritionPerPawnPerDay = 1.6f;
    internal const float ComfortBaselineTemp = 15f;
    internal const float BaseCoalPerPawnPerDay = 0.5f;
    internal const float CoalPerDegreeBelowBaselinePerPawnPerDay = 0.06f;
    internal const float WhiteoutTemperatureOffset = -50f;

    // Stress bar tuning (0..1 per bar, ticked every in-game hour).
    internal const float StressRecoveryPerHour = 0.04f;
    internal const float StarvationGainPerHour = 0.02f;
    internal const float CoalDeficitBaseGainPerHour = 0.025f;
    internal const float CoalDeficitMaxGainPerHour = 0.06f;
    internal const float BelowMinTempBaseGainPerHour = 0.008f;
    internal const float BelowMinTempPerDegreeGainPerHour = 0.0012f;
    internal const float BelowMinTempMaxGainPerHour = 0.05f;
    internal const float MaxFreezingGainPerHour = 0.08f;
    internal const float WorkHaltStressThreshold = 0.75f;
    internal const float WarningStressThreshold = 0.45f;
    internal const float LethalStressThreshold = 0.80f;
    internal const int LethalDeathIntervalHoursNormal = 12;
    internal const int LethalDeathIntervalHoursCritical = 8;
    internal const float LowSupplyWarningDays = 3f;

    // Base yields per refugee per 15-day cycle at Lv.1 (1.0x), tuned around VOE defaults.
    internal const float BaseNobleSculptureValuePerCycle = 320f;
    internal const float BaseNobleResearchManualsPerCycle = 0.6f;

    internal static readonly RefugeeCampTierSpec[] Tiers =
    {
        new(
            level: 1,
            nameKey: "LastAutumn_RefugeeCampTier1",
            maxCapacity: 8,
            minAcceptableTemp: -15f,
            outputMultiplier: 1.00f,
            upgradeToNextCosts: new[]
            {
                new RefugeeCampUpgradeCost("Steel", 250),
                new RefugeeCampUpgradeCost("WoodLog", 200),
                new RefugeeCampUpgradeCost("ComponentIndustrial", 4)
            }),
        new(
            level: 2,
            nameKey: "LastAutumn_RefugeeCampTier2",
            maxCapacity: 16,
            minAcceptableTemp: -45f,
            outputMultiplier: 1.25f,
            upgradeToNextCosts: new[]
            {
                new RefugeeCampUpgradeCost("Steel", 500),
                new RefugeeCampUpgradeCost("Cloth", 200),
                new RefugeeCampUpgradeCost("ComponentIndustrial", 10)
            }),
        new(
            level: 3,
            nameKey: "LastAutumn_RefugeeCampTier3",
            maxCapacity: 28,
            minAcceptableTemp: -80f,
            outputMultiplier: 1.55f,
            upgradeToNextCosts: new[]
            {
                new RefugeeCampUpgradeCost("Steel", 800),
                new RefugeeCampUpgradeCost("Plasteel", 100),
                new RefugeeCampUpgradeCost("Cloth", 300),
                new RefugeeCampUpgradeCost("ComponentIndustrial", 18)
            }),
        new(
            level: 4,
            nameKey: "LastAutumn_RefugeeCampTier4",
            maxCapacity: 45,
            minAcceptableTemp: -130f,
            outputMultiplier: 1.90f,
            upgradeToNextCosts: Array.Empty<RefugeeCampUpgradeCost>())
    };

    internal static int MaxLevel => Tiers.Length;

    internal static RefugeeCampTierSpec GetTier(int level)
    {
        int index = Mathf.Clamp(level - 1, 0, Tiers.Length - 1);
        return Tiers[index];
    }

    internal static bool IsAllowedRefugee(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed)
            return false;

        PawnKindDef kind = pawn.kindDef;
        if (kind == null)
            return false;

        return kind == LastAutumnDefs.RatkinRefugeeCivilian || kind == LastAutumnDefs.RatkinRefugeeNoble;
    }

    internal static bool IsCivilianRefugee(Pawn pawn) =>
        IsAllowedRefugee(pawn) && pawn.kindDef == LastAutumnDefs.RatkinRefugeeCivilian;

    internal static bool IsNobleRefugee(Pawn pawn) =>
        IsAllowedRefugee(pawn) && pawn.kindDef == LastAutumnDefs.RatkinRefugeeNoble;

    internal static bool IsCoal(Thing thing) =>
        thing != null && thing.def == LastAutumnDefs.LastAutumn_Coal;

    internal static bool IsEdibleFoodForCamp(Thing thing)
    {
        if (thing == null || thing is Pawn || thing is Corpse)
            return false;

        ThingDef def = thing.def;
        if (def == null || !def.IsNutritionGivingIngestible || def.IsDrug || def.ingestible == null)
            return false;

        if (def.ingestible.preferability <= FoodPreferability.DesperateOnly)
            return false;

        return thing.GetStatValue(StatDefOf.Nutrition) > 0f;
    }

    internal static float GetThingUnitNutrition(Thing thing)
    {
        if (!IsEdibleFoodForCamp(thing))
            return 0f;

        return Mathf.Max(0f, thing.GetStatValue(StatDefOf.Nutrition));
    }

    internal static bool IsWhiteoutActive()
    {
        Map towerMap = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map;
        if (IsWhiteoutActiveOnMap(towerMap))
            return true;

        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (map != null && map.IsPlayerHome && IsWhiteoutActiveOnMap(map))
                    return true;
            }
        }

        return false;
    }

    private static bool IsWhiteoutActiveOnMap(Map map)
    {
        if (map == null)
            return false;

        if (LastAutumnDefs.LastAutumn_Whiteout != null &&
            map.weatherManager?.curWeather == LastAutumnDefs.LastAutumn_Whiteout)
        {
            return true;
        }

        return map.gameConditionManager?.GetActiveCondition<GameCondition_Whiteout>() != null;
    }

    internal static float GetBaseTileTemperature(PlanetTile tile)
    {
        if (!tile.Valid || Find.WorldGrid == null)
            return 0f;

        Tile worldTile = Find.WorldGrid[tile];
        return worldTile != null ? worldTile.temperature : 0f;
    }

    internal static float GetEffectiveTemperature(PlanetTile tile) =>
        GetBaseTileTemperature(tile) + (IsWhiteoutActive() ? WhiteoutTemperatureOffset : 0f);

    internal static float DailyCoalPerPawnAtTemp(float effectiveTemp)
    {
        float degreesBelow = Mathf.Max(0f, ComfortBaselineTemp - effectiveTemp);
        return BaseCoalPerPawnPerDay + degreesBelow * CoalPerDegreeBelowBaselinePerPawnPerDay;
    }

    internal static ThingDef ResolveCivilianProductDef(RefugeeCampCivilianProduct product) => product switch
    {
        RefugeeCampCivilianProduct.RawRice => LastAutumnDefs.RawRice ?? DefDatabase<ThingDef>.GetNamedSilentFail("RawRice"),
        RefugeeCampCivilianProduct.RawCorn => DefDatabase<ThingDef>.GetNamedSilentFail("RawCorn"),
        RefugeeCampCivilianProduct.Cloth => ThingDefOf.Cloth ?? DefDatabase<ThingDef>.GetNamedSilentFail("Cloth"),
        RefugeeCampCivilianProduct.PsychoidLeaves => DefDatabase<ThingDef>.GetNamedSilentFail("PsychoidLeaves"),
        RefugeeCampCivilianProduct.Steel => ThingDefOf.Steel,
        RefugeeCampCivilianProduct.Plasteel => ThingDefOf.Plasteel,
        RefugeeCampCivilianProduct.Uranium => ThingDefOf.Uranium,
        RefugeeCampCivilianProduct.Coal => LastAutumnDefs.LastAutumn_Coal,
        _ => LastAutumnDefs.RawRice
    };

    internal static float GetBaseCivilianYieldPerCycle(RefugeeCampCivilianProduct product) => product switch
    {
        RefugeeCampCivilianProduct.RawRice => 260f,
        RefugeeCampCivilianProduct.RawCorn => 280f,
        RefugeeCampCivilianProduct.Cloth => 160f,
        RefugeeCampCivilianProduct.PsychoidLeaves => 120f,
        RefugeeCampCivilianProduct.Steel => 120f,
        RefugeeCampCivilianProduct.Plasteel => 30f,
        RefugeeCampCivilianProduct.Uranium => 45f,
        RefugeeCampCivilianProduct.Coal => 110f,
        _ => 120f
    };

    internal static string GetCivilianProductLabel(RefugeeCampCivilianProduct product)
    {
        ThingDef def = ResolveCivilianProductDef(product);
        return def != null ? def.LabelCap.ToString() : product.ToString();
    }

    internal static string GetNobleProductLabel(RefugeeCampNobleProduct product) => product switch
    {
        RefugeeCampNobleProduct.Sculpture => "LastAutumn_RefugeeCampProductSculpture".Translate().RawText,
        RefugeeCampNobleProduct.ResearchManual =>
            LastAutumnDefs.LastAutumn_ResearchManual?.LabelCap.ToString()
            ?? "LastAutumn_RefugeeCampProductResearchManual".Translate().RawText,
        _ => product.ToString()
    };

    internal static AcceptanceReport CanEstablishCampAt(PlanetTile tile)
    {
        if (!tile.Valid || Find.WorldGrid == null || Find.World == null)
            return "LastAutumn_RefugeeCampInvalidTile".Translate();

        if (tile.LayerDef != null && tile.LayerDef.isSpace)
            return "LastAutumn_RefugeeCampInvalidTile".Translate();

        if (Find.World.Impassable(tile))
            return "LastAutumn_RefugeeCampImpassableTile".Translate();

        Tile worldTile = Find.WorldGrid[tile];
        if (worldTile == null || worldTile.WaterCovered)
            return "LastAutumn_RefugeeCampInvalidTile".Translate();

        List<WorldObject> existing = Find.WorldObjects?.AllWorldObjects;
        if (existing != null)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                WorldObject obj = existing[i];
                if (obj == null || !obj.Spawned || obj.Tile != tile)
                    continue;
                if (obj is Caravan || obj is TravellingTransporters)
                    continue;

                return "LastAutumn_RefugeeCampTileOccupied".Translate();
            }
        }

        return true;
    }

    internal static string GenerateDefaultCampName()
    {
        int nextNumber = 1;
        List<WorldObject> objects = Find.WorldObjects?.AllWorldObjects;
        if (objects != null)
        {
            var usedNames = new HashSet<string>();
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is WorldObject_RefugeeCamp camp && !camp.CampName.NullOrEmpty())
                    usedNames.Add(camp.CampName);
            }

            while (usedNames.Contains("LastAutumn_RefugeeCampDefaultName".Translate(nextNumber).RawText))
                nextNumber++;
        }

        return "LastAutumn_RefugeeCampDefaultName".Translate(nextNumber).RawText;
    }

    internal static WorldObject_RefugeeCamp EstablishEmptyCamp(PlanetTile tile, Faction faction = null)
    {
        if (!CanEstablishCampAt(tile).Accepted || LastAutumnDefs.LastAutumn_RefugeeCamp == null)
            return null;

        var camp = (WorldObject_RefugeeCamp)WorldObjectMaker.MakeWorldObject(LastAutumnDefs.LastAutumn_RefugeeCamp);
        camp.Tile = tile;
        camp.SetFaction(faction ?? Faction.OfPlayer);
        camp.SetCampName(GenerateDefaultCampName());
        Find.WorldObjects.Add(camp);
        return camp;
    }

    internal static List<Thing> GenerateValueBoundSculptures(float targetMarketValue, List<Pawn> residentNobles)
    {
        var results = new List<Thing>();
        if (targetMarketValue <= 0f)
            return results;

        var sculptureDefs = new List<ThingDef>(3);
        ThingDef small = DefDatabase<ThingDef>.GetNamedSilentFail("SculptureSmall");
        ThingDef large = DefDatabase<ThingDef>.GetNamedSilentFail("SculptureLarge");
        ThingDef grand = DefDatabase<ThingDef>.GetNamedSilentFail("SculptureGrand");
        if (small != null)
            sculptureDefs.Add(small);
        if (large != null)
            sculptureDefs.Add(large);
        if (grand != null)
            sculptureDefs.Add(grand);

        if (sculptureDefs.Count == 0)
            return results;

        float remaining = targetMarketValue;
        const int maxSculpturesPerDelivery = 16;

        while (results.Count < maxSculpturesPerDelivery)
        {
            Thing best = PickBestSculptureCandidate(sculptureDefs, remaining, isFirst: results.Count == 0);
            if (best == null)
                break;

            if (residentNobles != null && residentNobles.Count > 0 && best.TryGetComp<CompArt>() is CompArt art)
            {
                Pawn author = residentNobles.RandomElement();
                art.JustCreatedBy(author);
            }

            float value = Mathf.Max(1f, best.MarketValue);
            results.Add(best);
            remaining -= value;

            if (remaining < 110f)
                break;
        }

        return results;
    }

    private static Thing PickBestSculptureCandidate(List<ThingDef> sculptureDefs, float targetValue, bool isFirst)
    {
        Thing best = null;
        float bestScore = float.MaxValue;

        const int sampleCount = 10;
        for (int i = 0; i < sampleCount; i++)
        {
            ThingDef chosenDef = ChooseCandidateSculptureDef(sculptureDefs, targetValue);
            ThingDef stuff = PickRandomSculptureStuff(chosenDef);
            if (stuff == null)
                continue;

            Thing candidate = ThingMaker.MakeThing(chosenDef, stuff);
            if (candidate == null)
                continue;

            if (candidate.TryGetComp<CompQuality>() is CompQuality compQuality)
                compQuality.SetQuality(RollRandomSculptureQuality(), ArtGenerationContext.Colony);

            float value = candidate.MarketValue;
            float diff = Mathf.Abs(value - targetValue);
            // Slightly penalize overshooting the remaining budget when generating follow-up pieces.
            float score = value > targetValue * 1.25f ? diff * 2.2f : diff;

            if (score < bestScore)
            {
                best?.Destroy();
                best = candidate;
                bestScore = score;
            }
            else
            {
                candidate.Destroy();
            }
        }

        // If this is not the first sculpture and even our best candidate massively overshoots, stop here.
        if (!isFirst && best != null && best.MarketValue > targetValue * 1.65f)
        {
            best.Destroy();
            return null;
        }

        return best;
    }

    private static ThingDef ChooseCandidateSculptureDef(List<ThingDef> sculptureDefs, float targetValue)
    {
        if (sculptureDefs.Count == 1)
            return sculptureDefs[0];

        if (targetValue < 360f)
            return sculptureDefs[0];

        if (targetValue < 900f)
            return Rand.Chance(0.65f) ? sculptureDefs[0] : sculptureDefs[Mathf.Min(1, sculptureDefs.Count - 1)];

        return sculptureDefs.RandomElement();
    }

    private static ThingDef PickRandomSculptureStuff(ThingDef sculptureDef)
    {
        var eligible = new List<ThingDef>();
        foreach (ThingDef stuff in GenStuff.AllowedStuffsFor(sculptureDef))
        {
            if (stuff?.stuffProps == null)
                continue;
            if (stuff.BaseMarketValue <= 0f || stuff.BaseMarketValue > 15f)
                continue;

            List<StuffCategoryDef> cats = stuff.stuffProps.categories;
            if (cats == null)
                continue;

            if (cats.Contains(StuffCategoryDefOf.Stony) ||
                cats.Contains(StuffCategoryDefOf.Woody) ||
                cats.Contains(StuffCategoryDefOf.Metallic))
            {
                eligible.Add(stuff);
            }
        }

        if (eligible.Count > 0)
            return eligible.RandomElement();

        return GenStuff.DefaultStuffFor(sculptureDef);
    }

    private static QualityCategory RollRandomSculptureQuality()
    {
        float roll = Rand.Value;
        if (roll < 0.10f)
            return QualityCategory.Poor;
        if (roll < 0.45f)
            return QualityCategory.Normal;
        if (roll < 0.75f)
            return QualityCategory.Good;
        if (roll < 0.92f)
            return QualityCategory.Excellent;
        if (roll < 0.985f)
            return QualityCategory.Masterwork;
        return QualityCategory.Legendary;
    }

    internal static void ApplyEvacuationHediffs(Pawn pawn, float starvation, float freezing)
    {
        if (pawn == null || pawn.Dead || pawn.health == null)
            return;

        if (starvation >= 0.15f)
        {
            float targetSeverity = Mathf.Clamp(starvation * 0.75f, 0.10f, 0.75f);
            Hediff existing = pawn.health.hediffSet?.GetFirstHediffOfDef(HediffDefOf.Malnutrition);
            if (existing == null || existing.Severity < targetSeverity)
                HealthUtility.AdjustSeverity(pawn, HediffDefOf.Malnutrition, targetSeverity - (existing?.Severity ?? 0f));
        }

        if (freezing >= 0.15f)
        {
            float targetSeverity = Mathf.Clamp(freezing * 0.75f, 0.10f, 0.75f);
            Hediff existing = pawn.health.hediffSet?.GetFirstHediffOfDef(HediffDefOf.Hypothermia);
            if (existing == null || existing.Severity < targetSeverity)
                HealthUtility.AdjustSeverity(pawn, HediffDefOf.Hypothermia, targetSeverity - (existing?.Severity ?? 0f));
        }
    }
}

public sealed class WorldObject_RefugeeCamp : WorldObject, IThingHolder
{
    private const int LowFoodAlertCooldownTicks = 3 * GenDate.TicksPerDay;
    private const int LowCoalAlertCooldownTicks = 3 * GenDate.TicksPerDay;
    private const int ColdTempAlertCooldownTicks = 3 * GenDate.TicksPerDay;
    private const int StressAlertCooldownTicks = 2 * GenDate.TicksPerDay;

    private string campName;
    private int level = 1;
    private readonly ThingOwner<Thing> innerContainer;
    private List<Pawn> savedResidents;
    private List<Thing> savedGoods;
    private float storedNutrition;
    private float storedCoal;
    private float starvationStress;
    private float freezingStress;
    private RefugeeCampCivilianProduct civilianProduct = RefugeeCampCivilianProduct.Steel;
    private RefugeeCampNobleProduct nobleProduct = RefugeeCampNobleProduct.Sculpture;
    private double civilianProgress;
    private double civilianYieldPoints;
    private double nobleProgress;
    private double nobleYieldPoints;
    private float nobleManualRemainder;
    private int accumulatedTicks;
    private int hoursSinceStarvationDeath;
    private int hoursSinceFreezingDeath;
    private int lastLowFoodAlertTick = -999999;
    private int lastLowCoalAlertTick = -999999;
    private int lastColdTempAlertTick = -999999;
    private int lastStarvationAlertTick = -999999;
    private int lastFreezingAlertTick = -999999;
    private bool disbanding;

    public WorldObject_RefugeeCamp()
    {
        innerContainer = new ThingOwner<Thing>(this);
    }

    public string CampName => campName;
    public override string Label => !campName.NullOrEmpty() ? campName : base.Label;
    public int Level => Mathf.Clamp(level, 1, RefugeeCampUtility.MaxLevel);
    internal RefugeeCampTierSpec CurrentTier => RefugeeCampUtility.GetTier(Level);
    internal RefugeeCampTierSpec NextTier => Level < RefugeeCampUtility.MaxLevel ? RefugeeCampUtility.GetTier(Level + 1) : null;
    internal bool CanUpgradeLevel => NextTier != null;
    internal int MaxCapacity => CurrentTier.MaxCapacity;
    internal float MinAcceptableTemp => CurrentTier.MinAcceptableTemp;
    internal float OutputMultiplier => CurrentTier.OutputMultiplier;

    internal float StoredNutrition => storedNutrition;
    internal float StoredCoal => storedCoal;
    internal float StarvationStress => starvationStress;
    internal float FreezingStress => freezingStress;
    internal RefugeeCampCivilianProduct CivilianProduct
    {
        get => civilianProduct;
        set => civilianProduct = value;
    }
    internal RefugeeCampNobleProduct NobleProduct
    {
        get => nobleProduct;
        set => nobleProduct = value;
    }
    internal float CivilianProgress => (float)civilianProgress;
    internal float NobleProgress => (float)nobleProgress;
    internal float NobleManualRemainder => nobleManualRemainder;

    internal float BaseTileTemperature => RefugeeCampUtility.GetBaseTileTemperature(Tile);
    internal bool IsWhiteoutActive => RefugeeCampUtility.IsWhiteoutActive();
    internal float EffectiveTemperature => RefugeeCampUtility.GetEffectiveTemperature(Tile);
    internal bool IsBelowMinAcceptableTemp => EffectiveTemperature < MinAcceptableTemp;

    internal float WorkEfficiency
    {
        get
        {
            float starvationPenalty = starvationStress >= RefugeeCampUtility.WorkHaltStressThreshold ? 1f : starvationStress;
            float freezingPenalty = freezingStress >= RefugeeCampUtility.WorkHaltStressThreshold ? 1f : freezingStress;
            return Mathf.Clamp01((1f - starvationPenalty) * (1f - freezingPenalty));
        }
    }

    public ThingOwner GetDirectlyHeldThings() => innerContainer;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
    }

    internal void SetCampName(string name)
    {
        if (!name.NullOrEmpty())
            campName = name.Trim();
    }

    internal List<Pawn> GetResidentRefugees()
    {
        var result = new List<Pawn>();
        if (innerContainer == null)
            return result;

        for (int i = 0; i < innerContainer.Count; i++)
        {
            if (innerContainer[i] is Pawn pawn && !pawn.Dead && !pawn.Destroyed)
                result.Add(pawn);
        }
        return result;
    }

    internal List<Pawn> GetResidentCivilians()
    {
        var result = new List<Pawn>();
        if (innerContainer == null)
            return result;

        for (int i = 0; i < innerContainer.Count; i++)
        {
            if (innerContainer[i] is Pawn pawn && RefugeeCampUtility.IsCivilianRefugee(pawn))
                result.Add(pawn);
        }
        return result;
    }

    internal List<Pawn> GetResidentNobles()
    {
        var result = new List<Pawn>();
        if (innerContainer == null)
            return result;

        for (int i = 0; i < innerContainer.Count; i++)
        {
            if (innerContainer[i] is Pawn pawn && RefugeeCampUtility.IsNobleRefugee(pawn))
                result.Add(pawn);
        }
        return result;
    }

    internal List<Thing> GetStoredItems()
    {
        var result = new List<Thing>();
        if (innerContainer == null)
            return result;

        for (int i = 0; i < innerContainer.Count; i++)
        {
            Thing thing = innerContainer[i];
            if (thing != null && thing is not Pawn && !thing.Destroyed)
                result.Add(thing);
        }
        return result;
    }

    internal int RefugeeCount
    {
        get
        {
            int count = 0;
            if (innerContainer == null)
                return 0;

            for (int i = 0; i < innerContainer.Count; i++)
            {
                if (innerContainer[i] is Pawn pawn && !pawn.Dead && !pawn.Destroyed)
                    count++;
            }
            return count;
        }
    }

    internal int CivilianCount
    {
        get
        {
            int count = 0;
            if (innerContainer == null)
                return 0;

            for (int i = 0; i < innerContainer.Count; i++)
            {
                if (innerContainer[i] is Pawn pawn && RefugeeCampUtility.IsCivilianRefugee(pawn))
                    count++;
            }
            return count;
        }
    }

    internal int NobleCount
    {
        get
        {
            int count = 0;
            if (innerContainer == null)
                return 0;

            for (int i = 0; i < innerContainer.Count; i++)
            {
                if (innerContainer[i] is Pawn pawn && RefugeeCampUtility.IsNobleRefugee(pawn))
                    count++;
            }
            return count;
        }
    }

    internal int RemainingCapacity => Mathf.Max(0, MaxCapacity - RefugeeCount);

    internal float DailyNutritionConsumption => RefugeeCount * RefugeeCampUtility.NutritionPerPawnPerDay;
    internal float DailyCoalConsumption => RefugeeCount * RefugeeCampUtility.DailyCoalPerPawnAtTemp(EffectiveTemperature);

    internal float FoodDaysRemaining =>
        DailyNutritionConsumption > 0.0001f ? storedNutrition / DailyNutritionConsumption : float.PositiveInfinity;

    internal float CoalDaysRemaining =>
        DailyCoalConsumption > 0.0001f ? storedCoal / DailyCoalConsumption : float.PositiveInfinity;

    // Only the unfinished part of this cycle uses today's population and camp tier.
    private double ProjectedNoblePoints => nobleYieldPoints + (1d - nobleProgress) * NobleCount * OutputMultiplier;

    internal int EstimatedCivilianDelivery =>
        CivilianDeliveryCount(civilianYieldPoints + (1d - civilianProgress) * CivilianCount * OutputMultiplier);

    internal float EstimatedSculptureValue => (float)ProjectedNoblePoints * RefugeeCampUtility.BaseNobleSculptureValuePerCycle;

    internal int EstimatedManualDelivery => Mathf.FloorToInt(ManualTotal(ProjectedNoblePoints));

    private int CivilianDeliveryCount(double points) => Mathf.Max(1, Mathf.RoundToInt(
        (float)(points * RefugeeCampUtility.GetBaseCivilianYieldPerCycle(civilianProduct))));

    private float ManualTotal(double points) =>
        nobleManualRemainder + (float)points * RefugeeCampUtility.BaseNobleResearchManualsPerCycle;

    internal bool TryAddRefugee(Pawn pawn)
    {
        if (!RefugeeCampUtility.IsAllowedRefugee(pawn) || RemainingCapacity <= 0)
            return false;

        if (innerContainer.Contains(pawn))
            return true;

        pawn.holdingOwner?.Remove(pawn);
        if (!innerContainer.TryAdd(pawn, canMergeWithExistingStacks: false))
            return false;

        EnsureWorldPawn(pawn);
        return true;
    }

    private static void EnsureWorldPawn(Pawn pawn)
    {
        if (Find.WorldPawns.Contains(pawn))
            return;

        // Vanilla treats camp residents as free world pawns and randomly reassigns
        // player pawns to another faction. Keep them in transit during registration.
        bool wasTeleporting = pawn.teleporting;
        pawn.teleporting = true;
        try
        {
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
        }
        finally
        {
            pawn.teleporting = wasTeleporting;
        }
    }

    internal bool RemoveRefugeeForTransfer(Pawn pawn)
    {
        if (pawn == null || !innerContainer.Contains(pawn))
            return false;

        if (!innerContainer.Remove(pawn))
            return false;

        RefugeeCampUtility.ApplyEvacuationHediffs(pawn, starvationStress, freezingStress);
        return true;
    }

    internal void DepositThing(Thing thing, out float addedNutrition, out float addedCoal, out bool storedInWarehouse)
    {
        addedNutrition = 0f;
        addedCoal = 0f;
        storedInWarehouse = false;

        if (thing == null || thing.Destroyed || thing is Pawn)
            return;

        if (RefugeeCampUtility.IsCoal(thing))
        {
            addedCoal = thing.stackCount;
            storedCoal += addedCoal;
            thing.holdingOwner?.Remove(thing);
            thing.Destroy();
            return;
        }

        if (RefugeeCampUtility.IsEdibleFoodForCamp(thing))
        {
            float unitNutrition = RefugeeCampUtility.GetThingUnitNutrition(thing);
            addedNutrition = unitNutrition * thing.stackCount;
            storedNutrition += addedNutrition;
            thing.holdingOwner?.Remove(thing);
            thing.Destroy();
            return;
        }

        thing.holdingOwner?.Remove(thing);
        storedInWarehouse = innerContainer.TryAdd(thing, canMergeWithExistingStacks: true);
    }

    internal void DepositThingCount(Thing sourceThing, int count, out float addedNutrition, out float addedCoal, out bool storedInWarehouse)
    {
        addedNutrition = 0f;
        addedCoal = 0f;
        storedInWarehouse = false;

        if (sourceThing == null || sourceThing.Destroyed || count <= 0 || sourceThing is Pawn)
            return;

        int transferCount = Mathf.Min(count, sourceThing.stackCount);
        Thing toDeposit = transferCount >= sourceThing.stackCount
            ? sourceThing
            : sourceThing.SplitOff(transferCount);

        DepositThing(toDeposit, out addedNutrition, out addedCoal, out storedInWarehouse);
    }

    internal int CountStoredDef(ThingDef def)
    {
        if (def == null || innerContainer == null)
            return 0;

        int total = 0;
        for (int i = 0; i < innerContainer.Count; i++)
        {
            Thing thing = innerContainer[i];
            if (thing != null && thing is not Pawn && !thing.Destroyed && thing.def == def)
                total += thing.stackCount;
        }
        return total;
    }

    internal bool HasResourcesForUpgrade()
    {
        if (!CanUpgradeLevel)
            return false;

        RefugeeCampUpgradeCost[] costs = CurrentTier.UpgradeToNextCosts;
        for (int i = 0; i < costs.Length; i++)
        {
            ThingDef def = costs[i].ResolveDef();
            if (def == null || CountStoredDef(def) < costs[i].Count)
                return false;
        }
        return true;
    }

    internal bool TryUpgrade()
    {
        if (!HasResourcesForUpgrade())
            return false;

        RefugeeCampUpgradeCost[] costs = CurrentTier.UpgradeToNextCosts;
        for (int i = 0; i < costs.Length; i++)
        {
            ThingDef def = costs[i].ResolveDef();
            ConsumeStoredDef(def, costs[i].Count);
        }

        level = Mathf.Min(RefugeeCampUtility.MaxLevel, level + 1);
        Messages.Message(
            "LastAutumn_RefugeeCampUpgradedMsg".Translate(Label, Level, CurrentTier.NameKey.Translate()),
            this,
            MessageTypeDefOf.PositiveEvent);
        return true;
    }

    private void ConsumeStoredDef(ThingDef def, int count)
    {
        int remaining = count;
        for (int i = innerContainer.Count - 1; i >= 0 && remaining > 0; i--)
        {
            Thing thing = innerContainer[i];
            if (thing == null || thing is Pawn || thing.Destroyed || thing.def != def)
                continue;

            int take = Mathf.Min(remaining, thing.stackCount);
            if (take >= thing.stackCount)
            {
                innerContainer.Remove(thing);
                thing.Destroy();
            }
            else
            {
                thing.stackCount -= take;
            }
            remaining -= take;
        }
    }

    internal Caravan ExtractToNewCaravan(List<Pawn> selectedPawns, Dictionary<Thing, int> selectedItems)
    {
        var pawnsToExtract = new List<Pawn>();
        if (selectedPawns != null)
        {
            for (int i = 0; i < selectedPawns.Count; i++)
            {
                Pawn pawn = selectedPawns[i];
                if (pawn != null && RemoveRefugeeForTransfer(pawn))
                    pawnsToExtract.Add(pawn);
            }
        }

        if (pawnsToExtract.Count == 0)
            return null;

        Caravan caravan = CaravanMaker.MakeCaravan(
            pawnsToExtract,
            Faction ?? Faction.OfPlayer,
            Tile,
            addToWorldPawnsIfNotAlready: true);

        if (caravan != null && selectedItems != null)
        {
            foreach (KeyValuePair<Thing, int> entry in selectedItems)
            {
                Thing thing = entry.Key;
                int count = entry.Value;
                if (thing == null || thing.Destroyed || count <= 0 || !innerContainer.Contains(thing))
                    continue;

                Thing taken = count >= thing.stackCount ? thing : thing.SplitOff(count);
                if (taken == thing)
                    innerContainer.Remove(thing);

                Pawn carrier = CaravanInventoryUtility.FindPawnToMoveInventoryTo(taken, pawnsToExtract, null)
                               ?? pawnsToExtract[0];
                if (!carrier.inventory.innerContainer.TryAdd(taken, canMergeWithExistingStacks: true))
                    innerContainer.TryAdd(taken, canMergeWithExistingStacks: true);
            }
        }

        return caravan;
    }

    internal void DisbandCamp()
    {
        if (disbanding || Destroyed)
            return;

        disbanding = true;
        List<Pawn> remainingRefugees = GetResidentRefugees();
        if (remainingRefugees.Count > 0)
        {
            var allItems = new Dictionary<Thing, int>();
            List<Thing> items = GetStoredItems();
            for (int i = 0; i < items.Count; i++)
                allItems[items[i]] = items[i].stackCount;

            ExtractToNewCaravan(remainingRefugees, allItems);
        }
        else
        {
            // Empty camp: return any stored items to the nearest player caravan on the same tile, or discard cleanly.
            Caravan sameTileCaravan = FindPlayerCaravanAtSameTile();
            if (sameTileCaravan != null)
            {
                List<Thing> items = GetStoredItems();
                for (int i = 0; i < items.Count; i++)
                {
                    Thing item = items[i];
                    innerContainer.Remove(item);
                    Pawn carrier = CaravanInventoryUtility.FindPawnToMoveInventoryTo(
                        item, sameTileCaravan.PawnsListForReading, null);
                    if (carrier == null || !carrier.inventory.innerContainer.TryAdd(item, canMergeWithExistingStacks: true))
                        item.Destroy();
                }
            }
            else
            {
                innerContainer.ClearAndDestroyContents();
            }
        }

        Messages.Message("LastAutumn_RefugeeCampDisbandedMsg".Translate(Label),
            new GlobalTargetInfo(Tile), MessageTypeDefOf.NeutralEvent);
        Destroy();
    }

    internal Caravan FindPlayerCaravanAtSameTile()
    {
        List<Caravan> caravans = Find.WorldObjects?.Caravans;
        if (caravans == null)
            return null;

        for (int i = 0; i < caravans.Count; i++)
        {
            Caravan caravan = caravans[i];
            if (caravan != null && caravan.Spawned && caravan.IsPlayerControlled && caravan.Tile == Tile)
                return caravan;
        }
        return null;
    }

    internal void AddDebugSupplies(float nutrition, float coal)
    {
        storedNutrition = Mathf.Max(0f, storedNutrition + nutrition);
        storedCoal = Mathf.Max(0f, storedCoal + coal);
    }

    internal void SimulateDebugHours(int hours)
    {
        for (int i = 0; i < hours; i++)
            SimulateOneHour();
    }

    internal void ForceDeliverNowForDebug()
    {
        if (CivilianCount > 0)
        {
            if (civilianYieldPoints <= 0f)
                civilianYieldPoints = CivilianCount * OutputMultiplier;
            DeliverCivilianOutput(civilianYieldPoints);
            civilianProgress = 0f;
            civilianYieldPoints = 0f;
        }

        if (NobleCount > 0)
        {
            if (nobleYieldPoints <= 0f)
                nobleYieldPoints = NobleCount * OutputMultiplier;
            DeliverNobleOutput(nobleYieldPoints);
            nobleProgress = 0f;
            nobleYieldPoints = 0f;
        }
    }

    protected override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (!Spawned || disbanding)
            return;

        accumulatedTicks += delta;
        while (accumulatedTicks >= RefugeeCampUtility.SimulationIntervalTicks)
        {
            accumulatedTicks -= RefugeeCampUtility.SimulationIntervalTicks;
            SimulateOneHour();
        }
    }

    private void SimulateOneHour()
    {
        int totalPop = RefugeeCount;
        if (totalPop <= 0)
        {
            starvationStress = 0f;
            freezingStress = 0f;
            hoursSinceStarvationDeath = 0;
            hoursSinceFreezingDeath = 0;
            return;
        }

        SimulateFoodHour(totalPop);
        SimulateHeatingHour(totalPop);
        SimulateProductionHour();
        SimulateDeathsHour();
        CheckLowSupplyAndTempAlerts();
    }

    private void SimulateFoodHour(int totalPop)
    {
        float neededNutrition = totalPop * (RefugeeCampUtility.NutritionPerPawnPerDay / GenDate.HoursPerDay);
        if (storedNutrition >= neededNutrition)
        {
            storedNutrition -= neededNutrition;
            starvationStress = Mathf.Max(0f, starvationStress - RefugeeCampUtility.StressRecoveryPerHour);
        }
        else
        {
            float deficitRatio = neededNutrition > 0f
                ? Mathf.Clamp01(1f - (storedNutrition / neededNutrition))
                : 1f;
            storedNutrition = 0f;
            starvationStress = Mathf.Min(1f, starvationStress + RefugeeCampUtility.StarvationGainPerHour * deficitRatio);
        }
    }

    private void SimulateHeatingHour(int totalPop)
    {
        float effectiveTemp = EffectiveTemperature;
        float neededCoal = totalPop * (RefugeeCampUtility.DailyCoalPerPawnAtTemp(effectiveTemp) / GenDate.HoursPerDay);

        float coalDeficitRatio;
        if (storedCoal >= neededCoal)
        {
            storedCoal -= neededCoal;
            coalDeficitRatio = 0f;
        }
        else
        {
            coalDeficitRatio = neededCoal > 0f
                ? Mathf.Clamp01(1f - (storedCoal / neededCoal))
                : 1f;
            storedCoal = 0f;
        }

        float belowMinDegrees = Mathf.Max(0f, MinAcceptableTemp - effectiveTemp);
        if (coalDeficitRatio <= 0.0001f && belowMinDegrees <= 0.0001f)
        {
            freezingStress = Mathf.Max(0f, freezingStress - RefugeeCampUtility.StressRecoveryPerHour);
            return;
        }

        float coalGain = 0f;
        if (coalDeficitRatio > 0f)
        {
            float coldSeverityFactor = 1f + Mathf.Max(0f, -effectiveTemp) / 80f;
            coalGain = Mathf.Min(
                RefugeeCampUtility.CoalDeficitMaxGainPerHour,
                RefugeeCampUtility.CoalDeficitBaseGainPerHour * coalDeficitRatio * coldSeverityFactor);
        }

        float tempGain = 0f;
        if (belowMinDegrees > 0f)
        {
            tempGain = Mathf.Min(
                RefugeeCampUtility.BelowMinTempMaxGainPerHour,
                RefugeeCampUtility.BelowMinTempBaseGainPerHour +
                belowMinDegrees * RefugeeCampUtility.BelowMinTempPerDegreeGainPerHour);
        }

        float totalGain = Mathf.Min(RefugeeCampUtility.MaxFreezingGainPerHour, coalGain + tempGain);
        freezingStress = Mathf.Min(1f, freezingStress + totalGain);
    }

    private void SimulateProductionHour()
    {
        float eff = WorkEfficiency;
        if (eff <= 0f)
            return;

        double hourStep = (double)eff / RefugeeCampUtility.ProductionCycleHours;
        float tierMult = OutputMultiplier;
        if (AdvanceProduction(ref civilianProgress, ref civilianYieldPoints, CivilianCount * tierMult, hourStep, out double civilians))
            DeliverCivilianOutput(civilians);
        if (AdvanceProduction(ref nobleProgress, ref nobleYieldPoints, NobleCount * tierMult, hourStep, out double nobles))
            DeliverNobleOutput(nobles);
    }

    private static bool AdvanceProduction(ref double progress, ref double points, double rate, double step, out double completed)
    {
        completed = 0d;
        if (rate <= 0d)
            return false;

        double remaining = 1d - progress;
        if (step + 1e-12 < remaining)
        {
            progress += step;
            points += rate * step;
            return false;
        }

        // Credit the part of the final hour beyond the boundary to the next cycle.
        completed = points + rate * remaining;
        progress = Math.Max(0d, step - remaining);
        points = rate * progress;
        return true;
    }

    private void DeliverCivilianOutput(double points)
    {
        ThingDef def = RefugeeCampUtility.ResolveCivilianProductDef(civilianProduct);
        if (def == null)
            return;

        int totalCount = CivilianDeliveryCount(points);

        var things = CreateStackedThings(def, totalCount);
        if (things.Count == 0)
            return;

        DeliverProducedThingsToColony(
            things,
            "LastAutumn_RefugeeCampDeliveryCivilianLabel".Translate(Label),
            "LastAutumn_RefugeeCampDeliveryCivilianText".Translate(Label, totalCount, def.LabelCap));
    }

    private void DeliverNobleOutput(double points)
    {
        if (nobleProduct == RefugeeCampNobleProduct.Sculpture)
        {
            float targetValue = (float)points * RefugeeCampUtility.BaseNobleSculptureValuePerCycle;
            List<Thing> sculptures = RefugeeCampUtility.GenerateValueBoundSculptures(targetValue, GetResidentNobles());
            if (sculptures.Count == 0)
                return;

            float totalValue = 0f;
            for (int i = 0; i < sculptures.Count; i++)
                totalValue += sculptures[i].MarketValue;

            DeliverProducedThingsToColony(
                sculptures,
                "LastAutumn_RefugeeCampDeliveryNobleLabel".Translate(Label),
                "LastAutumn_RefugeeCampDeliverySculptureText".Translate(
                    Label, sculptures.Count, Mathf.RoundToInt(totalValue)));
        }
        else
        {
            ThingDef manualDef = LastAutumnDefs.LastAutumn_ResearchManual;
            if (manualDef == null)
                return;

            float totalManuals = ManualTotal(points);
            int wholeManuals = Mathf.FloorToInt(totalManuals);
            nobleManualRemainder = totalManuals - wholeManuals;

            if (wholeManuals <= 0)
            {
                Messages.Message(
                    "LastAutumn_RefugeeCampManualProgressMsg".Translate(
                        Label, nobleManualRemainder.ToStringPercent("F0")),
                    this,
                    MessageTypeDefOf.NeutralEvent);
                return;
            }

            List<Thing> manuals = CreateStackedThings(manualDef, wholeManuals);
            DeliverProducedThingsToColony(
                manuals,
                "LastAutumn_RefugeeCampDeliveryNobleLabel".Translate(Label),
                "LastAutumn_RefugeeCampDeliveryManualText".Translate(Label, wholeManuals, manualDef.LabelCap));
        }
    }

    private static List<Thing> CreateStackedThings(ThingDef def, int totalCount)
    {
        var list = new List<Thing>();
        int stackLimit = Mathf.Max(1, def.stackLimit);
        int remaining = totalCount;
        while (remaining > 0)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = Mathf.Min(remaining, stackLimit);
            remaining -= thing.stackCount;
            list.Add(thing);
        }
        return list;
    }

    private void DeliverProducedThingsToColony(List<Thing> things, TaggedString letterLabel, TaggedString letterText)
    {
        Map map = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null)
        {
            for (int i = 0; i < things.Count; i++)
                innerContainer.TryAdd(things[i], canMergeWithExistingStacks: true);

            Find.LetterStack?.ReceiveLetter(
                letterLabel,
                letterText + "\n\n" + "LastAutumn_RefugeeCampDeliveryStoredFallback".Translate(),
                LetterDefOf.NeutralEvent,
                new LookTargets(this));
            return;
        }

        IntVec3 dropCell = DropCellFinder.TradeDropSpot(map);
        if (!dropCell.IsValid)
            dropCell = DropCellFinder.RandomDropSpot(map);

        DropPodUtility.DropThingsNear(
            dropCell,
            map,
            things,
            openDelay: 110,
            canInstaDropDuringInit: false,
            leaveSlag: false,
            canRoofPunch: false,
            forbid: false);

        Find.LetterStack?.ReceiveLetter(
            letterLabel,
            letterText,
            LetterDefOf.PositiveEvent,
            new LookTargets(dropCell, map));
    }

    private void SimulateDeathsHour()
    {
        if (starvationStress >= RefugeeCampUtility.LethalStressThreshold)
        {
            hoursSinceStarvationDeath++;
            int interval = starvationStress >= 0.99f
                ? RefugeeCampUtility.LethalDeathIntervalHoursCritical
                : RefugeeCampUtility.LethalDeathIntervalHoursNormal;
            if (hoursSinceStarvationDeath >= interval)
            {
                hoursSinceStarvationDeath = 0;
                KillRandomResident(fromStarvation: true);
            }
        }
        else
        {
            hoursSinceStarvationDeath = 0;
        }

        if (freezingStress >= RefugeeCampUtility.LethalStressThreshold)
        {
            hoursSinceFreezingDeath++;
            int interval = freezingStress >= 0.99f
                ? RefugeeCampUtility.LethalDeathIntervalHoursCritical
                : RefugeeCampUtility.LethalDeathIntervalHoursNormal;
            if (hoursSinceFreezingDeath >= interval)
            {
                hoursSinceFreezingDeath = 0;
                KillRandomResident(fromStarvation: false);
            }
        }
        else
        {
            hoursSinceFreezingDeath = 0;
        }
    }

    private void KillRandomResident(bool fromStarvation)
    {
        List<Pawn> residents = GetResidentRefugees();
        if (residents.Count == 0)
            return;

        Pawn victim = residents.RandomElement();
        string victimName = victim.Name?.ToStringFull ?? victim.LabelCap.ToString();

        HediffDef culpritDef = fromStarvation ? HediffDefOf.Malnutrition : HediffDefOf.Hypothermia;
        Hediff culprit = null;
        if (victim.health != null && culpritDef != null)
        {
            culprit = victim.health.hediffSet?.GetFirstHediffOfDef(culpritDef);
            if (culprit == null)
            {
                culprit = HediffMaker.MakeHediff(culpritDef, victim);
                victim.health.AddHediff(culprit);
            }
            culprit.Severity = 1f;
        }

        innerContainer.Remove(victim);
        victim.Kill(null, culprit);
        if (victim.Corpse != null && !victim.Corpse.Destroyed)
            victim.Corpse.Destroy();

        string labelKey = fromStarvation
            ? "LastAutumn_RefugeeCampStarvationDeathLabel"
            : "LastAutumn_RefugeeCampFreezingDeathLabel";
        string textKey = fromStarvation
            ? "LastAutumn_RefugeeCampStarvationDeathText"
            : "LastAutumn_RefugeeCampFreezingDeathText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(Label),
            textKey.Translate(victimName, Label, RefugeeCount),
            LetterDefOf.Death,
            new LookTargets(this));
    }

    private void CheckLowSupplyAndTempAlerts()
    {
        int now = Find.TickManager.TicksGame;

        if (FoodDaysRemaining < RefugeeCampUtility.LowSupplyWarningDays &&
            now - lastLowFoodAlertTick >= LowFoodAlertCooldownTicks)
        {
            lastLowFoodAlertTick = now;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeCampLowFoodLabel".Translate(Label),
                "LastAutumn_RefugeeCampLowFoodText".Translate(Label, FoodDaysRemaining.ToString("0.0")),
                LetterDefOf.NegativeEvent,
                new LookTargets(this));
        }

        if (CoalDaysRemaining < RefugeeCampUtility.LowSupplyWarningDays &&
            now - lastLowCoalAlertTick >= LowCoalAlertCooldownTicks)
        {
            lastLowCoalAlertTick = now;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeCampLowCoalLabel".Translate(Label),
                "LastAutumn_RefugeeCampLowCoalText".Translate(Label, CoalDaysRemaining.ToString("0.0")),
                LetterDefOf.NegativeEvent,
                new LookTargets(this));
        }

        if (IsBelowMinAcceptableTemp && now - lastColdTempAlertTick >= ColdTempAlertCooldownTicks)
        {
            lastColdTempAlertTick = now;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeCampTooColdLabel".Translate(Label),
                "LastAutumn_RefugeeCampTooColdText".Translate(
                    Label,
                    EffectiveTemperature.ToStringTemperature("F0"),
                    MinAcceptableTemp.ToStringTemperature("F0")),
                LetterDefOf.NegativeEvent,
                new LookTargets(this));
        }

        if (starvationStress >= RefugeeCampUtility.WarningStressThreshold &&
            now - lastStarvationAlertTick >= StressAlertCooldownTicks)
        {
            lastStarvationAlertTick = now;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeCampStarvationWarnLabel".Translate(Label),
                "LastAutumn_RefugeeCampStarvationWarnText".Translate(Label, starvationStress.ToStringPercent("F0")),
                LetterDefOf.ThreatSmall,
                new LookTargets(this));
        }

        if (freezingStress >= RefugeeCampUtility.WarningStressThreshold &&
            now - lastFreezingAlertTick >= StressAlertCooldownTicks)
        {
            lastFreezingAlertTick = now;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeCampFreezingWarnLabel".Translate(Label),
                "LastAutumn_RefugeeCampFreezingWarnText".Translate(Label, freezingStress.ToStringPercent("F0")),
                LetterDefOf.ThreatSmall,
                new LookTargets(this));
        }
    }

    public override string GetInspectString()
    {
        var sb = new StringBuilder();
        string baseStr = base.GetInspectString();
        if (!baseStr.NullOrEmpty())
            sb.AppendLine(baseStr);

        sb.AppendLine("LastAutumn_RefugeeCampInspectHeader".Translate(
            Level, CurrentTier.NameKey.Translate(), RefugeeCount, MaxCapacity, CivilianCount, NobleCount));

        string tempLine = IsWhiteoutActive
            ? "LastAutumn_RefugeeCampInspectTempWhiteout".Translate(
                EffectiveTemperature.ToStringTemperature("F0"),
                BaseTileTemperature.ToStringTemperature("F0"),
                MinAcceptableTemp.ToStringTemperature("F0"))
            : "LastAutumn_RefugeeCampInspectTemp".Translate(
                EffectiveTemperature.ToStringTemperature("F0"),
                MinAcceptableTemp.ToStringTemperature("F0"));
        sb.AppendLine(tempLine);

        string foodDays = float.IsPositiveInfinity(FoodDaysRemaining)
            ? "-"
            : FoodDaysRemaining.ToString("0.0");
        string coalDays = float.IsPositiveInfinity(CoalDaysRemaining)
            ? "-"
            : CoalDaysRemaining.ToString("0.0");
        sb.AppendLine("LastAutumn_RefugeeCampInspectSupplies".Translate(
            storedNutrition.ToString("0.0"), foodDays, storedCoal.ToString("0.0"), coalDays));

        sb.AppendLine("LastAutumn_RefugeeCampInspectStress".Translate(
            starvationStress.ToStringPercent("F0"),
            freezingStress.ToStringPercent("F0"),
            WorkEfficiency.ToStringPercent("F0")));

        sb.Append("LastAutumn_RefugeeCampInspectOutput".Translate(
            RefugeeCampUtility.GetCivilianProductLabel(civilianProduct),
            ((float)civilianProgress).ToStringPercent("F0"),
            RefugeeCampUtility.GetNobleProductLabel(nobleProduct),
            ((float)nobleProgress).ToStringPercent("F0")));

        return sb.ToString().TrimEnd();
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;

        yield return new Command_Action
        {
            defaultLabel = "LastAutumn_RefugeeCampManageGizmo".Translate(),
            defaultDesc = "LastAutumn_RefugeeCampManageGizmoDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("World/LastAutumn/RefugeeCamp", reportFailure: false) ?? BaseContent.BadTex,
            action = () => Find.WindowStack.Add(new Dialog_RefugeeCamp(this))
        };

        Caravan localCaravan = FindPlayerCaravanAtSameTile();
        if (localCaravan != null)
        {
            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_RefugeeCampTransferGizmo".Translate(),
                defaultDesc = "LastAutumn_RefugeeCampTransferGizmoDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/MergeCaravans", reportFailure: false) ?? BaseContent.BadTex,
                action = () => Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(this, localCaravan))
            };
        }

        if (RefugeeCount > 0)
        {
            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_RefugeeCampExtractGizmo".Translate(),
                defaultDesc = "LastAutumn_RefugeeCampExtractGizmoDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan", reportFailure: false) ?? BaseContent.BadTex,
                action = () => Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(this, caravan: null))
            };
        }

        yield return new Command_Action
        {
            defaultLabel = "LastAutumn_RefugeeCampDisbandGizmo".Translate(),
            defaultDesc = "LastAutumn_RefugeeCampDisbandGizmoDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", reportFailure: false) ?? BaseContent.BadTex,
            action = () =>
            {
                string confirmText = RefugeeCount > 0
                    ? "LastAutumn_RefugeeCampDisbandConfirmWithPawns".Translate(Label, RefugeeCount)
                    : "LastAutumn_RefugeeCampDisbandConfirmEmpty".Translate(Label);
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(confirmText, DisbandCamp, destructive: true));
            }
        };

        if (Prefs.DevMode)
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: +200 Food / +200 Coal",
                action = () => AddDebugSupplies(200f, 200f)
            };

            yield return new Command_Action
            {
                defaultLabel = "DEV: Simulate +1 Day",
                action = () => SimulateDebugHours(GenDate.HoursPerDay)
            };

            yield return new Command_Action
            {
                defaultLabel = "DEV: Deliver Output Now",
                action = ForceDeliverNowForDebug
            };
        }
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
    {
        foreach (FloatMenuOption option in base.GetFloatMenuOptions(caravan))
            yield return option;

        foreach (FloatMenuOption option in CaravanArrivalAction_VisitRefugeeCamp.GetFloatMenuOptions(caravan, this))
            yield return option;
    }

    public override IEnumerable<FloatMenuOption> GetTransportersFloatMenuOptions(
        IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction)
    {
        foreach (FloatMenuOption option in base.GetTransportersFloatMenuOptions(pods, launchAction))
            yield return option;

        foreach (FloatMenuOption option in TransportersArrivalAction_SupplyRefugeeCamp.GetFloatMenuOptions(launchAction, pods, this))
            yield return option;
    }

    public override IEnumerable<FloatMenuOption> GetShuttleFloatMenuOptions(
        IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction)
    {
        foreach (IThingHolder pod in pods)
        {
            if (pod is CompTransporter { parent: Building_HotAirBalloon balloon })
            {
                foreach (FloatMenuOption option in BalloonCampTrip.Options(balloon, this, launchAction))
                    yield return option;
                yield break;
            }
        }

        foreach (FloatMenuOption option in base.GetShuttleFloatMenuOptions(pods, launchAction))
            yield return option;

        foreach (FloatMenuOption option in TransportersArrivalAction_SupplyRefugeeCamp.GetFloatMenuOptions(launchAction, pods, this))
            yield return option;
    }

    public override void PostRemove()
    {
        base.PostRemove();
        if (!disbanding && innerContainer != null && innerContainer.Count > 0)
        {
            List<Pawn> residents = GetResidentRefugees();
            if (residents.Count > 0)
            {
                for (int i = 0; i < residents.Count; i++)
                    innerContainer.Remove(residents[i]);
                CaravanMaker.MakeCaravan(residents, Faction ?? Faction.OfPlayer, Tile, addToWorldPawnsIfNotAlready: true);
            }
            innerContainer.ClearAndDestroyContents();
        }
    }

    // WorldPawns owns the deep copy of each resident. Keep the mixed runtime
    // owner for normal IThingHolder traversal, but never deep-save it directly.
    private void ExposeContents()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            savedResidents = GetResidentRefugees();
            savedGoods = GetStoredItems();
        }
        else if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            MigrateLegacyContents(Scribe.loader.curXmlParent);
        }

        Scribe_Collections.Look(ref savedResidents, "residentPawns", LookMode.Reference);
        Scribe_Collections.Look(ref savedGoods, "warehouse", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            if (savedResidents != null)
                foreach (Pawn pawn in savedResidents)
                    RestoreResident(pawn);
            if (savedGoods != null)
            {
                foreach (Thing item in savedGoods)
                {
                    // An old save may have the only copy of a pawn in the camp.
                    if (item is Pawn pawn)
                        RestoreResident(pawn);
                    else if (item != null && !item.Destroyed && !innerContainer.TryAdd(item, canMergeWithExistingStacks: false))
                        Log.Error($"[Last Autumn] Could not restore camp item {item.ThingID}.");
                }
            }
        }
        if (Scribe.mode is LoadSaveMode.Saving or LoadSaveMode.PostLoadInit)
        {
            savedResidents = null;
            savedGoods = null;
        }
    }

    private void RestoreResident(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed || innerContainer.Contains(pawn))
            return;
        if (pawn.Spawned || pawn.holdingOwner != null || !innerContainer.TryAdd(pawn, canMergeWithExistingStacks: false))
        {
            Log.Warning($"[Last Autumn] Could not restore camp resident {pawn.ThingID} without changing ownership.");
            return;
        }
        EnsureWorldPawn(pawn);
    }

    // Convert the in-memory XML before Scribe creates a second pawn (and its gear)
    // with the same load ID. Never discard an unmatched deep record.
    // The Windows game runtime marks all of System.Private.Xml as Windows-only.
    // This migration uses only portable XML DOM operations.
#pragma warning disable CA1416
    private static void MigrateLegacyContents(XmlNode camp)
    {
        XmlNode contents = camp["innerContainer"]?["innerList"];
        if (contents == null || camp["residentPawns"] != null || camp["warehouse"] != null)
            return;

        XmlNode residents = camp.AppendChild(camp.OwnerDocument.CreateElement("residentPawns"));
        XmlNode goods = camp.AppendChild(camp.OwnerDocument.CreateElement("warehouse"));
        if (!contents.HasChildNodes)
            return;

        XmlNode world = camp.ParentNode;
        while (world != null && world["worldPawns"] == null)
            world = world.ParentNode;
        var worldIds = new HashSet<string>();
        foreach (string group in new[] { "pawnsAlive", "pawnsMothballed", "pawnsDead" })
        {
            XmlNode pawns = world?["worldPawns"]?[group];
            if (pawns == null)
                continue;
            foreach (XmlNode pawn in pawns.ChildNodes)
                if (pawn["id"]?.InnerText is { Length: > 0 } id)
                    worldIds.Add(id);
        }

        while (contents.FirstChild is XmlNode entry)
        {
            contents.RemoveChild(entry);
            string id = entry["id"]?.InnerText;
            if (id != null && worldIds.Contains(id))
                residents.AppendChild(camp.OwnerDocument.CreateElement("li")).InnerText = "Thing_" + id;
            else
                goods.AppendChild(entry);
        }
    }
#pragma warning restore CA1416

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref campName, "campName");
        Scribe_Values.Look(ref level, "level", 1);
        ExposeContents();
        Scribe_Values.Look(ref storedNutrition, "storedNutrition");
        Scribe_Values.Look(ref storedCoal, "storedCoal");
        Scribe_Values.Look(ref starvationStress, "starvationStress");
        Scribe_Values.Look(ref freezingStress, "freezingStress");
        Scribe_Values.Look(ref civilianProduct, "civilianProduct", RefugeeCampCivilianProduct.Steel);
        Scribe_Values.Look(ref nobleProduct, "nobleProduct", RefugeeCampNobleProduct.Sculpture);
        Scribe_Values.Look(ref civilianProgress, "civilianProgress");
        Scribe_Values.Look(ref civilianYieldPoints, "civilianYieldPoints");
        Scribe_Values.Look(ref nobleProgress, "nobleProgress");
        Scribe_Values.Look(ref nobleYieldPoints, "nobleYieldPoints");
        Scribe_Values.Look(ref nobleManualRemainder, "nobleManualRemainder");
        Scribe_Values.Look(ref accumulatedTicks, "accumulatedTicks");
        Scribe_Values.Look(ref hoursSinceStarvationDeath, "hoursSinceStarvationDeath");
        Scribe_Values.Look(ref hoursSinceFreezingDeath, "hoursSinceFreezingDeath");
        Scribe_Values.Look(ref lastLowFoodAlertTick, "lastLowFoodAlertTick", -999999);
        Scribe_Values.Look(ref lastLowCoalAlertTick, "lastLowCoalAlertTick", -999999);
        Scribe_Values.Look(ref lastColdTempAlertTick, "lastColdTempAlertTick", -999999);
        Scribe_Values.Look(ref lastStarvationAlertTick, "lastStarvationAlertTick", -999999);
        Scribe_Values.Look(ref lastFreezingAlertTick, "lastFreezingAlertTick", -999999);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            level = Mathf.Clamp(level, 1, RefugeeCampUtility.MaxLevel);
        }
    }
}
