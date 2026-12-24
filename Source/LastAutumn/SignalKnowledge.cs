using System;
using System.Collections.Generic;
using Verse;
using RimWorld;

namespace LastAutumn;

public sealed class SignalSource : IExposable
{
    public string code, origin;
    public int tick;

    public void ExposeData()
    {
        Scribe_Values.Look(ref code, "code");
        Scribe_Values.Look(ref origin, "origin");
        Scribe_Values.Look(ref tick, "tick");
    }
}

public sealed partial class LastAutumnRebelIntel
{
    private List<SignalSource> sources = new();
    private int nextAppendix;
    private bool firstHintUsed;
    internal const int SweepCost = 5;
    internal const int ResearchCost = 25;

    internal int HintCost(InterceptMessage p) => p.hintUsed || !firstHintUsed ? 0 : 3;

    private bool TrySpend(int amount)
    {
        if (amount < 0 || rebelIntel < amount) return false;
        rebelIntel -= amount;
        return true;
    }

    internal bool RequestHint(InterceptMessage p)
    {
        if (!packets.Contains(p) || !p.Captured || p.Solved) return false;
        if (p.hintUsed)
        {
            if (p.channel == 7) p.EnsureCh07HintLocked(this);
            else if (p.channel == 0) p.EnsureCh00HintRowLocked(this);
            return true;
        }
        if (!TrySpend(HintCost(p))) return false;
        firstHintUsed = p.hintUsed = true;
        if (p.channel == 7) p.EnsureCh07HintLocked(this);
        else if (p.channel == 0) p.EnsureCh00HintRowLocked(this);
        return true;
    }

    internal bool RequestSweep(InterceptMessage p)
    {
        if (p.channel != 5 || !packets.Contains(p) || !p.Captured || p.Solved || p.screened ||
            !TrySpend(SweepCost)) return false;
        p.ApplyBombesSweep();
        return true;
    }

    internal bool CanLaunchGardening(out string disabledReason)
    {
        EnsureActiveCh05Cycle();
        if (TryGetSolvedCh05Cycle(ch05CycleId, out _))
        {
            disabledReason = "LastAutumn_GardeningCycleSolved".Translate();
            return false;
        }
        if (ch05CycleBaitUsed || pendingBaitTick > 0)
        {
            disabledReason = "LastAutumn_GardeningAlreadyUsed".Translate();
            return false;
        }
        if (Count(0) >= 2 && Count(1) >= 5)
        {
            disabledReason = "LastAutumn_GardeningQueueFull".Translate();
            return false;
        }
        disabledReason = null;
        return true;
    }

    internal bool TryLaunchGardening(string baitCode)
    {
        if (!CanLaunchGardening(out _) || !IsCodeValid(baitCode))
            return false;

        DrainConcealment(GardeningConcealmentPenalty);
        ch05CycleBaitUsed = true;
        pendingBaitCycleId = ch05CycleId;
        pendingBaitCode = baitCode;
        pendingBaitTick = Find.TickManager.TicksGame +
            Rand.RangeInclusive(GardeningMinDelayHours, GardeningMaxDelayHours) * GenDate.TicksPerHour;
        return true;
    }

    internal bool ResearchArchive(InterceptMessage p)
    {
        if (!p.Solved || !packets.Contains(p) || Readable(p) == p.GroupTotal || !TrySpend(ResearchCost)) return false;
        var terms = new List<string> { p.Subject };
        terms.AddRange(p.PlainGroups);
        terms.AddRange(p.second);
        if (ReadDocument("Research", 1, terms.ToArray()).Count != 0) return true;
        AddRebelIntel(ResearchCost);
        return false;
    }


    internal string Provenance(string code)
    {
        if (!IsCodeKnown(code)) return "";
        SignalSource record = sources.Find(s => s.code == code);
        if (record == null)
            return (CodebookByCode[code].DefaultKnown ? "LastAutumn_SourceInitial" : "LastAutumn_SourceLegacy").Translate();
        return "LastAutumn_SourceStamp".Translate(("LastAutumn_Source" + record.origin).Translate(),
            (Find.TickManager.TicksGame - record.tick).ToStringTicksToPeriod());
    }

    internal string ReadGroup(string code) => IsCodeKnown(code) ? CodebookByCode[code].Label : "——";

    internal int Readable(InterceptMessage p)
    {
        int count = 0;
        foreach (string c in p.PlainGroups) if (IsCodeKnown(c)) count++;
        foreach (string c in p.second) if (IsCodeKnown(c)) count++;
        return count;
    }

    internal string ReportStatus(InterceptMessage p)
    {
        int count = Readable(p);
        return (count == p.GroupTotal ? "LastAutumn_ReadFull" : "LastAutumn_ReadPart").Translate(count, p.GroupTotal);
    }

    internal string ReportTitle(InterceptMessage p) =>
        IsCodeKnown(p.Subject) ? ReadGroup(p.Subject) : "LastAutumn_Unconfirmed".Translate().ToString();

    internal string Report(InterceptMessage p)
    {
        if (p.channel == 0)
            return "LastAutumn_Ch00ReportSummary".Translate();
        return "LastAutumn_Confirmed".Translate(ReportTitle(p), ReadGroup(p.Site), ReadGroup(p.Order));
    }

    // Half for restoring the recording, the remainder for confirmed groups.
    internal int ValueOf(InterceptMessage p) =>
        p.channel == 0 ? 0 : p.RewardIntel * (p.GroupTotal + Readable(p)) / (2 * p.GroupTotal);

    private bool UnlockCode(string code, string origin)
    {
        if (!CodebookByCode.ContainsKey(code) || IsCodeKnown(code) || !unlockedCodes.Add(code)) return false;
        sources.Add(new SignalSource { code = code, origin = origin, tick = Find.TickManager.TicksGame });
        return true;
    }

    // Prefer material that explains an archived dispatch. A document can also introduce new terms.
    internal List<string> ReadDocument(string origin, int limit, string[] page = null)
    {
        List<string> pool = new();
        void Include(string code)
        {
            if (!IsCodeKnown(code) && !pool.Contains(code)) pool.Add(code);
        }
        if (page != null)
        {
            foreach (string c in page) Include(c);
        }
        else
        {
            foreach (var p in packets)
            {
                if (!p.Solved) continue;
                foreach (string c in p.PlainGroups) Include(c);
                foreach (string c in p.second) Include(c);
            }
            var extra = new List<string>();
            foreach (var entry in AllCodebookEntries)
                if (!IsCodeKnown(entry.Code)) extra.Insert(Rand.Range(0, extra.Count + 1), entry.Code);
            foreach (string c in extra) Include(c);
        }

        List<string> added = new();
        foreach (string c in pool)
        {
            if (added.Count >= limit) break;
            if (UnlockCode(c, origin)) added.Add(c);
        }
        if (added.Count == 0) return added;
        int updated = 0, bonus = 0;
        foreach (var p in packets)
        {
            if (!p.Solved) continue;
            int value = ValueOf(p);
            if (value > p.credited)
            {
                bonus += value - p.credited;
                p.credited = value;
            }
            if (added.Exists(c => ContainsGroup(p.PlainGroups, c) || p.second.Contains(c))) updated++;
        }
        AddRebelIntel(bonus);
        string text = "LastAutumn_NewEvidence".Translate(("LastAutumn_Source" + origin).Translate(),
            string.Join(", ", added.ConvertAll(c => c + " " + ReadGroup(c))));
        if (updated > 0) text += "LastAutumn_Reinterpreted".Translate(updated, bonus);
        Messages.Message(text, MessageTypeDefOf.PositiveEvent);
        return added;
    }

    private static bool ContainsGroup(IReadOnlyList<string> groups, string code)
    {
        foreach (string group in groups) if (group == code) return true;
        return false;
    }

    internal string AppendixDisabled
    {
        get
        {
            if (KnownCodeCount == AllCodebookEntries.Length) return "LastAutumn_KingdomRadioCopyCodebookDone".Translate();
            int wait = nextAppendix - Find.TickManager.TicksGame;
            return wait <= 0 ? null : "LastAutumn_NextAppendix".Translate(wait.ToStringTicksToPeriod()).ToString();
        }
    }

    public bool TryCopyKingdomCodebookAppendix(out List<string> newlyUnlocked)
    {
        newlyUnlocked = new List<string>();
        if (AppendixDisabled != null) return false;
        bool first = !kingdomDocsCopied && Array.Exists(KingdomDocUnlockedCodes, c => !IsCodeKnown(c));
        newlyUnlocked = ReadDocument("Appendix", 3, first ? KingdomDocUnlockedCodes : null);
        if (newlyUnlocked.Count == 0) return false;
        kingdomDocsCopied = true;
        nextAppendix = Find.TickManager.TicksGame + 2 * GenDate.TicksPerDay;
        DrainConcealment(CopyKingdomDocsConcealmentPenalty);
        return true;
    }

    public void ResetKingdomDocsCopiedForDebug()
    {
        kingdomDocsCopied = false;
        nextAppendix = 0;
        foreach (var s in sources.FindAll(s => s.origin == "Appendix")) unlockedCodes.Remove(s.code);
        sources.RemoveAll(s => s.origin == "Appendix");
    }

    internal string QueryManifest()
    {
        var msg = packets.Find(p => p.channel == 2 && p.Captured && !p.Solved && !p.BatchClueRevealed);
        if (msg == null) return null;
        msg.MarkBatchClueRevealed();
        return Manifest(msg);
    }

    internal string Manifest(InterceptMessage msg) =>
        msg.routeSlip
            ? "LastAutumn_ManifestSchedule".Translate(msg.InterceptId, ReadGroup(msg.Order))
            : "LastAutumn_Manifest".Translate(msg.InterceptId, ReadGroup(msg.Site));
}
