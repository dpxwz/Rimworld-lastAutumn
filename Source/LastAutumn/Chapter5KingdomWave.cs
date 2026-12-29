using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using static LastAutumn.KingdomArms;

namespace LastAutumn;

[Flags]
internal enum KingdomArms { None = 0, F = 1, A = 2, D = 4, FD = F | D, FA = F | A, AD = A | D, All = FA | D }

// One plan per calendar entry. IDs link to the existing battery and tunnel records.
internal sealed class KingdomWavePlan : IExposable
{
    private int roll, points, front, artillery, drill, commissars, batteryId, drillId;
    private KingdomArms drawn, selected, started;
    private bool flares;
    private string fallback;

    public void ExposeData()
    {
        Scribe_Values.Look(ref roll, "roll");
        Scribe_Values.Look(ref points, "points");
        Scribe_Values.Look(ref drawn, "drawn");
        Scribe_Values.Look(ref selected, "selected");
        Scribe_Values.Look(ref fallback, "fallback");
        Scribe_Values.Look(ref front, "front");
        Scribe_Values.Look(ref artillery, "artillery");
        Scribe_Values.Look(ref drill, "drill");
        Scribe_Values.Look(ref commissars, "commissars");
        Scribe_Values.Look(ref started, "started");
        Scribe_Values.Look(ref batteryId, "batteryId");
        Scribe_Values.Look(ref drillId, "drillId");
        Scribe_Values.Look(ref flares, "flares");
    }

    internal static KingdomArms Draw(KingdomArms main, int roll) =>
        roll >= 80 ? All : main switch
        {
            F => roll < 40 ? FA : FD,
            A => roll < 40 ? FA : AD,
            _ => roll < 40 ? FD : AD
        };

    internal static bool Allocate(KingdomArms arms, int total, out int f, out int a, out int d)
    {
        d = (arms & D) == 0 ? 0 : total * 24 / 100;
        a = arms switch
        {
            AD => total - d,
            FA or All => Math.Max(CounterBatteryTuning.MinArtilleryBudget, total * (arms == FA ? 40 : 30) / 100),
            _ => 0
        };
        f = total - d - a;
        return ((arms & F) == 0 || f >= KingdomCommissarPushTuning.MinRegularFrontlineBudget)
            && ((arms & A) == 0 || a >= CounterBatteryTuning.MinArtilleryBudget)
            && ((arms & D) == 0 || d >= SubterraneanAssaultTuning.MinDrillBudget);
    }

    private IEnumerable<KingdomArms> Candidates(KingdomArms main)
    {
        if (drawn == All) yield return All;
        var pairs = new[] { FD, FA, AD };
        // Prefer the designated main arm, then the original pairing, then table order.
        for (int score = 3; score >= 0; score--)
            foreach (var pair in pairs)
                if (((pair & main) != 0 ? 2 : 0) + (pair == drawn ? 1 : 0) == score)
                    yield return pair;
        yield return F;
    }

    internal KingdomArms Started => started;

    internal bool Launch(Map map, Chapter5Wave wave, Chapter5Director director, KingdomArms debugArms = None)
    {
        var battery = Current.Game.GetComponent<GameComponent_KingdomCounterBattery>();
        var underground = MapComponent_KingdomSubterraneanAssault.GetOrCreate(map);
        var push = Current.Game.GetComponent<GameComponent_KingdomCommissarPush>();
        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        float shift = LastAutumnThreatPoints.GetPowerShiftMultiplier(campaign.Project144KingdomPowerShift);
        float mult = wave.multiplier;
        points = Mathf.FloorToInt(LastAutumnThreatPoints.EvaluateChapter5WavePoints(map, mult, shift, out float raw));
        var main = wave.attack switch { Chapter5Attack.Artillery => A, Chapter5Attack.Drill => D, _ => F };
        roll = debugArms == None ? Rand.Range(0, 100) : -1;
        drawn = debugArms == None ? Draw(main, roll) : debugArms;
        int limit = wave.Day == 4 ? 2 : SubterraneanAssaultTuning.DefaultMaxExits;
        IntVec3 entry = IntVec3.Invalid;
        List<PlanetTile> sites = null;
        List<MapComponent_KingdomSubterraneanAssault.SelectedExitCandidate> exits = null;
        foreach (var arms in Candidates(main))
        {
            if (!Allocate(arms, points, out int f, out int a, out int d))
            {
                fallback ??= "budget";
                continue;
            }
            if (f > 0 && !entry.IsValid && !GameComponent_KingdomCommissarPush.TryFindAssaultEntryCell(map, out entry))
            {
                entry = IntVec3.Invalid;
                fallback ??= "entry";
                continue;
            }
            if (d > 0)
            {
                exits ??= underground.SelectExitCells(SubterraneanAssaultTuning.ComputeMaxExitsSupportedByBudget(d, limit));
                if (exits.Count == 0)
                {
                    fallback ??= "tunnel";
                    continue;
                }
            }
            if (a > 0)
            {
                int desired = CounterBatteryTuning.DesiredSitesForBudget(a, !battery.HasTriggeredCounterBatteryOnce);
                sites = GameComponent_KingdomCounterBattery.FindArtillerySiteTiles(map.Tile, desired);
                if (sites.Count == 0)
                {
                    fallback ??= "sites";
                    continue;
                }
            }
            selected = arms;
            front = f;
            artillery = a;
            drill = d;
            break;
        }

        if (artillery > 0 && battery.TryTriggerWithBudget(map, raw, mult, shift, points, artillery,
                null, false, out var guns, out _, sites))
        {
            started |= A;
            batteryId = guns.waveId;
        }
        if (drill > 0 && underground.TryTriggerWithBudget(raw, mult, shift, points, drill, limit,
                false, out var tunnels, out _, exits))
        {
            started |= D;
            drillId = tunnels.waveId;
        }
        if (front > 0 && push.TryTriggerWithBudget(map, raw, mult, shift, points, front,
                allowCommissars: selected != F && wave.Day > 2, spawnFlares: false, sendLetter: true,
                ensureHostile: false, out var force, out _, entry))
        {
            started |= F;
            commissars = force.commissarCount;
            director.Track(force.spawnedPawns);
        }
        if (started != selected)
            Log.Warning($"[Last Autumn] W{wave.Day} Kingdom assault started {started} of {selected}.");
        if (started == None) return false;
        GameComponent_KingdomCounterBattery.SpawnKingdomWaveFlares(map);
        flares = true;
        return true;
    }

    internal bool DrillActive(Map map)
    {
        if (drillId == 0) return false;
        foreach (var wave in map.GetComponent<MapComponent_KingdomSubterraneanAssault>().Waves)
        {
            if (wave.waveId != drillId) continue;
            if (wave.IsPendingEmergence) return true;
            foreach (var exit in wave.exits)
                if (exit.spawnedPawns.Any(p => Chapter5Director.Fighting(p, map))) return true;
        }
        return false;
    }
}
