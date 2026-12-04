using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public enum RefugeeWaveOutcome
{
    Pending = 0,
    AcceptedToColony = 1,
    RoutedToCamp = 2,
    TurnedAway = 3
}

public sealed class RefugeeWaveRecord : IExposable
{
    public int tick;
    public int chapterNumber;
    public int civilianCount;
    public int nobleCount;
    public RefugeeWaveOutcome outcome;
    public string destinationLabel;

    public RefugeeWaveRecord()
    {
    }

    public RefugeeWaveRecord(
        int tick,
        int chapterNumber,
        int civilianCount,
        int nobleCount,
        RefugeeWaveOutcome outcome,
        string destinationLabel = null)
    {
        this.tick = tick;
        this.chapterNumber = chapterNumber;
        this.civilianCount = civilianCount;
        this.nobleCount = nobleCount;
        this.outcome = outcome;
        this.destinationLabel = destinationLabel;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref tick, "tick");
        Scribe_Values.Look(ref chapterNumber, "chapterNumber");
        Scribe_Values.Look(ref civilianCount, "civilianCount");
        Scribe_Values.Look(ref nobleCount, "nobleCount");
        Scribe_Values.Look(ref outcome, "outcome", RefugeeWaveOutcome.Pending);
        Scribe_Values.Look(ref destinationLabel, "destinationLabel");
    }
}

public sealed class LastAutumnRefugeeSystem : GameComponent
{
    private const int CheckIntervalTicks = 250;
    private const float CivilianRatio = 0.75f;
    private const int MaxWaveLogEntries = 40;
    private const int WaveLetterTimeoutTicks = GenDate.TicksPerDay;

    // Chapter-scaled intervals (days). Peak frequency during Chapters 3 & 4; lower in Chapters 2 & 5.
    internal const float Chapter2MinDays = 6.0f;
    internal const float Chapter2MaxDays = 10.0f;
    internal const float Chapter34MinDays = 2.5f;
    internal const float Chapter34MaxDays = 5.5f;
    internal const float Chapter5MinDays = 5.0f;
    internal const float Chapter5MaxDays = 9.0f;

    private bool enabled;
    private bool influxStarted;
    private bool influxEnded;
    private int lastKnownChapter;
    private int nextWaveTick = -1;
    private int totalWavesTriggered;
    private int totalCiviliansArrived;
    private int totalNoblesArrived;
    private int totalAccepted;
    private int totalTurnedAway;
    private List<RefugeeWaveRecord> waveHistory = new();

    public LastAutumnRefugeeSystem(Game game)
    {
    }

    internal bool Enabled => enabled;
    internal bool InfluxStarted => influxStarted;
    internal bool InfluxEnded => influxEnded;
    internal bool IsInfluxActive => enabled && influxStarted && !influxEnded;
    internal int NextWaveTick => nextWaveTick;
    internal int TotalWavesTriggered => totalWavesTriggered;
    internal int TotalCiviliansArrived => totalCiviliansArrived;
    internal int TotalNoblesArrived => totalNoblesArrived;
    internal int TotalAccepted => totalAccepted;
    internal int TotalTurnedAway => totalTurnedAway;
    internal IReadOnlyList<RefugeeWaveRecord> WaveHistory => waveHistory;

    internal int CurrentChapterNumber =>
        Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter?.number ?? 0;

    internal bool HasChapter5WhiteoutStarted()
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        int chapter = campaign?.CurrentChapter?.number ?? 0;
        if (chapter < 5)
            return false;

        return campaign.Chapter5WhiteoutTriggered || RefugeeCampUtility.IsWhiteoutActive();
    }

    internal string GetCurrentIntensitySummary()
    {
        if (influxEnded)
            return "LastAutumn_RefugeeInfluxIntensityEnded".Translate();

        int chapter = CurrentChapterNumber;
        return chapter switch
        {
            < 2 => "LastAutumn_RefugeeInfluxIntensityPending".Translate(),
            2 => "LastAutumn_RefugeeInfluxIntensityLow".Translate(Chapter2MinDays.ToString("0.#"), Chapter2MaxDays.ToString("0.#")),
            3 or 4 => "LastAutumn_RefugeeInfluxIntensityHigh".Translate(Chapter34MinDays.ToString("0.#"), Chapter34MaxDays.ToString("0.#")),
            _ => "LastAutumn_RefugeeInfluxIntensityLow".Translate(Chapter5MinDays.ToString("0.#"), Chapter5MaxDays.ToString("0.#"))
        };
    }

    public override void FinalizeInit()
    {
        enabled = ScenPart_LastAutumn.IsEnabled;
        if (!enabled)
            return;

        SyncLifecycleState(suppressStartLetter: true);
    }

    public override void GameComponentTick()
    {
        if (!enabled || Find.TickManager.TicksGame % CheckIntervalTicks != 0)
            return;

        SyncLifecycleState(suppressStartLetter: false);
        if (!IsInfluxActive)
            return;

        if (nextWaveTick < 0)
        {
            ScheduleNextWave(CurrentChapterNumber, initialWave: totalWavesTriggered == 0);
            return;
        }

        if (Find.TickManager.TicksGame >= nextWaveTick)
        {
            TriggerRefugeeWave(bypassActiveCheck: false);
            ScheduleNextWave(CurrentChapterNumber, initialWave: false);
        }
    }

    private void SyncLifecycleState(bool suppressStartLetter)
    {
        int chapter = CurrentChapterNumber;
        if (chapter < 2)
        {
            lastKnownChapter = chapter;
            return;
        }

        if (HasChapter5WhiteoutStarted())
        {
            if (!influxEnded)
                EndRefugeeInflux(sendLetter: !suppressStartLetter && influxStarted);
            EnsureWorldCondition(active: false);
            lastKnownChapter = chapter;
            return;
        }

        if (!influxStarted)
        {
            StartRefugeeInflux(sendLetter: !suppressStartLetter);
        }
        else if (chapter != lastKnownChapter)
        {
            // When moving into peak chapters 3/4, clamp any long remaining timer so the surge is felt quickly.
            if (chapter is 3 or 4 && nextWaveTick > 0)
            {
                int maxAllowedTick = Find.TickManager.TicksGame + Mathf.RoundToInt(Chapter34MaxDays * GenDate.TicksPerDay);
                if (nextWaveTick > maxAllowedTick)
                    nextWaveTick = Find.TickManager.TicksGame + Mathf.RoundToInt(Rand.Range(1.5f, 4.0f) * GenDate.TicksPerDay);
            }
        }

        EnsureWorldCondition(active: true);
        EnsureOngoingQuest();
        if (nextWaveTick < 0)
            ScheduleNextWave(chapter, initialWave: totalWavesTriggered == 0);

        lastKnownChapter = chapter;
    }

    private void StartRefugeeInflux(bool sendLetter)
    {
        influxStarted = true;
        influxEnded = false;
        EnsureWorldCondition(active: true);
        Quest quest = EnsureOngoingQuest();
        ScheduleNextWave(CurrentChapterNumber, initialWave: true);

        if (sendLetter)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeInfluxStartedLabel".Translate(),
                "LastAutumn_RefugeeInfluxStartedText".Translate(),
                LetterDefOf.NeutralEvent,
                LookTargets.Invalid,
                quest: quest);
        }
    }

    private void EndRefugeeInflux(bool sendLetter)
    {
        influxEnded = true;
        nextWaveTick = -1;
        EnsureWorldCondition(active: false);
        CompleteOngoingQuest();

        if (sendLetter)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_RefugeeInfluxEndedLabel".Translate(),
                "LastAutumn_RefugeeInfluxEndedText".Translate(totalWavesTriggered, totalAccepted),
                LetterDefOf.NeutralEvent);
        }
    }

    private static void EnsureWorldCondition(bool active)
    {
        GameConditionManager manager = Find.World?.gameConditionManager;
        GameConditionDef def = LastAutumnDefs.LastAutumn_RefugeeInflux;
        if (manager == null || def == null)
            return;

        GameCondition existing = manager.GetActiveCondition(def);
        if (active && existing == null)
        {
            manager.RegisterCondition(GameConditionMaker.MakeConditionPermanent(def));
        }
        else if (!active && existing != null)
        {
            existing.suppressEndMessage = true;
            existing.End();
        }
    }

    private Quest EnsureOngoingQuest()
    {
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_RefugeeInfluxQuest;
        if (questDef == null || Find.QuestManager == null)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest existing = quests[i];
            if (existing != null && existing.root == questDef &&
                (existing.State == QuestState.Ongoing || existing.State == QuestState.NotYetAccepted))
            {
                return existing;
            }
        }

        Map map = ResolveHomeMap();
        var slate = new Slate();
        if (map != null)
            slate.Set("map", map);

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest == null)
            return null;

        if (!quest.initiallyAccepted && QuestUtility.CanAcceptQuest(quest))
            quest.SetInitiallyAccepted();

        Find.QuestManager.Add(quest);
        return quest;
    }

    private static void CompleteOngoingQuest()
    {
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_RefugeeInfluxQuest;
        if (questDef == null || Find.QuestManager == null)
            return;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest existing = quests[i];
            if (existing != null && existing.root == questDef &&
                (existing.State == QuestState.Ongoing || existing.State == QuestState.NotYetAccepted))
            {
                existing.End(QuestEndOutcome.Success, sendLetter: false);
            }
        }
    }

    private void ScheduleNextWave(int chapter, bool initialWave)
    {
        float minDays;
        float maxDays;
        if (initialWave)
        {
            minDays = 1.5f;
            maxDays = 3.5f;
        }
        else
        {
            switch (chapter)
            {
                case 2:
                    minDays = Chapter2MinDays;
                    maxDays = Chapter2MaxDays;
                    break;
                case 3:
                case 4:
                    minDays = Chapter34MinDays;
                    maxDays = Chapter34MaxDays;
                    break;
                default:
                    minDays = Chapter5MinDays;
                    maxDays = Chapter5MaxDays;
                    break;
            }
        }

        nextWaveTick = Find.TickManager.TicksGame + Mathf.RoundToInt(Rand.Range(minDays, maxDays) * GenDate.TicksPerDay);
    }

    internal bool TriggerRefugeeWave(bool bypassActiveCheck)
    {
        if (!bypassActiveCheck && !IsInfluxActive)
            return false;

        Map map = ResolveHomeMap();
        if (map == null || LastAutumnDefs.LastAutumn_RefugeeWaveLetter == null)
            return false;

        int chapter = Math.Max(2, CurrentChapterNumber);
        int waveSize = RollWaveSize(chapter);

        int civilians = 0;
        int nobles = 0;
        for (int i = 0; i < waveSize; i++)
        {
            if (Rand.Chance(CivilianRatio))
                civilians++;
            else
                nobles++;
        }

        totalWavesTriggered++;
        totalCiviliansArrived += civilians;
        totalNoblesArrived += nobles;

        var letter = (ChoiceLetter_RefugeeWave)LetterMaker.MakeLetter(LastAutumnDefs.LastAutumn_RefugeeWaveLetter);
        letter.Configure(map, chapter, civilians, nobles);
        letter.StartTimeout(WaveLetterTimeoutTicks);
        Find.LetterStack.ReceiveLetter(letter);
        return true;
    }

    private static int RollWaveSize(int chapter) => chapter switch
    {
        <= 2 => Rand.RangeInclusive(1, 3),
        3 => Rand.RangeInclusive(2, 5),
        4 => Rand.RangeInclusive(3, 6),
        _ => Rand.RangeInclusive(1, 3)
    };

    internal void RecordWaveResolution(
        int chapterNumber,
        int civilians,
        int nobles,
        RefugeeWaveOutcome outcome,
        string destinationLabel = null)
    {
        int total = civilians + nobles;
        if (outcome is RefugeeWaveOutcome.AcceptedToColony or RefugeeWaveOutcome.RoutedToCamp)
            totalAccepted += total;
        else if (outcome == RefugeeWaveOutcome.TurnedAway)
            totalTurnedAway += total;

        waveHistory.Insert(0, new RefugeeWaveRecord(
            Find.TickManager.TicksGame,
            chapterNumber,
            civilians,
            nobles,
            outcome,
            destinationLabel));

        while (waveHistory.Count > MaxWaveLogEntries)
            waveHistory.RemoveAt(waveHistory.Count - 1);
    }

    internal static Map ResolveHomeMap() =>
        Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;

    internal static List<WorldObject_RefugeeCamp> GetAllPlayerCamps()
    {
        var camps = new List<WorldObject_RefugeeCamp>();
        List<WorldObject> objects = Find.WorldObjects?.AllWorldObjects;
        if (objects == null)
            return camps;

        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i] is WorldObject_RefugeeCamp camp && camp.Spawned && camp.Faction == Faction.OfPlayer)
                camps.Add(camp);
        }
        return camps;
    }

    internal static void CollectGlobalRefugeeStats(
        out int totalRefugees,
        out int totalCivilians,
        out int totalNobles,
        out int inCamps,
        out int outsideCamps,
        out int campCount,
        out int totalCampCapacity,
        out float totalDailyNutrition,
        out float totalDailyCoal,
        out int alertCamps)
    {
        totalRefugees = 0;
        totalCivilians = 0;
        totalNobles = 0;
        inCamps = 0;
        outsideCamps = 0;
        campCount = 0;
        totalCampCapacity = 0;
        totalDailyNutrition = 0f;
        totalDailyCoal = 0f;
        alertCamps = 0;

        var seen = new HashSet<Pawn>();

        List<WorldObject_RefugeeCamp> camps = GetAllPlayerCamps();
        campCount = camps.Count;
        for (int i = 0; i < camps.Count; i++)
        {
            WorldObject_RefugeeCamp camp = camps[i];
            totalCampCapacity += camp.MaxCapacity;
            totalDailyNutrition += camp.DailyNutritionConsumption;
            totalDailyCoal += camp.DailyCoalConsumption;

            if (camp.RefugeeCount > 0 &&
                (camp.IsBelowMinAcceptableTemp ||
                 camp.StarvationStress >= RefugeeCampUtility.WarningStressThreshold ||
                 camp.FreezingStress >= RefugeeCampUtility.WarningStressThreshold ||
                 camp.FoodDaysRemaining < RefugeeCampUtility.LowSupplyWarningDays ||
                 camp.CoalDaysRemaining < RefugeeCampUtility.LowSupplyWarningDays))
            {
                alertCamps++;
            }

            List<Pawn> residents = camp.GetResidentRefugees();
            for (int j = 0; j < residents.Count; j++)
            {
                Pawn pawn = residents[j];
                if (!seen.Add(pawn))
                    continue;

                totalRefugees++;
                inCamps++;
                if (RefugeeCampUtility.IsNobleRefugee(pawn))
                    totalNobles++;
                else
                    totalCivilians++;
            }
        }

        // Count living player-faction refugees on maps, caravans, or travelling transporters.
        foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
        {
            if (!RefugeeCampUtility.IsAllowedRefugee(pawn) || !seen.Add(pawn))
                continue;

            totalRefugees++;
            outsideCamps++;
            if (RefugeeCampUtility.IsNobleRefugee(pawn))
                totalNobles++;
            else
                totalCivilians++;
        }
    }

    internal static List<Pawn> GenerateRefugeePawns(int civilians, int nobles, PlanetTile tile)
    {
        var list = new List<Pawn>(civilians + nobles);
        for (int i = 0; i < civilians; i++)
        {
            Pawn p = GenerateSingleRefugee(LastAutumnDefs.RatkinRefugeeCivilian, tile);
            if (p != null)
                list.Add(p);
        }

        for (int i = 0; i < nobles; i++)
        {
            Pawn p = GenerateSingleRefugee(LastAutumnDefs.RatkinRefugeeNoble, tile);
            if (p != null)
                list.Add(p);
        }

        return list;
    }

    private static Pawn GenerateSingleRefugee(PawnKindDef kind, PlanetTile tile)
    {
        if (kind == null)
            return null;

        var request = new PawnGenerationRequest(
            kind,
            faction: Faction.OfPlayer,
            context: PawnGenerationContext.NonPlayer,
            tile: tile,
            forceGenerateNewPawn: true,
            allowDead: false,
            allowDowned: false,
            canGeneratePawnRelations: true,
            mustBeCapableOfViolence: false,
            allowPregnant: false,
            developmentalStages: DevelopmentalStage.Adult);

        Pawn pawn = PawnGenerator.GeneratePawn(request);
        if (pawn != null && pawn.kindDef != kind)
            pawn.ChangeKind(kind);
        return pawn;
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref influxStarted, "refugeeInfluxStarted");
        Scribe_Values.Look(ref influxEnded, "refugeeInfluxEnded");
        Scribe_Values.Look(ref lastKnownChapter, "refugeeInfluxLastChapter");
        Scribe_Values.Look(ref nextWaveTick, "refugeeInfluxNextWaveTick", -1);
        Scribe_Values.Look(ref totalWavesTriggered, "refugeeInfluxTotalWaves");
        Scribe_Values.Look(ref totalCiviliansArrived, "refugeeInfluxTotalCivilians");
        Scribe_Values.Look(ref totalNoblesArrived, "refugeeInfluxTotalNobles");
        Scribe_Values.Look(ref totalAccepted, "refugeeInfluxTotalAccepted");
        Scribe_Values.Look(ref totalTurnedAway, "refugeeInfluxTotalTurnedAway");
        Scribe_Collections.Look(ref waveHistory, "refugeeInfluxWaveHistory", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            waveHistory ??= new List<RefugeeWaveRecord>();
            waveHistory.RemoveAll(r => r == null);
        }
    }
}

public sealed class GameCondition_RefugeeInflux : GameCondition
{
    public override string LabelCap
    {
        get
        {
            LastAutumnRefugeeSystem.CollectGlobalRefugeeStats(
                out int total, out _, out _, out _, out _, out int camps, out _, out _, out _, out int alerts);
            return alerts > 0
                ? "LastAutumn_RefugeeInfluxHudLabelAlert".Translate(total, camps, alerts)
                : "LastAutumn_RefugeeInfluxHudLabel".Translate(total, camps);
        }
    }

    public override string Description
    {
        get
        {
            LastAutumnRefugeeSystem sys = Current.Game?.GetComponent<LastAutumnRefugeeSystem>();
            LastAutumnRefugeeSystem.CollectGlobalRefugeeStats(
                out int total, out int civs, out int nobles, out int inCamps, out _, out int camps, out int cap, out _, out _, out _);

            return base.Description.Formatted(
                sys?.GetCurrentIntensitySummary() ?? "-",
                total,
                civs,
                nobles,
                camps,
                inCamps,
                cap,
                sys?.TotalWavesTriggered ?? 0);
        }
    }
}

public sealed class QuestNode_RefugeeInflux : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ScenPart_LastAutumn.IsEnabled;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        quest.AddPart<QuestPart_RefugeeInflux>();
        slate.Set("resolvedQuestName", "LastAutumn_RefugeeInfluxQuestName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_RefugeeInfluxQuestDesc".Translate().RawText);
    }
}

public sealed class QuestPart_RefugeeInflux : QuestPart
{
    public override string DescriptionPart
    {
        get
        {
            LastAutumnRefugeeSystem sys = Current.Game?.GetComponent<LastAutumnRefugeeSystem>();
            LastAutumnRefugeeSystem.CollectGlobalRefugeeStats(
                out int total, out int civs, out int nobles, out int inCamps, out int outsideCamps,
                out int camps, out int cap, out float dailyFood, out float dailyCoal, out int alerts);

            string status = sys == null
                ? "-"
                : sys.IsInfluxActive
                    ? "LastAutumn_RefugeeMonitorStatusActive".Translate(sys.CurrentChapterNumber).RawText
                    : sys.InfluxEnded
                        ? "LastAutumn_RefugeeMonitorStatusEnded".Translate().RawText
                        : "LastAutumn_RefugeeMonitorStatusPending".Translate().RawText;

            return "LastAutumn_RefugeeInfluxQuestLiveSummary".Translate(
                status,
                sys?.GetCurrentIntensitySummary() ?? "-",
                total,
                civs,
                nobles,
                inCamps,
                outsideCamps,
                camps,
                cap,
                dailyFood.ToString("0.0"),
                dailyCoal.ToString("0.0"),
                alerts);
        }
    }
}

public sealed class ChoiceLetter_RefugeeWave : ChoiceLetter
{
    private Map targetMap;
    private int chapterNumber;
    private int civilianCount;
    private int nobleCount;
    private bool resolved;

    public override bool CanDismissWithRightClick => false;

    internal void Configure(Map map, int chapter, int civilians, int nobles)
    {
        targetMap = map;
        chapterNumber = chapter;
        civilianCount = civilians;
        nobleCount = nobles;
        resolved = false;

        int total = civilians + nobles;
        Label = "LastAutumn_RefugeeWaveLetterLabel".Translate(total);
        Text = "LastAutumn_RefugeeWaveLetterText".Translate(total, civilians, nobles);
        lookTargets = map != null ? new LookTargets(map.Center, map) : LookTargets.Invalid;
    }

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (ArchivedOnly || resolved)
            {
                yield return Option_Close;
                yield break;
            }

            // 1. Accept into main colony
            yield return new DiaOption("LastAutumn_RefugeeWaveOptionAcceptColony".Translate())
            {
                action = AcceptToColony,
                resolveTree = true
            };

            // 2. Direct directly to an existing Refugee Camp with free capacity
            List<WorldObject_RefugeeCamp> camps = LastAutumnRefugeeSystem.GetAllPlayerCamps();
            var campsWithSpace = new List<WorldObject_RefugeeCamp>();
            for (int i = 0; i < camps.Count; i++)
            {
                if (camps[i].RemainingCapacity > 0)
                    campsWithSpace.Add(camps[i]);
            }

            if (campsWithSpace.Count > 0)
            {
                int total = civilianCount + nobleCount;
                yield return new DiaOption("LastAutumn_RefugeeWaveOptionRouteCamp".Translate(campsWithSpace.Count))
                {
                    action = () =>
                    {
                        var menuOptions = new List<FloatMenuOption>();
                        for (int i = 0; i < campsWithSpace.Count; i++)
                        {
                            WorldObject_RefugeeCamp camp = campsWithSpace[i];
                            string optLabel = camp.RemainingCapacity >= total
                                ? "LastAutumn_RefugeeWaveCampMenuFullFit".Translate(
                                    camp.Label, camp.Level, camp.RemainingCapacity, camp.EffectiveTemperature.ToStringTemperature("F0"))
                                : "LastAutumn_RefugeeWaveCampMenuPartialFit".Translate(
                                    camp.Label, camp.Level, camp.RemainingCapacity, total - camp.RemainingCapacity);
                            menuOptions.Add(new FloatMenuOption(optLabel, () => RouteToCamp(camp)));
                        }
                        Find.WindowStack.Add(new FloatMenu(menuOptions));
                    },
                    resolveTree = false
                };
            }
            else
            {
                var disabledCamp = new DiaOption("LastAutumn_RefugeeWaveOptionNoCamp".Translate());
                disabledCamp.Disable("LastAutumn_RefugeeWaveOptionNoCampDesc".Translate());
                yield return disabledCamp;
            }

            // 3. Turn away
            yield return new DiaOption("LastAutumn_RefugeeWaveOptionTurnAway".Translate())
            {
                action = TurnAway,
                resolveTree = true
            };

            // 4. Postpone (keep letter open until 24h timeout)
            yield return Option_Postpone;
        }
    }

    private void AcceptToColony()
    {
        if (resolved)
            return;

        Map map = targetMap != null && Find.Maps.Contains(targetMap)
            ? targetMap
            : LastAutumnRefugeeSystem.ResolveHomeMap();
        if (map == null)
        {
            TurnAway();
            return;
        }

        resolved = true;
        List<Pawn> pawns = LastAutumnRefugeeSystem.GenerateRefugeePawns(civilianCount, nobleCount, map.Tile);
        SpawnRefugeesOnMap(map, pawns, out IntVec3 entryCell);

        Current.Game?.GetComponent<LastAutumnRefugeeSystem>()?.RecordWaveResolution(
            chapterNumber, civilianCount, nobleCount, RefugeeWaveOutcome.AcceptedToColony, map.Parent?.LabelCap);

        if (pawns.Count > 0)
        {
            Messages.Message(
                "LastAutumn_RefugeeWaveAcceptedColonyMsg".Translate(pawns.Count, civilianCount, nobleCount),
                new LookTargets(entryCell, map),
                MessageTypeDefOf.PositiveEvent);
        }

        Find.LetterStack.RemoveLetter(this);
    }

    private void RouteToCamp(WorldObject_RefugeeCamp camp)
    {
        if (resolved || camp == null || !camp.Spawned || camp.Destroyed)
            return;

        resolved = true;
        Map map = targetMap != null && Find.Maps.Contains(targetMap)
            ? targetMap
            : LastAutumnRefugeeSystem.ResolveHomeMap();
        PlanetTile genTile = map != null ? map.Tile : camp.Tile;

        List<Pawn> pawns = LastAutumnRefugeeSystem.GenerateRefugeePawns(civilianCount, nobleCount, genTile);
        int admitted = 0;
        var overflow = new List<Pawn>();

        for (int i = 0; i < pawns.Count; i++)
        {
            if (camp.RemainingCapacity > 0 && camp.TryAddRefugee(pawns[i]))
                admitted++;
            else
                overflow.Add(pawns[i]);
        }

        if (overflow.Count > 0 && map != null)
            SpawnRefugeesOnMap(map, overflow, out _);

        Current.Game?.GetComponent<LastAutumnRefugeeSystem>()?.RecordWaveResolution(
            chapterNumber, civilianCount, nobleCount, RefugeeWaveOutcome.RoutedToCamp, camp.Label);

        string msg = overflow.Count > 0
            ? "LastAutumn_RefugeeWaveRoutedPartialMsg".Translate(admitted, camp.Label, overflow.Count)
            : "LastAutumn_RefugeeWaveRoutedFullMsg".Translate(admitted, camp.Label);
        Messages.Message(msg, camp, MessageTypeDefOf.PositiveEvent);

        Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
        Find.LetterStack.RemoveLetter(this);
    }

    private void TurnAway()
    {
        if (resolved)
            return;

        resolved = true;
        Current.Game?.GetComponent<LastAutumnRefugeeSystem>()?.RecordWaveResolution(
            chapterNumber, civilianCount, nobleCount, RefugeeWaveOutcome.TurnedAway);

        Messages.Message(
            "LastAutumn_RefugeeWaveTurnedAwayMsg".Translate(civilianCount + nobleCount),
            MessageTypeDefOf.NeutralEvent);

        Find.LetterStack.RemoveLetter(this);
    }

    private static void SpawnRefugeesOnMap(Map map, List<Pawn> pawns, out IntVec3 entryCell)
    {
        if (!CellFinder.TryFindRandomEdgeCellWith(
                c => map.reachability.CanReachColony(c) && !c.Fogged(map),
                map,
                CellFinder.EdgeRoadChance_Neutral,
                out entryCell))
        {
            entryCell = CellFinder.RandomEdgeCell(map);
        }

        for (int i = 0; i < pawns.Count; i++)
        {
            IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(entryCell, map, 6);
            GenSpawn.Spawn(pawns[i], spawnCell, map, Rot4.Random);
        }
    }

    public override void Removed()
    {
        base.Removed();
        if (!resolved)
        {
            resolved = true;
            Current.Game?.GetComponent<LastAutumnRefugeeSystem>()?.RecordWaveResolution(
                chapterNumber, civilianCount, nobleCount, RefugeeWaveOutcome.TurnedAway);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref targetMap, "targetMap");
        Scribe_Values.Look(ref chapterNumber, "chapterNumber");
        Scribe_Values.Look(ref civilianCount, "civilianCount");
        Scribe_Values.Look(ref nobleCount, "nobleCount");
        Scribe_Values.Look(ref resolved, "resolved");
    }
}

internal static class RefugeeInfluxDebugActions
{
    private const string Category = "The Last Autumn";

    [DebugAction(Category, "Trigger refugee wave", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode TriggerWave()
    {
        return new DebugActionNode
        {
            labelGetter = () => "LastAutumn_DevTriggerRefugeeWave".Translate(),
            action = () =>
            {
                LastAutumnRefugeeSystem sys = Current.Game?.GetComponent<LastAutumnRefugeeSystem>();
                if (sys == null || !sys.TriggerRefugeeWave(bypassActiveCheck: true))
                {
                    Messages.Message("LastAutumn_DevTriggerRefugeeWaveFailed".Translate(),
                        MessageTypeDefOf.RejectInput, historical: false);
                }
            }
        };
    }

    [DebugAction(Category, "Open refugee monitor", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode OpenMonitor()
    {
        return new DebugActionNode
        {
            labelGetter = () => "LastAutumn_RefugeeMonitorOpenBtn".Translate(),
            action = () => Find.WindowStack.Add(new Dialog_RefugeeMonitor())
        };
    }
}
