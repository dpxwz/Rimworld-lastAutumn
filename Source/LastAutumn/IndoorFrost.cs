using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

// Visual state belongs to cells so splitting or merging a room preserves the ice.
public sealed class MapComponent_IndoorFrost : MapComponent
{
    internal const int Full = 6000;
    private static readonly int[] Targets = { 0, 1200, 2700, 4500, Full };
    private readonly ushort[] amount;
    private readonly ushort[] target;
    private readonly List<IntVec3> active = new();
    internal readonly HashSet<Building_Radiator> Radiators = new();
    internal readonly bool[,] Changed;
    internal readonly bool[,] WallsChanged;
    internal readonly int[,] FrozenCells;
    internal int Amount(IntVec3 c) => amount[map.cellIndices.CellToIndex(c)];

    public MapComponent_IndoorFrost(Map map) : base(map)
    {
        amount = new ushort[map.cellIndices.NumGridCells];
        target = new ushort[amount.Length];
        Changed = new bool[map.Size.x / Section.Size + 1, map.Size.z / Section.Size + 1];
        WallsChanged = new bool[Changed.GetLength(0), Changed.GetLength(1)];
        FrozenCells = new int[Changed.GetLength(0), Changed.GetLength(1)];
    }

    public override void ExposeData()
    {
        base.ExposeData();
        MapExposeUtility.ExposeUshort(map, c => (ushort)Amount(c), (c, value) =>
        {
            if (value == 0) return;
            amount[map.cellIndices.CellToIndex(c)] = value;
            active.Add(c);
            FrozenCells[c.x / Section.Size, c.z / Section.Size]++;
            MarkChanged(c);
        }, "indoorFrost");
    }

    private static bool Indoor(Room room) =>
        room != null && !room.IsDoorway && !room.UsesOutdoorTemperature && room.ProperRoom;

    public override void MapComponentTick()
    {
        // 40 steps to freeze, 60 to thaw (2 and 3 game hours).
        if ((GenTicks.TicksGame + map.uniqueID) % 125 != 0) return;

        var rooms = map.regionGrid.AllRooms;
        for (int r = 0; r < rooms.Count; r++)
        {
            Room room = rooms[r];
            if (!Indoor(room)) continue;
            int goal = Targets[Freezing.Tier(room.Temperature)];
            if (goal == 0) continue;
            foreach (IntVec3 c in room.Cells)
            {
                if (!c.Roofed(map) || c.Fogged(map)) continue;
                int i = map.cellIndices.CellToIndex(c);
                if (amount[i] == 0 && target[i] == 0)
                {
                    active.Add(c);
                    FrozenCells[c.x / Section.Size, c.z / Section.Size]++;
                }
                target[i] = (ushort)goal;
            }
        }

        if (active.Count == 0) return;
        foreach (var radiator in Radiators)
            if (radiator.IsActivelyHeating) ApplyHeat(radiator);

        for (int n = active.Count - 1; n >= 0; n--)
        {
            IntVec3 c = active[n];
            int i = map.cellIndices.CellToIndex(c);
            int goal = target[i];
            target[i] = 0;
            int old = amount[i];
            int thaw = goal == 1 ? 300 : 100;
            int next = old < goal ? Mathf.Min(goal, old + 150) : Mathf.Max(goal, old - thaw);
            // Remove the overlay immediately when the cell stops being indoor floor.
            if (goal == 0 && (!c.Roofed(map) || !Indoor(c.GetRoom(map)))) next = 0;
            if (next != old)
            {
                amount[i] = (ushort)next;
                MarkChanged(c);
            }
            if (next == 0)
            {
                FrozenCells[c.x / Section.Size, c.z / Section.Size]--;
                active[n] = active[active.Count - 1];
                active.RemoveAt(active.Count - 1);
            }
        }
    }

    private void ApplyHeat(Building_Radiator radiator)
    {
        Room room = radiator.Position.GetRoom(map);
        Vector3 center = radiator.TrueCenter();
        CellRect area = radiator.OccupiedRect().ExpandedBy(3);
        area.ClipInsideMap(map);
        foreach (IntVec3 c in area)
        {
            int i = map.cellIndices.CellToIndex(c);
            if (target[i] == 0 || c.GetRoom(map) != room) continue;
            float distance = (c.ToVector3Shifted() - center).magnitude;
            // Overlapping heaters share the strongest falloff. A one-unit floor
            // keeps the clear core in the active set without visible ice.
            int cap = Mathf.RoundToInt(Full * Mathf.InverseLerp(1.25f, 2.8f, distance));
            target[i] = (ushort)Mathf.Min(target[i], Mathf.Max(1, cap));
        }
    }

    private void MarkChanged(IntVec3 c)
    {
        // Adjacent tiles share corner samples, including across section boundaries.
        for (int x = Mathf.Max(0, c.x - 1) / Section.Size; x <= (c.x + 1) / Section.Size; x++)
            for (int z = Mathf.Max(0, c.z - 1) / Section.Size; z <= (c.z + 1) / Section.Size; z++)
                Changed[x, z] = true;
    }
}
