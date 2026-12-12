using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_Project141Ruins : GenStep
{
    private const int PlaceholderBodyguardRegularCount = 4;
    private const int PlaceholderBodyguardEliteCount = 1;
    private const float PlaceholderThreeWayThreatFactor = 0.85f;
    private const float PlaceholderThreeWayMinPoints = 500f;
    private const float PlaceholderThreeWayMaxPoints = 1500f;

    public override int SeedPart => 141;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        PrefabDef prefab = LastAutumnDefs.LastAutumn_Project141RuinsPrefab;
        Building_DamagedEnergyTower damagedTower = null;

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
                if (thing is Building_DamagedEnergyTower tower)
                    damagedTower = tower;
            });

        if (damagedTower == null && LastAutumnDefs.LastAutumn_DamagedEnergyTower != null)
            damagedTower = GenSpawn.Spawn(LastAutumnDefs.LastAutumn_DamagedEnergyTower, center, map) as Building_DamagedEnergyTower;

        if (damagedTower != null)
            damagedTower.extractionDisabled = true;

        IntVec3 startSpot = footprint.IsEmpty
            ? center + new IntVec3(0, 0, -19)
            : new IntVec3(center.x, 0, footprint.minZ - 2);
        if (startSpot.InBounds(map) && startSpot.Standable(map))
            MapGenerator.PlayerStartSpot = startSpot;

        var site = map.Parent as Site_Project141;
        QuestPart_Project141Recovery questPart = site?.FindQuestPart();
        SnakeInTheNestVariant variant = site?.variant ?? questPart?.variant ?? SnakeInTheNestVariant.KingdomArrestRebelsHostile;

        MapComponent_Project141 mapComp = map.GetComponent<MapComponent_Project141>();
        if (mapComp != null)
            mapComp.InitializeForSite(site, questPart, variant, center);

        switch (variant)
        {
            case SnakeInTheNestVariant.KingdomArrestRebelsHostile:
                SpawnArrestScenario(map, center, questPart, mapComp, useLocalHostility: false);
                break;

            case SnakeInTheNestVariant.KingdomArrestRebelsFriendly:
                SpawnArrestScenario(map, center, questPart, mapComp, useLocalHostility: true);
                break;

            case SnakeInTheNestVariant.RebelExtraction:
                SpawnRebelExtractionScenario(map, center, questPart, mapComp);
                break;

            case SnakeInTheNestVariant.ThreeWayIntercept:
                SpawnThreeWayScenario(map, center, questPart, mapComp);
                break;
        }
    }

    private static void SpawnArrestScenario(
        Map map,
        IntVec3 center,
        QuestPart_Project141Recovery questPart,
        MapComponent_Project141 mapComp,
        bool useLocalHostility)
    {
        Faction rebels = questPart?.rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        if (rebels == null)
            return;

        Pawn engineer = SpawnEngineer(map, center, rebels);
        var bodyguards = new List<Pawn>(PlaceholderBodyguardRegularCount + PlaceholderBodyguardEliteCount);

        PawnKindDef regularKind = LastAutumnDefs.RatkinRebel ?? LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
        PawnKindDef eliteKind = LastAutumnDefs.RatkinRebelElite ?? regularKind;

        for (int i = 0; i < PlaceholderBodyguardRegularCount; i++)
        {
            Pawn guard = SpawnGuard(map, center, rebels, regularKind, 5, 13);
            if (guard != null)
                bodyguards.Add(guard);
        }

        for (int i = 0; i < PlaceholderBodyguardEliteCount; i++)
        {
            Pawn elite = SpawnGuard(map, center, rebels, eliteKind, 4, 10);
            if (elite != null)
                bodyguards.Add(elite);
        }

        var defenders = new List<Pawn>();
        if (engineer != null)
            defenders.Add(engineer);
        defenders.AddRange(bodyguards);

        if (defenders.Count > 0)
            LordMaker.MakeNewLord(rebels, new LordJob_Project141Defenders(center), map, defenders);

        questPart?.RegisterSiteContents(engineer, bodyguards, null, null);
        mapComp?.RegisterInitialDefenders(engineer, bodyguards, useLocalHostility);
    }

    private static void SpawnRebelExtractionScenario(
        Map map,
        IntVec3 center,
        QuestPart_Project141Recovery questPart,
        MapComponent_Project141 mapComp)
    {
        Faction rebels = questPart?.rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        if (rebels == null)
            return;

        Pawn engineer = SpawnEngineer(map, center, rebels);
        if (engineer != null)
            LordMaker.MakeNewLord(rebels, new LordJob_Project141WaitingEngineer(engineer.Position), map, new[] { engineer });

        questPart?.RegisterSiteContents(engineer, null, null, null);
        mapComp?.RegisterWaitingEngineer(engineer);
    }

    private static void SpawnThreeWayScenario(
        Map map,
        IntVec3 center,
        QuestPart_Project141Recovery questPart,
        MapComponent_Project141 mapComp)
    {
        Faction kingdom = questPart?.kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = questPart?.rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        if (kingdom == null || rebels == null)
            return;

        PermanentEnemyFactions.EnforceHostileRelation(kingdom, rebels);

        Pawn engineer = SpawnEngineer(map, center, rebels);
        Thing blueprint = null;
        Thing core = null;
        if (engineer != null)
        {
            ThingDef blueprintDef = LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerBlueprintCore");
            if (blueprintDef != null)
            {
                blueprint = ThingMaker.MakeThing(blueprintDef);
                if (!engineer.inventory.innerContainer.TryAdd(blueprint, canMergeWithExistingStacks: false))
                    GenPlace.TryPlaceThing(blueprint, engineer.Position, map, ThingPlaceMode.Near);
            }

            ThingDef coreDef = LastAutumnDefs.LastAutumn_EnergyTowerCore
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerCore");
            if (coreDef != null)
            {
                core = ThingMaker.MakeThing(coreDef);
                if (!engineer.inventory.innerContainer.TryAdd(core, canMergeWithExistingStacks: false))
                    GenPlace.TryPlaceThing(core, engineer.Position, map, ThingPlaceMode.Near);
            }
        }

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        float basePoints = home != null ? StorytellerUtility.DefaultThreatPointsNow(home) : 800f;
        float combatPoints = Mathf.Clamp(basePoints * PlaceholderThreeWayThreatFactor, PlaceholderThreeWayMinPoints, PlaceholderThreeWayMaxPoints);

        IntVec3 kingdomEntry = FindEdgeEntryCell(map, preferWestOrNorth: true);
        IntVec3 rebelEntry = FindEdgeEntryCell(map, preferWestOrNorth: false);

        List<Pawn> kingdomForce = Project141Utility.SpawnCombatGroupAtEdge(
            map, kingdom, combatPoints, kingdomEntry, minCount: 5, maxCount: 10);
        List<Pawn> rebelForce = Project141Utility.SpawnCombatGroupAtEdge(
            map, rebels, combatPoints, rebelEntry, minCount: 5, maxCount: 10);

        if (engineer != null && !rebelForce.Contains(engineer))
            rebelForce.Add(engineer);

        if (kingdomForce.Count > 0)
        {
            LordMaker.MakeNewLord(
                kingdom,
                new LordJob_Project141ThreeWayBattle(kingdom, rebels, center),
                map,
                kingdomForce);
        }

        if (rebelForce.Count > 0)
        {
            LordMaker.MakeNewLord(
                rebels,
                new LordJob_Project141ThreeWayBattle(rebels, kingdom, center),
                map,
                rebelForce);
        }

        questPart?.RegisterSiteContents(engineer, rebelForce, blueprint, core);
        mapComp?.RegisterThreeWayForces(engineer, kingdomForce, rebelForce, blueprint, core);
    }

    private static Pawn SpawnEngineer(Map map, IntVec3 center, Faction faction)
    {
        PawnKindDef engineerKind = LastAutumnDefs.LastAutumn_DefectingEngineer
            ?? LastAutumnDefs.LastAutumn_SnowpiercerEngineer
            ?? LastAutumnDefs.RatkinColonist;

        PawnGenerationRequest req = new PawnGenerationRequest(
            kind: engineerKind,
            faction: faction,
            context: PawnGenerationContext.NonPlayer,
            tile: map.Tile,
            forceGenerateNewPawn: true,
            allowDead: false,
            allowDowned: false,
            canGeneratePawnRelations: false,
            mustBeCapableOfViolence: false,
            colonistRelationChanceFactor: 0f,
            allowFood: true,
            allowAddictions: false);

        Pawn engineer = PawnGenerator.GeneratePawn(req);
        // Strip weapons so the engineer behaves clearly as a high-value non-combatant target.
        engineer.equipment?.DestroyAllEquipment();

        IntVec3 spawnCell = FindRuinsStandableSpot(map, center, 5, 11);
        return (Pawn)GenSpawn.Spawn(engineer, spawnCell, map, Rot4.South);
    }

    private static Pawn SpawnGuard(Map map, IntVec3 center, Faction faction, PawnKindDef kind, int minRadius, int maxRadius)
    {
        PawnGenerationRequest req = new PawnGenerationRequest(
            kind: kind,
            faction: faction,
            context: PawnGenerationContext.NonPlayer,
            tile: map.Tile,
            forceGenerateNewPawn: true,
            allowDead: false,
            allowDowned: false,
            canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true,
            colonistRelationChanceFactor: 0f);

        Pawn guard = PawnGenerator.GeneratePawn(req);
        IntVec3 spawnCell = FindRuinsStandableSpot(map, center, minRadius, maxRadius);
        return (Pawn)GenSpawn.Spawn(guard, spawnCell, map, Rot4.Random);
    }

    private static IntVec3 FindRuinsStandableSpot(Map map, IntVec3 center, int minRadius, int maxRadius)
    {
        if (CellFinder.TryFindRandomCellNear(
                center,
                map,
                maxRadius,
                c => c.InBounds(map) &&
                     c.Standable(map) &&
                     !c.Fogged(map) &&
                     c.GetFirstPawn(map) == null &&
                     c.DistanceTo(center) >= minRadius,
                out IntVec3 result))
        {
            return result;
        }

        if (CellFinder.TryFindRandomCellNear(
                center,
                map,
                maxRadius + 6,
                c => c.InBounds(map) && c.Standable(map) && c.GetFirstPawn(map) == null,
                out result))
        {
            return result;
        }

        return CellFinder.StandableCellNear(center, map, 14f);
    }

    private static IntVec3 FindEdgeEntryCell(Map map, bool preferWestOrNorth)
    {
        bool Validator(IntVec3 c)
        {
            if (!c.InBounds(map) || !c.Standable(map) || c.Fogged(map))
                return false;

            if (preferWestOrNorth)
                return c.x <= 2 || c.z >= map.Size.z - 3;

            return c.x >= map.Size.x - 3 || c.z <= 2;
        }

        if (RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 cell, map, CellFinder.EdgeRoadChance_Hostile, extraValidator: Validator))
            return cell;

        if (RCellFinder.TryFindRandomPawnEntryCell(out cell, map, CellFinder.EdgeRoadChance_Hostile))
            return cell;

        return CellFinder.RandomEdgeCell(map);
    }
}
