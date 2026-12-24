using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed partial class InterceptMessage
{
    public int channel, expires, finished, topic, cribPos, focus, socket = -1;
    public string input = "", crib = "0104", links = "", wiring = "", learned = "";
    public bool screened;
    public List<int> wheels = new(), targets = new(), candidates = new();
    public List<string> second = new(), tape = new(), guesses = new();
    public int Remaining => expires - Find.TickManager.TicksGame;
    public float Low => channel == 2 ? 14f : channel == 5 ? 8.5f : 17.2f;
    public float High => channel == 2 ? 15f : channel == 5 ? 9.2f : 18f;
    public string Name => "CH-0" + channel + " / " + ("LastAutumn_Channel" + channel).Translate();
    public string Band => $"{Low:F1}–{High:F1} MHz  {targetMode}";
    public string Summary => ("LastAutumn_Report" + topic).Translate(
        Label(plainGroups[2]), Label(plainGroups[3]), Label(plainGroups[1]));
    public static string Label(string code) => ("LastAutumn_Codebook_" + code).Translate();

    public static InterceptMessage Create(int id, int ch)
    {
        var m = new InterceptMessage {
            interceptId = id, channel = ch, expires = Find.TickManager.TicksGame + GenDate.TicksPerDay,
            dtgStamp = $"{Rand.Range(0,24):00}{Rand.Range(0,60):00}Z",
            targetMode = ch == 2 ? InterceptDemodMode.RTTY : ch == 5 ? InterceptDemodMode.CW : InterceptDemodMode.BURST,
            rewardIntel = ch == 2 ? BaseIntelReward : ch == 5 ? 25 : 40,
            topic = ch == 2 ? Rand.Range(0,8) : ch == 5 ? Rand.Range(8,14) : Rand.Range(14,19)
        };
        m.targetFrequency = Rand.RangeInclusive((int)Math.Round(m.Low*20), (int)Math.Round(m.High*20)) / 20f;
        m.plainGroups = new List<string> {
            ch == 7 ? "5502" : "0104", (8100+m.topic).ToString(),
            Rand.Element("0740","0619","1150","1024","8119","8120","8121","8122"),
            Rand.Element("8123","8124","8125","8126"), ch == 5 ? "2045" : "3099"
        };
        if (ch == 2)
        {
            m.key4 = GenerateKey4();
            m.cipherGroups = EncryptGroups(m.plainGroups, m.key4);
            return m;
        }
        // Decorative radio tape. Puzzle state is generated independently.
        for (int i=0; i<5; i++)
        {
            m.cipherGroups.Add(Rand.Range(0,10000).ToString("0000"));
            if (ch == 7) m.tape.Add(Rand.Range(0,10000).ToString("0000"));
        }
        if (ch == 7)
        {
            m.second = new List<string> {"8136", Rand.Element("0520","0215","6618","0412"),
                Rand.Element("0881","0740","0619"), Rand.Element("8134","8135","8139"), "3099"};
            for (int i=0;i<10;i++) m.guesses.Add("");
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
        Scribe_Values.Look(ref cribPos, "cribPos");
        Scribe_Values.Look(ref focus, "focus");
        Scribe_Values.Look(ref socket, "socket", -1);
        Scribe_Values.Look(ref input, "input", "");
        Scribe_Values.Look(ref crib, "crib");
        Scribe_Values.Look(ref links, "links", "");
        Scribe_Values.Look(ref wiring, "wiring", "");
        Scribe_Values.Look(ref learned, "learned", "");
        Scribe_Values.Look(ref screened, "screened");
        Scribe_Collections.Look(ref wheels, "wheels", LookMode.Value);
        Scribe_Collections.Look(ref targets, "targets", LookMode.Value);
        Scribe_Collections.Look(ref candidates, "candidates", LookMode.Value);
        Scribe_Collections.Look(ref second, "second", LookMode.Value);
        Scribe_Collections.Look(ref tape, "tape", LookMode.Value);
        Scribe_Collections.Look(ref guesses, "guesses", LookMode.Value);

    }
}

public sealed partial class LastAutumnRebelIntel
{
    private int nextSignal = -1;
    private List<InterceptMessage> packets = new();
    internal IEnumerable<InterceptMessage> Packets => packets;
    internal int Count(int tab) => packets.FindAll(p => Tab(p)==tab).Count;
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
        string body = "LastAutumn_NewSignal".Translate(p.Name,p.Band);
        if (ch==7) Find.LetterStack.ReceiveLetter(p.Name,body,LetterDefOf.NeutralEvent,radio);
        else Messages.Message(body,radio,MessageTypeDefOf.NeutralEvent);
    }

    internal InterceptMessage Spawn(int ch)
    {
        var p = InterceptMessage.Create(nextInterceptId++,ch);
        packets.Insert(0,p);
        return p;
    }

    internal int Complete(InterceptMessage p, bool byColonist)
    {
        if (!packets.Contains(p) || !p.Captured || p.Solved) return 0;
        p.MarkSolved(byColonist);
        p.finished = Find.TickManager.TicksGame;
        int value = byColonist ? (int)Math.Round(p.RewardIntel*ColonistAutoDecryptRewardMultiplier) : p.RewardIntel;
        AddRebelIntel(value);
        totalDecryptedCount++;
        var added = new List<string>();
        foreach (string code in p.PlainGroups) if (UnlockCode(code)) added.Add(code);
        foreach (string code in p.second) if (UnlockCode(code)) added.Add(code);
        int bonus = p.channel==2 ? Rand.Range(8127,8131) : p.channel==5 ? Rand.Range(8131,8134) : 7733;
        if (UnlockCode(bonus.ToString())) added.Add(bonus.ToString());
        p.learned = string.Join(", ",added);
        packets.Remove(p);
        packets.Insert(0,p);
        if (Count(2)>20) packets.RemoveAt(packets.FindLastIndex(x=>x.Solved));
        return value;
    }

    internal void Discard(InterceptMessage p) { if (Tab(p)==1) packets.Remove(p); }

    internal void DebugSignal(int op)
    {
        if (op==0) nextSignal = Find.TickManager.TicksGame;
        if (op==1) packets.RemoveAll(p=>!p.Captured);
        if (op==2) packets.RemoveAll(p=>p.Captured && !p.Solved);
        if (op==3) foreach(var e in AllCodebookEntries) UnlockCode(e.Code);
        if (op==4) { packets.Clear(); nextSignal=-1; nextInterceptId=1; totalDecryptedCount=0; unlockedCodes.Clear(); kingdomDocsCopied=false; }
        if (op==5) Messages.Message($"Live {Count(0)}, inbox {Count(1)}, next {Next} ticks",MessageTypeDefOf.NeutralEvent);
    }
}
