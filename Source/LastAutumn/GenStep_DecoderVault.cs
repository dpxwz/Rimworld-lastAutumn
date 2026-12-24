using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_DecoderVault : GenStep
{
    internal const int PlaceholderInitialGuardCount = 0;
    internal const int PlaceholderBonusSpacerCount = 2;

    public override int SeedPart => 14300;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        PrefabDef prefab = LastAutumnDefs.LastAutumn_DecoderVaultPlaceholderPrefab
            ?? DefDatabase<PrefabDef>.GetNamedSilentFail("LastAutumn_DecoderVaultPlaceholderPrefab");

        Building_VaultDoor door = null;
        Building_VaultAuthTerminal terminal = null;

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
                if (thing is Building_VaultDoor d)
                    door = d;
                else if (thing is Building_VaultAuthTerminal t)
                    terminal = t;
            });

        IntVec3 roomCenter = footprint.IsEmpty
            ? center
            : new IntVec3(footprint.minX + 7, 0, footprint.minZ + 7);

        if (door != null)
            door.SetInnerRoomCell(door.Position + IntVec3.North);

        if (terminal != null && door != null)
            terminal.BindDoor(door);

        SpawnVaultLoot(map, roomCenter);

        IntVec3 startSpot = footprint.IsEmpty
            ? center + new IntVec3(0, 0, -10)
            : new IntVec3(center.x, 0, footprint.minZ - 3);
        if (startSpot.InBounds(map) && startSpot.Standable(map))
            MapGenerator.PlayerStartSpot = startSpot;
        else
        {
            IntVec3 near = CellFinder.StandableCellNear(startSpot.ClampInsideMap(map), map, 6f);
            if (near.IsValid && near.InBounds(map))
                MapGenerator.PlayerStartSpot = near;
        }

        MapComponent_DecoderVault comp = map.GetComponent<MapComponent_DecoderVault>();
        comp?.MarkAsVaultMap();

        int initialGuards = PlaceholderInitialGuardCount;
        if (initialGuards > 0)
            SpawnInitialPlaceholderGuards(map, startSpot, comp);
    }

    private static void SpawnVaultLoot(Map map, IntVec3 roomCenter)
    {
        IntVec3 lootCell = roomCenter.InBounds(map) && roomCenter.Standable(map)
            ? roomCenter
            : CellFinder.StandableCellNear(roomCenter.ClampInsideMap(map), map, 4f);

        ThingDef techprintDef = ModsConfig.RoyaltyActive
            ? LastAutumnDefs.ResolveEnergyTowerDecoderTechprintDef()
            : null;

        if (techprintDef != null)
        {
            Thing techprint = ThingMaker.MakeThing(techprintDef);
            GenPlace.TryPlaceThing(techprint, lootCell, map, ThingPlaceMode.Near);
        }
        else
        {
            ThingDef fallbackDecoder = EnergyTowerRemoteLockoutUtility.ResolveDecoderDef();
            if (fallbackDecoder != null)
            {
                Thing decoder = ThingMaker.MakeThing(fallbackDecoder);
                GenPlace.TryPlaceThing(decoder, lootCell, map, ThingPlaceMode.Near);
                Log.Message("[Last Autumn] Royalty inactive or decoder techprint unavailable; spawned fallback LastAutumn_EnergyTowerDecoder in protocol vault.");
            }
        }

        if (PlaceholderBonusSpacerCount > 0 && ThingDefOf.ComponentSpacer != null)
        {
            Thing spacers = ThingMaker.MakeThing(ThingDefOf.ComponentSpacer);
            spacers.stackCount = PlaceholderBonusSpacerCount;
            GenPlace.TryPlaceThing(spacers, lootCell, map, ThingPlaceMode.Near);
        }
    }

    private static void SpawnInitialPlaceholderGuards(Map map, IntVec3 anchor, MapComponent_DecoderVault comp)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
            return;

        PawnKindDef guardKind = LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
        if (guardKind == null)
            return;

        var guards = new List<Pawn>(PlaceholderInitialGuardCount);
        for (int i = 0; i < PlaceholderInitialGuardCount; i++)
        {
            var req = new PawnGenerationRequest(
                kind: guardKind,
                faction: kingdom,
                context: PawnGenerationContext.NonPlayer,
                tile: map.Tile,
                forceGenerateNewPawn: true,
                allowDead: false,
                allowDowned: false,
                canGeneratePawnRelations: false,
                mustBeCapableOfViolence: true,
                colonistRelationChanceFactor: 0f);
            Pawn guard = PawnGenerator.GeneratePawn(req);
            IntVec3 cell = CellFinder.StandableCellNear(anchor, map, 10f);
            if (cell.IsValid && cell.InBounds(map))
            {
                GenSpawn.Spawn(guard, cell, map, Rot4.South);
                guards.Add(guard);
            }
        }

        if (guards.Count > 0)
        {
            comp?.RegisterAlertGuards(guards);
            LordMaker.MakeNewLord(
                kingdom,
                new LordJob_DefendPoint(anchor, wanderRadius: 6f, defendRadius: 12f),
                map,
                guards);
        }
    }
}
