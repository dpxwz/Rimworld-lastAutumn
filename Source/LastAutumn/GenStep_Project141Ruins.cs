using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class GenStep_Project141Ruins : GenStep
{
    public override int SeedPart => 141;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        PrefabDef prefab = LastAutumnDefs.LastAutumn_Project141RuinsPrefab;
        bool spawnedTower = false;

        CellRect footprint = FixedPrefabUtility.SpawnFixedPrefab(
            map,
            prefab,
            center,
            Rot4.North,
            faction: null,
            autoRoofEnclosedRooms: true,
            clearMargin: 2,
            usedRectMargin: 4,
            onSpawned: thing =>
            {
                if (thing.def == LastAutumnDefs.LastAutumn_DamagedEnergyTower)
                    spawnedTower = true;
            });

        if (!spawnedTower && LastAutumnDefs.LastAutumn_DamagedEnergyTower != null)
            GenSpawn.Spawn(LastAutumnDefs.LastAutumn_DamagedEnergyTower, center, map);

        IntVec3 startSpot = footprint.IsEmpty
            ? center + new IntVec3(0, 0, -19)
            : new IntVec3(center.x, 0, footprint.minZ - 2);
        if (startSpot.InBounds(map) && startSpot.Standable(map))
            MapGenerator.PlayerStartSpot = startSpot;
    }
}
