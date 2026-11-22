using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class GenStep_Project141Ruins : GenStep
{
    public override int SeedPart => 141;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        var gravel = TerrainDef.Named("Gravel");
        var road = TerrainDef.Named("PackedDirt");
        var concrete = TerrainDef.Named("Concrete");
        var stone = ThingDef.Named("Sandstone");
        var rockFloor = TerrainDef.Named("Sandstone_Rough");
        foreach (IntVec3 cell in map.AllCells)
        {
            int x = cell.x - center.x;
            int z = cell.z - center.z;
            bool accessRoad = (x >= -2 && x <= 2 && z <= 18) ||
                (x >= -26 && x <= 26 && z >= -1 && z <= 1);
            map.terrainGrid.SetTerrain(cell, accessRoad ? road : gravel);
        }

        foreach (IntVec3 cell in CellRect.CenteredOn(center, 6))
            map.terrainGrid.SetTerrain(cell, concrete);
        GenSpawn.Spawn(LastAutumnDefs.LastAutumn_DamagedEnergyTower, center, map);

        // Low outcrops frame the works while leaving every map edge open to caravans.
        Outcrop(-44, 27, 17, 7);
        Outcrop(-33, 34, 13, 6);
        Outcrop(36, 24, 11, 8);
        Outcrop(44, 15, 8, 6);
        Outcrop(39, -33, 16, 6);
        Outcrop(-34, -39, 9, 5);

        // Rows run north to south. Gaps in the walls are breaches facing the service yard.
        Room(-23, 10, false, // Machine shop
            "#####..#####",
            "#..........#",
            "#..M....C..#",
            "#..........#",
            "#..........#",
            "##..####...#");
        Room(11, 11, true, // Intact stores keep the supplies under cover.
            "############",
            "#..........#",
            "#.S.S..P.P.#",
            "#..........#",
            "#.F........#",
            "####+#######");
        Room(-21, -6, false, // Bunkhouse
            "#..####.###",
            "#.........#",
            "#.B.B.B...#",
            "#.........#",
            "#.......h.#",
            "######..###");
        Room(10, -6, false, // Site office
            "##..#####",
            "#.......#",
            "#..T....#",
            "#..h....#",
            "##...####");

        var slag = ThingDef.Named("ChunkSlagSteel");
        foreach (IntVec3 offset in new[] { new IntVec3(-8, 0, 4), new IntVec3(-9, 0, 5),
                     new IntVec3(6, 0, -8), new IntVec3(8, 0, -9), new IntVec3(16, 0, 14),
                     new IntVec3(-19, 0, 12), new IntVec3(4, 0, -21) })
            GenSpawn.Spawn(slag, center + offset, map);

        MapGenerator.UsedRects.Add(CellRect.CenteredOn(center, 55, 43));
        MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -19);

        void Outcrop(int offsetX, int offsetZ, int radiusX, int radiusZ)
        {
            for (int z = -radiusZ; z <= radiusZ; z++)
            {
                for (int x = -radiusX; x <= radiusX; x++)
                {
                    float distance = (float)(x * x) / (radiusX * radiusX) + (float)(z * z) / (radiusZ * radiusZ);
                    IntVec3 cell = center + new IntVec3(offsetX + x, 0, offsetZ + z);
                    if (distance > 1f || !cell.InBounds(map))
                        continue;
                    map.terrainGrid.SetTerrain(cell, rockFloor);
                    if (distance < 0.6f && cell.GetEdifice(map) == null)
                        GenSpawn.Spawn(stone, cell, map);
                }
            }
        }

        void Room(int west, int north, bool roofed, params string[] rows)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                for (int col = 0; col < rows[row].Length; col++)
                {
                    IntVec3 cell = center + new IntVec3(west + col, 0, north - row);
                    map.terrainGrid.SetTerrain(cell, concrete);
                    switch (rows[row][col])
                    {
                        case '#': Place(ThingDefOf.Wall, cell, ThingDefOf.Steel); break;
                        case '+': Place(ThingDef.Named("Door"), cell, ThingDefOf.Steel); break;
                        case 'M': Place(ThingDef.Named("TableMachining"), cell); break;
                        case 'C': Place(ThingDef.Named("ToolCabinet"), cell); break;
                        case 'B': Place(ThingDef.Named("Bed"), cell, ThingDefOf.WoodLog); break;
                        case 'T': Place(ThingDef.Named("Table2x2c"), cell, ThingDefOf.WoodLog); break;
                        case 'h': Place(ThingDef.Named("Stool"), cell, ThingDefOf.WoodLog); break;
                        case 'S': Place(ThingDefOf.Steel, cell, count: 75); break;
                        case 'P': Place(LastAutumnDefs.LastAutumn_PrefabricatedMaterial, cell, count: 50); break;
                        case 'F': Place(ThingDefOf.MealSurvivalPack, cell, count: 10); break;
                    }
                    if (roofed)
                        map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                }
            }
        }

        void Place(ThingDef def, IntVec3 cell, ThingDef stuff = null, int count = 1)
        {
            Thing thing = ThingMaker.MakeThing(def, stuff);
            thing.stackCount = count;
            if (thing is Building && def.useHitPoints)
                thing.HitPoints = thing.MaxHitPoints / 2;
            GenSpawn.Spawn(thing, cell, map, Rot4.North);
        }
    }
}
