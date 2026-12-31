using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class Building_EnergyTower
{
    private const float RadialTarget = 21f;
    private const float MaxRadialEnergy = 9000f;
    private static readonly (int Radius, float Energy, Color Color)[] RadialBands =
    {
        (15, 6f, new Color(1f, .46f, .22f)),
        (25, 4f, new Color(1f, .72f, .3f)),
        (35, 3f, new Color(1f, .94f, .62f)),
        (45, 2f, new Color(.55f, .9f, 1f))
    };

    private bool radialEnabled;
    private float radialHeat;
    private float radialEnergy;
    private int radialRooms;
    private float pendingRadialSeconds;
    private int pendingRadialTick = -1;
    private HashSet<Room> radialSeen;
    private List<(Room Room, IntVec3 Cell, float Energy)> radialTargets;

    internal bool RadialHeating => radialEnabled && Distribution == "RadialArray";
    internal float RadialHeatRequest => RadialHeating ? EffectiveMaxHeatOutputPerSecond * .5f : 0f;

    private void ExposeRadialHeating()
    {
        Scribe_Values.Look(ref radialEnabled, "towerRadialEnabled");
        Scribe_Values.Look(ref radialHeat, "towerRadialHeat");
        Scribe_Values.Look(ref pendingRadialSeconds, "towerPendingRadialSeconds");
        Scribe_Values.Look(ref pendingRadialTick, "towerPendingRadialTick", -1);
        if (!RadialHeating)
            ResetRadialHeating();
    }

    private void ResetRadialHeating()
    {
        radialEnabled = false;
        radialHeat = radialEnergy = pendingRadialSeconds = 0f;
        radialRooms = 0;
        pendingRadialTick = -1;
    }

    // The network burns fuel every second, but rooms exchange heat every two.
    // Carry only the preceding paid second across the network's output reset.
    private void RunRadialHeating(float fraction)
    {
        if (!HeatingNetwork.IsRoomHeatingTick)
        {
            pendingRadialSeconds = fraction;
            pendingRadialTick = GenTicks.TicksGame;
            return;
        }
        float seconds = fraction;
        if (GenTicks.TicksGame - pendingRadialTick == GenTicks.TicksPerRealSecond)
            seconds += pendingRadialSeconds;
        pendingRadialSeconds = 0f;
        radialEnergy = 0f;
        radialRooms = 0;
        if (seconds <= 0f)
            return;

        Map map = Map;
        radialSeen ??= new HashSet<Room>();
        radialTargets ??= new List<(Room, IntVec3, float)>();
        // Markers may be outside the outer ring, even when part of their room is inside.
        foreach (Thing marker in map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_NoHeatingSpot))
            radialSeen.Add(marker.Position.GetRoom(map));

        float demand = 0f;
        int index = 0;
        foreach (var band in RadialBands)
        {
            // GenRadial is ordered by distance. The first hit wins for the whole room.
            int end = GenRadial.NumCellsInRadius(band.Radius);
            for (; index < end; index++)
            {
                IntVec3 cell = Position + GenRadial.RadialPattern[index];
                if (!cell.InBounds(map))
                    continue;
                Room room = cell.GetRoom(map);
                if (room == null || !radialSeen.Add(room) || room.IsDoorway ||
                    room.UsesOutdoorTemperature || !room.ProperRoom || room.Temperature >= RadialTarget)
                    continue;
                float energy = band.Energy * room.CellCount;
                radialTargets.Add((room, cell, energy));
                demand += energy;
            }
        }

        float scale = demand > MaxRadialEnergy ? MaxRadialEnergy / demand : 1f;
        radialRooms = radialTargets.Count;
        radialEnergy = demand * scale * seconds / 2f;
        foreach (var target in radialTargets)
        {
            float change = GenTemperature.ControlTemperatureTempChange(target.Cell, map,
                target.Energy * scale * seconds, RadialTarget);
            if (change > 0f)
                target.Room.Temperature += change;
        }
        radialTargets.Clear();
        radialSeen.Clear();
    }
}
