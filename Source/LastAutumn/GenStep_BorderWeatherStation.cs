using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_BorderWeatherStation : GenStep
{
    public override int SeedPart => 14303;

    public override void Generate(Map map, GenStepParams parms)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        IntVec3 center = map.Center;
        Building_WeatherMonitoringDevice weatherDevice = null;
        var (guardSpawns, patrolPoints) = OutpostStations.Spawn(
            map, LastAutumnDefs.LastAutumn_BorderWeatherStationPrefab, kingdom, thing =>
            {
                if (thing is Building_WeatherMonitoringDevice device)
                    weatherDevice = device;
            });

        PawnKindDef guardKind = QuestNode_Deserter.ResolveSearcherPawnKind();
        var guards = new List<Pawn>(2);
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

        MapComponent_BorderWeatherStation comp = map.GetComponent<MapComponent_BorderWeatherStation>();
        comp?.InitializeStation(kingdom, weatherDevice, guards, patrolPoints);

        if (guards.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_WeatherStationGuard(kingdom);
            LordMaker.MakeNewLord(kingdom, lordJob, map, guards);
        }
    }
}
