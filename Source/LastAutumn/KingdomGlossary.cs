using System.Collections.Generic;
using Verse;

namespace LastAutumn;

internal sealed class KingdomGlossary
{
    internal readonly struct Entry
    {
        internal readonly string Title;
        internal readonly string Body;
        internal readonly int Version;

        internal Entry(string name, string variant = "")
        {
            string key = "LastAutumn_Glossary_" + name;
            Title = key.Translate();
            Body = (key + variant + "Text").Translate();
            // Keep reads stable across saves and list reordering, but flag revised text.
            Version = GenText.StableStringHash(key + "\n" + Title + "\n" + Body);
        }
    }

    private readonly LastAutumnCampaign campaign;
    private HashSet<int> readVersions = new();
    private Entry[] entries;
    private LoadedLanguage language;
    private bool chapter2Reached;

    internal KingdomGlossary(LastAutumnCampaign campaign)
    {
        this.campaign = campaign;
    }

    internal Entry[] Entries
    {
        get
        {
            bool revised = campaign.CurrentChapter?.number >= 2;
            if (entries != null && chapter2Reached == revised && language == LanguageDatabase.activeLanguage)
                return entries;

            chapter2Reached = revised;
            language = LanguageDatabase.activeLanguage;
            entries = new Entry[]
            {
                new("IceAge", revised ? "Chapter2" : ""),
                new("Concealment"),
                new("RoyalAcademy"),
                new("ColdStress"),
                new("IndoorFrost"),
                new("Project14x"),
                new("EnergyTower"),
                new("SteamHub"),
                new("TowerBackdoor"),
                new("RiceShochu"),
                new("HandWarmer"),
                new("Pervitin"),
                new("SteamGenerator"),
                new("RebelArmy")
            };
            return entries;
        }
    }

    internal bool HasUnread
    {
        get
        {
            foreach (Entry entry in Entries)
                if (IsUnread(entry))
                    return true;
            return false;
        }
    }

    internal bool IsUnread(Entry entry) => !readVersions.Contains(entry.Version);
    internal void MarkRead(Entry entry) => readVersions.Add(entry.Version);

    internal void ExposeData()
    {
        Scribe_Collections.Look(ref readVersions, "readGlossaryVersions", LookMode.Value);
        readVersions ??= new HashSet<int>();
    }
}
