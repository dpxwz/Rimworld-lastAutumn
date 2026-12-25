using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public static class KingdomCommissarUtility
{
    public const int SquadSize = 2;
    public const int StayDurationDays = 7;
    public const int StayDurationTicks = StayDurationDays * GenDate.TicksPerDay;
    public const int DeathGoodwillPenalty = 40;
    public const int ArrestGoodwillPenalty = 30;
    public const float InterrogationSelectionWeight = 0.8f;

    public static bool IsCommissar(Pawn pawn)
    {
        HediffDef statusDef = ResolveStatusHediffDef();
        return statusDef != null && pawn?.health?.hediffSet?.HasHediff(statusDef) == true;
    }

    public static HediffDef ResolveStatusHediffDef() =>
        LastAutumnDefs.LastAutumn_KingdomCommissarStatus
        ?? DefDatabase<HediffDef>.GetNamedSilentFail("LastAutumn_KingdomCommissarStatus");

    public static PawnKindDef ResolveCommissarKindDef() =>
        LastAutumnDefs.LastAutumn_KingdomCommissar
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("LastAutumn_KingdomCommissar")
        ?? LastAutumnDefs.RatkinSoldier
        ?? LastAutumnDefs.RatkinColonist;

    public static QuestScriptDef ResolveQuestDef() =>
        LastAutumnDefs.LastAutumn_KingdomCommissars
        ?? DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_KingdomCommissars");

    public static void EnsureCommissarHediff(Pawn pawn)
    {
        HediffDef statusDef = ResolveStatusHediffDef();
        if (pawn?.health?.hediffSet == null || statusDef == null)
            return;

        if (!pawn.health.hediffSet.HasHediff(statusDef))
            pawn.health.AddHediff(statusDef);

        pawn.Notify_DisabledWorkTypesChanged();
    }

    public static void RemoveCommissarHediff(Pawn pawn)
    {
        HediffDef statusDef = ResolveStatusHediffDef();
        if (pawn?.health?.hediffSet == null || statusDef == null)
            return;

        Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(statusDef);
        if (existing != null)
            pawn.health.RemoveHediff(existing);

        pawn.Notify_DisabledWorkTypesChanged();
    }

    public static void EnsureCommissarApparelLocked(Pawn pawn)
    {
        pawn?.apparel?.LockAll();
    }

    public static bool IsActiveOverseeingCommissar(Pawn pawn, Map map = null)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.IsPrisoner || pawn.IsPrisonerOfColony)
            return false;

        if (!IsCommissar(pawn))
            return false;

        if (pawn.Faction != Faction.OfPlayer)
            return false;

        Map heldMap = pawn.MapHeld;
        if (heldMap == null)
            return false;

        return map != null ? heldMap == map : heldMap.IsPlayerHome;
    }

    public static bool AreCommissarsPresent(Map map = null)
    {
        if (Find.QuestManager != null)
        {
            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                Quest quest = quests[i];
                if (quest == null || quest.State != QuestState.Ongoing)
                    continue;

                QuestPart_KingdomCommissarSquad part = quest.GetFirstPartOfType<QuestPart_KingdomCommissarSquad>();
                if (part != null && part.HasActiveOverseeingCommissar(map))
                    return true;
            }
        }

        // Fallback scan in case a commissar pawn exists outside quest lookup (e.g., dev spawn).
        if (map != null)
        {
            List<Pawn> colonists = map.mapPawns?.FreeColonists;
            if (colonists != null)
            {
                for (int i = 0; i < colonists.Count; i++)
                {
                    if (IsActiveOverseeingCommissar(colonists[i], map))
                        return true;
                }
            }
        }

        return false;
    }

    public static bool TryGetActiveInspectionSummary(out int activeCount, out int maxRemainingTicks)
    {
        activeCount = 0;
        maxRemainingTicks = 0;

        if (Find.QuestManager == null)
            return false;

        int now = Find.TickManager.TicksGame;
        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest == null || quest.State != QuestState.Ongoing)
                continue;

            QuestPart_KingdomCommissarSquad part = quest.GetFirstPartOfType<QuestPart_KingdomCommissarSquad>();
            if (part == null)
                continue;

            int count = part.CountActiveOverseeingCommissars();
            if (count <= 0)
                continue;

            activeCount += count;
            int remaining = Mathf.Max(0, part.LeaveTick - now);
            if (remaining > maxRemainingTicks)
                maxRemainingTicks = remaining;
        }

        return activeCount > 0;
    }

    public static Quest TriggerCommissarSquad(Map map, int thresholdGoodwill)
    {
        if (map == null || !map.IsPlayerHome)
            return null;

        QuestScriptDef questDef = ResolveQuestDef();
        if (questDef == null)
            return null;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("thresholdGoodwill", thresholdGoodwill);
        return QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
    }

    internal static string FormatPawnNames(List<Pawn> pawns)
    {
        var names = new List<string>();
        if (pawns != null)
        {
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (pawn != null)
                    names.Add(pawn.Name?.ToStringShort ?? pawn.LabelShort);
            }
        }

        return names.ToCommaList(useAnd: true);
    }

    public static bool IsKingdomHostileToPlayer(Faction kingdom = null)
    {
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        if (resolvedKingdom == null || Faction.OfPlayer == null || resolvedKingdom.IsPlayer)
            return false;

        return resolvedKingdom.HostileTo(Faction.OfPlayer)
            || Faction.OfPlayer.HostileTo(resolvedKingdom)
            || resolvedKingdom.PlayerGoodwill <= KingdomGoodwillPenalties.HostileGoodwillThreshold;
    }

    internal static void EnsureKingdomRelationHostile(Faction kingdom)
    {
        if (kingdom == null || Faction.OfPlayer == null || kingdom.IsPlayer)
            return;

        if (kingdom.HostileTo(Faction.OfPlayer) && Faction.OfPlayer.HostileTo(kingdom))
            return;

        FactionRelation relKingdom = kingdom.RelationWith(Faction.OfPlayer, allowNull: true);
        FactionRelation relPlayer = Faction.OfPlayer.RelationWith(kingdom, allowNull: true);
        if (relKingdom != null)
            relKingdom.kind = FactionRelationKind.Hostile;
        if (relPlayer != null)
            relPlayer.kind = FactionRelationKind.Hostile;
    }

    public static void HandleKingdomBecameHostile(Faction kingdom = null)
    {
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        if (!IsKingdomHostileToPlayer(resolvedKingdom))
            return;

        EnsureKingdomRelationHostile(resolvedKingdom);

        if (Find.QuestManager != null)
        {
            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = quests.Count - 1; i >= 0; i--)
            {
                Quest quest = quests[i];
                if (quest == null || quest.State != QuestState.Ongoing)
                    continue;

                QuestPart_KingdomCommissarSquad part = quest.GetFirstPartOfType<QuestPart_KingdomCommissarSquad>();
                if (part != null)
                    part.ForceHandleKingdomBecameHostile(resolvedKingdom);
            }
        }

        ConvertOrphanedCommissarsToHostile(resolvedKingdom);
    }

    internal static List<Pawn> ConvertCommissarsToHostile(IList<Pawn> pawns, Faction resolvedKingdom)
    {
        var converted = new List<Pawn>();
        if (pawns == null || pawns.Count == 0)
            return converted;

        EnsureKingdomRelationHostile(resolvedKingdom);
        var assaultByMap = new Dictionary<Map, List<Pawn>>();

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Destroyed)
                continue;

            RemoveCommissarHediff(pawn);
            pawn.apparel?.UnlockAll();

            if (pawn.Dead || pawn.IsPrisoner || pawn.IsPrisonerOfColony)
                continue;

            pawn.ownership?.UnclaimAll();

            if (pawn.IsCaravanMember())
            {
                Caravan caravan = pawn.GetCaravan();
                if (caravan != null)
                {
                    caravan.RemovePawn(pawn);
                    if (caravan.PawnsListForReading.Count == 0 && !caravan.Destroyed)
                        caravan.Destroy();
                }

                if (!pawn.IsWorldPawn())
                    Find.WorldPawns?.PassToWorld(pawn, PawnDiscardDecideMode.Decide);
            }

            if (pawn.Drafted && pawn.drafter != null)
                pawn.drafter.Drafted = false;

            pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedByQuest);

            if (resolvedKingdom != null && pawn.Faction != resolvedKingdom)
                pawn.SetFaction(resolvedKingdom);

            converted.Add(pawn);

            if (!pawn.Downed)
            {
                if (!pawn.Awake())
                    RestUtility.WakeUp(pawn);

                if (pawn.Spawned)
                {
                    pawn.jobs?.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
                    pawn.ClearMind_NewTemp(ifLayingKeepLaying: false);
                }

                Map mapHeld = pawn.MapHeld;
                if (mapHeld != null && resolvedKingdom != null)
                {
                    if (!assaultByMap.TryGetValue(mapHeld, out List<Pawn> mapPawns))
                    {
                        mapPawns = new List<Pawn>();
                        assaultByMap[mapHeld] = mapPawns;
                    }

                    mapPawns.Add(pawn);
                }
            }
        }

        if (resolvedKingdom != null)
        {
            foreach (KeyValuePair<Map, List<Pawn>> kv in assaultByMap)
            {
                Map map = kv.Key;
                List<Pawn> mapPawns = kv.Value;
                if (map == null || mapPawns.Count == 0)
                    continue;

                LordMaker.MakeNewLord(
                    resolvedKingdom,
                    new LordJob_AssaultColony(
                        resolvedKingdom,
                        canKidnap: false,
                        canTimeoutOrFlee: true,
                        sappers: false,
                        useAvoidGridSmart: true,
                        canSteal: false),
                    map,
                    mapPawns);

                for (int i = 0; i < mapPawns.Count; i++)
                {
                    Pawn p = mapPawns[i];
                    if (p.Spawned)
                    {
                        p.jobs?.CheckForJobOverride();
                        p.Map?.attackTargetsCache?.UpdateTarget(p);
                    }
                }
            }
        }

        if (Current.ProgramState == ProgramState.Playing)
            Find.ColonistBar?.MarkColonistsDirty();

        return converted;
    }

    private static void ConvertOrphanedCommissarsToHostile(Faction resolvedKingdom)
    {
        List<Map> maps = Find.Maps;
        if (maps == null || maps.Count == 0)
            return;

        var orphans = new List<Pawn>();
        for (int m = 0; m < maps.Count; m++)
        {
            List<Pawn> colonists = maps[m]?.mapPawns?.FreeColonists;
            if (colonists == null)
                continue;

            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn pawn = colonists[i];
                if (pawn != null && !pawn.Dead && !pawn.Destroyed &&
                    !pawn.IsPrisoner && !pawn.IsPrisonerOfColony &&
                    pawn.Faction == Faction.OfPlayer && IsCommissar(pawn))
                {
                    orphans.Add(pawn);
                }
            }
        }

        if (orphans.Count == 0)
            return;

        List<Pawn> turnedHostile = ConvertCommissarsToHostile(orphans, resolvedKingdom);
        List<Pawn> onMap = turnedHostile.FindAll(p => p != null && p.SpawnedOrAnyParentSpawned);
        if (onMap.Count > 0)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_CommissarTurnedHostileLetterLabel".Translate(),
                "LastAutumn_CommissarTurnedHostileLetterText".Translate(FormatPawnNames(onMap)),
                LetterDefOf.ThreatBig,
                new LookTargets(onMap),
                resolvedKingdom);
        }
    }
}

public sealed class QuestNode_KingdomCommissars : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null &&
        KingdomCommissarUtility.ResolveCommissarKindDef() != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        if (map == null)
            return;

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
            return;

        int thresholdGoodwill = slate.Get("thresholdGoodwill", KingdomGoodwillPenalties.Tier1GoodwillThreshold);
        PawnKindDef kind = KingdomCommissarUtility.ResolveCommissarKindDef();
        Ideo kingdomIdeo = kingdom.ideos?.PrimaryIdeo;

        var commissars = new List<Pawn>(KingdomCommissarUtility.SquadSize);
        for (int i = 0; i < KingdomCommissarUtility.SquadSize; i++)
        {
            var request = new PawnGenerationRequest(
                kind: kind,
                faction: kingdom,
                context: PawnGenerationContext.NonPlayer,
                tile: map.Tile,
                forceGenerateNewPawn: true,
                allowDead: false,
                allowDowned: false,
                canGeneratePawnRelations: false,
                colonistRelationChanceFactor: 0f,
                forceAddFreeWarmLayerIfNeeded: true,
                allowGay: true,
                allowPregnant: false,
                allowFood: true,
                allowAddictions: false,
                fixedIdeo: kingdomIdeo,
                developmentalStages: DevelopmentalStage.Adult);

            Pawn commissar = quest.GeneratePawn(request);
            if (commissar == null)
                continue;

            KingdomCommissarUtility.EnsureCommissarHediff(commissar);
            KingdomCommissarUtility.EnsureCommissarApparelLocked(commissar);
            commissars.Add(commissar);
        }

        if (commissars.Count == 0)
            return;

        quest.ExtraFaction(kingdom, commissars, ExtraFactionType.HomeFaction);

        string commissarTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("commissars");
        for (int i = 0; i < commissars.Count; i++)
            QuestUtility.AddQuestTag(ref commissars[i].questTags, commissarTag);

        string names = KingdomCommissarUtility.FormatPawnNames(commissars);
        slate.Set("resolvedQuestName", "LastAutumn_CommissarQuestName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_CommissarQuestDescription".Translate(
            thresholdGoodwill,
            commissars.Count,
            names,
            KingdomCommissarUtility.StayDurationDays,
            KingdomCommissarUtility.DeathGoodwillPenalty,
            KingdomCommissarUtility.ArrestGoodwillPenalty).RawText);

        string arrivedSignal = QuestGenUtility.HardcodedSignalWithQuestID("CommissarsArrived");

        var arrive = quest.AddPart<QuestPart_KingdomCommissarArrive>();
        arrive.inSignal = slate.Get<string>("inSignal");
        arrive.mapParent = map.Parent;
        arrive.kingdom = kingdom;
        arrive.thresholdGoodwill = thresholdGoodwill;
        arrive.arrivedSignal = arrivedSignal;
        arrive.pawns.AddRange(commissars);

        var squad = quest.AddPart<QuestPart_KingdomCommissarSquad>();
        squad.inSignalEnable = arrivedSignal;
        squad.mapParent = map.Parent;
        squad.kingdom = kingdom;
        squad.thresholdGoodwill = thresholdGoodwill;
        squad.inSignalDestroyed = commissarTag + ".Destroyed";
        squad.inSignalArrested = commissarTag + ".Arrested";
        squad.commissars.AddRange(commissars);
    }
}

public sealed class QuestPart_KingdomCommissarArrive : QuestPart
{
    internal string inSignal;
    internal MapParent mapParent;
    internal Faction kingdom;
    internal int thresholdGoodwill;
    internal string arrivedSignal;
    internal List<Pawn> pawns = new List<Pawn>();

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i] != null && !pawns[i].Destroyed)
                    yield return pawns[i];
            }
        }
    }

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag != inSignal || quest.State != QuestState.Ongoing)
            return;

        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        if (KingdomCommissarUtility.IsKingdomHostileToPlayer(resolvedKingdom))
        {
            for (int i = 0; i < pawns.Count; i++)
                KingdomCommissarUtility.RemoveCommissarHediff(pawns[i]);

            quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            return;
        }

        Map map = mapParent?.Map ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null || pawns.Count == 0)
        {
            quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            return;
        }

        IntVec3 dropSpot = DropCellFinder.TradeDropSpot(map);
        bool useDropPods = dropSpot.IsValid &&
            DropCellFinder.IsGoodDropSpot(dropSpot, map, allowFogged: false, canRoofPunch: false);

        var landedPawns = new List<Pawn>(pawns.Count);
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Destroyed || pawn.Dead)
                continue;

            PawnKindDef originalKind = pawn.kindDef;
            if (pawn.Faction != Faction.OfPlayer)
                pawn.SetFaction(Faction.OfPlayer);
            if (originalKind != null && pawn.kindDef != originalKind)
                pawn.ChangeKind(originalKind);

            KingdomCommissarUtility.EnsureCommissarHediff(pawn);
            KingdomCommissarUtility.EnsureCommissarApparelLocked(pawn);
            pawn.workSettings?.EnableAndInitialize();
            pawn.ClearMind_NewTemp();

            if (useDropPods)
            {
                IntVec3 cell = dropSpot;
                if (!DropCellFinder.TryFindDropSpotNear(dropSpot, map, out cell, allowFogged: false, canRoofPunch: false))
                    cell = dropSpot;

                var pod = new ActiveTransporterInfo();
                pod.innerContainer.TryAdd(pawn);
                DropPodUtility.MakeDropPodAt(cell, map, pod);
                landedPawns.Add(pawn);
            }
            else if (RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, map, CellFinder.EdgeRoadChance_Friendly))
            {
                GenSpawn.Spawn(pawn, entryCell, map);
                landedPawns.Add(pawn);
            }
            else
            {
                IntVec3 fallback = CellFinder.RandomClosewalkCellNear(map.Center, map, 6);
                GenSpawn.Spawn(pawn, fallback, map);
                landedPawns.Add(pawn);
            }
        }

        if (landedPawns.Count == 0)
        {
            quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            return;
        }

        string names = KingdomCommissarUtility.FormatPawnNames(landedPawns);
        LookTargets lookTargets = useDropPods
            ? new LookTargets(dropSpot, map)
            : new LookTargets(landedPawns);
        Find.LetterStack.ReceiveLetter(
            "LastAutumn_CommissarArrivalLetterLabel".Translate(),
            "LastAutumn_CommissarArrivalLetterText".Translate(
                thresholdGoodwill,
                landedPawns.Count,
                names,
                KingdomCommissarUtility.StayDurationDays,
                KingdomCommissarUtility.DeathGoodwillPenalty,
                KingdomCommissarUtility.ArrestGoodwillPenalty),
            LetterDefOf.NegativeEvent,
            lookTargets,
            kingdom,
            quest);

        if (!string.IsNullOrEmpty(arrivedSignal))
            Find.SignalManager.SendSignal(new Signal(arrivedSignal));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref thresholdGoodwill, "thresholdGoodwill");
        Scribe_Values.Look(ref arrivedSignal, "arrivedSignal");
        Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            pawns ??= new List<Pawn>();
    }
}

public sealed class QuestPart_KingdomCommissarSquad : QuestPartActivable
{
    internal MapParent mapParent;
    internal Faction kingdom;
    internal int thresholdGoodwill;
    internal string inSignalDestroyed;
    internal string inSignalArrested;
    internal List<Pawn> commissars = new List<Pawn>();

    private List<Pawn> penalizedDeathPawns = new List<Pawn>();
    private List<Pawn> penalizedArrestPawns = new List<Pawn>();
    private int leaveTick = -1;
    private bool resolved;

    internal int LeaveTick => leaveTick;

    public override string DescriptionPart
    {
        get
        {
            if (State != QuestPartState.Enabled || resolved || leaveTick < 0)
                return null;

            int remaining = Mathf.Max(0, leaveTick - Find.TickManager.TicksGame);
            int activeCount = CountActiveOverseeingCommissars();
            return "LastAutumn_CommissarQuestStatusPart".Translate(
                activeCount,
                remaining.ToStringTicksToPeriod());
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            for (int i = 0; i < commissars.Count; i++)
            {
                Pawn pawn = commissars[i];
                if (pawn != null && !pawn.Destroyed && !pawn.Dead)
                    yield return pawn;
            }
        }
    }

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    internal bool HasActiveOverseeingCommissar(Map map = null)
    {
        if (State != QuestPartState.Enabled || resolved)
            return false;

        for (int i = 0; i < commissars.Count; i++)
        {
            if (KingdomCommissarUtility.IsActiveOverseeingCommissar(commissars[i], map))
                return true;
        }

        return false;
    }

    internal int CountActiveOverseeingCommissars(Map map = null)
    {
        if (State != QuestPartState.Enabled || resolved)
            return 0;

        int count = 0;
        for (int i = 0; i < commissars.Count; i++)
        {
            if (KingdomCommissarUtility.IsActiveOverseeingCommissar(commissars[i], map))
                count++;
        }

        return count;
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        if (leaveTick < 0)
            leaveTick = Find.TickManager.TicksGame + KingdomCommissarUtility.StayDurationTicks;
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (State != QuestPartState.Enabled || resolved)
            return;

        if (signal.tag == inSignalDestroyed || signal.tag == inSignalArrested)
        {
            CheckDeathsAndArrests();
            if (!resolved && KingdomCommissarUtility.IsKingdomHostileToPlayer(kingdom))
                ForceHandleKingdomBecameHostile(kingdom);
        }
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (State != QuestPartState.Enabled || resolved)
            return;

        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        if (KingdomCommissarUtility.IsKingdomHostileToPlayer(resolvedKingdom))
        {
            ForceHandleKingdomBecameHostile(resolvedKingdom);
            return;
        }

        if (Find.TickManager.TicksGame % 60 != 0)
            return;

        CheckDeathsAndArrests();
        if (resolved)
            return;

        if (KingdomCommissarUtility.IsKingdomHostileToPlayer(resolvedKingdom))
        {
            ForceHandleKingdomBecameHostile(resolvedKingdom);
            return;
        }

        bool anyAliveRemaining = false;
        for (int i = 0; i < commissars.Count; i++)
        {
            Pawn pawn = commissars[i];
            if (pawn == null || pawn.Destroyed || pawn.Dead)
                continue;

            if (pawn.Faction == Faction.OfPlayer && !pawn.IsPrisoner && !pawn.IsPrisonerOfColony)
            {
                KingdomCommissarUtility.EnsureCommissarApparelLocked(pawn);
                if (pawn.Drafted && pawn.drafter != null)
                    pawn.drafter.Drafted = false;
            }

            if (pawn.SpawnedOrAnyParentSpawned)
                anyAliveRemaining = true;
        }

        if (!anyAliveRemaining)
        {
            CleanupAllCommissarStatuses();
            resolved = true;
            quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            return;
        }

        if (leaveTick >= 0 && Find.TickManager.TicksGame >= leaveTick)
            CompleteOversightAndDepart();
    }

    private void CheckDeathsAndArrests()
    {
        for (int i = 0; i < commissars.Count; i++)
        {
            if (resolved)
                return;

            Pawn pawn = commissars[i];
            if (pawn == null)
                continue;

            if ((pawn.Dead || pawn.Destroyed) && !penalizedDeathPawns.Contains(pawn))
            {
                penalizedDeathPawns.Add(pawn);
                ApplyCommissarPenalty(pawn, isDeath: true);
            }
            else if (!pawn.Dead && !pawn.Destroyed &&
                     (pawn.IsPrisoner || pawn.IsPrisonerOfColony) &&
                     !penalizedArrestPawns.Contains(pawn))
            {
                penalizedArrestPawns.Add(pawn);
                ApplyCommissarPenalty(pawn, isDeath: false);
            }
        }
    }

    private void ApplyCommissarPenalty(Pawn pawn, bool isDeath)
    {
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        int requestedPenalty = isDeath
            ? KingdomCommissarUtility.DeathGoodwillPenalty
            : KingdomCommissarUtility.ArrestGoodwillPenalty;
        HistoryEventDef reason = isDeath
            ? LastAutumnDefs.LastAutumn_CommissarDied
            : LastAutumnDefs.LastAutumn_CommissarArrested;

        int actualChange = resolvedKingdom != null
            ? LastAutumnCampaign.TryAffectFactionGoodwill(
                resolvedKingdom,
                -requestedPenalty,
                reason: reason,
                canSendMessage: false,
                canSendHostilityLetter: true,
                lookTarget: pawn.SpawnedOrAnyParentSpawned ? new GlobalTargetInfo(pawn) : (GlobalTargetInfo?)null)
            : 0;

        int actualDrop = Math.Abs(actualChange);
        string pawnName = pawn.Name?.ToStringFull ?? pawn.LabelCap.ToString();
        string label = isDeath
            ? "LastAutumn_CommissarDeathLetterLabel".Translate(pawn.Name?.ToStringShort ?? pawn.LabelShort)
            : "LastAutumn_CommissarArrestLetterLabel".Translate(pawn.Name?.ToStringShort ?? pawn.LabelShort);
        string text = isDeath
            ? "LastAutumn_CommissarDeathLetterText".Translate(pawnName, actualDrop)
            : "LastAutumn_CommissarArrestLetterText".Translate(pawnName, actualDrop);

        LookTargets lookTargets = pawn.Dead && pawn.Corpse?.Spawned == true
            ? new LookTargets(pawn.Corpse)
            : (pawn.SpawnedOrAnyParentSpawned ? new LookTargets(pawn) : LookTargets.Invalid);

        Find.LetterStack.ReceiveLetter(label, text, LetterDefOf.NegativeEvent, lookTargets, resolvedKingdom, quest);
    }

    internal void ForceHandleKingdomBecameHostile(Faction resolvedKingdom = null)
    {
        if (resolved)
            return;

        resolved = true;
        resolvedKingdom ??= kingdom ?? LastAutumnCampaign.FindKingdom();

        if (quest != null)
        {
            List<QuestPart> parts = quest.PartsListForReading;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i] is QuestPart_ExtraFaction extraFactionPart && extraFactionPart.affectedPawns != null)
                {
                    for (int j = 0; j < commissars.Count; j++)
                        extraFactionPart.affectedPawns.Remove(commissars[j]);
                }
            }
        }

        List<Pawn> turnedHostile = KingdomCommissarUtility.ConvertCommissarsToHostile(commissars, resolvedKingdom);
        List<Pawn> onMap = turnedHostile.FindAll(p => p != null && p.SpawnedOrAnyParentSpawned);
        if (onMap.Count > 0)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_CommissarTurnedHostileLetterLabel".Translate(),
                "LastAutumn_CommissarTurnedHostileLetterText".Translate(KingdomCommissarUtility.FormatPawnNames(onMap)),
                LetterDefOf.ThreatBig,
                new LookTargets(onMap),
                resolvedKingdom,
                quest);
        }

        if (quest != null && !quest.Historical)
            quest.End(QuestEndOutcome.Unknown, sendLetter: false);

        if (Current.ProgramState == ProgramState.Playing)
            Find.ColonistBar?.MarkColonistsDirty();
    }

    private void CompleteOversightAndDepart()
    {
        resolved = true;
        var leaving = new List<Pawn>();
        for (int i = 0; i < commissars.Count; i++)
        {
            Pawn pawn = commissars[i];
            if (pawn == null || pawn.Destroyed)
                continue;

            KingdomCommissarUtility.RemoveCommissarHediff(pawn);
            if (!pawn.Dead && !pawn.IsPrisoner && !pawn.IsPrisonerOfColony)
                leaving.Add(pawn);
        }

        // Make commissars leave BEFORE ending the quest so ExtraFaction restores them to the Ratkin Kingdom cleanly.
        if (leaving.Count > 0)
            LeaveQuestPartUtility.MakePawnsLeave(leaving, sendLetter: false, quest, wakeUp: true);

        Find.LetterStack.ReceiveLetter(
            "LastAutumn_CommissarDepartureLetterLabel".Translate(),
            "LastAutumn_CommissarDepartureLetterText".Translate(KingdomCommissarUtility.FormatPawnNames(leaving)),
            LetterDefOf.NeutralEvent,
            leaving.Count > 0 ? new LookTargets(leaving) : LookTargets.Invalid,
            kingdom,
            quest);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    private void CleanupAllCommissarStatuses()
    {
        for (int i = 0; i < commissars.Count; i++)
            KingdomCommissarUtility.RemoveCommissarHediff(commissars[i]);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        CleanupAllCommissarStatuses();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref thresholdGoodwill, "thresholdGoodwill");
        Scribe_Values.Look(ref inSignalDestroyed, "inSignalDestroyed");
        Scribe_Values.Look(ref inSignalArrested, "inSignalArrested");
        Scribe_Collections.Look(ref commissars, "commissars", LookMode.Reference);
        Scribe_Collections.Look(ref penalizedDeathPawns, "penalizedDeathPawns", LookMode.Reference);
        Scribe_Collections.Look(ref penalizedArrestPawns, "penalizedArrestPawns", LookMode.Reference);
        Scribe_Values.Look(ref leaveTick, "leaveTick", -1);
        Scribe_Values.Look(ref resolved, "resolved");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            commissars ??= new List<Pawn>();
            penalizedDeathPawns ??= new List<Pawn>();
            penalizedArrestPawns ??= new List<Pawn>();
        }
    }
}

public sealed class InteractionWorker_CommissarInterrogation : InteractionWorker
{
    public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
    {
        if (initiator == null || recipient == null || initiator == recipient)
            return 0f;

        if (!KingdomCommissarUtility.IsCommissar(initiator))
            return 0f;

        if (initiator.IsPrisoner || initiator.IsPrisonerOfColony || !initiator.IsColonist)
            return 0f;

        if (KingdomCommissarUtility.IsCommissar(recipient))
            return 0f;

        if (!recipient.IsColonist || recipient.IsPrisoner || recipient.IsPrisonerOfColony)
            return 0f;

        return KingdomCommissarUtility.InterrogationSelectionWeight;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class KingdomCommissarPatches
{
    static KingdomCommissarPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(KingdomCommissarPatches)).Patch();
    }

    // Prevent Kingdom commissars from being drafted via hotkey, gizmo, or scripts.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
    private static bool PreventCommissarDrafting(Pawn_DraftController __instance, bool value)
    {
        if (value && (KingdomCommissarUtility.IsCommissar(__instance?.pawn) ||
                      Chapter5RoyalParty.IsGuest(__instance?.pawn)))
            return false;

        return true;
    }

    // Show the Draft gizmo as disabled with a clear explanation on Kingdom commissars.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    private static IEnumerable<Gizmo> DisableCommissarDraftGizmo(
        IEnumerable<Gizmo> gizmos, Pawn __instance)
    {
        bool isCommissar = KingdomCommissarUtility.IsCommissar(__instance);
        bool royal = Chapter5RoyalParty.IsGuest(__instance);
        foreach (Gizmo gizmo in gizmos)
        {
            if ((isCommissar || royal) && gizmo is Command_Toggle toggle &&
                toggle.hotKey == KeyBindingDefOf.Command_ColonistDraft)
            {
                toggle.Disable((royal ? "LA_C5_NoDraft" : "LastAutumn_CommissarCannotDraft").Translate());
            }

            yield return gizmo;
        }
    }

    // Only death and arrest of Kingdom commissars deduct goodwill; suppress vanilla attack, surgery, strip, and duplicate hooks.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool SuppressCommissarDamageGoodwill(Pawn member) =>
        !KingdomCommissarUtility.IsCommissar(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressCommissarVanillaDeathGoodwill(Pawn member) =>
        !KingdomCommissarUtility.IsCommissar(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberCaptured))]
    private static bool SuppressCommissarVanillaCaptureGoodwill(Pawn member) =>
        !KingdomCommissarUtility.IsCommissar(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberStripped))]
    private static bool SuppressCommissarStripGoodwill(Pawn member) =>
        !KingdomCommissarUtility.IsCommissar(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberExitedMap))]
    private static bool SuppressCommissarExitGoodwill(Pawn member) =>
        !KingdomCommissarUtility.IsCommissar(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
    private static bool SuppressCommissarSurgeryOrOtherGoodwill(
        HistoryEventDef reason, GlobalTargetInfo? lookTarget, ref bool __result)
    {
        if (lookTarget?.Thing is not Pawn targetPawn || !KingdomCommissarUtility.IsCommissar(targetPawn))
            return true;

        if (reason == LastAutumnDefs.LastAutumn_CommissarDied ||
            reason == LastAutumnDefs.LastAutumn_CommissarArrested)
        {
            return true;
        }

        __result = false;
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_RelationKindChanged))]
    private static void OnFactionRelationKindChanged(Faction __instance, Faction other)
    {
        if (Current.ProgramState != ProgramState.Playing)
            return;

        Faction kingdom = LastAutumnCampaign.FindKingdom();
        if (kingdom == null || (__instance != kingdom && other != kingdom))
            return;

        if (Faction.OfPlayer != null &&
            kingdom.HostileTo(Faction.OfPlayer) &&
            Faction.OfPlayer.HostileTo(kingdom))
        {
            KingdomCommissarUtility.HandleKingdomBecameHostile(kingdom);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
    private static void OnFactionGoodwillChanged(Faction __instance, Faction other)
    {
        if (Current.ProgramState != ProgramState.Playing)
            return;

        Faction kingdom = LastAutumnCampaign.FindKingdom();
        if (kingdom == null || (__instance != kingdom && other != kingdom))
            return;

        if (KingdomCommissarUtility.IsKingdomHostileToPlayer(kingdom))
            KingdomCommissarUtility.HandleKingdomBecameHostile(kingdom);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.SetRelationDirect))]
    private static void OnFactionRelationSetDirect(Faction __instance, Faction other)
    {
        if (Current.ProgramState != ProgramState.Playing)
            return;

        Faction kingdom = LastAutumnCampaign.FindKingdom();
        if (kingdom == null || (__instance != kingdom && other != kingdom))
            return;

        if (KingdomCommissarUtility.IsKingdomHostileToPlayer(kingdom))
            KingdomCommissarUtility.HandleKingdomBecameHostile(kingdom);
    }
}
