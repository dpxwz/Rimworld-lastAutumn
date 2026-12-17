using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

// All positions and rectangles use the prefab's southwest corner as their origin.
public sealed class OutpostStations : DefModExtension
{
    public List<IntVec3> guards;
    public List<IntVec3> patrol;
    public List<IntVec3> officePatrol;
    public List<CellRect> restrictedAreas;

    internal static (List<IntVec3> guards, List<IntVec3> patrol) Spawn(
        Map map, PrefabDef prefab, Faction kingdom, Action<Thing> register, bool includeCores = true)
    {
        OutpostStations stations = prefab.GetModExtension<OutpostStations>();
        IntVec3 root = PrefabUtility.GetRoot(prefab, map.Center, Rot4.North);
        CellRect footprint = FixedPrefabUtility.SpawnFixedPrefab(
            map, prefab, map.Center, Rot4.North, faction: kingdom,
            shouldSpawn: (data, _, _) => includeCores || data.def != LastAutumnDefs.LastAutumn_EnergyTowerCore,
            onSpawned: thing =>
            {
                if (thing is Building_SteamHub || thing.def.defName == "ChemfuelPoweredGenerator")
                {
                    CompRefuelable fuel = thing.TryGetComp<CompRefuelable>();
                    fuel?.Refuel(fuel.Props.fuelCapacity);
                }
                register(thing);
            });

        IntVec3 start = new IntVec3(map.Center.x, 0, footprint.minZ - 2);
        if (start.InBounds(map) && start.Standable(map))
            MapGenerator.PlayerStartSpot = start;

        return (stations.guards.ConvertAll(cell => root + cell),
                stations.patrol.ConvertAll(cell => root + cell));
    }
}
