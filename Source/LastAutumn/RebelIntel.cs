using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public enum InterceptDemodMode
{
    CW = 0,
    RTTY = 1,
    BURST = 2
}

public readonly struct KingdomCodebookEntry
{
    public readonly string Code;
    public readonly string LabelKey;
    public readonly string CategoryKey;
    public readonly bool DefaultKnown;

    public KingdomCodebookEntry(string code, string labelKey, string categoryKey, bool defaultKnown)
    {
        Code = code;
        LabelKey = labelKey;
        CategoryKey = categoryKey;
        DefaultKnown = defaultKnown;
    }

    public string Label => LabelKey.Translate();
    public string Category => CategoryKey.Translate();
}

public readonly struct CodebookLookupResult
{
    public readonly bool IsValid;
    public readonly bool IsKnown;
    public readonly string Code;
    public readonly string DisplayLabel;

    public CodebookLookupResult(bool isValid, bool isKnown, string code, string displayLabel)
    {
        IsValid = isValid;
        IsKnown = isKnown;
        Code = code;
        DisplayLabel = displayLabel;
    }
}

public sealed class LastAutumnRebelIntel : GameComponent
{
    internal const int MaxSignals = 2, MaxPending = 5, MaxArchive = 20;
    internal const float ErrorCost = 0.02f, HintCost = 0.02f;
    public const float CopyKingdomDocsConcealmentPenalty = 0.04f;

    public static readonly string[] KingdomDocUnlockedCodes = { "0308", "1440", "2045" };

    public static readonly KingdomCodebookEntry[] AllCodebookEntries =
    {
        new("0104", "LastAutumn_Codebook_0104", "LastAutumn_CodebookCat_Callsign", true),
        new("0215", "LastAutumn_Codebook_0215", "LastAutumn_CodebookCat_Target", true),
        new("0308", "LastAutumn_Codebook_0308", "LastAutumn_CodebookCat_Classified", false),
        new("0412", "LastAutumn_Codebook_0412", "LastAutumn_CodebookCat_Logistics", true),
        new("0520", "LastAutumn_Codebook_0520", "LastAutumn_CodebookCat_Force", true),
        new("0619", "LastAutumn_Codebook_0619", "LastAutumn_CodebookCat_Site", true),
        new("0740", "LastAutumn_Codebook_0740", "LastAutumn_CodebookCat_Site", true),
        new("0881", "LastAutumn_Codebook_0881", "LastAutumn_CodebookCat_Site", true),
        new("1024", "LastAutumn_Codebook_1024", "LastAutumn_CodebookCat_Sector", true),
        new("1150", "LastAutumn_Codebook_1150", "LastAutumn_CodebookCat_Sector", true),
        new("1299", "LastAutumn_Codebook_1299", "LastAutumn_CodebookCat_Action", true),
        new("1440", "LastAutumn_Codebook_1440", "LastAutumn_CodebookCat_Classified", false),
        new("2001", "LastAutumn_Codebook_2001", "LastAutumn_CodebookCat_Schedule", true),
        new("2045", "LastAutumn_Codebook_2045", "LastAutumn_CodebookCat_Tactical", false),
        new("2190", "LastAutumn_Codebook_2190", "LastAutumn_CodebookCat_Tactical", true),
        new("3099", "LastAutumn_Codebook_3099", "LastAutumn_CodebookCat_Format", true),
        new("4017", "LastAutumn_Codebook_4017", "LastAutumn_CodebookCat_Weather", true),
        new("5502", "LastAutumn_Codebook_5502", "LastAutumn_CodebookCat_Clearance", true),
        new("6618", "LastAutumn_Codebook_6618", "LastAutumn_CodebookCat_Logistics", true),
        new("7733", "LastAutumn_Codebook_7733", "LastAutumn_CodebookCat_Classified", false),
        new("3101", "LastAutumn_Codebook_3101", "LastAutumn_CodebookCat_Logistics", true),
        new("3102", "LastAutumn_Codebook_3102", "LastAutumn_CodebookCat_Logistics", true),
        new("3103", "LastAutumn_Codebook_3103", "LastAutumn_CodebookCat_Logistics", true),
        new("3104", "LastAutumn_Codebook_3104", "LastAutumn_CodebookCat_Logistics", true),
        new("3105", "LastAutumn_Codebook_3105", "LastAutumn_CodebookCat_Logistics", true),
        new("3106", "LastAutumn_Codebook_3106", "LastAutumn_CodebookCat_Logistics", true),
        new("3201", "LastAutumn_Codebook_3201", "LastAutumn_CodebookCat_Site", true),
        new("3202", "LastAutumn_Codebook_3202", "LastAutumn_CodebookCat_Site", true),
        new("3203", "LastAutumn_Codebook_3203", "LastAutumn_CodebookCat_Site", true),
        new("3204", "LastAutumn_Codebook_3204", "LastAutumn_CodebookCat_Site", true),
        new("3301", "LastAutumn_Codebook_3301", "LastAutumn_CodebookCat_Action", true),
        new("3302", "LastAutumn_Codebook_3302", "LastAutumn_CodebookCat_Action", true),
        new("3303", "LastAutumn_Codebook_3303", "LastAutumn_CodebookCat_Action", true),
        new("3304", "LastAutumn_Codebook_3304", "LastAutumn_CodebookCat_Action", true),
        new("3401", "LastAutumn_Codebook_3401", "LastAutumn_CodebookCat_Force", false),
        new("3402", "LastAutumn_Codebook_3402", "LastAutumn_CodebookCat_Force", false),
        new("3403", "LastAutumn_Codebook_3403", "LastAutumn_CodebookCat_Force", false),
        new("3404", "LastAutumn_Codebook_3404", "LastAutumn_CodebookCat_Force", false),
        new("3405", "LastAutumn_Codebook_3405", "LastAutumn_CodebookCat_Force", false),
        new("3406", "LastAutumn_Codebook_3406", "LastAutumn_CodebookCat_Force", false),
        new("3501", "LastAutumn_Codebook_3501", "LastAutumn_CodebookCat_Classified", false),
        new("3502", "LastAutumn_Codebook_3502", "LastAutumn_CodebookCat_Classified", false),
        new("3503", "LastAutumn_Codebook_3503", "LastAutumn_CodebookCat_Classified", false),
        new("3504", "LastAutumn_Codebook_3504", "LastAutumn_CodebookCat_Classified", false),
        new("3505", "LastAutumn_Codebook_3505", "LastAutumn_CodebookCat_Classified", false),
        new("3601", "LastAutumn_Codebook_3601", "LastAutumn_CodebookCat_Callsign", false),
        new("3602", "LastAutumn_Codebook_3602", "LastAutumn_CodebookCat_Callsign", false),
        new("3603", "LastAutumn_Codebook_3603", "LastAutumn_CodebookCat_Callsign", false),
        new("3701", "LastAutumn_Codebook_3701", "LastAutumn_CodebookCat_Tactical", false),
        new("3702", "LastAutumn_Codebook_3702", "LastAutumn_CodebookCat_Tactical", false),
        new("3703", "LastAutumn_Codebook_3703", "LastAutumn_CodebookCat_Tactical", false),
        new("3704", "LastAutumn_Codebook_3704", "LastAutumn_CodebookCat_Tactical", false),
        new("3801", "LastAutumn_Codebook_3801", "LastAutumn_CodebookCat_Clearance", false),
        new("3802", "LastAutumn_Codebook_3802", "LastAutumn_CodebookCat_Clearance", false),
        new("3803", "LastAutumn_Codebook_3803", "LastAutumn_CodebookCat_Clearance", false),
        new("3804", "LastAutumn_Codebook_3804", "LastAutumn_CodebookCat_Clearance", false),
        new("3901", "LastAutumn_Codebook_3901", "LastAutumn_CodebookCat_Schedule", false),
        new("3902", "LastAutumn_Codebook_3902", "LastAutumn_CodebookCat_Schedule", false),
        new("3903", "LastAutumn_Codebook_3903", "LastAutumn_CodebookCat_Schedule", false),
        new("3904", "LastAutumn_Codebook_3904", "LastAutumn_CodebookCat_Schedule", false),
    };

    private static readonly Dictionary<string, KingdomCodebookEntry> CodebookByCode;

    static LastAutumnRebelIntel()
    {
        CodebookByCode = new Dictionary<string, KingdomCodebookEntry>(AllCodebookEntries.Length, StringComparer.Ordinal);
        for (int i = 0; i < AllCodebookEntries.Length; i++)
            CodebookByCode[AllCodebookEntries[i].Code] = AllCodebookEntries[i];
    }

    private int rebelIntel;
    private int totalDecryptedCount;
    private int nextInterceptId = 1;
    private int nextTick = -1, broadcasts;
    private List<RebelInterceptMessage> messages = new();
    internal IReadOnlyList<RebelInterceptMessage> MessagesList => messages;
    internal int NextTick => nextTick;
    internal int ActiveCount => Count(InterceptStatus.Broadcasting);
    internal int PendingCount => Count(InterceptStatus.Captured);

    private int Count(InterceptStatus status)
    {
        int count = 0;
        foreach (var m in messages)
            if (m.Status == status) count++;
        return count;
    }

    private HashSet<string> unlockedCodes = new HashSet<string>(StringComparer.Ordinal);
    private bool kingdomDocsCopied;

    public LastAutumnRebelIntel(Game game)
    {
    }

    public int RebelIntel => rebelIntel;
    public int TotalDecryptedCount => totalDecryptedCount;
    public bool KingdomDocsCopied => kingdomDocsCopied || Array.TrueForAll(KingdomDocUnlockedCodes, IsCodeKnown);

    public void AddRebelIntel(int delta)
    {
        rebelIntel = Math.Max(0, rebelIntel + delta);
    }

    public bool IsCodeKnown(string code)
    {
        if (code.NullOrEmpty() || !CodebookByCode.TryGetValue(code, out KingdomCodebookEntry entry))
            return false;
        return entry.DefaultKnown || (unlockedCodes != null && unlockedCodes.Contains(code));
    }

    public int KnownCodeCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < AllCodebookEntries.Length; i++)
            {
                if (IsCodeKnown(AllCodebookEntries[i].Code))
                    count++;
            }
            return count;
        }
    }

    public CodebookLookupResult LookupCode(string code)
    {
        if (code.NullOrEmpty() || !CodebookByCode.TryGetValue(code, out KingdomCodebookEntry entry))
            return new CodebookLookupResult(false, false, code, "LastAutumn_RebelIntercept_InvalidCode".Translate());

        bool known = entry.DefaultKnown || (unlockedCodes != null && unlockedCodes.Contains(code));
        string label = known
            ? entry.Label
            : "LastAutumn_RebelIntercept_UnknownValidCode".Translate(code).ToString();
        return new CodebookLookupResult(true, known, code, label);
    }

    public bool UnlockCode(string code)
    {
        if (code.NullOrEmpty() || !CodebookByCode.TryGetValue(code, out KingdomCodebookEntry entry) || entry.DefaultKnown)
            return false;
        unlockedCodes ??= new HashSet<string>(StringComparer.Ordinal);
        return unlockedCodes.Add(code);
    }

    private static Thing AvailableRadio()
    {
        if (LastAutumnDefs.LastAutumn_RebelRadio == null) return null;
        foreach (Map map in Find.Maps)
        {
            var radios = map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_RebelRadio);
            if (radios.Count == 0 || KingdomCommissarUtility.AreCommissarsPresent(map)) continue;
            foreach (Thing radio in radios)
                if (radio.Spawned && radio.Faction == Faction.OfPlayer && !LastAutumnCampaign.RebelsAreHostile)
                    return radio;
        }
        return null;
    }

    public override void GameComponentTick()
    {
        int now = Find.TickManager.TicksGame;
        if (now % GenDate.TicksPerHour == 0) Schedule(now);
    }

    internal void Schedule(int now, bool immediate = false)
    {
        messages.RemoveAll(m => m.Status == InterceptStatus.Broadcasting && m.Expires <= now);
        if (!immediate && now < nextTick) return;
        Thing radio = AvailableRadio();
        if (radio == null) return;
        var msg = NextBroadcast(now, immediate);
        if (msg == null) return;
        if (msg.Channel == InterceptChannel.CH07)
            Find.LetterStack.ReceiveLetter(msg.Title, "LastAutumn_RX_Rare".Translate(msg.Band), LetterDefOf.NeutralEvent, radio);
        else
            Messages.Message("LastAutumn_RX_Signal".Translate(msg.Title, msg.Band), radio, MessageTypeDefOf.NeutralEvent);
    }

    private RebelInterceptMessage NextBroadcast(int now, bool immediate)
    {
        if (ActiveCount >= MaxSignals) return null;
        if (nextTick < 0 && !immediate)
        {
            nextTick = now + Rand.RangeInclusive(6, 12) * GenDate.TicksPerHour;
            return null;
        }

        int roll = Rand.Range(0, 100);
        InterceptChannel channel = broadcasts < 3 ? (InterceptChannel)broadcasts
            : roll < 50 ? InterceptChannel.CH02 : roll < 85 ? InterceptChannel.CH05 : InterceptChannel.CH07;
        var msg = Generate(channel, now);
        broadcasts++;
        nextTick = now + Rand.RangeInclusive(36, 72) * GenDate.TicksPerHour;
        return msg;
    }

    internal RebelInterceptMessage Generate(InterceptChannel channel, int now)
    {
        if (ActiveCount >= MaxSignals) return null;
        var msg = RebelInterceptMessage.Create(nextInterceptId++, channel, now);
        messages.Add(msg);
        return msg;
    }

    internal bool TryCapture(RebelInterceptMessage msg)
    {
        if (msg.Status != InterceptStatus.Broadcasting || !messages.Contains(msg)
            || msg.Expires <= Find.TickManager.TicksGame || PendingCount >= MaxPending) return false;
        msg.Status = InterceptStatus.Captured;
        msg.Progress = 1f;
        return true;
    }

    internal bool Complete(RebelInterceptMessage msg, bool debug = false)
    {
        // Solved is also the receipt. Reopening an archive never runs settlement again.
        if (msg.Status != InterceptStatus.Captured || !messages.Contains(msg) || (!debug && !msg.Correct)) return false;
        msg.Status = InterceptStatus.Solved;
        msg.Completed = Find.TickManager.TicksGame;
        AddRebelIntel(msg.Reward);
        totalDecryptedCount++;
        foreach (string code in msg.Words)
            if (UnlockCode(code)) msg.Learned.Add(code);

        // A loose appendix page provides collection progress even on a repeated dispatch.
        var missing = new List<string>();
        foreach (var entry in AllCodebookEntries)
            if (!IsCodeKnown(entry.Code)) missing.Add(entry.Code);
        // Leave the Kingdom appendix useful until the other entries are collected.
        if (missing.Exists(code => Array.IndexOf(KingdomDocUnlockedCodes, code) < 0))
            missing.RemoveAll(code => Array.IndexOf(KingdomDocUnlockedCodes, code) >= 0);
        if (missing.Count > 0)
        {
            string code = missing[Rand.Range(0, missing.Count)];
            UnlockCode(code);
            msg.Learned.Add(code);
        }
        messages.Remove(msg);
        messages.Insert(0, msg);
        if (Count(InterceptStatus.Solved) > MaxArchive)
            messages.RemoveAt(messages.FindLastIndex(m => m.Solved));
        return true;
    }

    public bool TryQueryKingdomLogisticsManifest(out string batchRefCode, out bool hasUnsolvedIntercept)
    {
        var batches = new List<string>();
        foreach (var msg in messages)
        {
            if (msg.Channel != InterceptChannel.CH02 || msg.Solved) continue;
            msg.Manifest = true;
            batches.Add($"#{msg.Id:000} / {msg.Batch(msg.RequestedStamp)}");
        }
        batchRefCode = string.Join(", ", batches);
        hasUnsolvedIntercept = batches.Count > 0;
        return hasUnsolvedIntercept;
    }

    internal void DebugClear(bool reset)
    {
        messages.RemoveAll(m => reset || m.Status == InterceptStatus.Captured);
        if (!reset) return;
        nextTick = -1;
        broadcasts = totalDecryptedCount = 0;
        nextInterceptId = 1;
        unlockedCodes.Clear();
        kingdomDocsCopied = false;
        // The balance is shared with physical intel items.
    }

    /// <summary>
    /// Kingdom Radio action: secretly copy classified codebook appendix pages during paperwork check.
    /// Costs concealment and permanently unlocks 3 classified codes in the Kingdom Codebook.
    /// </summary>
    public bool TryCopyKingdomCodebookAppendix(out List<string> newlyUnlocked)
    {
        newlyUnlocked = new List<string>();
        if (KingdomDocsCopied)
            return false;

        kingdomDocsCopied = true;
        DrainConcealment(CopyKingdomDocsConcealmentPenalty);
        for (int i = 0; i < KingdomDocUnlockedCodes.Length; i++)
        {
            string code = KingdomDocUnlockedCodes[i];
            if (UnlockCode(code))
                newlyUnlocked.Add(code);
        }
        return true;
    }

    public void ResetKingdomDocsCopiedForDebug()
    {
        kingdomDocsCopied = false;
        if (unlockedCodes != null)
        {
            for (int i = 0; i < KingdomDocUnlockedCodes.Length; i++)
                unlockedCodes.Remove(KingdomDocUnlockedCodes[i]);
        }
    }

    public static void DrainConcealment(float amount)
    {
        if (amount <= 0f)
            return;

        LastAutumnConcealment concealment = Current.Game?.GetComponent<LastAutumnConcealment>();
        if (concealment?.Enabled == true)
            concealment.ChangeConcealment(-amount);
    }

    public static bool IsWhiteoutActiveOn(Map map)
    {
        if (map?.gameConditionManager == null)
            return false;
        return map.gameConditionManager.GetActiveCondition<GameCondition_Whiteout>() != null;
    }

    public static bool IsBlindSpotRelayInstalled()
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        return campaign?.BlindSpotRelayResolved == true;
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref rebelIntel, "rebelIntel");
        Scribe_Values.Look(ref totalDecryptedCount, "totalDecryptedCount");
        Scribe_Values.Look(ref nextInterceptId, "nextInterceptId", 1);
        Scribe_Values.Look(ref nextTick, "nextBroadcast", -1);
        Scribe_Values.Look(ref broadcasts, "broadcasts");
        Scribe_Collections.Look(ref messages, "intercepts", LookMode.Deep);
        Scribe_Collections.Look(ref unlockedCodes, "unlockedCodes", LookMode.Value);
        Scribe_Values.Look(ref kingdomDocsCopied, "kingdomDocsCopied");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            unlockedCodes ??= new HashSet<string>(StringComparer.Ordinal);
            messages ??= new List<RebelInterceptMessage>();
        }
    }
}
