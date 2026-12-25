using System;
using System.Text;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed partial class InterceptMessage
{
    private int publicStep, interferenceStep, stationVariant;
    private int recorded;
    internal int Recorded => Captured ? GroupCount : recorded;
    internal float RecordedFraction => Recorded / (float)GroupCount;
    internal float PublicFrequency => publicStep / 20f;
    internal float InterferenceFrequency => interferenceStep / 20f;
    internal float PulseRate => 6f + stationVariant * 1.25f;
    internal string Station => ("LastAutumn_CivilStation" + (stationVariant % 3)).Translate();
    internal string PublicTraffic => ("LastAutumn_CivilTraffic" + stationVariant).Translate();
    internal string Interference => ("LastAutumn_Interference" + (stationVariant % 2)).Translate();
    internal string DiscoveryName => "LastAutumn_Unidentified".Translate(InterceptId);

    private static string TransmissionTime()
    {
        int minutes = GenDate.DayTick(Find.TickManager.TicksAbs, 0f) * 1440 / GenDate.TicksPerDay;
        return $"{minutes/60:00}{minutes%60:00}Z";
    }

    private void SetStations()
    {
        // Use a local generator so migrating an old recording never advances game randomness.
        var random = new Random(unchecked(interceptId * 7919 + expires));
        int Pick(int avoid)
        {
            int step;
            do step = random.Next(70, 391);
            while (Math.Abs(step / 20f - targetFrequency) < 1.2f || Math.Abs(step - avoid) < 26);
            return step;
        }
        publicStep = Pick(0);
        interferenceStep = Pick(publicStep);
        stationVariant = random.Next(6);
    }

    internal void SetTutorialStations(int pubStep, int intStep, int variant)
    {
        publicStep = pubStep;
        interferenceStep = intStep;
        stationVariant = variant;
    }

    private void SaveReception()
    {
        Scribe_Values.Look(ref recorded, "recordedGroups");
        Scribe_Values.Look(ref publicStep, "publicStep");
        Scribe_Values.Look(ref interferenceStep, "interferenceStep");
        Scribe_Values.Look(ref stationVariant, "stationVariant");
        if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
        if (!Solved && (publicStep == 0 || interferenceStep == 0)) SetStations();
        recorded = Captured ? GroupCount : Math.Clamp(recorded, 0, GroupCount - 1);
    }

    internal float AdvanceRecording(float progress, bool locked, float dt, bool relay)
    {
        if (Captured) return 1f;
        // Only the unfinished group fades when the receiver loses lock.
        float next = Math.Clamp(progress + dt * (locked ? (relay ? .33f : .24f) : -.18f), RecordedFraction, 1f);
        recorded = (int)(next * GroupCount);
        if (recorded == GroupCount) MarkCaptured();
        return next;
    }

    internal string RecordingPreview()
    {
        if (channel == 0)
        {
            var frame = new StringBuilder();
            for (int i = 0; i < GroupCount; i++)
            {
                if (i > 0) frame.Append("  ");
                if (i < Recorded && i < cipherGroups.Count)
                    frame.Append('F').Append(i + 1).Append(':').Append(cipherGroups[i]);
                else
                    frame.Append("·····");
            }
            return frame.ToString();
        }
        if (channel == 7)
        {
            var twin = new StringBuilder();
            for (int i = 0; i < GroupCount; i++)
            {
                if (i > 0) twin.Append("  ");
                if (i < Recorded && i < cipherGroups.Count && i < secondCipher.Count)
                    twin.Append("A:").Append(cipherGroups[i]).Append("/B:").Append(secondCipher[i]);
                else
                    twin.Append("····/····");
            }
            return twin.ToString();
        }
        var line = new StringBuilder();
        for (int i = 0; i < GroupCount; i++)
        {
            if (i > 0) line.Append("  ");
            line.Append(i < Recorded && i < cipherGroups.Count ? cipherGroups[i] : "····");
        }
        return line.ToString();
    }
}
