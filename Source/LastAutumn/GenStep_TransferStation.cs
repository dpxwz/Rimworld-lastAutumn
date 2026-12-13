using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_TransferStation : GenStep
{
    public override int SeedPart => 14302;

    public override void Generate(Map map, GenStepParams parms)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        IntVec3 center = map.Center;
        Building_OutpostKingdomRadio outpostRadio = null;
        var crates = new List<Building_SupplyCrate>(4);
        var (guardSpawns, patrolPoints) = OutpostStations.Spawn(
            map, LastAutumnDefs.LastAutumn_TransferStationPrefab, kingdom, thing =>
            {
                if (thing is Building_OutpostKingdomRadio radio)
                    outpostRadio = radio;
                if (thing is Building_SupplyCrate crate)
                {
                    if (crate.Faction != null)
                        crate.SetFactionDirect(null);
                    crates.Add(crate);
                }
            });

        // Keep the two objectives in different, randomly chosen crates.
        crates.Shuffle();
        Building_SupplyCrate blueprintCrate = crates[0];
        Building_SupplyCrate rosterCrate = crates[1];
        blueprintCrate.Configure(600f, new[]
        {
            new ThingDefCountClass(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler, 1)
        });
        rosterCrate.Configure(600f, new[]
        {
            new ThingDefCountClass(LastAutumnDefs.LastAutumn_PersonnelRoster, 1)
        });
        for (int i = 2; i < crates.Count; i++)
        {
            crates[i].Configure(600f, new[]
            {
                new ThingDefCountClass(ThingDefOf.MealSurvivalPack, 2),
                new ThingDefCountClass(ThingDefOf.Steel, 25)
            });
        }

        // Spawn 5 RatkinSoldier guards belonging to the Ratkin Kingdom.
        PawnKindDef guardKind = LastAutumnDefs.RatkinSoldier
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinSoldier")
            ?? LastAutumnDefs.RatkinColonist;

        var guards = new List<Pawn>(5);
        for (int i = 0; i < guardSpawns.Count; i++)
        {
            IntVec3 spawnCell = guardSpawns[i];
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
            {
                CellFinder.TryFindRandomCellNear(center, map, 12,
                    c => c.InBounds(map) && c.Standable(map), out spawnCell);
            }

            var request = new PawnGenerationRequest(
                guardKind,
                faction: kingdom,
                tile: map.Tile,
                mustBeCapableOfViolence: true,
                forceGenerateNewPawn: true,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn guard = PawnGenerator.GeneratePawn(request);
            GenSpawn.Spawn(guard, spawnCell, map);
            guards.Add(guard);
        }

        Pawn officer = guards.Count > 0 ? guards[0] : null;
        MapComponent_TransferStation comp = map.GetComponent<MapComponent_TransferStation>();
        comp?.InitializeStation(kingdom, outpostRadio, blueprintCrate, rosterCrate, crates, guards, officer, patrolPoints);

        if (guards.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_TransferStationGuard(kingdom, officer);
            LordMaker.MakeNewLord(kingdom, lordJob, map, guards);
        }
    }
}
