using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class MapComponent_WhiteoutVisuals
{
    // One linear texel per cell. Rebuild only when wind blockers change.
    private Texture2D windField;
    private Color32[] flow;
    private bool[] solid;
    private int nextWindScan;
    private readonly List<Building_Door> doors = new();
    private readonly HashSet<Building_Door> openDoors = new();

    internal Texture2D WindField
    {
        get
        {
            RefreshWind();
            return windField;
        }
    }

    private bool windBuildingsDirty = true;

    private void InvalidateWindBuildings(Building building)
    {
        if (building is Building_Door || building.def.Fillage == FillCategory.Full)
            windBuildingsDirty = true;
    }

    private void StopTrackingWind()
    {
        if (watchingWindBuildings)
        {
            map.events.BuildingSpawned -= InvalidateWindBuildings;
            map.events.BuildingDespawned -= InvalidateWindBuildings;
            watchingWindBuildings = false;
        }
        windBuildingsDirty = true;
        doors.Clear();
        openDoors.Clear();
        nextWindScan = 0;
    }

    private bool watchingWindBuildings;

    private void RefreshWind()
    {
        int tick = Find.TickManager.TicksGame;
        if (windField != null && tick < nextWindScan)
            return;
        nextWindScan = tick + 30;
        int w = map.Size.x, h = map.Size.z;
        bool changed = windField == null;
        if (changed)
        {
            solid = new bool[w * h];
            flow = new Color32[w * h];
            windField = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        if (!watchingWindBuildings)
        {
            map.events.BuildingSpawned += InvalidateWindBuildings;
            map.events.BuildingDespawned += InvalidateWindBuildings;
            watchingWindBuildings = true;
        }

        if (windBuildingsDirty || changed)
        {
            doors.Clear();
            for (int i = 0; i < solid.Length; i++)
            {
                Building b = map.edificeGrid[i];
                bool blocks = b != null && b.def.Fillage == FillCategory.Full;
                if (b is Building_Door door)
                {
                    if (door.Position.z * w + door.Position.x == i)
                        doors.Add(door);
                    blocks = !door.Open;
                }
                changed |= blocks != solid[i];
                solid[i] = blocks;
            }
            openDoors.RemoveWhere(d => !d.Spawned || d.Map != map);
            windBuildingsDirty = false;
        }
        else
        {
            // Moving doors change shelter without spawning or despawning a building.
            foreach (Building_Door door in doors)
            {
                bool blocks = !door.Open;
                if (solid[door.Position.z * w + door.Position.x] == blocks)
                    continue;
                foreach (IntVec3 cell in door.OccupiedRect())
                    solid[cell.z * w + cell.x] = blocks;
                changed = true;
            }
        }
        if (!changed)
            return;

        // Advect shelter west and slightly south. Narrow wakes diffuse faster than broad ones.
        for (int x = w - 1; x >= 0; x--)
        for (int i = x; i < solid.Length; i += w)
        {
            int wake = 0;
            if (x + 1 < w)
            {
                int east = i + 1;
                // A one-cell corridor channels the wind instead of sheltering it.
                bool channel = i >= w && i + w < solid.Length && solid[i - w] && solid[i + w];
                wake = channel
                    ? flow[east].r - 35
                    : (6 * flow[east].r + 3 * Shelter(east + w) + Shelter(east - w)) / 10 - 17;
            }
            flow[i] = new Color32(solid[i] ? (byte)255 : (byte)Mathf.Max(0, wake), 128, 0, 255);
        }

        // B = windward pressure, A = channel between walls.
        for (int i = 0; i < solid.Length; i++)
        {
            flow[i].a = 0;
            if (solid[i])
                continue;
            int north = Shelter(i + w) + Shelter(i + 2 * w) / 2;
            int south = Shelter(i - w) + Shelter(i - 2 * w) / 2;
            int pressure = 0;
            for (int d = 1; d <= 3 && d <= i % w; d++)
                if (solid[i - d])
                {
                    pressure = 330 - 80 * d;
                    break;
                }
            flow[i].b = (byte)pressure;
            flow[i].a = (byte)Mathf.Min(255, Mathf.Min(north, south));
        }

        // G drives animated curl. A shelter gradient alone also occurs along an
        // entire straight wall, so seed it only at exposed ends and convex corners.
        for (int i = 0; i < solid.Length; i++)
        {
            if (!solid[i])
                continue;
            int x = i % w;
            bool westOpen = x > 0 && !solid[i - 1];
            bool eastOpen = x + 1 < w && !solid[i + 1];
            if (!westOpen && !eastOpen)
                continue;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int side = i + sign * w;
                if ((uint)side >= (uint)solid.Length || solid[side])
                    continue;
                if (!(westOpen && !solid[side - 1]) && !(eastOpen && !solid[side + 1]))
                    continue;
                for (int distance = 1; distance <= 2; distance++)
                {
                    int row = i + sign * distance * w;
                    if ((uint)row >= (uint)solid.Length || solid[row])
                        break;
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        if ((uint)(x + dx) >= (uint)w || solid[row + dx])
                            continue;
                        int strength = (distance == 1 ? 104 : 54) / (1 + Mathf.Abs(dx));
                        ref Color32 cell = ref flow[row + dx];
                        cell.g = (byte)Mathf.Clamp(cell.g + sign * strength, 1, 255);
                    }
                }
            }
        }
        windField.SetPixels32(flow);
        windField.Apply(false);
    }

    private int Shelter(int i) => (uint)i < (uint)flow.Length ? flow[i].r : 0;

    private void SpawnDoorSnow(CellRect view, int tick, float strength)
    {
        FleckDef def = LastAutumnDefs.LastAutumn_Fleck_DoorSnow;
        if (def == null)
            return;
        foreach (Building_Door door in doors)
        {
            if (!door.Spawned || !door.Open)
            {
                openDoors.Remove(door);
                continue;
            }
            bool burst = openDoors.Add(door);
            if (!view.Contains(door.Position) || (!burst && tick % 12 != 0))
                continue;
            IntVec3 axis = door.Rotation.FacingCell;
            foreach (IntVec3 threshold in door.OccupiedRect())
            {
                IntVec3 inside = threshold + axis, outside = threshold - axis;
                if (!inside.InBounds(map) || !outside.InBounds(map))
                    continue;
                if (IsCellExposedOutdoors(inside))
                    (inside, outside) = (outside, inside);
                Room room = inside.GetRoom(map);
                if (room == null || room.UsesOutdoorTemperature || inside.Fogged(map) ||
                    !inside.Roofed(map) || !inside.Walkable(map) || !outside.Walkable(map) ||
                    !IsCellExposedOutdoors(outside) || !IsCellBehindSnowWall(outside))
                    continue;

                IntVec3 dir = inside - threshold;
                int depth = 1;
                while (depth < 4)
                {
                    IntVec3 next = inside + dir * depth;
                    if (!next.InBounds(map) || !next.Walkable(map) || next.GetRoom(map) != room)
                        break;
                    depth++;
                }
                float angle = dir.ToVector3().AngleFlat();
                float force = (0.75f - 0.28f * dir.x - 0.06f * dir.z) * (0.75f + currentGust * 0.5f);
                for (int n = 0; n < (burst ? 8 : 1); n++)
                {
                    // A broad, slower cloud fills the threshold behind the faster jets.
                    bool cloud = burst && n % 3 == 0;
                    var data = FleckMaker.GetDataStatic(threshold.ToVector3Shifted() + dir.ToVector3() * 0.55f,
                        map, def, cloud ? Rand.Range(1.35f, 1.65f) : Rand.Range(0.95f, 1.35f));
                    data.velocityAngle = angle + Rand.Range(-14f, 14f);
                    data.rotation = angle - 90f;
                    data.rotationRate = Rand.Range(-12f, 12f);
                    float speed = cloud ? Rand.Range(1.1f, 2.1f) : Rand.Range(2.6f, 4.6f);
                    data.velocitySpeed = Mathf.Min(depth * 0.85f, speed * force);
                    data.instanceColor = new Color(0.80f, 0.92f, 1f, Mathf.Clamp01(strength * force * (burst ? 0.80f : 0.68f)));
                    map.flecks.CreateFleck(data);
                }
            }
        }
    }
}
