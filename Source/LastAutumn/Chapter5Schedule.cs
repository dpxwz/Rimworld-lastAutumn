using System.Collections.Generic;
using RimWorld;
using Verse;
using static LastAutumn.Chapter5Attack;

namespace LastAutumn;

public enum Chapter5Branch { None, KingdomAlly, KingdomNonAlly, RebelAligned, BothHostile }
public enum Chapter5Ending { None, NewCapital, RoyalLoss, HostileTakeover, RebelLegacy, IsolatedBastion, LoneCitadel }
internal enum Chapter5Attack { Infantry, Assassins, Snipers, Front, Artillery, Drill, Railway, Xue }
internal enum Chapter5Status { Pending, Launched, Skipped }

internal sealed class Chapter5Wave : IExposable
{
    internal int due;
    internal Chapter5Attack attack;
    internal float multiplier;
    internal Chapter5Status status;
    internal int retryAt;
    internal KingdomWavePlan plan;

    public Chapter5Wave() { }

    internal Chapter5Wave(int day, Chapter5Attack attack, float multiplier = 1f, int hour = 0)
    {
        due = day * GenDate.TicksPerDay + hour * GenDate.TicksPerHour;
        this.attack = attack;
        this.multiplier = multiplier;
    }

    internal int Day => due / GenDate.TicksPerDay;
    internal bool Final => attack is Railway or Xue;

    public void ExposeData()
    {
        Scribe_Values.Look(ref due, "due");
        Scribe_Values.Look(ref attack, "attack");
        Scribe_Values.Look(ref multiplier, "multiplier", 1f);
        Scribe_Values.Look(ref status, "status");
        Scribe_Values.Look(ref retryAt, "retryAt");
        Scribe_Deep.Look(ref plan, "plan");
    }
}

internal static class Chapter5Schedule
{
    internal const int RelocationDay = 5, DemandDay = 6, ArrivalDay = 8, MergeDay = 9;
    internal const int End = RailwayTuning.EndDay * GenDate.TicksPerDay;
    internal const int PincerHours = 3;
    internal const float FinalMultiplier = RailwayTuning.WaveMultiplier;

    internal static Chapter5Branch Select(bool kingdomHostile, bool kingdomAlly, bool rebelsHostile, bool rebelTrack)
    {
        if (!kingdomHostile)
            return kingdomAlly ? Chapter5Branch.KingdomAlly : Chapter5Branch.KingdomNonAlly;
        return !rebelsHostile && rebelTrack ? Chapter5Branch.RebelAligned : Chapter5Branch.BothHostile;
    }

    internal static List<Chapter5Wave> Build(Chapter5Branch branch)
    {
        if (branch == Chapter5Branch.RebelAligned)
            return new()
            {
                new(2, Front, .65f), new(4, Drill), new(6, Artillery, .80f),
                new(9, Front, .95f), new(12, Drill), new(14, Artillery, 1.10f),
                new(18, Front, 1.25f), new(21, Artillery, 1.25f),
                new(RailwayTuning.StartDay, Railway, FinalMultiplier)
            };

        // Independent operations never advance the infantry sequence.
        var waves = new List<Chapter5Wave>
        {
            new(2, Infantry, .65f), new(4, Assassins), new(6, Infantry, .80f),
            new(10, Snipers), new(12, Assassins), new(16, Snipers), new(21, Assassins)
        };
        if (branch == Chapter5Branch.BothHostile)
        {
            waves.Add(new(4, Drill, 1f, PincerHours));
            AddDualOffensive(waves);
        }
        else
        {
            waves.Add(new(9, Infantry, .95f));
            waves.Add(new(14, Infantry, 1.10f));
            waves.Add(new(18, Infantry, 1.25f));
            waves.Add(new(24, Xue, FinalMultiplier));
            waves.Sort((a, b) => a.due.CompareTo(b.due));
        }
        return waves;
    }

    internal static void AddDualOffensive(List<Chapter5Wave> waves)
    {
        waves.RemoveAll(w => w.Day >= MergeDay && w.attack is Infantry or Xue);
        waves.Add(new(MergeDay, Front, .95f));
        waves.Add(new(13, Artillery, 1.1f));
        waves.Add(new(13, Infantry, 1.1f, PincerHours));
        waves.Add(new(17, Drill, 1.1f));
        waves.Add(new(19, Infantry, 1.25f));
        waves.Add(new(19, Front, 1.25f, PincerHours));
        waves.Add(new(RailwayTuning.StartDay, Railway, FinalMultiplier));
        waves.Add(new(26, Xue, FinalMultiplier));
        waves.Sort((a, b) => a.due.CompareTo(b.due));
    }

    internal static Chapter5Ending Ending(Chapter5Branch branch, bool royalsAlive) => branch switch
    {
        Chapter5Branch.KingdomAlly => royalsAlive ? Chapter5Ending.NewCapital : Chapter5Ending.RoyalLoss,
        Chapter5Branch.RebelAligned => Chapter5Ending.RebelLegacy,
        Chapter5Branch.KingdomNonAlly => Chapter5Ending.IsolatedBastion,
        Chapter5Branch.BothHostile => Chapter5Ending.LoneCitadel,
        _ => Chapter5Ending.None
    };
}
