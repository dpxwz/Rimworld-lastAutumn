using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal static class FixedPrefabUtility
{
    private readonly struct PendingSpawn(PrefabThingData data, IntVec3 cell, Rot4 rot)
    {
        public readonly PrefabThingData Data = data;
        public readonly IntVec3 Cell = cell;
        public readonly Rot4 Rot = rot;
    }

    internal static CellRect SpawnFixedPrefab(
        Map map,
        PrefabDef prefab,
        IntVec3 center,
        Rot4? rotation = null,
        Faction faction = null,
        bool autoRoofEnclosedRooms = true,
        int clearMargin = 2,
        int usedRectMargin = 4,
        Func<PrefabThingData, IntVec3, Rot4, bool> shouldSpawn = null,
        Action<Thing> onSpawned = null)
    {
        if (map == null || prefab == null)
            return CellRect.Empty;

        Rot4 rot = PrefabUtility.ValidateRotation(prefab, rotation ?? Rot4.North);
        CellRect footprint = GenAdj.OccupiedRect(center, rot, prefab.size);
        IntVec3 root = PrefabUtility.GetRoot(prefab, center, rot);

        ClearArea(map, footprint.ExpandedBy(clearMargin));
        ClearCardinalApproaches(map, footprint, clearMargin, approachLength: 6);
        EnsureSolidGround(map, footprint);
        ApplyTerrain(map, prefab, root, rot);
        SpawnThingsInOrder(map, prefab, center, rot, faction, shouldSpawn, onSpawned);

        if (autoRoofEnclosedRooms)
            ApplyEnclosedRoomRoofs(map, footprint);

        MapGenerator.UsedRects.Add(footprint.ExpandedBy(usedRectMargin).ClipInsideMap(map));
        return footprint;
    }

    internal static void ClearArea(Map map, CellRect rect)
    {
        CellRect clipped = rect.ClipInsideMap(map);
        var toDestroy = new List<Thing>();
        foreach (IntVec3 cell in clipped)
        {
            map.roofGrid.SetRoof(cell, null);
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing != null && !thing.Destroyed && thing.def.destroyable && thing is not Pawn)
                    toDestroy.Add(thing);
            }
        }

        for (int i = 0; i < toDestroy.Count; i++)
        {
            if (!toDestroy[i].Destroyed)
                toDestroy[i].Destroy(DestroyMode.Vanish);
        }
    }

    private static void ClearCardinalApproaches(Map map, CellRect footprint, int clearMargin, int approachLength)
    {
        int midX = (footprint.minX + footprint.maxX) / 2;
        int midZ = (footprint.minZ + footprint.maxZ) / 2;

        CellRect south = new CellRect(midX - 1, footprint.minZ - clearMargin - approachLength, 3, approachLength);
        CellRect north = new CellRect(midX - 1, footprint.maxZ + clearMargin + 1, 3, approachLength);
        CellRect west = new CellRect(footprint.minX - clearMargin - approachLength, midZ - 1, approachLength, 3);
        CellRect east = new CellRect(footprint.maxX + clearMargin + 1, midZ - 1, approachLength, 3);

        ClearNaturalRocks(map, south);
        ClearNaturalRocks(map, north);
        ClearNaturalRocks(map, west);
        ClearNaturalRocks(map, east);
    }

    private static void ClearNaturalRocks(Map map, CellRect rect)
    {
        CellRect clipped = rect.ClipInsideMap(map);
        foreach (IntVec3 cell in clipped)
        {
            Building edifice = cell.GetEdifice(map);
            if (edifice != null && edifice.def.building?.isNaturalRock == true && edifice.def.destroyable)
            {
                map.roofGrid.SetRoof(cell, null);
                edifice.Destroy(DestroyMode.Vanish);
            }

            TerrainDef terrain = cell.GetTerrain(map);
            if (terrain != null && (terrain.IsWater || terrain.passability == Traversability.Impassable))
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Gravel);
        }
    }

    internal static void EnsureSolidGround(Map map, CellRect footprint)
    {
        CellRect clipped = footprint.ClipInsideMap(map);
        foreach (IntVec3 cell in clipped)
        {
            TerrainDef terrain = cell.GetTerrain(map);
            if (terrain == null ||
                terrain.IsWater ||
                terrain.passability == Traversability.Impassable ||
                !terrain.affordances.Contains(TerrainAffordanceDefOf.Heavy))
            {
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Gravel);
            }
        }
    }

    private static void ApplyTerrain(Map map, PrefabDef prefab, IntVec3 root, Rot4 rot)
    {
        foreach ((PrefabTerrainData terrainData, IntVec3 local) in prefab.GetTerrain())
        {
            if (terrainData?.def == null || !Rand.Chance(terrainData.chance))
                continue;

            IntVec3 cell = root + PrefabUtility.GetAdjustedLocalPosition(local, rot);
            if (!cell.InBounds(map))
                continue;

            map.terrainGrid.SetTerrain(cell, terrainData.def);
            if (terrainData.color != null)
                map.terrainGrid.SetTerrainColor(cell, terrainData.color);
        }
    }

    internal static void SpawnThingsInOrder(
        Map map,
        PrefabDef prefab,
        IntVec3 center,
        Rot4 rot,
        Faction faction,
        Func<PrefabThingData, IntVec3, Rot4, bool> shouldSpawn,
        Action<Thing> onSpawned)
    {
        var edifices = new List<PendingSpawn>();
        var conduits = new List<PendingSpawn>();
        var attachments = new List<PendingSpawn>();
        var others = new List<PendingSpawn>();

        foreach ((PrefabThingData data, IntVec3 cell, Rot4 thingRot) in PrefabUtility.GetThings(prefab, center, rot))
        {
            if (data?.def == null || !cell.InBounds(map) || !Rand.Chance(data.chance))
                continue;

            ThingDef def = data.def.IsBlueprint ? data.def.entityDefToBuild as ThingDef : data.def;
            if (def == null)
                continue;

            Rot4 finalRot = def.rotatable ? thingRot : def.defaultPlacingRot;
            if (shouldSpawn != null && !shouldSpawn(data, cell, finalRot))
                continue;

            var pending = new PendingSpawn(data, cell, finalRot);
            if (def.building?.isAttachment == true)
                attachments.Add(pending);
            else if (def.category == ThingCategory.Building && !def.IsEdifice() && def.altitudeLayer == AltitudeLayer.Conduits)
                conduits.Add(pending);
            else if (def.category == ThingCategory.Building)
                edifices.Add(pending);
            else
                others.Add(pending);
        }

        // Edifices first, then conduits/pipes (so CanSpawnAt walkability checks never drop pipes under walls),
        // then wall attachments, then loose items/chunks/filth (so walls/doors never wipe filth on thresholds).
        SpawnBatch(map, edifices, faction, onSpawned);
        SpawnBatch(map, conduits, faction, onSpawned);
        SpawnBatch(map, attachments, faction, onSpawned);
        SpawnBatch(map, others, faction, onSpawned);
    }

    private static void SpawnBatch(Map map, List<PendingSpawn> batch, Faction faction, Action<Thing> onSpawned)
    {
        for (int i = 0; i < batch.Count; i++)
        {
            PendingSpawn item = batch[i];
            PrefabThingData data = item.Data;
            ThingDef def = data.def.IsBlueprint ? data.def.entityDefToBuild as ThingDef : data.def;
            if (def == null)
                continue;

            bool inBounds = true;
            foreach (IntVec3 occupied in GenAdj.OccupiedRect(item.Cell, item.Rot, def.Size))
            {
                if (!occupied.InBounds(map))
                {
                    inBounds = false;
                    break;
                }
            }
            if (!inBounds)
                continue;

            ThingDef stuff = data.stuff;
            if (def.MadeFromStuff && stuff == null)
                stuff = GenStuff.DefaultStuffFor(def);

            Thing thing = ThingMaker.MakeThing(def, stuff);
            if (faction != null && def.CanHaveFaction)
                thing.SetFactionDirect(faction);

            if (def.stackLimit > 1 && data.stackCountRange != IntRange.One)
                thing.stackCount = Mathf.Clamp(data.stackCountRange.RandomInRange, 1, def.stackLimit);

            if (def.useHitPoints && data.hp > 0)
                thing.HitPoints = Mathf.Clamp(data.hp, 1, thing.MaxHitPoints);

            if (data.colorDef != null && thing is Building building)
                building.ChangePaint(data.colorDef);
            else if (data.color != default && thing.TryGetComp(out CompColorable colorable))
                colorable.SetColor(data.color);

            if (data.quality.HasValue && thing.TryGetComp(out CompQuality quality))
                quality.SetQuality(data.quality.Value, ArtGenerationContext.Outsider);

            GenSpawn.Spawn(thing, item.Cell, map, item.Rot);
            onSpawned?.Invoke(thing);
        }
    }

    private static void ApplyEnclosedRoomRoofs(Map map, CellRect footprint)
    {
        CellRect clipped = footprint.ClipInsideMap(map);
        CellRect padded = clipped.ExpandedBy(1);

        var outside = new HashSet<IntVec3>();
        var queue = new Queue<IntVec3>();

        foreach (IntVec3 edge in padded.EdgeCells)
        {
            if (outside.Add(edge))
                queue.Enqueue(edge);
        }

        while (queue.Count > 0)
        {
            IntVec3 cur = queue.Dequeue();
            for (int i = 0; i < 4; i++)
            {
                IntVec3 next = cur + GenAdj.CardinalDirections[i];
                if (!padded.Contains(next) || outside.Contains(next))
                    continue;
                if (clipped.Contains(next) && IsRoomBoundary(map, next))
                    continue;

                outside.Add(next);
                queue.Enqueue(next);
            }
        }

        var enclosed = new HashSet<IntVec3>();
        foreach (IntVec3 cell in clipped)
        {
            if (!outside.Contains(cell) && !IsRoomBoundary(map, cell))
                enclosed.Add(cell);
        }

        foreach (IntVec3 cell in enclosed)
            map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);

        foreach (IntVec3 cell in clipped)
        {
            if (!IsRoomBoundary(map, cell))
                continue;

            for (int i = 0; i < 8; i++)
            {
                if (enclosed.Contains(cell + GenAdj.AdjacentCells[i]))
                {
                    map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                    break;
                }
            }
        }
    }

    private static bool IsRoomBoundary(Map map, IntVec3 cell)
    {
        Building edifice = cell.GetEdifice(map);
        if (edifice == null)
            return false;

        return edifice is Building_Door ||
               (edifice.def.holdsRoof && edifice.def.passability == Traversability.Impassable);
    }
}
