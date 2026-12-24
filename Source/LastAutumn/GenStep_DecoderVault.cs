using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class GenStep_DecoderVault : GenStep
{
    public override int SeedPart => 14300;

    public override void Generate(Map map, GenStepParams parms)
    {
        CellRect footprint = FixedPrefabUtility.SpawnFixedPrefab(
            map, LastAutumnDefs.LastAutumn_DecoderVaultPrefab, map.Center, Rot4.North,
            autoRoofEnclosedRooms: false, clearMargin: 4, onSpawned: ActivateDefenses);
        if (footprint.IsEmpty)
        {
            Log.Error("[Last Autumn] Missing decoder vault prefab.");
            return;
        }

        // The whole rectangular bunker is underground, including the outer walls.
        foreach (IntVec3 cell in footprint)
            map.roofGrid.SetRoof(cell, RoofDefOf.RoofRockThick);

        IntVec3 archive = new IntVec3(footprint.CenterCell.x, 0, footprint.maxZ - 4);
        SpawnVaultLoot(map, archive);
        IntVec3 approach = new IntVec3(footprint.CenterCell.x, 0, footprint.minZ - 3);
        FixedPrefabUtility.EnsureSolidGround(map, new CellRect(approach.x - 1, approach.z - 1, 3, 4));
        MapGenerator.PlayerStartSpot = approach;
        map.GetComponent<MapComponent_DecoderVault>()?.MarkAsVaultMap();
    }

    private static void ActivateDefenses(Thing thing)
    {
        // Leave the interior doors factionless so explorers can open them normally.
        if (thing is Building_TurretGun or Building_Trap)
        {
            thing.SetFaction(Faction.OfAncientsHostile);
            thing.TryGetComp<CompCanBeDormant>()?.WakeUp();
        }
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

        if (ThingDefOf.ComponentSpacer != null)
        {
            Thing spacers = ThingMaker.MakeThing(ThingDefOf.ComponentSpacer);
            spacers.stackCount = 2;
            GenPlace.TryPlaceThing(spacers, lootCell, map, ThingPlaceMode.Near);
        }
    }
}
