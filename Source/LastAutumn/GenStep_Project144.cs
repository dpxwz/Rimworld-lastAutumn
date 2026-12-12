using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_Project144 : GenStep
{
    public override int SeedPart => 14401;

    private static readonly string[] DefenderKindNames =
    {
        "RatkinEliteSoldier",
        "RatkinEliteSoldier",
        "RatkinEliteGuardener",
        "RatkinEliteGuardener",
        "RatkinDefender",
        "RatkinDefender",
        "RatkinDefender",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier"
    };

    public override void Generate(Map map, GenStepParams parms)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        QuestPart_Project144Raid questPart = (map.Parent as Site_Project144)?.FindQuestPart();
        Project144RouteMode routeMode = questPart?.RouteMode ?? Project144RouteMode.RebelAssault;
        Project144EntryVariant entryVariant = questPart?.EntryVariant ?? Project144EntryVariant.EntryB;
        bool spawnEnergyTowerCores = routeMode == Project144RouteMode.RebelAssault ||
                                     routeMode == Project144RouteMode.BetrayKingdom;
        bool spawnDeadMansSwitch = routeMode == Project144RouteMode.RebelAssault;
        IntVec3 center = map.Center;
        TerrainDef gravel = TerrainDef.Named("Gravel");
        TerrainDef road = TerrainDef.Named("PackedDirt");
        TerrainDef concrete = TerrainDef.Named("Concrete");
        ThingDef stone = ThingDef.Named("Sandstone");
        TerrainDef rockFloor = TerrainDef.Named("Sandstone_Rough");

        foreach (IntVec3 cell in map.AllCells)
        {
            int x = cell.x - center.x;
            int z = cell.z - center.z;
            bool accessRoad = (x >= -2 && x <= 2 && z <= 18) ||
                              (x >= -22 && x <= 22 && z >= -1 && z <= 1);
            map.terrainGrid.SetTerrain(cell, accessRoad ? road : gravel);
        }

        // Central energy tower plaza
        foreach (IntVec3 cell in CellRect.CenteredOn(center, 17, 17))
            map.terrainGrid.SetTerrain(cell, concrete);

        // Decorative rock outcrops away from map edges so caravans and rebel assaults have clear entry paths.
        Outcrop(-42, 30, 11, 6);
        Outcrop(40, 28, 10, 6);
        Outcrop(-40, -32, 11, 5);
        Outcrop(40, -30, 12, 6);

        // Central Stage 4 Project 144 Energy Tower (7x7 at center).
        Building_Project144EnergyTower energyTower = null;
        if (LastAutumnDefs.LastAutumn_Project144EnergyTower != null)
        {
            energyTower = (Building_Project144EnergyTower)PlaceBuilding(
                LastAutumnDefs.LastAutumn_Project144EnergyTower, center);
        }

        var radios = new List<Building_OutpostKingdomRadio>(4);
        var powerAnchors = new List<IntVec3>(12);
        var coreCells = new List<IntVec3>(2);
        var lootCells = new List<IntVec3>(12);
        IntVec3 generatorAnchor = center + new IntVec3(-15, 0, 0);

        // Placeholder fixed Project 144 colony layout (to be refined later):
        // - 4 Comms / Guard Posts (NW, NE, SW, SE), each with a Kingdom Communications Radio
        // - North Stockpile Vault (2 Energy Tower Cores + placeholder supplies)
        // - West Power House (2 Chemfuel Generators supplying power net for RatkinTunnel_Guerrilla targeting)
        // - East Barracks

        // NW Comms Post: x in [-18..-9], z in [16..10] (10x7)
        Room(-18, 16,
            "##########",
            "#K......L#",
            "#........#",
            "#..T..h..#",
            "#........#",
            "#.......E#",
            "####+#####");

        // NE Comms Post: x in [9..18], z in [16..10] (10x7)
        Room(9, 16,
            "##########",
            "#L......K#",
            "#........#",
            "#..h..T..#",
            "#........#",
            "#E.......#",
            "#####+####");

        // SW Comms Post: x in [-18..-9], z in [-10..-16] (10x7)
        Room(-18, -10,
            "####+#####",
            "#.......E#",
            "#..T..h..#",
            "#........#",
            "#........#",
            "#K......L#",
            "##########");

        // SE Comms Post: x in [9..18], z in [-10..-16] (10x7)
        Room(9, -10,
            "#####+####",
            "#E.......#",
            "#..h..T..#",
            "#........#",
            "#........#",
            "#L......K#",
            "##########");

        // North Stockpile Vault: x in [-6..6], z in [17..11] (13x7)
        Room(-6, 17,
            "#############",
            "#L.S.S.S.S.L#",
            "#...........#",
            "#..C.....C..#",
            "#...........#",
            "#E.S.S.S.S.E#",
            "######+######");

        // West Power House: x in [-18..-11], z in [4..-4] (8x9)
        Room(-18, 4,
            "########",
            "#......#",
            "#..G...#",
            "#......#",
            "#.....L+",
            "#......#",
            "#..G...#",
            "#......#",
            "########");

        // East Barracks: x in [11..18], z in [4..-4] (8x9)
        Room(11, 4,
            "########",
            "#E....L#",
            "#..B..B#",
            "#......#",
            "+......#",
            "#..B..B#",
            "#..T..h#",
            "#E.....#",
            "########");

        // Connect all powered devices to the West Power House so the map has an active PowerNet.
        for (int i = 0; i < powerAnchors.Count; i++)
            LayConduitLine(generatorAnchor, powerAnchors[i]);

        // Spawn the 2 fixed Energy Tower Cores ONLY on B (RebelAssault) and C1 (BetrayKingdom) routes.
        if (spawnEnergyTowerCores && LastAutumnDefs.LastAutumn_EnergyTowerCore != null)
        {
            for (int i = 0; i < coreCells.Count; i++)
            {
                Thing core = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_EnergyTowerCore);
                GenPlace.TryPlaceThing(core, coreCells[i], map, ThingPlaceMode.Near);
            }
        }

        // Spawn placeholder stockpiled supplies in the North Stockpile Vault.
        SpawnPlaceholderLoot(map, lootCells);

        // Patrol waypoints across the central plaza and compound corridors.
        var patrolPoints = new List<IntVec3>
        {
            center + new IntVec3(-8, 0, 8),
            center + new IntVec3(8, 0, 8),
            center + new IntVec3(-8, 0, -8),
            center + new IntVec3(8, 0, -8),
            center + new IntVec3(0, 0, 8),
            center + new IntVec3(0, 0, -8),
            center + new IntVec3(-8, 0, 0),
            center + new IntVec3(8, 0, 0),
            center + new IntVec3(-14, 0, 8),
            center + new IntVec3(14, 0, 8),
            center + new IntVec3(-14, 0, -8),
            center + new IntVec3(14, 0, -8),
            center + new IntVec3(0, 0, 14),
            center + new IntVec3(-14, 0, 13),
            center + new IntVec3(14, 0, 13),
            center + new IntVec3(-14, 0, -13),
            center + new IntVec3(14, 0, -13)
        };

        // Spawn 15 combat-capable, armed Ratkin defenders.
        var spawnOffsets = new[]
        {
            new IntVec3(0, 0, 7),
            new IntVec3(-6, 0, 7),
            new IntVec3(6, 0, 7),
            new IntVec3(-7, 0, 3),
            new IntVec3(7, 0, 3),
            new IntVec3(-7, 0, -3),
            new IntVec3(7, 0, -3),
            new IntVec3(-6, 0, -7),
            new IntVec3(6, 0, -7),
            new IntVec3(0, 0, -8),
            new IntVec3(-13, 0, 8),
            new IntVec3(13, 0, 8),
            new IntVec3(-13, 0, -8),
            new IntVec3(13, 0, -8),
            new IntVec3(0, 0, 14)
        };

        var defenders = new List<Pawn>(15);
        for (int i = 0; i < DefenderKindNames.Length; i++)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(DefenderKindNames[i])
                ?? LastAutumnDefs.RatkinSoldier
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinCombatant")
                ?? LastAutumnDefs.RatkinColonist;

            IntVec3 spawnCell = center + spawnOffsets[i % spawnOffsets.Length];
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
            {
                CellFinder.TryFindRandomCellNear(center, map, 14,
                    c => c.InBounds(map) && c.Standable(map), out spawnCell);
            }

            var request = new PawnGenerationRequest(
                kind,
                faction: kingdom,
                tile: map.Tile,
                mustBeCapableOfViolence: true,
                allowDowned: false,
                forceGenerateNewPawn: true,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn defender = PawnGenerator.GeneratePawn(request);
            EnsureDefenderArmed(defender);
            GenSpawn.Spawn(defender, spawnCell, map);
            defenders.Add(defender);
        }

        // Equip 1 randomly selected defender with the Dead Man's Switch waist apparel ONLY on B (RebelAssault) route.
        Pawn switchCarrier = null;
        Apparel_DeadMansSwitch deadMansSwitch = null;
        if (spawnDeadMansSwitch && defenders.Count > 0 && LastAutumnDefs.LastAutumn_DeadMansSwitch != null)
        {
            switchCarrier = defenders[Rand.Range(0, defenders.Count)];
            if (switchCarrier.apparel != null)
            {
                // Remove any conflicting waist/belt apparel first so the switch always equips cleanly.
                List<Apparel> worn = switchCarrier.apparel.WornApparel;
                for (int i = worn.Count - 1; i >= 0; i--)
                {
                    Apparel existing = worn[i];
                    if (existing?.def?.apparel?.layers != null &&
                        existing.def.apparel.layers.Contains(ApparelLayerDefOf.Belt))
                    {
                        switchCarrier.apparel.Remove(existing);
                        existing.Destroy(DestroyMode.Vanish);
                    }
                }

                deadMansSwitch = (Apparel_DeadMansSwitch)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_DeadMansSwitch);
                switchCarrier.apparel.Wear(deadMansSwitch, dropReplacedApparel: false, locked: false);
                deadMansSwitch.AssignCarrier(switchCarrier);
            }
        }

        MapComponent_Project144Raid comp = map.GetComponent<MapComponent_Project144Raid>();
        comp?.InitializeCompound(
            routeMode,
            entryVariant,
            kingdom,
            energyTower,
            radios,
            defenders,
            switchCarrier,
            deadMansSwitch,
            patrolPoints);

        if (defenders.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_Project144Defenders(kingdom);
            LordMaker.MakeNewLord(kingdom, lordJob, map, defenders);
        }

        MapGenerator.UsedRects.Add(CellRect.CenteredOn(center, 44, 40));
        MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -24);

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

        void Room(int west, int north, params string[] rows)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                for (int col = 0; col < rows[row].Length; col++)
                {
                    IntVec3 cell = center + new IntVec3(west + col, 0, north - row);
                    if (!cell.InBounds(map))
                        continue;

                    map.terrainGrid.SetTerrain(cell, concrete);
                    map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);

                    switch (rows[row][col])
                    {
                        case '#':
                            PlaceBuilding(ThingDefOf.Wall, cell, ThingDefOf.Steel);
                            break;
                        case '+':
                            PlaceBuilding(ThingDef.Named("Door"), cell, ThingDefOf.Steel);
                            break;
                        case 'K':
                        {
                            var radio = (Building_OutpostKingdomRadio)PlaceBuilding(
                                LastAutumnDefs.LastAutumn_OutpostKingdomRadio, cell);
                            if (radio != null)
                                radios.Add(radio);
                            break;
                        }
                        case 'L':
                        {
                            ThingDef lampDef = DefDatabase<ThingDef>.GetNamedSilentFail("StandingLamp");
                            if (lampDef != null)
                            {
                                PlaceBuilding(lampDef, cell);
                                powerAnchors.Add(cell);
                            }
                            break;
                        }
                        case 'E':
                        {
                            ThingDef heaterDef = DefDatabase<ThingDef>.GetNamedSilentFail("Heater");
                            if (heaterDef != null)
                            {
                                PlaceBuilding(heaterDef, cell);
                                powerAnchors.Add(cell);
                            }
                            break;
                        }
                        case 'G':
                        {
                            ThingDef genDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChemfuelPoweredGenerator")
                                ?? DefDatabase<ThingDef>.GetNamedSilentFail("WoodFiredGenerator");
                            if (genDef != null)
                            {
                                Building gen = PlaceBuilding(genDef, cell);
                                CompRefuelable refuel = gen?.GetComp<CompRefuelable>();
                                if (refuel != null)
                                    refuel.Refuel(refuel.Props.fuelCapacity);
                                generatorAnchor = cell;
                                powerAnchors.Add(cell);
                            }
                            break;
                        }
                        case 'B':
                            PlaceBuilding(ThingDef.Named("Bed"), cell, ThingDefOf.WoodLog);
                            break;
                        case 'T':
                            PlaceBuilding(ThingDef.Named("Table2x2c"), cell, ThingDefOf.WoodLog);
                            break;
                        case 'h':
                            PlaceBuilding(ThingDef.Named("Stool"), cell, ThingDefOf.WoodLog);
                            break;
                        case 'C':
                            coreCells.Add(cell);
                            break;
                        case 'S':
                            lootCells.Add(cell);
                            break;
                    }
                }
            }
        }

        Building PlaceBuilding(ThingDef def, IntVec3 cell, ThingDef stuff = null)
        {
            if (def == null)
                return null;
            var building = (Building)ThingMaker.MakeThing(def, stuff);
            if (kingdom != null && def.CanHaveFaction)
                building.SetFactionDirect(kingdom);
            GenSpawn.Spawn(building, cell, map, Rot4.North);
            return building;
        }

        void LayConduitLine(IntVec3 from, IntVec3 to)
        {
            ThingDef conduitDef = ThingDefOf.PowerConduit;
            if (conduitDef == null)
                return;

            IntVec3 cur = from;
            PlaceConduit(cur, conduitDef);
            while (cur.x != to.x)
            {
                cur.x += cur.x < to.x ? 1 : -1;
                PlaceConduit(cur, conduitDef);
            }
            while (cur.z != to.z)
            {
                cur.z += cur.z < to.z ? 1 : -1;
                PlaceConduit(cur, conduitDef);
            }
        }

        void PlaceConduit(IntVec3 cell, ThingDef conduitDef)
        {
            if (!cell.InBounds(map))
                return;

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].def == conduitDef)
                    return;
            }

            var conduit = (Building)ThingMaker.MakeThing(conduitDef);
            if (kingdom != null && conduitDef.CanHaveFaction)
                conduit.SetFactionDirect(kingdom);
            GenSpawn.Spawn(conduit, cell, map, Rot4.North);
        }
    }

    private static void EnsureDefenderArmed(Pawn pawn)
    {
        if (pawn?.equipment == null || pawn.equipment.Primary != null)
            return;

        ThingDef weaponDef = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_BoltActionRifle")
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_LongSword");
        if (weaponDef == null)
            return;

        ThingDef stuff = weaponDef.MadeFromStuff ? ThingDefOf.Steel : null;
        if (ThingMaker.MakeThing(weaponDef, stuff) is ThingWithComps weapon)
            pawn.equipment.AddEquipment(weapon);
    }

    private static void SpawnPlaceholderLoot(Map map, List<IntVec3> lootCells)
    {
        if (lootCells == null || lootCells.Count == 0)
            return;

        var lootEntries = new (ThingDef def, int count)[]
        {
            (LastAutumnDefs.LastAutumn_PrefabricatedMaterial ?? ThingDefOf.Steel, 150),
            (ThingDefOf.ComponentSpacer, 6),
            (ThingDefOf.ComponentIndustrial, 20),
            (LastAutumnDefs.LastAutumn_Coal ?? ThingDefOf.Steel, 150),
            (ThingDefOf.Steel, 250),
            (ThingDefOf.Gold, 40),
            (ThingDefOf.MealSurvivalPack, 30),
            (ThingDefOf.MedicineIndustrial, 15)
        };

        for (int i = 0; i < lootEntries.Length && i < lootCells.Count; i++)
        {
            ThingDef def = lootEntries[i].def;
            int remaining = lootEntries[i].count;
            if (def == null || remaining <= 0)
                continue;

            int stackLimit = def.stackLimit > 0 ? def.stackLimit : 1;
            while (remaining > 0)
            {
                int batch = remaining > stackLimit ? stackLimit : remaining;
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = batch;
                GenPlace.TryPlaceThing(thing, lootCells[i], map, ThingPlaceMode.Near);
                remaining -= batch;
            }
        }
    }
}
