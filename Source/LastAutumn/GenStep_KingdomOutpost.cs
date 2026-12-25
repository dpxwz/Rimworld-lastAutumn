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
        bool isConvoy = parms.sitePart?.def == LastAutumnDefs.LastAutumn_KingdomConvoy;
        KingdomRaidCategoryDef category = KingdomRaidCategoryRegistry.GetOrRoll(map.Parent as Site, isConvoy);
        StockWarehouse(map, root, prefab.GetModExtension<OutpostStockpile>().area, category, isConvoy);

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

    private static void StockWarehouse(Map map, IntVec3 root, CellRect area,
        KingdomRaidCategoryDef category, bool isConvoy)
    {
        var cells = new List<IntVec3>();
        foreach (IntVec3 local in area)
            cells.Add(root + local);
        cells.Shuffle();
        int next = 0;
        foreach (Thing item in KingdomRaidLoot.GenerateLoot(category, isConvoy))
            GenPlace.TryPlaceThing(item, cells[next++ % cells.Count], map, ThingPlaceMode.Near);
    }
}
