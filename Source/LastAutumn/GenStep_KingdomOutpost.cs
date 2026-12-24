using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.BaseGen;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class OutpostStockpile : DefModExtension
{
    public CellRect area;
}

public sealed class GenStep_KingdomOutpost : GenStep
{
    public List<PrefabDef> layouts;
    public override int SeedPart => 184725;

    public override void Generate(Map map, GenStepParams parms)
    {
        PrefabDef prefab = layouts.RandomElement();
        Faction kingdom = map.ParentFaction;
        IntVec3 center = map.Center;
        if (MapGenUtility.TryGetClosestClearRectTo(out CellRect clear, prefab.size, center,
                r => !MapGenerator.UsedRects.Exists(used => used.Overlaps(r))))
            center = clear.CenterCell;

        CellRect footprint = FixedPrefabUtility.SpawnFixedPrefab(map, prefab, center, Rot4.North,
            faction: kingdom, onSpawned: thing =>
            {
                if (thing.TryGetComp<CompRefuelable>() is { } fuel)
                    fuel.Refuel(fuel.Props.fuelCapacity);
            });

        IntVec3 root = PrefabUtility.GetRoot(prefab, center, Rot4.North);
        StockWarehouse(map, root, prefab.GetModExtension<OutpostStockpile>().area);

        // Use the same settlement group and seed as SitePartWorker_Outpost's enemy count.
        SitePartParams siteParams = parms.sitePart.parms;
        BaseGen.globalSettings.map = map;
        BaseGen.symbolStack.Push("pawnGroup", new ResolveParams
        {
            rect = footprint,
            faction = kingdom,
            singlePawnLord = LordMaker.MakeNewLord(kingdom, new LordJob_DefendBase(kingdom, center, 25000), map),
            pawnGroupKindDef = PawnGroupKindDefOf.Settlement,
            pawnGroupMakerParams = new PawnGroupMakerParms
            {
                tile = map.Tile,
                faction = kingdom,
                points = siteParams.threatPoints,
                inhabitants = true,
                seed = OutpostSitePartUtility.GetPawnGroupMakerSeed(siteParams)
            }
        });
        BaseGen.Generate();
    }

    private static void StockWarehouse(Map map, IntVec3 root, CellRect area)
    {
        var cells = new List<IntVec3>();
        foreach (IntVec3 local in area)
            cells.Add(root + local);
        cells.Shuffle();
        int next = 0;
        ResearchProjectDef project = LastAutumnDefs.ResolvePrefabricatedMaterialResearch();
        bool needsPrint = project != null && !project.IsFinished && !project.TechprintRequirementMet;
        foreach (ThingDefCount reward in RollLoot(needsPrint))
        {
            for (int left = reward.Count; left > 0; left -= reward.ThingDef.stackLimit)
            {
                Thing stack = ThingMaker.MakeThing(reward.ThingDef);
                stack.stackCount = Math.Min(left, reward.ThingDef.stackLimit);
                GenPlace.TryPlaceThing(stack, cells[next++ % cells.Count], map, ThingPlaceMode.Near);
            }
        }
    }

    internal static IEnumerable<ThingDefCount> RollLoot(bool needsPrefabPrint)
    {
        const float high = 0.65f, medium = 0.35f, low = 0.10f, veryLow = 0.02f;
        yield return new(ThingDefOf.MealSurvivalPack, Rand.RangeInclusive(12, 20));
        yield return new(LastAutumnDefs.LastAutumn_PrefabricatedMaterial, Rand.RangeInclusive(40, 75));
        yield return new(ThingDefOf.Plasteel, Rand.RangeInclusive(25, 50));
        yield return new(ThingDefOf.ComponentIndustrial, Rand.RangeInclusive(6, 12));
        if (Rand.Chance(high))
            yield return new(ThingDefOf.ComponentSpacer, Rand.RangeInclusive(1, 3));
        if (Rand.Chance(high))
            yield return new(ThingDefOf.MedicineUltratech, Rand.RangeInclusive(2, 5));
        if (needsPrefabPrint && Rand.Chance(medium) &&
            LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef() is { } print)
            yield return new(print, 1);
        if (Rand.Chance(medium))
            yield return new(LastAutumnDefs.LastAutumn_KingdomIntelCommon, 1);
        if (Rand.Chance(medium))
            yield return Rand.Bool ? new(ThingDefOf.Silver, Rand.RangeInclusive(200, 400))
                : new(ThingDefOf.Gold, Rand.RangeInclusive(20, 40));
        if (Rand.Chance(low))
            yield return new(LastAutumnDefs.LastAutumn_EnergyTowerCore, 1);
        if (Rand.Chance(low))
            yield return new(LastAutumnDefs.LastAutumn_KingdomIntelEncrypted, 1);
        if (Rand.Chance(veryLow) && LastAutumnDefs.ResolveEnergyTowerDecoderTechprintDef() is { } decoder)
            yield return new(decoder, 1);
        if (Rand.Chance(veryLow))
            yield return new(LastAutumnDefs.LastAutumn_KingdomIntelTopSecret, 1);
    }
}
