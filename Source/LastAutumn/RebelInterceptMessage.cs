using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

internal enum InterceptChannel { CH02, CH05, CH07 }
internal enum InterceptStatus { Broadcasting, Captured, Solved }

// The boards are fictional matching games. A saved board never depends on UI state or the current language.
internal sealed class RebelInterceptMessage : IExposable
{
    public int Id, Started, Expires, Completed;
    public InterceptChannel Channel;
    public InterceptStatus Status;
    public float TargetFrequency, Tuned = 10f, Progress;
    public InterceptDemodMode SelectedMode = InterceptDemodMode.RTTY;
    public int Template, Hour;
    public List<string> Words = new();
    public List<string> Learned = new();
    public bool Hint, Manifest;
    public string BatchInput = "", SelectedWord = "";
    public int Cursor;
    public List<int> Tags = new();
    public List<int> Wheels = new();
    public List<int> Cables = new();
    public int Socket = -1;
    public List<int> Tiles = new();

    public bool Solved => Status == InterceptStatus.Solved;
    public int Reward => Channel switch { InterceptChannel.CH02 => 15, InterceptChannel.CH05 => 25, _ => 40 };
    public float BandMin => Channel switch { InterceptChannel.CH02 => 14f, InterceptChannel.CH05 => 8.5f, _ => 17.2f };
    public float BandMax => Channel switch { InterceptChannel.CH02 => 15f, InterceptChannel.CH05 => 9.2f, _ => 18f };
    public InterceptDemodMode TargetMode => Channel switch
    {
        InterceptChannel.CH02 => InterceptDemodMode.RTTY,
        InterceptChannel.CH05 => InterceptDemodMode.CW,
        _ => InterceptDemodMode.BURST
    };
    public string Band => $"{BandMin:F1}–{BandMax:F1} MHz  /  {TargetMode}";
    public string Title => $"#{Id:000}   " + ("LastAutumn_RX_" + Channel).Translate();
    public string Subject => ("LastAutumn_RX_Subject" + Template).Translate();
    public string Question => ("LastAutumn_RX_Question" + Template).Translate();

    // A separator marks each fragment on the operator's paper tape. Keep the same
    // localized text in the live translation and in the permanent archive.
    private string TextWithBreaks => ("LastAutumn_RX_Text" + Template).Translate(
        ("LastAutumn_Codebook_" + Words[1]).Translate(), $"{Hour:00}:00");
    public string Dispatch => Channel == InterceptChannel.CH07 ? FormatPair(Fragments) : TextWithBreaks.Replace("|", "");

    private static string FormatPair(string[] parts)
    {
        if (parts.Length != 10) return string.Concat(parts);
        return "A   " + string.Join("", parts, 0, 5) + "\nB   " + string.Join("", parts, 5, 5);
    }

    public string[] Fragments => TextWithBreaks.Split('|');

    public string TapeLine(int first) => string.Join("  ", Tape, first, 5);

    // Cosmetic serials make the recording recognizable between tuning and the workbench.
    private string[] tape;
    public string[] Tape
    {
        get
        {
            if (tape != null) return tape;
            var paper = new System.Random(Id);
            tape = new string[Words.Count];
            for (int i = 0; i < tape.Length; i++)
            {
                if (Channel == InterceptChannel.CH02)
                {
                    string stamp = Stamp(i);
                    tape[i] = stamp.Substring(0, 2) + "·" + stamp[3];
                }
                else tape[i] = paper.Next(1000, 10000).ToString();
            }
            return tape;
        }
    }

    public bool Revealed(int index)
    {
        if (Solved) return true;
        switch (Channel)
        {
            case InterceptChannel.CH02:
                return Correct || (Cursor == index && SelectedWord == Stamp(index));
            case InterceptChannel.CH05:
                return index < 3 ? Wheels[index] == Tags[4 + index] : Wired(index - 3);
            default:
                return Tiles[index] == index;
        }
    }

    public int ReadCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Words.Count; i++)
                if (Revealed(i)) count++;
            return count;
        }
    }

    public string Translation
    {
        get
        {
            if (Solved || Correct) return Dispatch;
            if (Channel == InterceptChannel.CH02)
                return ("LastAutumn_RX_Sealed").Translate();
            string[] fragments = Fragments;
            for (int i = 0; i < fragments.Length; i++)
            {
                if (i >= Words.Count || Revealed(i)) continue;
                fragments[i] = " [ " + (i % 5 + 1) + " ] ";
            }
            return Channel == InterceptChannel.CH07 ? FormatPair(fragments) : string.Concat(fragments);
        }
    }

    private static List<int> Shuffle(int length)
    {
        List<int> items = new();
        for (int i = 0; i < length; i++)
        {
            int j = Rand.RangeInclusive(0, i);
            items.Add(i);
            (items[i], items[j]) = (items[j], items[i]);
        }
        return items;
    }

    public static RebelInterceptMessage Create(int id, InterceptChannel channel, int now)
    {
        var m = new RebelInterceptMessage
        {
            Id = id, Channel = channel, Started = now, Expires = now + GenDate.TicksPerDay,
            Hour = Rand.Range(0, 24)
        };
        m.TargetFrequency = Rand.RangeInclusive((int)Math.Round(m.BandMin * 20), (int)Math.Round(m.BandMax * 20)) / 20f;
        RebelInterceptContent.Fill(m);
        m.ResetBoard();
        switch (channel)
        {
            case InterceptChannel.CH02:
                // Five shipping stamps, one for each position on the sliding ruler.
                m.Tags = Shuffle(5);
                for (int i = 0; i < 5; i++)
                    m.Tags.Add((m.Tags[i] + 1) * 1000 + Rand.Range(0, 1000));
                m.Tags.Add(Rand.Range(0, 5));
                break;
            case InterceptChannel.CH05:
                // Four distinct sockets for two leads, then three dial targets.
                m.Tags = Shuffle(10).GetRange(0, 4);
                for (int i = 0; i < 3; i++)
                    m.Tags.Add(Rand.Range(1, 10));
                break;
            case InterceptChannel.CH07:
                // The first ten tags label the route nodes, the next five label column seals.
                m.Tags = Shuffle(10);
                m.Tags.AddRange(Shuffle(5));
                m.Tags.AddRange(Shuffle(10)); // Stable order in the loose tile tray.
                m.Tags.AddRange(Shuffle(10)); // Rotate the printed words independently of the route.
                break;
        }
        return m;
    }

    public void ResetBoard()
    {
        Cursor = 0;
        BatchInput = SelectedWord = "";
        Wheels = new List<int> { 0, 0, 0 };
        Cables.Clear();
        Socket = -1;
        Tiles = new List<int> { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
    }

    public string Stamp(int index) => Words[Tags[index]];
    public string Batch(int index) => "K-" + Tags[5 + index];
    public int RequestedStamp => Tags[10];

    public void Turn(int wheel, int delta)
    {
        // A gear also drives its right-hand neighbour.
        for (int i = wheel; i <= Math.Min(2, wheel + 1); i++)
            Wheels[i] = (Wheels[i] + delta + 10) % 10;
    }

    public void Plug(int digit)
    {
        int index = Cables.IndexOf(digit);
        if (index >= 0)
        {
            Cables.RemoveRange(index / 2 * 2, 2);
            Socket = -1;
        }
        else if (Socket == digit)
            Socket = -1;
        else if (Socket >= 0)
        {
            Cables.Add(Socket);
            Cables.Add(digit);
            Socket = -1;
        }
        else if (Cables.Count < 4)
            Socket = digit;
    }

    public bool Wired(int pair)
    {
        int index = Cables.IndexOf(Tags[pair * 2]);
        return index >= 0 && Cables[index ^ 1] == Tags[pair * 2 + 1];
    }

    public string TileWord(int tile) => Words[Tags[25 + tile]];
    public char Node(int tile) => (char)('A' + Tags[tile]);
    public string Seal(int tile) => "#" + (Tags[10 + tile % 5] + 1);
    public string Route(int tile)
    {
        // Alternate missing links across rows. Each break can be bridged via the paired seal.
        string next = tile % 5 == 4 ? "END" : tile % 2 == 0 ? "?" : Node(tile + 1).ToString();
        return $"{Node(tile)} > {next}   {Seal(tile)}";
    }

    public void Place(int tile)
    {
        if (Tiles.Contains(tile)) return;
        Tiles[Cursor] = tile;
        int mate = Cursor < 5 ? Cursor + 5 : Cursor - 5;
        int next = Tiles[mate] < 0 ? mate : Tiles.IndexOf(-1);
        if (next >= 0) Cursor = next;
    }

    public bool Correct
    {
        get
        {
            switch (Channel)
            {
                case InterceptChannel.CH02:
                    return BatchInput == Batch(RequestedStamp);
                case InterceptChannel.CH05:
                    return Wheels[0] == Tags[4] && Wheels[1] == Tags[5] && Wheels[2] == Tags[6]
                        && Wired(0) && Wired(1);
                default:
                    for (int i = 0; i < 10; i++)
                        if (Tiles[i] != i) return false;
                    return true;
            }
        }
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Id, "Id");
        Scribe_Values.Look(ref Started, "Started");
        Scribe_Values.Look(ref Expires, "Expires");
        Scribe_Values.Look(ref Completed, "Completed");
        Scribe_Values.Look(ref Channel, "Channel");
        Scribe_Values.Look(ref Status, "Status");
        Scribe_Values.Look(ref TargetFrequency, "TargetFrequency");
        Scribe_Values.Look(ref Tuned, "Tuned", 10f);
        Scribe_Values.Look(ref Progress, "Progress");
        Scribe_Values.Look(ref SelectedMode, "SelectedMode", InterceptDemodMode.RTTY);
        Scribe_Values.Look(ref Template, "Template");
        Scribe_Values.Look(ref Hour, "Hour");
        Scribe_Values.Look(ref Hint, "Hint");
        Scribe_Values.Look(ref Manifest, "Manifest");
        Scribe_Values.Look(ref BatchInput, "BatchInput", "");
        Scribe_Values.Look(ref SelectedWord, "SelectedWord", "");
        Scribe_Values.Look(ref Cursor, "Cursor");
        Scribe_Values.Look(ref Socket, "Socket", -1);
        Scribe_Collections.Look(ref Words, "Words", LookMode.Value);
        Scribe_Collections.Look(ref Learned, "Learned", LookMode.Value);
        Scribe_Collections.Look(ref Tags, "Tags", LookMode.Value);
        Scribe_Collections.Look(ref Wheels, "Wheels", LookMode.Value);
        Scribe_Collections.Look(ref Cables, "Cables", LookMode.Value);
        Scribe_Collections.Look(ref Tiles, "Tiles", LookMode.Value);
    }
}
