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
        List<WeatherStationPatrolRoute> routeDefs = layout.patrolRoutes;
        int guardCount = routeDefs != null && routeDefs.Count > 0 ? routeDefs.Count : guardSpawns.Count;
        var guards = new List<Pawn>(guardCount);
        var patrolStates = new List<WeatherStationGuardPatrolState>(guardCount);

        for (int i = 0; i < guardCount; i++)
        {
            WeatherStationPatrolRoute routeDef = routeDefs != null && i < routeDefs.Count ? routeDefs[i] : null;
            List<WeatherStationPatrolWaypointState> mapWaypoints = BuildMapWaypoints(routeDef, root);

            IntVec3 spawnCell = mapWaypoints.Count > 0
                ? mapWaypoints[0].cell
                : (i < guardSpawns.Count ? guardSpawns[i] : center);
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
            Rot4 initialRot = ResolveInitialRotation(mapWaypoints);
            GenSpawn.Spawn(guard, spawnCell, map, initialRot);
            guards.Add(guard);

            if (mapWaypoints.Count > 0)
            {
                patrolStates.Add(new WeatherStationGuardPatrolState
                {
                    guard = guard,
                    routeId = routeDef?.id,
                    pingPong = routeDef?.pingPong ?? false,
                    waypoints = mapWaypoints,
                    currentIndex = 0,
                    stepDirection = 1
                });
            }
        }

        MapComponent_BorderWeatherStation comp = map.GetComponent<MapComponent_BorderWeatherStation>();
        comp?.InitializeStation(kingdom, weatherDevice, guards, patrolPoints, patrolStates);

        if (guards.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_WeatherStationGuard(kingdom);
            LordMaker.MakeNewLord(kingdom, lordJob, map, guards);
        }
    }

    private static List<WeatherStationPatrolWaypointState> BuildMapWaypoints(
        WeatherStationPatrolRoute routeDef, IntVec3 root)
    {
        var result = new List<WeatherStationPatrolWaypointState>();
        if (routeDef?.waypoints == null)
            return result;

        for (int i = 0; i < routeDef.waypoints.Count; i++)
        {
            WeatherStationPatrolWaypoint wp = routeDef.waypoints[i];
            if (wp == null)
                continue;

            result.Add(new WeatherStationPatrolWaypointState
            {
                cell = root + wp.cell,
                waitTicks = wp.waitTicks,
                facing = wp.facing
            });
        }

        return result;
    }

    private static Rot4 ResolveInitialRotation(List<WeatherStationPatrolWaypointState> waypoints)
    {
        if (waypoints == null || waypoints.Count == 0)
            return Rot4.South;

        if (waypoints[0].facing.IsValid)
            return waypoints[0].facing;

        if (waypoints.Count > 1)
        {
            IntVec3 delta = waypoints[1].cell - waypoints[0].cell;
            if (delta.x > 0)
                return Rot4.East;
            if (delta.x < 0)
                return Rot4.West;
            if (delta.z > 0)
                return Rot4.North;
            if (delta.z < 0)
                return Rot4.South;
        }

        return Rot4.South;
    }
}

public sealed class WeatherStationLayout : DefModExtension
{
    public CellRect courtyard;
    public List<WeatherStationLock> locks;
    public List<WeatherStationPatrolRoute> patrolRoutes;
}

public sealed class WeatherStationPatrolRoute
{
    public string id;
    public bool pingPong;
    public List<WeatherStationPatrolWaypoint> waypoints;
}

public sealed class WeatherStationPatrolWaypoint
{
    public IntVec3 cell;
    public int waitTicks;
    public Rot4 facing = Rot4.Invalid;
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
