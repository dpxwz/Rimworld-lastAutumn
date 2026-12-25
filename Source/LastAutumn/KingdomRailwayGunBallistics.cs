using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal enum RailwayShellKind { Spotting, HE, AP }

internal static class RailwayTuning
{
    internal const int StartDay = 24, EndDay = 28;
    internal const float WaveMultiplier = 1.5f, AlphaShare = .25f;
    internal const int AlphaGunHP = 2400, BetaGunHP = 4500, AlphaTerminalHP = 900, BetaTerminalHP = 1800;
    internal const float Disabled = .25f;
    internal const int MapSize = 120, MapHitHalfSpanCells = 48, RevealRadius = 18;
    internal const float ImpactMetersPerCell = 15f, MetersPerWorldTile = 10000f;
    internal const float MinimumRange = 25000f, MaximumRange = 140000f;
    internal const float RouteMin = MinimumRange + 5000f, RouteMax = MaximumRange - 10000f;
    internal const float PreferredRouteMax = 105000f;
    internal const int TravelTicks = 5 * GenDate.TicksPerHour, FixInterval = GenDate.TicksPerHour;
    internal const int WindPeriod = 4 * GenDate.TicksPerHour, ImpactObservationTicks = 1200, Descent = 90;
    internal const int CaptureTicks = 600, RepairTicks = 420, Steel = 15, Components = 1;
    internal const int SpotLoad = 180, HeLoad = 360, ApLoad = 480;
    internal const float SpotRadius = 1.9f, HeRadius = 6.8f, ApRadius = 3.2f;
    // Bomb multiplies damage to impassable buildings by four. Direct AP + blast = 1520 / 1780 HP.
    internal const int SpotDamage = 4, HeDamage = 140, ApDamage = 120, ApCoreDamage = 260;
    internal const float TraverseTicksPerDegree = 15f, CoolingPerTick = .8f / 60f;
    internal const float Hot = 65f, Unlock = 75f, HighAngleBonus = 1.25f;
    internal const float AlongWind = .35f, CrossWind = .55f, Gravity = 9.81f;
    internal const int MinFlightTicks = 600, MaxFlightTicks = 1680;
}

internal readonly struct RailwayTrajectory(float range, float seconds, float spin, float cross, Vector2 point)
{
    internal readonly float Range = range, Seconds = seconds, Spin = spin, Cross = cross;
    internal readonly Vector2 Point = point;
    internal int Ticks => Math.Clamp((int)MathF.Round(Seconds * 8f),
        RailwayTuning.MinFlightTicks, RailwayTuning.MaxFlightTicks);
}

internal static class RailwayBallistics
{
    private const float Rad = MathF.PI / 180f;
    internal static float Cold(float temperature) => Math.Clamp((-20f - temperature) * .001f, 0, .12f);
    internal static float Excess(float heat) => Math.Max(0f, (heat - RailwayTuning.Hot) / (100 - RailwayTuning.Hot));
    internal static Vector2 Axis(float degrees) => new(MathF.Sin(degrees * Rad), MathF.Cos(degrees * Rad));
    internal static float Bearing(Vector2 point) => (MathF.Atan2(point.x, point.y) / Rad + 360) % 360;
    internal static float Heat(int charge, RailwayShellKind kind) =>
        (charge == 4 ? 30 : 4 + charge * 6) * (kind == RailwayShellKind.AP ? 1.3f : kind == RailwayShellKind.HE ? 1 : .4f);
    internal static int Load(int charge, RailwayShellKind kind, int crew) =>
        (int)MathF.Ceiling((kind switch
        {
            RailwayShellKind.Spotting => RailwayTuning.SpotLoad,
            RailwayShellKind.HE => RailwayTuning.HeLoad,
            _ => RailwayTuning.ApLoad
        }) * (.7f + charge * .15f) / Efficiency(crew));
    internal static float Efficiency(int crew) => 1 + Math.Clamp(crew - 1, 0, 3) * .1f;

    // East / north coordinates. The range card, weather cursor and live shot share this calculation.
    internal static RailwayTrajectory Solve(int charge, float elevation, float azimuth = 0, float temperature = -20,
        float heat = 0, float speed = 0, float wind = 0)
    {
        float muzzle = charge switch { 1 => 620, 2 => 820, 3 => 1010, _ => 1180 };
        float standardMax = charge switch { 1 => 42000, 2 => 72000, 3 => 108000, _ => 145000 };
        float drag = standardMax * RailwayTuning.Gravity / (muzzle * muzzle);
        float v = muzzle * (1 - Cold(temperature)) * (1 - .025f * Excess(heat));
        float seconds = 2 * v * MathF.Sin(elevation * Rad) / RailwayTuning.Gravity;
        float spin = .012f * (elevation - 15) * seconds / 40;
        float relative = (wind - azimuth) * Rad;
        float range = drag * v * v * MathF.Sin(2 * elevation * Rad) / RailwayTuning.Gravity
            + RailwayTuning.AlongWind * speed * MathF.Cos(relative) * seconds;
        float cross = RailwayTuning.CrossWind * speed * MathF.Sin(relative) * seconds;
        return new RailwayTrajectory(range, seconds, spin, cross,
            Axis(azimuth + spin) * range + Axis(azimuth + 90) * cross);
    }

    internal static bool OnMap(Vector2 error)
    {
        const float limit = RailwayTuning.MapHitHalfSpanCells * RailwayTuning.ImpactMetersPerCell;
        return MathF.Abs(error.x) <= limit && MathF.Abs(error.y) <= limit;
    }

    internal static IntVec3 Cell(Vector2 error, IntVec3 center, IntVec3 size)
    {
        static int Offset(float meters) => (int)MathF.Round(meters / RailwayTuning.ImpactMetersPerCell);
        return new IntVec3(Math.Clamp(center.x + Offset(error.x), 3, size.x - 4), 0,
            Math.Clamp(center.z + Offset(error.y), 3, size.z - 4));
    }
}
