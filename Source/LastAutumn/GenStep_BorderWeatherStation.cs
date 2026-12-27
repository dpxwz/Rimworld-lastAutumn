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
        PrefabDef prefab = LastAutumnDefs.LastAutumn_BorderWeatherStationPrefab;
        var (guardSpawns, patrolPoints) = OutpostStations.Spawn(
            map, prefab, kingdom, thing =>
            {
                if (thing is Building_WeatherMonitoringDevice device)
                    weatherDevice = device;

                // Ordinary doors must still work if the Kingdom becomes hostile mid-mission.
                if (thing is Building_Door and not Building_StationSecurityDoor)
                    thing.SetFaction(null);
            });

        IntVec3 root = PrefabUtility.GetRoot(prefab, center, Rot4.North);
        WeatherStationLayout layout = prefab.GetModExtension<WeatherStationLayout>();
        foreach (IntVec3 cell in layout.courtyard)
            map.roofGrid.SetRoof(root + cell, null);

        foreach (WeatherStationLock pair in layout.locks)
        {
            var door = (Building_StationSecurityDoor)(root + pair.door).GetEdifice(map);
            door.Terminal = (Building_StationAccessTerminal)(root + pair.terminal).GetEdifice(map);
        }

        PawnKindDef guardKind = QuestNode_Deserter.ResolveSearcherPawnKind();
        var guards = new List<Pawn>(guardSpawns.Count);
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

public sealed class WeatherStationLayout : DefModExtension
{
    public CellRect courtyard;
    public List<WeatherStationLock> locks;
}

public sealed class WeatherStationLock
{
    public IntVec3 door;
    public IntVec3 terminal;
}

public sealed class Building_StationAccessTerminal : Building, IHackable
{
    public void OnHacked(Pawn pawn = null) => Map?.reachability.ClearCache();
    public void OnLockedOut(Pawn pawn = null) { }
}

public sealed class Building_StationSecurityDoor : Building_Door
{
    internal Building_StationAccessTerminal Terminal;

    // CompHackable owns both the saved progress and the lock state.
    private bool Locked => Terminal?.IsHacked() != true;
    protected override bool CheckFaction => false;
    public override bool PawnCanOpen(Pawn p) => !Locked && base.PawnCanOpen(p);

    protected override void DoorOpen(int ticksToClose = 110)
    {
        if (!Locked)
            base.DoorOpen(ticksToClose);
    }

    public override void DrawExtraSelectionOverlays()
    {
        base.DrawExtraSelectionOverlays();
        if (Locked && Terminal is { Spawned: true })
            GenDraw.DrawLineBetween(Position.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays),
                Terminal.Position.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays), SimpleColor.Cyan, 0.12f);
    }

    public override string GetInspectString()
    {
        string key = Locked ? "LastAutumn_StationDoorLocked" : "LastAutumn_StationDoorUnlocked";
        return (base.GetInspectString() + "\n" + key.Translate()).Trim();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref Terminal, "accessTerminal");
    }
}
