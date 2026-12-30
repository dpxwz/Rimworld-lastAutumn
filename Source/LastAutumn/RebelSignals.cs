using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class SolvedCh05Cycle : IExposable
{
    public int cycleId;
    public int rotorOrder;
    public string baseKey = "";

    public void ExposeData()
    {
        Scribe_Values.Look(ref cycleId, "cycleId");
        Scribe_Values.Look(ref rotorOrder, "rotorOrder");
        Scribe_Values.Look(ref baseKey, "baseKey", "");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            baseKey ??= "";
    }
}

public sealed partial class InterceptMessage
{
    public static readonly string[] RotorOrderNames =
    {
        "I - II - III",
        "I - III - II",
        "II - I - III",
        "II - III - I",
        "III - I - II",
        "III - II - I"
    };

    public static readonly string[] RotorFirstWheelNames =
    {
        "I", "I", "II", "II", "III", "III"
    };

    private static readonly int[,] RotorStrides =
    {
        { 1, 3, 7, 3 }, // 0: I - II - III
        { 1, 7, 3, 7 }, // 1: I - III - II
        { 3, 1, 7, 3 }, // 2: II - I - III
        { 3, 7, 1, 9 }, // 3: II - III - I
        { 7, 1, 3, 7 }, // 4: III - I - II
        { 7, 3, 1, 9 }, // 5: III - II - I
    };

    private static readonly string[] Ch05Origins = { "8137", "0520", "0881" };
    private static readonly string[] Locations = { "0740", "0619", "1150", "1024", "8119", "8120", "8121", "8122" };
    private static readonly string[] Orders = { "8123", "8124", "8125", "8126", "2001" };
    private static readonly string[] Ch05Instructions = { "2045", "2190", "8131", "8132", "8133" };

    // CH-07 column semantic pools (Spec §4.3).
    private static readonly string[] Ch07Col0A = { "5502", "8136", "1440" };
    private static readonly string[] Ch07Col0B = { "8136", "8137", "0104", "5502" };
    private static readonly string[] Ch07Col1B = { "0520", "0215", "6618", "0412", "0104" };
    private static readonly string[] Ch07Col2B = { "0881", "0740", "0619", "1024", "1150", "8119", "8120", "8121", "8122" };
    private static readonly string[] Ch07Col3B = { "8134", "8135", "8139", "1299", "4017", "2190" };
    private static readonly string[] Ch07Col4A = { "3099", "0308", "7733" };
    private static readonly string[] Ch07Col4B = { "3099", "4017", "1299", "2190", "2001" };

    private static Dictionary<string, int> codebookDiffCounts;

    // Shared & CH-02 fields
    public int channel, expires, finished, topic, cribPos = -1;
    public string input = "", crib = "";
    public bool screened, hintUsed, routeSlip;
    public int credited = -1;

    // CH-05 stepping rotor fields
    public int cycleId;
    public int rotorOrder;
    public int trialRotorOrder;
    public bool isBait;
    public string baitCode = "";
    public int baitPos = -1;
    public int ch05FormatClue;
    public int eliminatedRotorMask;

    // CH-00 Academy interleaved telemetry pools
    private static readonly string[] Ch00KnownSectors = { "1024", "1150", "8119", "8120", "8121", "8122", "0740", "0619" };
    private static readonly string[] Ch00ExtraCodes = { "9003", "9006", "9005", "9007" };
    public const int Ch00ColCount = 5;

    // CH-00 interleaved frame fields
    public List<int> ch00ColPerm = new();
    public List<int> ch00ColShift = new();
    public List<int> ch00TrialOrder = new();
    public List<int> ch00TrialShift = new();
    public int ch00LockedMask;
    public bool ch00SyncUsed;
    public int ch00HintRow = -1;

    // CH-07 Venona twin-dispatch fields
    public List<string> second = new();
    public List<string> secondCipher = new();
    public List<string> padKeys = new();
    public List<string> trialPads = new();
    public int activeCol;
    public int activeRow;
    public int colHintIndex = -1;
    public int colHintRow = -1;
    public string colHintDecoy = "";

    public string Ch05Origin => plainGroups.Find(c => Array.IndexOf(Ch05Origins, c) >= 0);
    public int Ch05OriginPosition => plainGroups.IndexOf(Ch05Origin);
    public string Site => plainGroups.Find(c => Array.IndexOf(Locations, c) >= 0)
        ?? second.Find(c => Array.IndexOf(Locations, c) >= 0);
    public string Order => plainGroups.Find(c => Array.IndexOf(Orders, c) >= 0)
        ?? second.Find(c => Array.IndexOf(Orders, c) >= 0);
    public int SitePosition => plainGroups.IndexOf(Site);
    public int OrderPosition => plainGroups.IndexOf(Order);
    public string Subject => (8100 + topic).ToString();
    public int GroupTotal => plainGroups.Count + second.Count;

    public int Remaining => expires - Find.TickManager.TicksGame;
    public float Low => channel == 0 ? 3.2f : channel == 2 ? 14f : channel == 5 ? 8.5f : 17.2f;
    public float High => channel == 0 ? 3.9f : channel == 2 ? 15f : channel == 5 ? 9.2f : 18f;
    public string ChannelCode => $"CH-{channel:00}";
    public string Name => ChannelCode + " / " + ("LastAutumn_Channel" + channel).Translate();
    public string Band => $"{Low:F1}–{High:F1} MHz  {targetMode}";
    public string RotorOrderName => RotorOrderNames[Math.Clamp(rotorOrder, 0, RotorOrderNames.Length - 1)];

    public bool IsRotorEliminated(int order) =>
        order >= 0 && order < RotorOrderNames.Length && (eliminatedRotorMask & (1 << order)) != 0;

    public static string AddMod10(string a, string b)
    {
        if (a.NullOrEmpty() || a.Length != GroupLength || b.NullOrEmpty() || b.Length != GroupLength)
            return "----";
        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int da = a[i] - '0';
            int db = b[i] - '0';
            if (da < 0 || da > 9 || db < 0 || db > 9)
                return "----";
            buf[i] = (char)('0' + ((da + db) % 10));
        }
        return new string(buf);
    }

    public static string SubMod10(string a, string b)
    {
        if (a.NullOrEmpty() || a.Length != GroupLength || b.NullOrEmpty() || b.Length != GroupLength)
            return "----";
        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int da = a[i] - '0';
            int db = b[i] - '0';
            if (da < 0 || da > 9 || db < 0 || db > 9)
                return "----";
            buf[i] = (char)('0' + ((da - db + 10) % 10));
        }
        return new string(buf);
    }

    public static string EncryptCh05Group(string plainGroup, int groupIndex, int order, string baseKey)
    {
        if (plainGroup.NullOrEmpty() || plainGroup.Length != GroupLength ||
            baseKey.NullOrEmpty() || baseKey.Length != GroupLength ||
            order < 0 || order >= RotorOrderNames.Length)
            return "----";

        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int pd = plainGroup[i] - '0';
            int bd = baseKey[i] - '0';
            if (pd < 0 || pd > 9 || bd < 0 || bd > 9)
                return "----";
            int shift = (bd + groupIndex * RotorStrides[order, i]) % 10;
            buf[i] = (char)('0' + ((pd + shift) % 10));
        }
        return new string(buf);
    }

    public static string DecryptCh05Group(string cipherGroup, int groupIndex, int order, string baseKey)
    {
        if (cipherGroup.NullOrEmpty() || cipherGroup.Length != GroupLength ||
            baseKey.NullOrEmpty() || baseKey.Length != GroupLength ||
            order < 0 || order >= RotorOrderNames.Length)
            return "----";

        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int cd = cipherGroup[i] - '0';
            int bd = baseKey[i] - '0';
            if (cd < 0 || cd > 9 || bd < 0 || bd > 9)
                return "----";
            int shift = (bd + groupIndex * RotorStrides[order, i]) % 10;
            buf[i] = (char)('0' + ((cd - shift + 100) % 10));
        }
        return new string(buf);
    }

    public static string DeriveCh05BaseKey(string cipherGroup, string cribPlainGroup, int groupIndex, int order)
    {
        if (cipherGroup.NullOrEmpty() || cipherGroup.Length != GroupLength ||
            cribPlainGroup.NullOrEmpty() || cribPlainGroup.Length != GroupLength ||
            order < 0 || order >= RotorOrderNames.Length)
            return "----";

        char[] buf = new char[GroupLength];
        for (int i = 0; i < GroupLength; i++)
        {
            int cd = cipherGroup[i] - '0';
            int pd = cribPlainGroup[i] - '0';
            if (cd < 0 || cd > 9 || pd < 0 || pd > 9)
                return "----";
            int b = (cd - pd - groupIndex * RotorStrides[order, i] + 100) % 10;
            buf[i] = (char)('0' + b);
        }
        return new string(buf);
    }

    public static List<string> EncryptCh05Groups(IReadOnlyList<string> plain, int order, string baseKey)
    {
        var result = new List<string>(plain.Count);
        for (int g = 0; g < plain.Count; g++)
            result.Add(EncryptCh05Group(plain[g], g, order, baseKey));
        return result;
    }

    internal bool MatchesCh05(int candidateRotorOrder, string candidateBaseKey) =>
        candidateRotorOrder == rotorOrder && MatchesKey(candidateBaseKey);

    internal void ApplyBombesSweep()
    {
        screened = true;
        eliminatedRotorMask = 0;
        var wrong = new List<int>(5);
        for (int r = 0; r < RotorOrderNames.Length; r++)
        {
            if (r != rotorOrder)
                wrong.Add(r);
        }
        // Keep 1 random wrong order as a decoy, eliminate the other 4.
        int keepIndex = Rand.Range(0, wrong.Count);
        for (int i = 0; i < wrong.Count; i++)
        {
            if (i != keepIndex)
                eliminatedRotorMask |= 1 << wrong[i];
        }
        if (IsRotorEliminated(trialRotorOrder))
        {
            for (int r = 0; r < RotorOrderNames.Length; r++)
            {
                if (!IsRotorEliminated(r))
                {
                    trialRotorOrder = r;
                    break;
                }
            }
        }
    }

    internal void ApplyTutorialBombesSweep()
    {
        screened = true;
        // Eliminate wrong orders 1, 3, 4, 5; retain 0 (I-II-III decoy) and 2 (II-I-III true).
        eliminatedRotorMask = (1 << 1) | (1 << 3) | (1 << 4) | (1 << 5);
        if (IsRotorEliminated(trialRotorOrder))
            trialRotorOrder = 0;
    }

    internal int Ch05ClueAnchorPosition()
    {
        if (isBait && baitPos >= 0 && baitPos < plainGroups.Count)
            return baitPos;
        return ch05FormatClue switch
        {
            0 => Ch05OriginPosition,
            1 => SitePosition,
            _ => OrderPosition
        };
    }

    internal string BuildCh05OriginHint(LastAutumnRebelIntel intel)
    {
        string actual = Ch05Origin;
        var others = new List<string>(2);
        for (int i = 0; i < Ch05Origins.Length; i++)
        {
            if (Ch05Origins[i] != actual)
                others.Add(Ch05Origins[i]);
        }
        string decoy = others[Math.Abs(interceptId) % others.Count];
        string first = string.CompareOrdinal(actual, decoy) < 0 ? actual : decoy;
        string secondCode = first == actual ? decoy : actual;
        return "LastAutumn_Hint5Origin".Translate(
            Ch05OriginPosition + 1,
            intel.ReadGroup(first),
            intel.ReadGroup(secondCode));
    }

    private static Dictionary<string, int> GetCodebookDiffCounts()
    {
        if (codebookDiffCounts != null)
            return codebookDiffCounts;

        var entries = LastAutumnRebelIntel.AllCodebookEntries;
        var counts = new Dictionary<string, int>(entries.Length * entries.Length, StringComparer.Ordinal);
        for (int i = 0; i < entries.Length; i++)
        {
            string a = entries[i].Code;
            for (int j = 0; j < entries.Length; j++)
            {
                if (i == j) continue;
                string diff = SubMod10(a, entries[j].Code);
                counts.TryGetValue(diff, out int cur);
                counts[diff] = cur + 1;
            }
        }
        codebookDiffCounts = counts;
        return counts;
    }

    internal static bool IsUniqueCodebookDiff(string codeA, string codeB)
    {
        if (codeA.NullOrEmpty() || codeB.NullOrEmpty() || codeA == codeB)
            return false;
        string diff = SubMod10(codeA, codeB);
        return GetCodebookDiffCounts().TryGetValue(diff, out int count) && count == 1;
    }

    internal string TwinColumnDiff(int col)
    {
        if (col < 0 || col >= cipherGroups.Count || col >= secondCipher.Count)
            return "----";
        return SubMod10(cipherGroups[col], secondCipher[col]);
    }

    internal string GetTrialPad(int col) =>
        trialPads != null && col >= 0 && col < trialPads.Count ? (trialPads[col] ?? "") : "";

    internal void SetTrialPad(int col, string pad)
    {
        EnsureTrialPadsList();
        if (col >= 0 && col < GroupCount)
            trialPads[col] = pad ?? "";
    }

    internal void ClearAllTrialPads()
    {
        EnsureTrialPadsList();
        for (int i = 0; i < GroupCount; i++)
            trialPads[i] = "";
    }

    internal void EnsureTrialPadsList()
    {
        trialPads ??= new List<string>(GroupCount);
        while (trialPads.Count < GroupCount)
            trialPads.Add("");
    }

    internal void ApplyTwinTrialCode(int row, int col, string code)
    {
        if (col < 0 || col >= cipherGroups.Count || col >= secondCipher.Count)
            return;
        string cipher = row == 0 ? cipherGroups[col] : secondCipher[col];
        string pad = SubMod10(cipher, code);
        if (pad != "----")
            SetTrialPad(col, pad);
    }

    internal string DecryptTwinSlot(int row, int col)
    {
        string pad = GetTrialPad(col);
        if (pad.Length != GroupLength)
            return "----";
        string cipher = row == 0
            ? (col < cipherGroups.Count ? cipherGroups[col] : null)
            : (col < secondCipher.Count ? secondCipher[col] : null);
        return SubMod10(cipher, pad);
    }

    internal bool IsTwinColumnDualValid(int col)
    {
        string pad = GetTrialPad(col);
        if (pad.Length != GroupLength)
            return false;
        string a = DecryptTwinSlot(0, col);
        string b = DecryptTwinSlot(1, col);
        return LastAutumnRebelIntel.IsCodeValid(a) && LastAutumnRebelIntel.IsCodeValid(b);
    }

    internal bool IsTwinColumnCorrect(int col) =>
        col >= 0 && col < padKeys.Count &&
        string.Equals(GetTrialPad(col), padKeys[col], StringComparison.Ordinal);

    internal bool TwinMatch()
    {
        if (padKeys == null || padKeys.Count != GroupCount)
            return false;
        for (int i = 0; i < GroupCount; i++)
        {
            if (!IsTwinColumnCorrect(i))
                return false;
        }
        return true;
    }

    internal void EnsureCh07HintLocked(LastAutumnRebelIntel intel)
    {
        if (channel != 7 || colHintIndex >= 0 && colHintIndex < GroupCount && !colHintDecoy.NullOrEmpty())
            return;

        // Pick first unsolved column; fallback to 0.
        int col = -1;
        for (int i = 0; i < GroupCount; i++)
        {
            if (!IsTwinColumnCorrect(i))
            {
                col = i;
                break;
            }
        }
        if (col < 0)
            col = 0;

        string codeA = col < plainGroups.Count ? plainGroups[col] : "";
        string codeB = col < second.Count ? second[col] : "";
        bool knownA = intel.IsCodeKnown(codeA);
        bool knownB = intel.IsCodeKnown(codeB);

        int row;
        if (knownA && !knownB) row = 0;
        else if (!knownA && knownB) row = 1;
        else row = col == 1 ? 1 : 0; // Col 2 (index 1) has secret subject in A, known in B.

        string answer = row == 0 ? codeA : codeB;
        string[] pool = GetCh07ColumnPool(col);
        var decoys = new List<string>();
        for (int i = 0; i < pool.Length; i++)
        {
            if (pool[i] != answer && intel.IsCodeKnown(pool[i]) && !decoys.Contains(pool[i]))
                decoys.Add(pool[i]);
        }
        if (decoys.Count == 0)
        {
            // Fallback to any known codebook entry of same category.
            LastAutumnRebelIntel.TryGetCodebookEntry(answer, out KingdomCodebookEntry ansEntry);
            foreach (var e in LastAutumnRebelIntel.AllCodebookEntries)
            {
                if (e.Code != answer && intel.IsCodeKnown(e.Code) && e.CategoryKey == ansEntry.CategoryKey)
                    decoys.Add(e.Code);
            }
        }
        if (decoys.Count == 0)
        {
            foreach (var e in LastAutumnRebelIntel.AllCodebookEntries)
            {
                if (e.Code != answer && intel.IsCodeKnown(e.Code))
                {
                    decoys.Add(e.Code);
                    break;
                }
            }
        }

        colHintIndex = col;
        colHintRow = row;
        colHintDecoy = decoys.Count > 0 ? decoys[Rand.Range(0, decoys.Count)] : answer;
    }

    internal string BuildCh07HintText(LastAutumnRebelIntel intel)
    {
        EnsureCh07HintLocked(intel);
        int col = Math.Clamp(colHintIndex, 0, GroupCount - 1);
        int row = Math.Clamp(colHintRow, 0, 1);
        string answer = row == 0 ? plainGroups[col] : second[col];
        string decoy = colHintDecoy.NullOrEmpty() ? answer : colHintDecoy;
        string first = string.CompareOrdinal(answer, decoy) < 0 ? answer : decoy;
        string secondCode = first == answer ? decoy : answer;
        string rowLabel = row == 0 ? "A" : "B";
        return "LastAutumn_Hint7".Translate(
            col + 1,
            rowLabel,
            intel.ReadGroup(first),
            intel.ReadGroup(secondCode));
    }

    private static string[] GetCh07ColumnPool(int col)
    {
        return col switch
        {
            0 => new[] { "5502", "8136", "1440", "8137", "0104" },
            1 => new[] { "8114", "8115", "8116", "8117", "8118", "0520", "0215", "6618", "0412", "0104" },
            2 => Ch07Col2B,
            3 => new[] { "8123", "8124", "8125", "8126", "2001", "8134", "8135", "8139", "1299", "4017", "2190" },
            _ => new[] { "3099", "0308", "7733", "4017", "1299", "2190", "2001" }
        };
    }

    private static bool TryPickCh07ColumnPair(IReadOnlyList<string> poolA, IReadOnlyList<string> poolB,
        bool allowSwap, out string codeA, out string codeB)
    {
        var valid = new List<(string a, string b)>();
        for (int i = 0; i < poolA.Count; i++)
        {
            string a = poolA[i];
            for (int j = 0; j < poolB.Count; j++)
            {
                string b = poolB[j];
                if (a == b) continue;
                if (!LastAutumnRebelIntel.IsCodeDefaultKnown(a) && !LastAutumnRebelIntel.IsCodeDefaultKnown(b))
                    continue;
                if (!IsUniqueCodebookDiff(a, b))
                    continue;
                valid.Add((a, b));
            }
        }
        if (valid.Count == 0)
        {
            codeA = "5502";
            codeB = "8136";
            return false;
        }
        var chosen = valid[Rand.Range(0, valid.Count)];
        if (allowSwap && Rand.Bool)
        {
            codeA = chosen.b;
            codeB = chosen.a;
        }
        else
        {
            codeA = chosen.a;
            codeB = chosen.b;
        }
        return true;
    }

    private void BuildCh07VenonaPayload()
    {
        string subject = Subject;
        plainGroups = new List<string>(GroupCount);
        second = new List<string>(GroupCount);

        // Col 1 (index 0): Callsign / Clearance (safe to swap A/B)
        TryPickCh07ColumnPair(Ch07Col0A, Ch07Col0B, allowSwap: true, out string a0, out string b0);
        plainGroups.Add(a0);
        second.Add(b0);

        // Col 2 (index 1): Top-secret Subject in A, known force/target in B
        TryPickCh07ColumnPair(new[] { subject }, Ch07Col1B, allowSwap: false, out string a1, out string b1);
        plainGroups.Add(a1);
        second.Add(b1);

        // Col 3 (index 2): Site / Location (keep a Location in A for Report(p))
        TryPickCh07ColumnPair(Locations, Ch07Col2B, allowSwap: false, out string a2, out string b2);
        if (Array.IndexOf(Locations, b2) >= 0 && Rand.Bool)
            (a2, b2) = (b2, a2);
        plainGroups.Add(a2);
        second.Add(b2);

        // Col 4 (index 3): Schedule / Directive (keep Order in A for Report(p))
        TryPickCh07ColumnPair(Orders, Ch07Col3B, allowSwap: false, out string a3, out string b3);
        plainGroups.Add(a3);
        second.Add(b3);

        // Col 5 (index 4): Instruction / Closing (safe to swap A/B)
        TryPickCh07ColumnPair(Ch07Col4A, Ch07Col4B, allowSwap: true, out string a4, out string b4);
        plainGroups.Add(a4);
        second.Add(b4);

        // 5 distinct non-degenerate random 4-digit pads
        padKeys = new List<string>(GroupCount);
        cipherGroups = new List<string>(GroupCount);
        secondCipher = new List<string>(GroupCount);
        for (int i = 0; i < GroupCount; i++)
        {
            string pad;
            int guard = 0;
            do
            {
                pad = GenerateKey4();
                guard++;
            } while (padKeys.Contains(pad) && guard < 32);

            padKeys.Add(pad);
            cipherGroups.Add(AddMod10(plainGroups[i], pad));
            secondCipher.Add(AddMod10(second[i], pad));
        }

        trialPads = new List<string>(GroupCount) { "", "", "", "", "" };
        activeCol = 0;
        activeRow = 0;
        colHintIndex = -1;
        colHintRow = -1;
        colHintDecoy = "";
    }

    internal bool VerifyCh07Invariants(out string failure)
    {
        if (plainGroups == null || plainGroups.Count != GroupCount ||
            second == null || second.Count != GroupCount ||
            padKeys == null || padKeys.Count != GroupCount ||
            cipherGroups == null || cipherGroups.Count != GroupCount ||
            secondCipher == null || secondCipher.Count != GroupCount)
        {
            failure = "Invalid list lengths";
            return false;
        }
        var seenPads = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < GroupCount; i++)
        {
            string a = plainGroups[i], b = second[i], pad = padKeys[i];
            if (a == b) { failure = $"Col {i}: zero diff ({a})"; return false; }
            if (!LastAutumnRebelIntel.IsCodeDefaultKnown(a) && !LastAutumnRebelIntel.IsCodeDefaultKnown(b))
            {
                failure = $"Col {i}: no default-known entry ({a}, {b})";
                return false;
            }
            if (!IsUniqueCodebookDiff(a, b))
            {
                failure = $"Col {i}: non-unique diff ({a}, {b})";
                return false;
            }
            if (!seenPads.Add(pad))
            {
                failure = $"Col {i}: duplicate pad ({pad})";
                return false;
            }
            if (cipherGroups[i] != AddMod10(a, pad) || secondCipher[i] != AddMod10(b, pad))
            {
                failure = $"Col {i}: cipher mismatch";
                return false;
            }
        }
        if (Site.NullOrEmpty() || Order.NullOrEmpty() || !plainGroups.Contains(Subject))
        {
            failure = "Missing Subject/Site/Order in plainGroups";
            return false;
        }
        failure = null;
        return true;
    }

    private void BuildCh05Payload(int targetCycleId, int targetRotorOrder, string targetBaseKey,
        bool bait, string targetBaitCode)
    {
        cycleId = targetCycleId;
        rotorOrder = Math.Clamp(targetRotorOrder, 0, RotorOrderNames.Length - 1);
        key4 = !targetBaseKey.NullOrEmpty() && targetBaseKey.Length == GroupLength ? targetBaseKey : GenerateKey4();
        trialRotorOrder = 0;
        isBait = bait;
        baitCode = bait ? (targetBaitCode ?? "") : "";
        eliminatedRotorMask = 0;
        screened = false;
        input = "";
        cribPos = -1;
        crib = "";

        string subject = Subject;
        List<string> bestPlain = null;
        List<string> bestCipher = null;
        int bestClue = 0;
        int bestBaitPos = -1;

        for (int attempt = 0; attempt < 16; attempt++)
        {
            string origin = Rand.Element(Ch05Origins);
            string location = Rand.Element(Locations);
            string order = Rand.Element(Orders);
            string instruction = Rand.Element(Ch05Instructions);

            if (isBait && !baitCode.NullOrEmpty())
            {
                if (Array.IndexOf(Ch05Origins, baitCode) >= 0) origin = baitCode;
                else if (Array.IndexOf(Locations, baitCode) >= 0) location = baitCode;
                else if (Array.IndexOf(Orders, baitCode) >= 0) order = baitCode;
            }

            var groups = new List<string> { origin, subject, location, order, instruction };
            if (Rand.Bool) groups.Reverse();
            int shift = Rand.Range(0, GroupCount);
            for (int s = 0; s < shift; s++)
            {
                groups.Add(groups[0]);
                groups.RemoveAt(0);
            }

            int clue = Rand.Range(0, 3);
            int anchor = isBait
                ? groups.IndexOf(baitCode)
                : clue == 0 ? groups.IndexOf(origin)
                : clue == 1 ? groups.IndexOf(location)
                : groups.IndexOf(order);
            if (anchor < 0) anchor = 0;

            var ciphers = EncryptCh05Groups(groups, rotorOrder, key4);

            bestPlain = groups;
            bestCipher = ciphers;
            bestClue = clue;
            bestBaitPos = isBait ? anchor : -1;

            // Anti-false-positive check: under every wrong rotor order, deriving baseKey from the
            // anchor's true plaintext must yield <= 1 valid codebook hit among the remaining 4 groups.
            bool clean = true;
            for (int r = 0; r < RotorOrderNames.Length; r++)
            {
                if (r == rotorOrder) continue;
                string derived = DeriveCh05BaseKey(ciphers[anchor], groups[anchor], anchor, r);
                int validOther = 0;
                for (int g = 0; g < GroupCount; g++)
                {
                    if (g == anchor) continue;
                    string decoded = DecryptCh05Group(ciphers[g], g, r, derived);
                    if (LastAutumnRebelIntel.IsCodeValid(decoded))
                        validOther++;
                }
                if (validOther > 1)
                {
                    clean = false;
                    break;
                }
            }
            if (clean)
                break;
        }

        plainGroups = bestPlain;
        cipherGroups = bestCipher;
        ch05FormatClue = bestClue;
        baitPos = bestBaitPos;
    }

    private static int ComputeChecksumDigit(string code4)
    {
        if (code4.NullOrEmpty() || code4.Length != GroupLength)
            return 0;
        int sum = 0;
        for (int i = 0; i < GroupLength; i++)
            sum += code4[i] - '0';
        return ((sum % 10) + 10) % 10;
    }

    internal void EnsureCh00TrialLists()
    {
        if (ch00TrialOrder == null || ch00TrialOrder.Count != Ch00ColCount)
            ch00TrialOrder = new List<int> { 0, 1, 2, 3, 4 };
        if (ch00TrialShift == null || ch00TrialShift.Count != Ch00ColCount)
            ch00TrialShift = new List<int> { 0, 0, 0, 0, 0 };
        if (ch00ColPerm == null || ch00ColPerm.Count != Ch00ColCount)
            ch00ColPerm = new List<int> { 0, 1, 2, 3, 4 };
        if (ch00ColShift == null || ch00ColShift.Count != Ch00ColCount)
            ch00ColShift = new List<int> { 0, 0, 0, 0, 0 };
    }

    internal bool IsCh00LogicalColLocked(int logicalCol) =>
        logicalCol >= 0 && logicalCol < Ch00ColCount && (ch00LockedMask & (1 << logicalCol)) != 0;

    internal void GetCh00ShiftedRxCols(out int s1, out int s2)
    {
        s1 = -1;
        s2 = -1;
        if (ch00ColShift == null)
            return;
        for (int j = 0; j < ch00ColShift.Count; j++)
        {
            if (ch00ColShift[j] != 0)
            {
                if (s1 < 0) s1 = j;
                else if (s2 < 0) s2 = j;
            }
        }
    }

    internal bool IsCh00RxColShifted(int rxCol) =>
        ch00ColShift != null && rxCol >= 0 && rxCol < ch00ColShift.Count && ch00ColShift[rxCol] != 0;

    internal int GetCh00TrialDigit(int row, int logicalCol)
    {
        EnsureCh00TrialLists();
        if (row < 0 || row >= GroupCount || logicalCol < 0 || logicalCol >= Ch00ColCount ||
            cipherGroups == null || cipherGroups.Count != GroupCount)
        {
            return 0;
        }

        int j = ch00TrialOrder[logicalCol];
        int shift = ch00TrialShift[j];
        int srcRow = ((row - shift) % GroupCount + GroupCount) % GroupCount;
        string cipherRow = cipherGroups[srcRow];
        if (cipherRow.NullOrEmpty() || j >= cipherRow.Length)
            return 0;
        return cipherRow[j] - '0';
    }

    internal string GetCh00TrialCode(int row)
    {
        char[] buf = new char[GroupLength];
        for (int c = 0; c < GroupLength; c++)
            buf[c] = (char)('0' + GetCh00TrialDigit(row, c));
        return new string(buf);
    }

    internal bool IsCh00RowChecksumValid(int row)
    {
        int sum = 0;
        for (int c = 0; c < GroupLength; c++)
            sum += GetCh00TrialDigit(row, c);
        return (sum % 10) == GetCh00TrialDigit(row, 4);
    }

    internal bool IsCh00Solved()
    {
        if (channel != 0 || cipherGroups == null || cipherGroups.Count != GroupCount)
            return false;

        for (int r = 0; r < GroupCount; r++)
        {
            if (!LastAutumnRebelIntel.IsCodeValid(GetCh00TrialCode(r)))
                return false;
            if (!IsCh00RowChecksumValid(r))
                return false;
        }
        return true;
    }

    internal bool SwapCh00LogicalCols(int c1, int c2)
    {
        EnsureCh00TrialLists();
        if (c1 < 0 || c1 >= Ch00ColCount || c2 < 0 || c2 >= Ch00ColCount || c1 == c2)
            return false;
        if (IsCh00LogicalColLocked(c1) || IsCh00LogicalColLocked(c2))
            return false;

        (ch00TrialOrder[c1], ch00TrialOrder[c2]) = (ch00TrialOrder[c2], ch00TrialOrder[c1]);
        return true;
    }

    internal bool AdjustCh00ColShift(int logicalCol, int delta)
    {
        EnsureCh00TrialLists();
        if (logicalCol < 0 || logicalCol >= Ch00ColCount || IsCh00LogicalColLocked(logicalCol))
            return false;

        int rx = ch00TrialOrder[logicalCol];
        ch00TrialShift[rx] = ((ch00TrialShift[rx] + delta) % GroupCount + GroupCount) % GroupCount;
        return true;
    }

    internal void ResetCh00Trial()
    {
        EnsureCh00TrialLists();
        var usedRx = new HashSet<int>();
        for (int c = 0; c < Ch00ColCount; c++)
        {
            if (IsCh00LogicalColLocked(c))
                usedRx.Add(ch00TrialOrder[c]);
        }

        int nextRx = 0;
        for (int c = 0; c < Ch00ColCount; c++)
        {
            if (IsCh00LogicalColLocked(c))
                continue;
            while (usedRx.Contains(nextRx))
                nextRx++;
            ch00TrialOrder[c] = nextRx;
            ch00TrialShift[nextRx] = 0;
            usedRx.Add(nextRx);
        }
    }

    internal bool ApplyCh00TowerSync(out int lockedCol)
    {
        lockedCol = -1;
        if (channel != 0 || ch00SyncUsed)
            return false;

        EnsureCh00TrialLists();
        // Prefer locking CHK column (4), then column 0, then first unlocked column.
        int[] preference = { 4, 0, 1, 2, 3 };
        for (int i = 0; i < preference.Length; i++)
        {
            int c = preference[i];
            if (!IsCh00LogicalColLocked(c))
            {
                lockedCol = c;
                break;
            }
        }
        if (lockedCol < 0)
            return false;

        int trueRx = ch00ColPerm[lockedCol];
        int currentPos = ch00TrialOrder.IndexOf(trueRx);
        if (currentPos >= 0 && currentPos != lockedCol)
            (ch00TrialOrder[lockedCol], ch00TrialOrder[currentPos]) = (ch00TrialOrder[currentPos], ch00TrialOrder[lockedCol]);

        ch00TrialShift[trueRx] = ch00ColShift[trueRx];
        ch00LockedMask |= 1 << lockedCol;
        ch00SyncUsed = true;
        return true;
    }

    internal void EnsureCh00HintRowLocked(LastAutumnRebelIntel intel)
    {
        if (channel != 0 || (ch00HintRow >= 0 && ch00HintRow < plainGroups.Count))
            return;

        // Prefer revealing a known anchor row (9001, 9002, 9004)
        string[] preferred = { "9001", "9002", "9004" };
        for (int i = 0; i < preferred.Length; i++)
        {
            int idx = plainGroups.IndexOf(preferred[i]);
            if (idx >= 0 && intel.IsCodeKnown(plainGroups[idx]))
            {
                ch00HintRow = idx;
                return;
            }
        }

        for (int r = 0; r < plainGroups.Count; r++)
        {
            if (intel.IsCodeKnown(plainGroups[r]))
            {
                ch00HintRow = r;
                return;
            }
        }

        ch00HintRow = 0;
    }

    internal string BuildCh00HintText(LastAutumnRebelIntel intel)
    {
        EnsureCh00HintRowLocked(intel);
        int r = Math.Clamp(ch00HintRow, 0, plainGroups.Count - 1);
        string code = plainGroups[r];
        return "LastAutumn_Hint0".Translate(r + 1, code, intel.ReadGroup(code));
    }

    private static int CountValidCh00Permutations(List<string> ciphers, List<int> trueShift)
    {
        int[,] unshifted = new int[GroupCount, Ch00ColCount];
        for (int r = 0; r < GroupCount; r++)
        {
            for (int j = 0; j < Ch00ColCount; j++)
            {
                int srcRow = ((r - trueShift[j]) % GroupCount + GroupCount) % GroupCount;
                unshifted[r, j] = ciphers[srcRow][j] - '0';
            }
        }

        int[] perm = { 0, 1, 2, 3, 4 };
        char[] buf = new char[GroupLength];
        int validCount = 0;

        do
        {
            bool allOk = true;
            for (int r = 0; r < GroupCount; r++)
            {
                int sum = 0;
                for (int c = 0; c < GroupLength; c++)
                {
                    int d = unshifted[r, perm[c]];
                    buf[c] = (char)('0' + d);
                    sum += d;
                }
                if ((sum % 10) != unshifted[r, perm[4]])
                {
                    allOk = false;
                    break;
                }
                if (!LastAutumnRebelIntel.IsCodeValid(new string(buf)))
                {
                    allOk = false;
                    break;
                }
            }
            if (allOk)
            {
                validCount++;
                if (validCount > 1)
                    return validCount;
            }
        }
        while (NextPermutation(perm));

        return validCount;
    }

    private static bool NextPermutation(int[] a)
    {
        int i = a.Length - 2;
        while (i >= 0 && a[i] >= a[i + 1])
            i--;
        if (i < 0)
            return false;
        int j = a.Length - 1;
        while (a[j] <= a[i])
            j--;
        (a[i], a[j]) = (a[j], a[i]);
        Array.Reverse(a, i + 1, a.Length - i - 1);
        return true;
    }

    private void BuildCh00Payload()
    {
        List<string> bestPlain = null;
        List<string> bestCipher = null;
        List<int> bestPerm = null;
        List<int> bestShift = null;

        for (int attempt = 0; attempt < 32; attempt++)
        {
            var rows = new List<string>(GroupCount)
            {
                "9001",
                "9002",
                "9004",
                Rand.Element(Ch00KnownSectors),
                Rand.Element(Ch00ExtraCodes)
            };
            rows.Shuffle();

            // Build P* (5x5)
            int[,] pStar = new int[GroupCount, Ch00ColCount];
            for (int r = 0; r < GroupCount; r++)
            {
                for (int c = 0; c < GroupLength; c++)
                    pStar[r, c] = rows[r][c] - '0';
                pStar[r, 4] = ComputeChecksumDigit(rows[r]);
            }

            // Pick column permutation with <= 1 fixed point
            var perm = new List<int> { 0, 1, 2, 3, 4 };
            for (int pTry = 0; pTry < 16; pTry++)
            {
                perm.Shuffle();
                int fixedPts = 0;
                for (int c = 0; c < Ch00ColCount; c++)
                    if (perm[c] == c) fixedPts++;
                if (fixedPts <= 1)
                    break;
            }

            int[] invPerm = new int[Ch00ColCount];
            for (int c = 0; c < Ch00ColCount; c++)
                invPerm[perm[c]] = c;

            // Pick 2 distinct RX columns with non-zero shift in 1..4
            var shift = new List<int> { 0, 0, 0, 0, 0 };
            int s1 = Rand.Range(0, Ch00ColCount);
            int s2;
            do s2 = Rand.Range(0, Ch00ColCount);
            while (s2 == s1);
            shift[s1] = Rand.RangeInclusive(1, 4);
            shift[s2] = Rand.RangeInclusive(1, 4);

            // Build interleaved cipher matrix M[r][j] = P*[(r + shift[j]) % 5][invPerm[j]]
            var ciphers = new List<string>(GroupCount);
            char[] rowBuf = new char[Ch00ColCount];
            for (int r = 0; r < GroupCount; r++)
            {
                for (int j = 0; j < Ch00ColCount; j++)
                {
                    int srcRow = (r + shift[j]) % GroupCount;
                    rowBuf[j] = (char)('0' + pStar[srcRow, invPerm[j]]);
                }
                ciphers.Add(new string(rowBuf));
            }

            bestPlain = rows;
            bestCipher = ciphers;
            bestPerm = perm;
            bestShift = shift;

            // Check invariant 1: 0 valid codebook rows in initial scrambled state
            bool initialClean = true;
            for (int r = 0; r < GroupCount; r++)
            {
                if (LastAutumnRebelIntel.IsCodeValid(ciphers[r].Substring(0, GroupLength)))
                {
                    initialClean = false;
                    break;
                }
            }
            if (!initialClean)
                continue;

            // Check invariant 2: unique valid permutation among all 5! = 120 arrangements
            if (CountValidCh00Permutations(ciphers, shift) == 1)
                break;
        }

        plainGroups = bestPlain;
        cipherGroups = bestCipher;
        ch00ColPerm = bestPerm;
        ch00ColShift = bestShift;
        ch00TrialOrder = new List<int> { 0, 1, 2, 3, 4 };
        ch00TrialShift = new List<int> { 0, 0, 0, 0, 0 };
        ch00LockedMask = 0;
        ch00SyncUsed = false;
        ch00HintRow = -1;
    }

    internal bool VerifyCh00Invariants(out string failure)
    {
        if (channel != 0 || plainGroups == null || plainGroups.Count != GroupCount ||
            cipherGroups == null || cipherGroups.Count != GroupCount ||
            ch00ColPerm == null || ch00ColPerm.Count != Ch00ColCount ||
            ch00ColShift == null || ch00ColShift.Count != Ch00ColCount)
        {
            failure = "Invalid CH-00 list lengths";
            return false;
        }

        int knownCount = 0;
        for (int r = 0; r < GroupCount; r++)
        {
            if (LastAutumnRebelIntel.IsCodeDefaultKnown(plainGroups[r]))
                knownCount++;
            if (cipherGroups[r].NullOrEmpty() || cipherGroups[r].Length != Ch00ColCount)
            {
                failure = $"Cipher row {r} invalid length";
                return false;
            }
            if (LastAutumnRebelIntel.IsCodeValid(cipherGroups[r].Substring(0, GroupLength)))
            {
                failure = $"Initial row {r} accidentally valid ({cipherGroups[r]})";
                return false;
            }
        }
        if (knownCount < 4)
        {
            failure = $"Only {knownCount} default-known rows (<4)";
            return false;
        }

        int shiftedCount = 0;
        for (int j = 0; j < Ch00ColCount; j++)
            if (ch00ColShift[j] != 0) shiftedCount++;
        if (shiftedCount != 2)
        {
            failure = $"Expected 2 shifted RX cols, got {shiftedCount}";
            return false;
        }

        int uniqueSolutions = CountValidCh00Permutations(cipherGroups, ch00ColShift);
        if (uniqueSolutions != 1)
        {
            failure = $"Expected 1 unique permutation solution, got {uniqueSolutions}";
            return false;
        }

        failure = null;
        return true;
    }

    public static InterceptMessage CreateCh00(int id)
    {
        var m = new InterceptMessage
        {
            interceptId = id,
            channel = 0,
            expires = Find.TickManager.TicksGame + LastAutumnRebelIntel.Ch00SignalLifetimeDays * GenDate.TicksPerDay,
            dtgStamp = TransmissionTime(),
            targetMode = InterceptDemodMode.RTTY,
            rewardIntel = 0,
            topic = 0
        };
        m.targetFrequency = Rand.RangeInclusive((int)Math.Round(m.Low * 20), (int)Math.Round(m.High * 20)) / 20f;
        m.SetStations();
        m.BuildCh00Payload();
        return m;
    }

    public static InterceptMessage CreateCh05(int id, int cycleId, int rotorOrder, string baseKey,
        bool isBait = false, string baitCode = "")
    {
        var m = new InterceptMessage
        {
            interceptId = id,
            channel = 5,
            expires = Find.TickManager.TicksGame + GenDate.TicksPerDay,
            dtgStamp = TransmissionTime(),
            targetMode = InterceptDemodMode.CW,
            rewardIntel = isBait ? LastAutumnRebelIntel.Ch05BaitRewardIntel : LastAutumnRebelIntel.Ch05BaseRewardIntel,
            topic = Rand.Range(8, 14)
        };
        m.targetFrequency = Rand.RangeInclusive((int)Math.Round(m.Low * 20), (int)Math.Round(m.High * 20)) / 20f;
        m.SetStations();
        m.BuildCh05Payload(cycleId, rotorOrder, baseKey, isBait, baitCode);
        return m;
    }

    public static InterceptMessage Create(int id, int ch)
    {
        if (ch == 0)
            return CreateCh00(id);
        if (ch == 5)
            return CreateCh05(id, 1, Rand.Range(0, RotorOrderNames.Length), GenerateKey4());

        var m = new InterceptMessage
        {
            interceptId = id,
            channel = ch,
            expires = Find.TickManager.TicksGame + GenDate.TicksPerDay,
            dtgStamp = TransmissionTime(),
            targetMode = ch == 2 ? InterceptDemodMode.RTTY : InterceptDemodMode.BURST,
            rewardIntel = ch == 2 ? BaseIntelReward : 40,
            topic = ch == 2 ? Rand.Range(0, 8) : Rand.Range(14, 19)
        };
        m.targetFrequency = Rand.RangeInclusive((int)Math.Round(m.Low * 20), (int)Math.Round(m.High * 20)) / 20f;
        m.SetStations();

        if (ch == 2)
        {
            string origin = Rand.Element("0104", "8138");
            string instruction = Rand.Element("3099", "1299", "4017", "8127", "8128", "8129", "8130");
            m.plainGroups = new List<string>
            {
                origin, m.Subject, Rand.Element(Locations), Rand.Element(Orders), instruction
            };
            // Dispatch forms vary in field order. Location and schedule are always familiar.
            m.routeSlip = Rand.Bool;
            if (Rand.Bool) m.plainGroups.Reverse();
            int shift = Rand.Range(0, GroupCount);
            for (int i = 0; i < shift; i++)
            {
                m.plainGroups.Add(m.plainGroups[0]);
                m.plainGroups.RemoveAt(0);
            }
            m.key4 = GenerateKey4();
            m.cipherGroups = EncryptGroups(m.plainGroups, m.key4);
            return m;
        }

        // CH-07: Venona two-time pad
        m.BuildCh07VenonaPayload();
        return m;
    }

    internal static InterceptMessage CreateTutorialCh02()
    {
        var m = new InterceptMessage
        {
            interceptId = 0,
            channel = 2,
            expires = int.MaxValue,
            dtgStamp = "0615Z",
            targetMode = InterceptDemodMode.RTTY,
            targetFrequency = 14.40f,
            rewardIntel = 0,
            topic = 0,
            routeSlip = true,
            batchClueRevealed = true,
            key4 = "2514",
            plainGroups = new List<string> { "0104", "8100", "0740", "8123", "3099" }
        };
        m.cipherGroups = EncryptGroups(m.plainGroups, m.key4);
        m.SetTutorialStations(pubStep: 124, intStep: 220, variant: 0);
        return m;
    }

    internal static InterceptMessage CreateTutorialCh05Main()
    {
        var m = new InterceptMessage
        {
            interceptId = 0,
            channel = 5,
            expires = int.MaxValue,
            dtgStamp = "0840Z",
            targetMode = InterceptDemodMode.CW,
            targetFrequency = 8.80f,
            rewardIntel = 0,
            topic = 8,
            cycleId = 0,
            rotorOrder = 2, // II - I - III
            trialRotorOrder = 0, // Intentionally wrong initial order (I - II - III)
            key4 = "3142",
            isBait = true,
            baitCode = "8119",
            baitPos = 1,
            ch05FormatClue = 1,
            plainGroups = new List<string> { "8137", "8119", "8108", "8123", "2190" }
        };
        m.cipherGroups = EncryptCh05Groups(m.plainGroups, m.rotorOrder, m.key4);
        m.SetTutorialStations(pubStep: 112, intStep: 270, variant: 1);
        m.MarkCaptured();
        return m;
    }

    internal static InterceptMessage CreateTutorialCh05Peer()
    {
        var m = new InterceptMessage
        {
            interceptId = 99,
            channel = 5,
            expires = int.MaxValue,
            dtgStamp = "0915Z",
            targetMode = InterceptDemodMode.CW,
            targetFrequency = 8.95f,
            rewardIntel = 0,
            topic = 9,
            cycleId = 0,
            rotorOrder = 2,
            key4 = "3142",
            plainGroups = new List<string> { "0520", "8109", "1024", "8125", "2190" }
        };
        m.cipherGroups = EncryptCh05Groups(m.plainGroups, m.rotorOrder, m.key4);
        m.SetTutorialStations(pubStep: 112, intStep: 270, variant: 1);
        m.MarkCaptured();
        return m;
    }

    internal static InterceptMessage CreateTutorialCh07()
    {
        var m = new InterceptMessage
        {
            interceptId = 0,
            channel = 7,
            expires = int.MaxValue,
            dtgStamp = "2115Z",
            targetMode = InterceptDemodMode.BURST,
            targetFrequency = 17.60f,
            rewardIntel = 0,
            topic = 15,
            plainGroups = new List<string> { "5502", "8115", "0740", "8123", "3099" },
            second = new List<string> { "8136", "0520", "0881", "1299", "4017" },
            padKeys = new List<string> { "3914", "6281", "4725", "1853", "7346" },
            trialPads = new List<string> { "", "", "", "", "" },
            activeCol = 0,
            activeRow = 0,
            colHintIndex = 2,
            colHintRow = 0,
            colHintDecoy = "8119"
        };
        m.cipherGroups = new List<string>(GroupCount);
        m.secondCipher = new List<string>(GroupCount);
        for (int i = 0; i < GroupCount; i++)
        {
            m.cipherGroups.Add(AddMod10(m.plainGroups[i], m.padKeys[i]));
            m.secondCipher.Add(AddMod10(m.second[i], m.padKeys[i]));
        }
        m.SetTutorialStations(pubStep: 100, intStep: 230, variant: 2);
        m.MarkCaptured();
        return m;
    }

    internal void MigrateLegacyCh05(int targetCycleId, int targetRotorOrder, string targetBaseKey)
    {
        cycleId = targetCycleId;
        rotorOrder = Math.Clamp(targetRotorOrder, 0, RotorOrderNames.Length - 1);
        key4 = targetBaseKey;
        trialRotorOrder = 0;
        isBait = false;
        baitCode = "";
        baitPos = -1;
        ch05FormatClue = 0;
        eliminatedRotorMask = 0;
        screened = false;
        input = "";
        cribPos = -1;
        crib = "";
        if (plainGroups == null || plainGroups.Count != GroupCount)
        {
            BuildCh05Payload(targetCycleId, targetRotorOrder, targetBaseKey, false, "");
            return;
        }
        cipherGroups = EncryptCh05Groups(plainGroups, rotorOrder, key4);
    }

    private void SaveBoard()
    {
        Scribe_Values.Look(ref channel, "channel");
        Scribe_Values.Look(ref expires, "expires");
        Scribe_Values.Look(ref finished, "finished");
        Scribe_Values.Look(ref topic, "topic");
        Scribe_Values.Look(ref cribPos, "cribPos", -1);
        Scribe_Values.Look(ref input, "input", "");
        Scribe_Values.Look(ref crib, "crib", "");
        Scribe_Values.Look(ref credited, "credited", -1);
        Scribe_Values.Look(ref routeSlip, "routeSlip");
        Scribe_Values.Look(ref hintUsed, "hintUsed");
        Scribe_Values.Look(ref screened, "screened");

        // CH-05 fields
        Scribe_Values.Look(ref cycleId, "cycleId");
        Scribe_Values.Look(ref rotorOrder, "rotorOrder");
        Scribe_Values.Look(ref trialRotorOrder, "trialRotorOrder");
        Scribe_Values.Look(ref isBait, "isBait");
        Scribe_Values.Look(ref baitCode, "baitCode", "");
        Scribe_Values.Look(ref baitPos, "baitPos", -1);
        Scribe_Values.Look(ref ch05FormatClue, "ch05FormatClue");
        Scribe_Values.Look(ref eliminatedRotorMask, "eliminatedRotorMask");

        // CH-07 fields
        Scribe_Collections.Look(ref second, "second", LookMode.Value);
        Scribe_Collections.Look(ref secondCipher, "secondCipher", LookMode.Value);
        Scribe_Collections.Look(ref padKeys, "padKeys", LookMode.Value);
        Scribe_Collections.Look(ref trialPads, "trialPads", LookMode.Value);
        Scribe_Values.Look(ref activeCol, "activeCol");
        Scribe_Values.Look(ref activeRow, "activeRow");
        Scribe_Values.Look(ref colHintIndex, "colHintIndex", -1);
        Scribe_Values.Look(ref colHintRow, "colHintRow", -1);
        Scribe_Values.Look(ref colHintDecoy, "colHintDecoy", "");

        // CH-00 interleaved frame fields
        Scribe_Collections.Look(ref ch00ColPerm, "ch00ColPerm", LookMode.Value);
        Scribe_Collections.Look(ref ch00ColShift, "ch00ColShift", LookMode.Value);
        Scribe_Collections.Look(ref ch00TrialOrder, "ch00TrialOrder", LookMode.Value);
        Scribe_Collections.Look(ref ch00TrialShift, "ch00TrialShift", LookMode.Value);
        Scribe_Values.Look(ref ch00LockedMask, "ch00LockedMask", 0);
        Scribe_Values.Look(ref ch00SyncUsed, "ch00SyncUsed", false);
        Scribe_Values.Look(ref ch00HintRow, "ch00HintRow", -1);
    }

    private void PostLoadMigrateBoard()
    {
        second ??= new List<string>();
        secondCipher ??= new List<string>();
        padKeys ??= new List<string>();
        trialPads ??= new List<string>();
        input ??= "";
        crib ??= "";
        baitCode ??= "";
        colHintDecoy ??= "";

        if (Solved && credited < 0)
            credited = RewardIntel; // Old archives paid in full.

        if (channel == 2 && cribPos < 0)
            crib = "";

        if (channel == 5)
        {
            rotorOrder = Math.Clamp(rotorOrder, 0, RotorOrderNames.Length - 1);
            trialRotorOrder = Math.Clamp(trialRotorOrder, 0, RotorOrderNames.Length - 1);
        }

        if (channel == 0)
        {
            EnsureCh00TrialLists();
            if (!Solved && (cipherGroups.Count != GroupCount || cipherGroups[0].Length != Ch00ColCount))
                BuildCh00Payload();
        }

        if (channel == 7)
        {
            activeCol = Math.Clamp(activeCol, 0, GroupCount - 1);
            activeRow = Math.Clamp(activeRow, 0, 1);
            if (!Solved && (padKeys.Count != GroupCount || secondCipher.Count != GroupCount ||
                            cipherGroups.Count != GroupCount || second.Count != GroupCount))
            {
                // Seamless migration from legacy strip-repair CH-07 saves.
                topic = Math.Clamp(topic, 14, 18);
                BuildCh07VenonaPayload();
                hintUsed = false;
            }
            EnsureTrialPadsList();
        }
    }
}

public sealed partial class LastAutumnRebelIntel
{
    internal const int Ch05CycleDurationDays = 4;
    internal const int Ch05BaseRewardIntel = 25;
    internal const int Ch05BaitRewardIntel = 10;
    internal const float GardeningConcealmentPenalty = 0.04f;
    internal const int GardeningMinDelayHours = 1;
    internal const int GardeningMaxDelayHours = 3;
    internal const int Ch05SweepEliminateCount = 4;

    private int nextSignal = -1;
    private List<InterceptMessage> packets = new();

    // CH-05 cycle key & gardening state
    private int ch05CycleId;
    private int ch05CycleExpiresTick;
    private int ch05CycleRotorOrder;
    private string ch05CycleBaseKey = "";
    private bool ch05CycleBaitUsed;
    private List<SolvedCh05Cycle> ch05SolvedCycles = new();
    private int pendingBaitTick = -1;
    private int pendingBaitCycleId;
    private string pendingBaitCode = "";

    internal IEnumerable<InterceptMessage> Packets => packets;
    internal int CurrentCh05CycleId
    {
        get
        {
            EnsureActiveCh05Cycle();
            return ch05CycleId;
        }
    }

    internal int Count(int tab)
    {
        int count = 0;
        foreach (var p in packets) if (Tab(p) == tab) count++;
        return count;
    }

    internal static int Tab(InterceptMessage p) => p.Solved ? 2 : p.Captured ? 1 : 0;
    internal bool Full => Count(1) >= 5;
    internal int Next => Math.Max(0, nextSignal - Find.TickManager.TicksGame);

    internal void EnsureActiveCh05Cycle()
    {
        int now = Find.TickManager?.TicksGame ?? 0;
        if (ch05CycleId <= 0 || now >= ch05CycleExpiresTick ||
            ch05CycleBaseKey.NullOrEmpty() || ch05CycleBaseKey.Length != InterceptMessage.GroupLength)
        {
            RotateCh05Cycle(now);
        }
    }

    internal void RotateCh05Cycle(int nowTicks = -1)
    {
        int now = nowTicks >= 0 ? nowTicks : (Find.TickManager?.TicksGame ?? 0);
        ch05CycleId = Math.Max(1, ch05CycleId + 1);
        ch05CycleRotorOrder = Rand.Range(0, InterceptMessage.RotorOrderNames.Length);
        ch05CycleBaseKey = InterceptMessage.GenerateKey4();
        ch05CycleBaitUsed = false;
        ch05CycleExpiresTick = now + Ch05CycleDurationDays * GenDate.TicksPerDay;
    }

    internal int Ch05CycleRemainingTicks(int targetCycleId)
    {
        EnsureActiveCh05Cycle();
        if (targetCycleId != ch05CycleId) return 0;
        return Math.Max(0, ch05CycleExpiresTick - Find.TickManager.TicksGame);
    }

    internal bool TryGetSolvedCh05Cycle(int targetCycleId, out SolvedCh05Cycle solved)
    {
        if (ch05SolvedCycles != null)
        {
            for (int i = 0; i < ch05SolvedCycles.Count; i++)
            {
                if (ch05SolvedCycles[i].cycleId == targetCycleId)
                {
                    solved = ch05SolvedCycles[i];
                    return true;
                }
            }
        }
        solved = null;
        return false;
    }

    private void RecordSolvedCh05Cycle(InterceptMessage p)
    {
        if (p.channel != 5 || p.cycleId <= 0) return;
        ch05SolvedCycles ??= new List<SolvedCh05Cycle>();
        if (TryGetSolvedCh05Cycle(p.cycleId, out _)) return;
        ch05SolvedCycles.Add(new SolvedCh05Cycle
        {
            cycleId = p.cycleId,
            rotorOrder = p.rotorOrder,
            baseKey = p.Key4
        });
        while (ch05SolvedCycles.Count > 30)
            ch05SolvedCycles.RemoveAt(0);
    }

    internal List<InterceptMessage> GetSameCycleCh05InboxPeers(InterceptMessage current)
    {
        var peers = new List<InterceptMessage>();
        if (current == null || current.channel != 5) return peers;
        foreach (var p in packets)
        {
            if (p != current && p.channel == 5 && p.Captured && !p.Solved && p.cycleId == current.cycleId)
                peers.Add(p);
        }
        return peers;
    }

    private void SaveCh05CycleData()
    {
        Scribe_Values.Look(ref ch05CycleId, "ch05CycleId");
        Scribe_Values.Look(ref ch05CycleExpiresTick, "ch05CycleExpiresTick");
        Scribe_Values.Look(ref ch05CycleRotorOrder, "ch05CycleRotorOrder");
        Scribe_Values.Look(ref ch05CycleBaseKey, "ch05CycleBaseKey", "");
        Scribe_Values.Look(ref ch05CycleBaitUsed, "ch05CycleBaitUsed");
        Scribe_Collections.Look(ref ch05SolvedCycles, "ch05SolvedCycles", LookMode.Deep);
        Scribe_Values.Look(ref pendingBaitTick, "pendingBaitTick", -1);
        Scribe_Values.Look(ref pendingBaitCycleId, "pendingBaitCycleId");
        Scribe_Values.Look(ref pendingBaitCode, "pendingBaitCode", "");
    }

    private void PostLoadMigrateCh05Cycles()
    {
        ch05SolvedCycles ??= new List<SolvedCh05Cycle>();
        ch05CycleBaseKey ??= "";
        pendingBaitCode ??= "";
        ch05CycleRotorOrder = Math.Clamp(ch05CycleRotorOrder, 0, InterceptMessage.RotorOrderNames.Length - 1);

        bool hasLegacyCh05 = false;
        for (int i = 0; i < packets.Count; i++)
        {
            var p = packets[i];
            if (p.channel == 5 && !p.Solved && p.cycleId <= 0)
            {
                hasLegacyCh05 = true;
                break;
            }
        }
        if (hasLegacyCh05)
        {
            EnsureActiveCh05Cycle();
            for (int i = 0; i < packets.Count; i++)
            {
                var p = packets[i];
                if (p.channel == 5 && !p.Solved && p.cycleId <= 0)
                    p.MigrateLegacyCh05(ch05CycleId, ch05CycleRotorOrder, ch05CycleBaseKey);
            }
        }
    }

    private static Thing AvailableRadio()
    {
        if (!LastAutumnCampaign.RebelsAreHostile && LastAutumnDefs.LastAutumn_RebelRadio != null)
            foreach (Map map in Find.Maps)
                foreach (Thing t in map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_RebelRadio))
                    if (t.Spawned && t.Faction == Faction.OfPlayer && !KingdomCommissarUtility.AreCommissarsPresent(map))
                        return t;
        return null;
    }

    public override void GameComponentTick()
    {
        int now = Find.TickManager.TicksGame;
        if (now % 250 != 0) return;
        packets.RemoveAll(p => !p.Captured && p.Remaining <= 0);
        TickDecoderVaultQuest(now);

        // Keep expiry and quest bookkeeping running while reception is offline.
        if (LastAutumnCampaign.RebelsAreHostile) return;

        // Deliver pending CH-05 gardening bait signal (allowed to queue up to 3 live signals).
        if (pendingBaitTick > 0 && now >= pendingBaitTick)
        {
            string code = pendingBaitCode;
            int targetCycle = pendingBaitCycleId;
            pendingBaitTick = -1;
            pendingBaitCode = "";
            pendingBaitCycleId = 0;

            Thing baitRadio = AvailableRadio();
            if (baitRadio != null && Count(0) < 3)
            {
                EnsureActiveCh05Cycle();
                if (ch05CycleId != targetCycle)
                    ch05CycleBaitUsed = true;
                var baitMsg = SpawnBaitCh05(code);
                Messages.Message("LastAutumn_BaitSignalArrived".Translate(baitMsg.DiscoveryName),
                    baitRadio, MessageTypeDefOf.PositiveEvent);
            }
        }

        if (now < nextSignal || Count(0) >= 2) return;
        Thing radio = AvailableRadio();
        if (radio == null) return;
        if (nextSignal < 0)
        {
            nextSignal = now + Rand.RangeInclusive(6, 12) * GenDate.TicksPerHour;
            return;
        }
        int roll = Rand.Range(0, 100);
        int ch = nextInterceptId == 1 ? 2 : nextInterceptId == 2 ? 5 : nextInterceptId == 3 ? 7 :
            roll < 50 ? 2 : roll < 85 ? 5 : 7;
        var p = Spawn(ch);
        nextSignal = now + Rand.RangeInclusive(36, 72) * GenDate.TicksPerHour;
        Messages.Message("LastAutumn_NewSignal".Translate(p.DiscoveryName), radio, MessageTypeDefOf.NeutralEvent);
    }

    internal InterceptMessage Spawn(int ch)
    {
        InterceptMessage p;
        if (ch == 5)
        {
            EnsureActiveCh05Cycle();
            p = InterceptMessage.CreateCh05(nextInterceptId++, ch05CycleId, ch05CycleRotorOrder, ch05CycleBaseKey);
        }
        else
        {
            p = InterceptMessage.Create(nextInterceptId++, ch);
        }
        packets.Insert(0, p);
        return p;
    }

    internal InterceptMessage SpawnBaitCh05(string baitCode)
    {
        EnsureActiveCh05Cycle();
        var p = InterceptMessage.CreateCh05(nextInterceptId++, ch05CycleId, ch05CycleRotorOrder, ch05CycleBaseKey,
            isBait: true, baitCode: baitCode);
        packets.Insert(0, p);
        return p;
    }

    internal bool TryComplete(InterceptMessage p)
    {
        if (!packets.Contains(p) || !p.Captured || p.Solved) return false;
        p.MarkSolved();
        p.finished = Find.TickManager.TicksGame;
        p.credited = ValueOf(p);
        if (p.channel == 5)
            RecordSolvedCh05Cycle(p);
        AddRebelIntel(p.credited);
        totalDecryptedCount++;
        packets.Remove(p);
        packets.Insert(0, p);
        if (p.channel == 0)
            OnCh00Decrypted(p);
        return true;
    }

    internal void Discard(InterceptMessage p) { if (Tab(p) == 1) packets.Remove(p); }

    internal string DebugRotateCh05Cycle()
    {
        RotateCh05Cycle();
        return $"[DEV] CH-05 Cycle #{ch05CycleId:00} · {InterceptMessage.RotorOrderNames[ch05CycleRotorOrder]} / {ch05CycleBaseKey}";
    }

    internal string DebugCh05CycleSummary()
    {
        EnsureActiveCh05Cycle();
        bool solved = TryGetSolvedCh05Cycle(ch05CycleId, out _);
        return $"Cycle #{ch05CycleId:00} ({InterceptMessage.RotorOrderNames[ch05CycleRotorOrder]} / {ch05CycleBaseKey}), " +
               $"left {Ch05CycleRemainingTicks(ch05CycleId).ToStringTicksToPeriod()}, baitUsed={ch05CycleBaitUsed}, solved={solved}";
    }

    internal static string DebugVerifyCh07Pools(int samples = 200)
    {
        int passed = 0;
        for (int i = 0; i < samples; i++)
        {
            var m = InterceptMessage.Create(10000 + i, 7);
            if (!m.VerifyCh07Invariants(out string err))
                return $"[DEV] CH-07 invariant FAILED at sample {i}: {err}";
            passed++;
        }
        return $"[DEV] CH-07 verified {passed}/{samples} dispatches ({passed * InterceptMessage.GroupCount} columns): 0 errors.";
    }

    internal static string DebugVerifyTutorialPayloads()
    {
        var ch02 = InterceptMessage.CreateTutorialCh02();
        if (InterceptMessage.DeriveKeyFromCrib(ch02.CipherGroups[2], "0740") != "2514")
            return "[DEV] Tutorial CH-02 crib derivation FAILED";

        var ch05 = InterceptMessage.CreateTutorialCh05Main();
        string wrongDerived = InterceptMessage.DeriveCh05BaseKey(ch05.CipherGroups[1], "8119", 1, 0);
        if (wrongDerived != "5942")
            return $"[DEV] Tutorial CH-05 wrong-order derived key expected 5942, got {wrongDerived}";
        for (int g = 0; g < InterceptMessage.GroupCount; g++)
        {
            if (g == 1) continue;
            string decWrong = InterceptMessage.DecryptCh05Group(ch05.CipherGroups[g], g, 0, wrongDerived);
            if (IsCodeValid(decWrong))
                return $"[DEV] Tutorial CH-05 wrong-order group {g + 1} unexpectedly valid: {decWrong}";
        }
        string rightDerived = InterceptMessage.DeriveCh05BaseKey(ch05.CipherGroups[1], "8119", 1, 2);
        if (rightDerived != "3142")
            return $"[DEV] Tutorial CH-05 right-order derived key expected 3142, got {rightDerived}";

        var ch07 = InterceptMessage.CreateTutorialCh07();
        if (!ch07.VerifyCh07Invariants(out string err))
            return $"[DEV] Tutorial CH-07 invariant FAILED: {err}";

        return "[DEV] Tutorial payloads verified (CH-02 / CH-05 / CH-07): 0 errors.";
    }

    internal void DebugSignal(int op)
    {
        if (op == 0) nextSignal = Find.TickManager.TicksGame;
        if (op == 1) packets.RemoveAll(p => !p.Captured);
        if (op == 2) packets.RemoveAll(p => p.Captured && !p.Solved);
        if (op == 3) foreach (var e in AllCodebookEntries) UnlockCode(e.Code, "Debug");
        if (op == 4)
        {
            packets.Clear();
            nextSignal = -1;
            nextInterceptId = 1;
            totalDecryptedCount = 0;
            unlockedCodes.Clear();
            sources.Clear();
            firstHintUsed = false;
            kingdomDocsCopied = false;
            nextAppendix = 0;
            ch05CycleId = 0;
            ch05CycleExpiresTick = 0;
            ch05CycleRotorOrder = 0;
            ch05CycleBaseKey = "";
            ch05CycleBaitUsed = false;
            ch05SolvedCycles.Clear();
            pendingBaitTick = -1;
            pendingBaitCycleId = 0;
            pendingBaitCode = "";
            DebugResetDecoderVaultState();
        }
        if (op == 5)
            Messages.Message($"Live {Count(0)}, inbox {Count(1)}, next {Next} ticks | {DebugCh05CycleSummary()}",
                MessageTypeDefOf.NeutralEvent);
    }
}
