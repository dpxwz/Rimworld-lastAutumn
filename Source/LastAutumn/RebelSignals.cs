using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed partial class InterceptMessage
{
    public int channel, expires, finished, topic, cribPos = -1, focus = -1, socket = -1;
    public string input = "", crib = "", links = "", wiring = "";
    public bool screened, hintUsed, routeSlip;
    public int credited = -1;
    public List<int> wheels = new(), targets = new(), candidates = new();
    public List<string> second = new(), tape = new();
    public List<int> strips = new();
    public string seams = "";

    // Each row has several possible chains. Only one pair also matches all five vertical stamps.
    private static readonly string[] Patterns = {
        "CACACBBCBBACBAABC", "BCABACCACBAABCBAC", "BABCACBAABBAACBCB",
        "ABABACABAACBBCCAC", "CBAACAACCACBBCBAA", "BACAACCBABCBAACBB"
    };

    private static readonly string[] Locations = { "0740","0619","1150","1024","8119","8120","8121","8122" };
    private static readonly string[] Orders = { "8123","8124","8125","8126","2001" };
    public string Site => plainGroups.Find(c => Array.IndexOf(Locations,c) >= 0);
    public string Order => plainGroups.Find(c => Array.IndexOf(Orders,c) >= 0);
    public int SitePosition => plainGroups.IndexOf(Site);
    public int OrderPosition => plainGroups.IndexOf(Order);
    public string Subject => (8100 + topic).ToString();
    public int GroupTotal => plainGroups.Count + second.Count;

    private void PrepareStrips()
    {
        // Relabel each set of stamps independently without changing the unique arrangement.
        char[] pattern = Patterns[Rand.Range(0, Patterns.Length)].ToCharArray();
        for (int start = 0; start < pattern.Length; start += 6)
        {
            string stamps = Rand.Element("ABC","ACB","BAC","BCA","CAB","CBA");
            for (int i = start; i < Math.Min(start+6, pattern.Length); i++)
                pattern[i] = stamps[pattern[i] - 'A'];
        }
        seams = new string(pattern);
        strips = new List<int>();
        for (int row = 0; row < 2; row++)
        {
            int start = row * 5;
            for (int i = 0; i < 5; i++)
                strips.Insert(start + Rand.Range(0, i + 1), i);
            if (strips[start] == 0 && strips[start+1] == 1 && strips[start+2] == 2 &&
                strips[start+3] == 3 && strips[start+4] == 4)
                strips.Reverse(start, 5);
        }
        focus = -1;
    }

    // CH-05 cards read the same mechanical constraints used when filing the report.
    internal readonly struct Calibration
    {
        public readonly int sum, gap, targetSum, targetGap, lead;
        public readonly string code;
        public bool Aligned => sum == targetSum && gap == targetGap;

        public Calibration(int sum, int gap, int targetSum, int targetGap, int lead,
            string slip, string output)
        {
            this.sum = sum;
            this.gap = gap;
            this.targetSum = targetSum;
            this.targetGap = targetGap;
            this.lead = lead;
            // The slips are serial numbers. Model a numbered display drum per card.
            // A missing lead leaves the circuit open, with no reading at all.
            int steps = (sum - targetSum) * 10 + gap - targetGap;
            int stride = 101 + 10 * (int.Parse(slip) % 90);
            code = sum < 0 ? null : steps == 0 ? output
                : ((int.Parse(output) + steps * stride % 10000 + 10000) % 10000).ToString("0000");
        }
    }

    private static (int sum, int gap) LeadReading(string pairs, int index)
    {
        if (index < 0 || 2 * index + 1 >= pairs.Length) return (-1, -1);
        int a = pairs[2 * index] - '0', b = pairs[2 * index + 1] - '0';
        return (a + b, Math.Abs(a - b));
    }

    internal Calibration ReadCalibration(int group)
    {
        if (group < 3)
        {
            int next = (group + 1) % 3;
            return new Calibration(wheels[group] + wheels[next], 0, targets[group] + targets[next], 0,
                -1, cipherGroups[group], plainGroups[group]);
        }

        // Keep a matching lead on its own card even when it was connected second.
        var first = LeadReading(links, 0);
        var other = LeadReading(links, 1);
        var left = LeadReading(wiring, 0);
        var right = LeadReading(wiring, 1);
        bool swap = first == right || other == left;
        int lead = (group - 3) ^ (swap ? 1 : 0);
        var reading = lead == 0 ? first : other;
        var required = group == 3 ? left : right;
        return new Calibration(reading.sum, reading.gap, required.sum, required.gap, lead,
            cipherGroups[group], plainGroups[group]);
    }

    internal bool RotorsMatch()
    {
        if (links.Length != 4) return false;
        for (int i = 0; i < GroupCount; i++)
            if (!ReadCalibration(i).Aligned) return false;
        return true;
    }

    internal bool StripsMatch()
    {
        for (int row = 0; row < 2; row++)
        {
            int edge = 6 * row;
            char expected = seams[edge];
            for (int col = 0; col < 5; col++)
            {
                int tile = strips[row * 5 + col];
                if (seams[edge + tile] != expected || seams[12 + tile] != seams[12 + strips[col]]) return false;
                expected = seams[edge + tile + 1];
            }
            if (expected != seams[edge + 5]) return false;
        }
        return true;
    }

    public int Remaining => expires - Find.TickManager.TicksGame;
    public float Low => channel == 2 ? 14f : channel == 5 ? 8.5f : 17.2f;
    public float High => channel == 2 ? 15f : channel == 5 ? 9.2f : 18f;
    public string ChannelCode => $"CH-{channel:00}";
    public string Name => ChannelCode + " / " + ("LastAutumn_Channel" + channel).Translate();
    public string Band => $"{Low:F1}–{High:F1} MHz  {targetMode}";
    public static InterceptMessage Create(int id, int ch)
    {
        var m = new InterceptMessage {
            interceptId = id, channel = ch, expires = Find.TickManager.TicksGame + GenDate.TicksPerDay,
            dtgStamp = TransmissionTime(),
            targetMode = ch == 2 ? InterceptDemodMode.RTTY : ch == 5 ? InterceptDemodMode.CW : InterceptDemodMode.BURST,
            rewardIntel = ch == 2 ? BaseIntelReward : ch == 5 ? 25 : 40,
            topic = ch == 2 ? Rand.Range(0,8) : ch == 5 ? Rand.Range(8,14) : Rand.Range(14,19)
        };
        m.targetFrequency = Rand.RangeInclusive((int)Math.Round(m.Low*20), (int)Math.Round(m.High*20)) / 20f;
        m.SetStations();
        string origin = ch == 2 ? Rand.Element("0104","8138") :
            ch == 5 ? Rand.Element("8137","0520","0881") : Rand.Element("5502","8136","1440");
        string instruction = ch == 2 ? Rand.Element("3099","1299","4017","8127","8128","8129","8130") :
            ch == 5 ? Rand.Element("2045","2190","8131","8132","8133") : Rand.Element("3099","0308","7733");
        m.plainGroups = new List<string> {
            origin, m.Subject, Rand.Element(Locations), Rand.Element(Orders), instruction
        };
        if (ch == 2)
        {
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
        // Sequence numbers printed on the calibration slips and torn strips.
        string NextSlip()
        {
            string number;
            do number = Rand.Range(0,10000).ToString("0000");
            while (m.cipherGroups.Contains(number) || m.tape.Contains(number));
            return number;
        }
        for (int i=0; i<5; i++)
        {
            m.cipherGroups.Add(NextSlip());
            if (ch == 7) m.tape.Add(NextSlip());
        }
        if (ch == 7)
        {
            m.second = new List<string> {"8136", Rand.Element("0520","0215","6618","0412"),
                Rand.Element("0881","0740","0619"), Rand.Element("8134","8135","8139"), "3099"};
            m.PrepareStrips();
        }
        else
        {
            int preset = Rand.Range(100,1000);
            m.targets.AddRange(new[]{preset/100,preset/10%10,preset%10});
            m.wheels.AddRange(new[]{0,0,0});
            m.candidates.Add(preset);
            while(m.candidates.Count<3)
            {
                int other = Rand.Range(100,1000);
                if (!m.candidates.Contains(other)) m.candidates.Insert(Rand.Range(0,m.candidates.Count+1), other);
            }
            while (m.wiring.Length < 4)
            {
                string digit = Rand.Range(0,10).ToString();
                if (!m.wiring.Contains(digit)) m.wiring += digit;
            }
        }
        return m;
    }

    private void SaveBoard()
    {
        Scribe_Values.Look(ref channel, "channel");
        Scribe_Values.Look(ref expires, "expires");
        Scribe_Values.Look(ref finished, "finished");
        Scribe_Values.Look(ref topic, "topic");
        Scribe_Values.Look(ref cribPos, "cribPos", -1);
        Scribe_Values.Look(ref focus, "focus", -1);
        Scribe_Values.Look(ref socket, "socket", -1);
        Scribe_Values.Look(ref input, "input", "");
        Scribe_Values.Look(ref crib, "crib", "");
        Scribe_Values.Look(ref links, "links", "");
        Scribe_Values.Look(ref wiring, "wiring", "");
        Scribe_Values.Look(ref credited, "credited", -1);
        Scribe_Values.Look(ref routeSlip, "routeSlip");
        Scribe_Values.Look(ref hintUsed, "hintUsed");
        Scribe_Values.Look(ref seams, "seams", "");
        Scribe_Collections.Look(ref strips, "strips", LookMode.Value);
        Scribe_Values.Look(ref screened, "screened");
        Scribe_Collections.Look(ref wheels, "wheels", LookMode.Value);
        Scribe_Collections.Look(ref targets, "targets", LookMode.Value);
        Scribe_Collections.Look(ref candidates, "candidates", LookMode.Value);
        Scribe_Collections.Look(ref second, "second", LookMode.Value);
        Scribe_Collections.Look(ref tape, "tape", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            second ??= new List<string>();
            tape ??= new List<string>();
            if (channel == 7 && !Solved && (strips?.Count != 10 || seams?.Length != 17))
                PrepareStrips();
            if (Solved && credited < 0) credited = RewardIntel; // Old archives paid in full.
            if (channel == 2 && cribPos < 0) crib = "";
            input ??= "";
        }

    }
}

public sealed partial class LastAutumnRebelIntel
{
    private int nextSignal = -1;
    private List<InterceptMessage> packets = new();
    internal IEnumerable<InterceptMessage> Packets => packets;
    internal int Count(int tab)
    {
        int count = 0;
        foreach (var p in packets) if (Tab(p) == tab) count++;
        return count;
    }
    internal static int Tab(InterceptMessage p) => p.Solved ? 2 : p.Captured ? 1 : 0;
    internal bool Full => Count(1) >= 5;
    internal int Next => Math.Max(0,nextSignal-Find.TickManager.TicksGame);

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
        if (now < nextSignal || Count(0)>=2) return;
        Thing radio = AvailableRadio();
        if (radio == null) return;
        if (nextSignal < 0)
        {
            nextSignal = now + Rand.RangeInclusive(6,12)*GenDate.TicksPerHour;
            return;
        }
        int roll = Rand.Range(0,100);
        int ch = nextInterceptId == 1 ? 2 : nextInterceptId == 2 ? 5 : nextInterceptId == 3 ? 7 :
            roll < 50 ? 2 : roll < 85 ? 5 : 7;
        var p = Spawn(ch);
        nextSignal = now + Rand.RangeInclusive(36,72)*GenDate.TicksPerHour;
        Messages.Message("LastAutumn_NewSignal".Translate(p.DiscoveryName), radio, MessageTypeDefOf.NeutralEvent);
    }

    internal InterceptMessage Spawn(int ch)
    {
        var p = InterceptMessage.Create(nextInterceptId++,ch);
        packets.Insert(0,p);
        return p;
    }

    internal bool TryComplete(InterceptMessage p)
    {
        if (!packets.Contains(p) || !p.Captured || p.Solved) return false;
        p.MarkSolved();
        p.finished = Find.TickManager.TicksGame;
        p.credited = ValueOf(p);
        AddRebelIntel(p.credited);
        totalDecryptedCount++;
        packets.Remove(p);
        packets.Insert(0,p);
        return true;
    }

    internal void Discard(InterceptMessage p) { if (Tab(p)==1) packets.Remove(p); }

    internal void DebugSignal(int op)
    {
        if (op==0) nextSignal = Find.TickManager.TicksGame;
        if (op==1) packets.RemoveAll(p=>!p.Captured);
        if (op==2) packets.RemoveAll(p=>p.Captured && !p.Solved);
        if (op==3) foreach(var e in AllCodebookEntries) UnlockCode(e.Code, "Debug");
        if (op==4) { packets.Clear(); nextSignal=-1; nextInterceptId=1; totalDecryptedCount=0; unlockedCodes.Clear(); sources.Clear(); firstHintUsed=false; kingdomDocsCopied=false; nextAppendix=0; }
        if (op==5) Messages.Message($"Live {Count(0)}, inbox {Count(1)}, next {Next} ticks",MessageTypeDefOf.NeutralEvent);
    }
}
