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

public sealed class InterceptedCh02Message : IExposable
{
    public const int GroupCount = 5;
    public const int GroupLength = 4;
    public const int BaseIntelReward = 15;

    private int interceptId;
    private float targetFrequency = 14.35f;
    private InterceptDemodMode targetMode = InterceptDemodMode.RTTY;
    private string key4 = "4729";
    private string dtgStamp = "0312Z";
    private List<string> plainGroups = new List<string>();
    private List<string> cipherGroups = new List<string>();
    private bool captured;
    private bool solved;
    private bool solvedByColonist;
    private bool batchClueRevealed;
    private int rewardIntel = BaseIntelReward;

    public int InterceptId => interceptId;
    public float TargetFrequency => targetFrequency;
    public InterceptDemodMode TargetMode => targetMode;
    public string Key4 => key4;
    public string BatchRefCode => "K-" + key4;
    public string DtgStamp => dtgStamp;
    public IReadOnlyList<string> PlainGroups => plainGroups;
    public IReadOnlyList<string> CipherGroups => cipherGroups;
    public bool Captured => captured;
    public bool Solved => solved;
    public bool SolvedByColonist => solvedByColonist;
    public bool BatchClueRevealed => batchClueRevealed;
    public int RewardIntel => rewardIntel;

    public static InterceptedCh02Message Generate(int id)
    {
        var msg = new InterceptedCh02Message
        {
            interceptId = id,
            // CH-02 logistics band: 14.05 ~ 14.95 MHz in 0.05 MHz steps.
            targetFrequency = 14.05f + Rand.RangeInclusive(0, 18) * 0.05f,
            targetMode = InterceptDemodMode.RTTY,
            key4 = GenerateKey4(),
            dtgStamp = $"{Rand.RangeInclusive(0, 23):00}{Rand.RangeInclusive(0, 59):00}Z",
            rewardIntel = BaseIntelReward
        };

        msg.plainGroups = PickPlainGroups();
        msg.cipherGroups = EncryptGroups(msg.plainGroups, msg.key4);
        return msg;
    }

    private static string GenerateKey4()
    {
        // Avoid trivial 0000 or all-same keys so the cipher always scrambles visibly.
        for (int attempt = 0; attempt < 16; attempt++)
        {
            int a = Rand.RangeInclusive(1, 9);
            int b = Rand.RangeInclusive(0, 9);
            int c = Rand.RangeInclusive(0, 9);
            int d = Rand.RangeInclusive(1, 9);
            if (!(a == b && b == c && c == d))
                return $"{a}{b}{c}{d}";
        }
        return "4729";
    }

    private static List<string> PickPlainGroups()
    {
        // Structured logistics dispatches:
        // [0] Station callsign anchor (0104 RAE-07)
        // [1] Subject (coal convoy / ammo supply / provost corps / snowpiercer)
        // [2] Location (transfer station / border weather station / artillery battery / south viaduct / north blindspot)
        // [3] Action/time (04:00 departure / emergency reroute / whiteout lockdown / artillery calibration)
        // [4] Terminator anchor (3099 OVER)
        string[] subjects = { "0412", "6618", "0520", "0215" };
        string[] locations = { "0740", "0619", "0881", "1024", "1150" };
        string[] actions = { "2001", "1299", "4017", "2190" };

        return new List<string>(GroupCount)
        {
            "0104",
            subjects[Rand.Range(0, subjects.Length)],
            locations[Rand.Range(0, locations.Length)],
            actions[Rand.Range(0, actions.Length)],
            "3099"
        };
    }

    public static List<string> EncryptGroups(IReadOnlyList<string> plain, string key4)
    {
        var result = new List<string>(plain.Count);
        for (int g = 0; g < plain.Count; g++)
        {
            string p = plain[g];
            char[] buf = new char[GroupLength];
            for (int i = 0; i < GroupLength; i++)
            {
                int pd = p[i] - '0';
                int kd = key4[i] - '0';
                buf[i] = (char)('0' + ((pd + kd) % 10));
            }
            result.Add(new string(buf));
        }
        return result;
    }

    public static string DecryptGroup(string cipherGroup, string key4)
    {
        if (cipherGroup.NullOrEmpty() || cipherGroup.Length != GroupLength ||
            key4.NullOrEmpty() || key4.Length != GroupLength)
        {
            return "----";
        }

        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int cd = cipherGroup[i] - '0';
            int kd = key4[i] - '0';
            if (cd < 0 || cd > 9 || kd < 0 || kd > 9)
                return "----";
            buf[i] = (char)('0' + ((cd - kd + 10) % 10));
        }
        return new string(buf);
    }

    public static string DeriveKeyFromCrib(string cipherGroup, string cribPlainGroup)
    {
        if (cipherGroup.NullOrEmpty() || cipherGroup.Length != GroupLength ||
            cribPlainGroup.NullOrEmpty() || cribPlainGroup.Length != GroupLength)
        {
            return "----";
        }

        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int cd = cipherGroup[i] - '0';
            int pd = cribPlainGroup[i] - '0';
            if (cd < 0 || cd > 9 || pd < 0 || pd > 9)
                return "----";
            buf[i] = (char)('0' + ((cd - pd + 10) % 10));
        }
        return new string(buf);
    }

    public void MarkCaptured() => captured = true;
    public void MarkBatchClueRevealed() => batchClueRevealed = true;

    public void MarkSolved(bool byColonist)
    {
        captured = true;
        solved = true;
        solvedByColonist = byColonist;
    }

    public bool MatchesKey(string candidateKey4) =>
        !candidateKey4.NullOrEmpty() &&
        candidateKey4.Length == GroupLength &&
        string.Equals(candidateKey4, key4, StringComparison.Ordinal);

    public void ExposeData()
    {
        Scribe_Values.Look(ref interceptId, "interceptId", 1);
        Scribe_Values.Look(ref targetFrequency, "targetFrequency", 14.35f);
        Scribe_Values.Look(ref targetMode, "targetMode", InterceptDemodMode.RTTY);
        Scribe_Values.Look(ref key4, "key4", "4729");
        Scribe_Values.Look(ref dtgStamp, "dtgStamp", "0312Z");
        Scribe_Collections.Look(ref plainGroups, "plainGroups", LookMode.Value);
        Scribe_Collections.Look(ref cipherGroups, "cipherGroups", LookMode.Value);
        Scribe_Values.Look(ref captured, "captured", false);
        Scribe_Values.Look(ref solved, "solved", false);
        Scribe_Values.Look(ref solvedByColonist, "solvedByColonist", false);
        Scribe_Values.Look(ref batchClueRevealed, "batchClueRevealed", false);
        Scribe_Values.Look(ref rewardIntel, "rewardIntel", BaseIntelReward);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            plainGroups ??= PickPlainGroups();
            if (cipherGroups == null || cipherGroups.Count != plainGroups.Count)
                cipherGroups = EncryptGroups(plainGroups, key4 ?? "4729");
        }
    }
}

public sealed class LastAutumnRebelIntel : GameComponent
{
    public const int InterceptRefreshCooldownTicks = 2 * GenDate.TicksPerDay;
    public const float WrongKeyConcealmentPenalty = 0.02f;
    public const float HintConcealmentPenalty = 0.02f;
    public const float ForceScanConcealmentPenalty = 0.03f;
    public const float CopyKingdomDocsConcealmentPenalty = 0.04f;
    public const float ColonistAutoDecryptRewardMultiplier = 0.65f;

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
        new("7733", "LastAutumn_Codebook_7733", "LastAutumn_CodebookCat_Classified", false)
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
    private int nextInterceptAvailableTick = -1;
    private InterceptedCh02Message activeCh02;
    private HashSet<string> unlockedCodes = new HashSet<string>(StringComparer.Ordinal);
    private bool kingdomDocsCopied;

    public LastAutumnRebelIntel(Game game)
    {
    }

    public int RebelIntel => rebelIntel;
    public int TotalDecryptedCount => totalDecryptedCount;
    public bool KingdomDocsCopied => kingdomDocsCopied;
    public InterceptedCh02Message ActiveCh02 => activeCh02;

    public int NextInterceptCooldownRemaining =>
        activeCh02 != null && activeCh02.Solved && nextInterceptAvailableTick > Find.TickManager.TicksGame
            ? nextInterceptAvailableTick - Find.TickManager.TicksGame
            : 0;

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

    public InterceptedCh02Message EnsureCurrentCh02()
    {
        int now = Find.TickManager.TicksGame;
        if (activeCh02 == null || (activeCh02.Solved && nextInterceptAvailableTick >= 0 && now >= nextInterceptAvailableTick))
        {
            activeCh02 = InterceptedCh02Message.Generate(nextInterceptId++);
            nextInterceptAvailableTick = -1;
        }
        return activeCh02;
    }

    public InterceptedCh02Message ForceGenerateNextCh02(bool applyConcealmentCost)
    {
        if (applyConcealmentCost)
            DrainConcealment(ForceScanConcealmentPenalty);

        activeCh02 = InterceptedCh02Message.Generate(nextInterceptId++);
        nextInterceptAvailableTick = -1;
        return activeCh02;
    }

    public int CompleteActiveCh02(bool byColonist)
    {
        if (activeCh02 == null || activeCh02.Solved)
            return 0;

        int earned = byColonist
            ? Math.Max(1, (int)Math.Round(activeCh02.RewardIntel * ColonistAutoDecryptRewardMultiplier))
            : activeCh02.RewardIntel;

        activeCh02.MarkSolved(byColonist);
        rebelIntel += earned;
        totalDecryptedCount++;
        nextInterceptAvailableTick = Find.TickManager.TicksGame + InterceptRefreshCooldownTicks;
        return earned;
    }

    /// <summary>
    /// Kingdom Radio action: query current logistics manifest. Reveals the real K-XXXX batch key for the active CH-02 intercept.
    /// </summary>
    public bool TryQueryKingdomLogisticsManifest(out string batchRefCode, out bool hasUnsolvedIntercept)
    {
        InterceptedCh02Message msg = EnsureCurrentCh02();
        if (msg != null && !msg.Solved)
        {
            msg.MarkBatchClueRevealed();
            batchRefCode = msg.BatchRefCode;
            hasUnsolvedIntercept = true;
            return true;
        }

        batchRefCode = msg?.BatchRefCode ?? "K-0000";
        hasUnsolvedIntercept = false;
        return false;
    }

    /// <summary>
    /// Kingdom Radio action: secretly copy classified codebook appendix pages during paperwork check.
    /// Costs concealment and permanently unlocks 3 classified codes in the Kingdom Codebook.
    /// </summary>
    public bool TryCopyKingdomCodebookAppendix(out List<string> newlyUnlocked)
    {
        newlyUnlocked = new List<string>();
        if (kingdomDocsCopied)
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

    public static int GetBestColonistIntellectualLevel(Map map)
    {
        if (map?.mapPawns?.FreeColonistsSpawned == null)
            return 0;

        int best = 0;
        List<Pawn> pawns = map.mapPawns.FreeColonistsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn p = pawns[i];
            if (p.Dead || p.Downed || p.WorkTypeIsDisabled(WorkTypeDefOf.Research))
                continue;
            int level = p.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0;
            if (level > best)
                best = level;
        }
        return best;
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
        Scribe_Values.Look(ref rebelIntel, "rebelIntel", 0);
        Scribe_Values.Look(ref totalDecryptedCount, "totalDecryptedCount", 0);
        Scribe_Values.Look(ref nextInterceptId, "nextInterceptId", 1);
        Scribe_Values.Look(ref nextInterceptAvailableTick, "nextInterceptAvailableTick", -1);
        Scribe_Deep.Look(ref activeCh02, "activeCh02");
        Scribe_Collections.Look(ref unlockedCodes, "unlockedCodes", LookMode.Value);
        Scribe_Values.Look(ref kingdomDocsCopied, "kingdomDocsCopied", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            unlockedCodes ??= new HashSet<string>(StringComparer.Ordinal);
    }
}
