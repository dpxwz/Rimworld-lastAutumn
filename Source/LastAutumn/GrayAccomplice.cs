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

public sealed class QuestNode_GrayAccomplice : QuestNode
{
    internal const int ShelterDays = 5;
    internal const int ShelterDurationTicks = ShelterDays * GenDate.TicksPerDay;
    internal const int SearchDurationTicks = 12 * GenDate.TicksPerHour;
    internal const int MinFirstBatchDelayTicks = 12 * GenDate.TicksPerHour;
    internal const int MaxSecondBatchDelayTicks = 104 * GenDate.TicksPerHour;
    internal const int MinBatchGapTicks = 24 * GenDate.TicksPerHour;
    internal const int MinSearcherCount = 2;
    internal const int MaxSearcherCount = 3;
    internal const int FallbackComponentSpacerCount = 10;
    internal const int FailGoodwillPenalty = 20;

    private const int MinWoundCount = 4;
    private const int MaxWoundCount = 6;
    private const float MinBloodLossSeverity = 0.32f;
    private const float MaxBloodLossSeverity = 0.45f;
    private const float MinInfectionSeverity = 0.08f;
    private const float MaxInfectionSeverity = 0.16f;

    internal static PawnKindDef ResolveAgentPawnKind() =>
        LastAutumnDefs.RatkinRebel
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebel")
        ?? LastAutumnDefs.RatkinColonist
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinColonist");

    internal static void ScheduleBatchDelays(out int firstDelayTicks, out int secondDelayTicks)
    {
        int slack = MaxSecondBatchDelayTicks - MinFirstBatchDelayTicks - MinBatchGapTicks;
        int a = Rand.RangeInclusive(0, slack);
        int b = Rand.RangeInclusive(0, slack);
        if (a > b)
            (a, b) = (b, a);

        firstDelayTicks = MinFirstBatchDelayTicks + a;
        secondDelayTicks = MinFirstBatchDelayTicks + b + MinBatchGapTicks;
    }

    internal static void ApplyEscapeInjuries(Pawn agent)
    {
        if (agent?.health?.hediffSet == null || agent.Dead)
            return;

        var injuredParts = new List<BodyPartRecord>();
        int targetWounds = Rand.RangeInclusive(MinWoundCount, MaxWoundCount);
        DamageDef[] woundDamages = { DamageDefOf.Bullet, DamageDefOf.Cut, DamageDefOf.Stab };

        for (int i = 0; i < targetWounds; i++)
        {
            BodyPartRecord part = PickWoundBodyPart(agent, injuredParts);
            if (part == null)
                break;

            float partHealth = agent.health.hediffSet.GetPartHealth(part);
            float maxSafeDamage = Mathf.Min(7f, partHealth * 0.4f);
            if (maxSafeDamage < 2.5f)
                continue;

            DamageDef damageDef = woundDamages.RandomElement();
            HediffDef hediffDef = HealthUtility.GetHediffDefFromDamage(damageDef, agent, part);
            if (hediffDef == null)
                continue;

            float dmg = Rand.Range(Mathf.Min(3.5f, maxSafeDamage), maxSafeDamage);
            if (agent.health.WouldDieAfterAddingHediff(hediffDef, part, dmg))
                continue;

            Hediff injury = HediffMaker.MakeHediff(hediffDef, agent, part);
            injury.Severity = dmg;
            agent.health.AddHediff(injury, part);
            if (!injuredParts.Contains(part))
                injuredParts.Add(part);
        }

        // Guarantee at least one visible bleeding wound even on unusual body defs.
        if (injuredParts.Count == 0)
        {
            BodyPartRecord fallbackPart = PickFallbackBodyPart(agent);
            if (fallbackPart != null)
            {
                float partHealth = agent.health.hediffSet.GetPartHealth(fallbackPart);
                float dmg = Mathf.Clamp(partHealth * 0.25f, 2f, 5f);
                HediffDef cutDef = HealthUtility.GetHediffDefFromDamage(DamageDefOf.Cut, agent, fallbackPart)
                    ?? HediffDefOf.Cut;
                if (cutDef != null && !agent.health.WouldDieAfterAddingHediff(cutDef, fallbackPart, dmg))
                {
                    Hediff injury = HediffMaker.MakeHediff(cutDef, agent, fallbackPart);
                    injury.Severity = dmg;
                    agent.health.AddHediff(injury, fallbackPart);
                    injuredParts.Add(fallbackPart);
                }
            }
        }

        // Guarantee blood loss.
        float targetBloodLoss = Rand.Range(MinBloodLossSeverity, MaxBloodLossSeverity);
        Hediff existingBloodLoss = agent.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss);
        if (existingBloodLoss != null)
        {
            if (existingBloodLoss.Severity < targetBloodLoss)
                existingBloodLoss.Severity = targetBloodLoss;
        }
        else if (!agent.health.WouldDieAfterAddingHediff(HediffDefOf.BloodLoss, null, targetBloodLoss))
        {
            Hediff bloodLoss = HediffMaker.MakeHediff(HediffDefOf.BloodLoss, agent);
            bloodLoss.Severity = targetBloodLoss;
            agent.health.AddHediff(bloodLoss);
        }

        // Guarantee a wound infection on one of the injured parts.
        if (agent.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.WoundInfection) == null)
        {
            BodyPartRecord infectedPart = injuredParts.Count > 0
                ? injuredParts.RandomElement()
                : PickFallbackBodyPart(agent) ?? agent.RaceProps?.body?.corePart;
            if (infectedPart != null)
            {
                float infectionSeverity = Rand.Range(MinInfectionSeverity, MaxInfectionSeverity);
                if (!agent.health.WouldDieAfterAddingHediff(HediffDefOf.WoundInfection, infectedPart, infectionSeverity))
                {
                    Hediff infection = HediffMaker.MakeHediff(HediffDefOf.WoundInfection, agent, infectedPart);
                    infection.Severity = infectionSeverity;
                    agent.health.AddHediff(infection, infectedPart);
                }
            }
        }
    }

    private static BodyPartRecord PickWoundBodyPart(Pawn agent, List<BodyPartRecord> alreadyInjured)
    {
        var freshCandidates = new List<BodyPartRecord>();
        var reuseCandidates = new List<BodyPartRecord>();

        foreach (BodyPartRecord part in agent.health.hediffSet.GetNotMissingParts())
        {
            if (!IsSafeWoundPart(agent, part))
                continue;

            if (alreadyInjured.Contains(part))
                reuseCandidates.Add(part);
            else
                freshCandidates.Add(part);
        }

        if (freshCandidates.Count > 0)
            return freshCandidates.RandomElementByWeight(part => Mathf.Max(0.01f, part.coverageAbs));
        if (reuseCandidates.Count > 0)
            return reuseCandidates.RandomElementByWeight(part => Mathf.Max(0.01f, part.coverageAbs));
        return null;
    }

    private static bool IsSafeWoundPart(Pawn agent, BodyPartRecord part)
    {
        if (part == null || part.depth != BodyPartDepth.Outside || part.coverageAbs <= 0f)
            return false;
        if (part.def == null || part.def.bleedRate <= 0f)
            return false;
        if (part.def == BodyPartDefOf.Head || part.def == BodyPartDefOf.Neck ||
            part.def == BodyPartDefOf.Eye || part.parent?.def == BodyPartDefOf.Head)
            return false;
        if (part.def.tags != null && part.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource))
            return false;
        if (part.def.GetMaxHealth(agent) < 12f)
            return false;

        return agent.health.hediffSet.GetPartHealth(part) >= 7f;
    }

    private static BodyPartRecord PickFallbackBodyPart(Pawn agent)
    {
        BodyPartRecord best = null;
        float bestHealth = 0f;
        foreach (BodyPartRecord part in agent.health.hediffSet.GetNotMissingParts())
        {
            if (part == null || part.coverageAbs <= 0f || part.def == null || part.def.bleedRate <= 0f)
                continue;
            if (part.def.tags != null && part.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource))
                continue;

            float hp = agent.health.hediffSet.GetPartHealth(part);
            if (hp > bestHealth)
            {
                bestHealth = hp;
                best = part;
            }
        }
        return best;
    }

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        ResolveAgentPawnKind() != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        PawnKindDef agentKind = ResolveAgentPawnKind();

        Pawn agent = quest.GeneratePawn_NewTemp(agentKind, faction: rebels, tile: map.Tile,
            mustBeCapableOfViolence: false, forceGenerateNewPawn: true, allowAddictions: false, allowPregnant: false);

        if (rebels != null)
            quest.ExtraFaction(rebels, new List<Pawn> { agent }, ExtraFactionType.HomeFaction);

        string agentTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("agent");
        QuestUtility.AddQuestTag(ref agent.questTags, agentTag);

        string agentName = agent.Name?.ToStringShort ?? agent.LabelShort ?? "agent";
        slate.Set("resolvedQuestName", "LastAutumn_GrayAccompliceName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_GrayAccompliceDescription".Translate(
            agentName, ShelterDays, FallbackComponentSpacerCount).RawText);

        string arrivedSignal = QuestGenUtility.HardcodedSignalWithQuestID("AgentArrived");
        var arrival = quest.AddPart<QuestPart_GrayAccompliceArrive>();
        arrival.inSignal = slate.Get<string>("inSignal");
        arrival.mapParent = map.Parent;
        arrival.kingdom = kingdom;
        arrival.rebels = rebels;
        arrival.joinPlayer = true;
        arrival.arrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        arrival.pawns.Add(agent);
        arrival.arrivedSignal = arrivedSignal;
        arrival.customLetterLabel = "LastAutumn_GrayAccompliceArrivalLabel".Translate().RawText;
        arrival.customLetterText = "LastAutumn_GrayAccompliceArrivalText".Translate(agentName, ShelterDays).RawText;
        arrival.customLetterDef = LetterDefOf.NeutralEvent;

        ScheduleBatchDelays(out int firstDelay, out int secondDelay);
        var shelter = quest.AddPart<QuestPart_GrayAccomplice>();
        shelter.inSignalEnable = arrivedSignal;
        shelter.mapParent = map.Parent;
        shelter.kingdom = kingdom;
        shelter.rebels = rebels;
        shelter.agent = agent;
        shelter.agentName = agentName;
        shelter.raidPoints = slate.Get("points", 0f);
        shelter.firstBatchDelayTicks = firstDelay;
        shelter.secondBatchDelayTicks = secondDelay;
        shelter.inSignalAgentDestroyed = agentTag + ".Destroyed";
        shelter.inSignalAgentKidnapped = agentTag + ".Kidnapped";
        shelter.inSignalAgentArrested = agentTag + ".Arrested";
        shelter.inSignalAgentLeftMap = agentTag + ".LeftMap";
        shelter.inSignalAgentLeftBehind = agentTag + ".LeftBehind";
        shelter.inSignalAgentBanished = agentTag + ".Banished";
        shelter.inSignalAgentSurgeryViolation = agentTag + ".SurgeryViolation";
        shelter.inSignalAgentRanWild = agentTag + ".RanWild";
        shelter.inSignalAgentChangedFaction = agentTag + ".ChangedFaction";
    }
}

public sealed class QuestPart_GrayAccompliceArrive : QuestPart_PawnsArrive
{
    internal Faction kingdom;
    internal Faction rebels;
    internal string arrivedSignal;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
            if (rebels != null)
                yield return rebels;
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        if (signal.tag != inSignal || quest.State != QuestState.Ongoing)
            return;

        base.Notify_QuestSignalReceived(signal);

        if (pawns.Count == 0 || !pawns.TrueForAll(pawn => pawn.SpawnedOrAnyParentSpawned && pawn.Faction == Faction.OfPlayer))
        {
            Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyGrayAccompliceResolved(quest);
            quest.End(QuestEndOutcome.Fail);
            return;
        }

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn agent = pawns[i];
            agent.apparel?.LockAll();
            QuestNode_GrayAccomplice.ApplyEscapeInjuries(agent);
        }

        if (!string.IsNullOrEmpty(arrivedSignal))
            Find.SignalManager.SendSignal(new Signal(arrivedSignal));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_Values.Look(ref arrivedSignal, "arrivedSignal");
    }
}

public sealed class QuestPart_GrayAccomplice : QuestPartActivable
{
    internal MapParent mapParent;
    internal Faction kingdom;
    internal Faction rebels;
    internal Pawn agent;
    internal string agentName;
    internal float raidPoints;
    internal int firstBatchDelayTicks = QuestNode_GrayAccomplice.MinFirstBatchDelayTicks;
    internal int secondBatchDelayTicks = QuestNode_GrayAccomplice.MinFirstBatchDelayTicks + QuestNode_GrayAccomplice.MinBatchGapTicks;

    internal string inSignalAgentDestroyed;
    internal string inSignalAgentKidnapped;
    internal string inSignalAgentArrested;
    internal string inSignalAgentLeftMap;
    internal string inSignalAgentLeftBehind;
    internal string inSignalAgentBanished;
    internal string inSignalAgentSurgeryViolation;
    internal string inSignalAgentRanWild;
    internal string inSignalAgentChangedFaction;

    private bool firstBatchTriggered;
    private bool secondBatchTriggered;
    private bool resolved;
    private bool campaignNotified;
    private bool failGoodwillPenaltyApplied;

    private string ResolvedAgentName =>
        !string.IsNullOrEmpty(agentName) ? agentName : (agent?.Name?.ToStringShort ?? agent?.LabelShort ?? "");

    private int TicksLeft => State == QuestPartState.Enabled
        ? Mathf.Max(0, QuestNode_GrayAccomplice.ShelterDurationTicks - (Find.TickManager.TicksGame - EnableTick))
        : QuestNode_GrayAccomplice.ShelterDurationTicks;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
            if (rebels != null)
                yield return rebels;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (agent != null && !agent.Destroyed && (agent.Spawned || agent.IsCaravanMember()))
                yield return agent;
        }
    }

    public override string ExpiryInfoPart =>
        quest == null || quest.Historical || State != QuestPartState.Enabled
            ? null
            : "LastAutumn_GrayAccompliceExpiryInfo".Translate(TicksLeft.ToStringTicksToPeriod()).RawText;

    public override string ExpiryInfoPartTip =>
        quest == null || quest.Historical || State != QuestPartState.Enabled
            ? null
            : "LastAutumn_GrayAccompliceExpiryInfoTip".Translate(
                GenDate.DateFullStringWithHourAt(
                    GenDate.TickGameToAbs(EnableTick + QuestNode_GrayAccomplice.ShelterDurationTicks),
                    QuestUtility.GetLocForDates())).RawText;

    public override void QuestPartTick()
    {
        if (resolved || quest == null || quest.State != QuestState.Ongoing)
            return;

        if (agent == null || agent.Dead || agent.Destroyed)
        {
            FailQuest("LastAutumn_GrayAccompliceFailDiedLabel", "LastAutumn_GrayAccompliceFailDiedText",
                makeAgentLeave: false);
            return;
        }

        int elapsed = Find.TickManager.TicksGame - EnableTick;
        Map map = ResolveHomeMap();

        if (!firstBatchTriggered && elapsed >= firstBatchDelayTicks)
        {
            firstBatchTriggered = true;
            TriggerCommissariatBatch(map, batchIndex: 1);
        }

        if (firstBatchTriggered && !secondBatchTriggered && elapsed >= secondBatchDelayTicks &&
            !HasActiveSearchersOnMap(map))
        {
            secondBatchTriggered = true;
            TriggerCommissariatBatch(map, batchIndex: 2);
        }

        if (elapsed >= QuestNode_GrayAccomplice.ShelterDurationTicks && !IsAgentCarriedBySearcher())
            CompleteQuestSuccess(map);
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (resolved || State != QuestPartState.Enabled || quest == null || quest.State != QuestState.Ongoing)
            return;

        if (signal.tag == inSignalAgentDestroyed)
        {
            FailQuest("LastAutumn_GrayAccompliceFailDiedLabel", "LastAutumn_GrayAccompliceFailDiedText",
                makeAgentLeave: false);
        }
        else if (signal.tag == inSignalAgentKidnapped)
        {
            FailQuest("LastAutumn_GrayAccompliceFailKidnappedLabel", "LastAutumn_GrayAccompliceFailKidnappedText",
                makeAgentLeave: false);
        }
        else if (signal.tag == inSignalAgentArrested)
        {
            FailQuest("LastAutumn_GrayAccompliceFailLostLabel", "LastAutumn_GrayAccompliceFailArrestedText",
                makeAgentLeave: false);
        }
        else if (signal.tag == inSignalAgentSurgeryViolation)
        {
            FailQuest("LastAutumn_GrayAccompliceFailLostLabel", "LastAutumn_GrayAccompliceFailViolatedText",
                makeAgentLeave: true);
        }
        else if (signal.tag == inSignalAgentLeftMap || signal.tag == inSignalAgentLeftBehind ||
                 signal.tag == inSignalAgentBanished || signal.tag == inSignalAgentRanWild)
        {
            FailQuest("LastAutumn_GrayAccompliceFailLostLabel", "LastAutumn_GrayAccompliceFailLeftText",
                makeAgentLeave: signal.tag != inSignalAgentRanWild);
        }
        else if (signal.tag == inSignalAgentChangedFaction && agent != null && agent.Faction != Faction.OfPlayer)
        {
            FailQuest("LastAutumn_GrayAccompliceFailLostLabel", "LastAutumn_GrayAccompliceFailLeftText",
                makeAgentLeave: false);
        }
    }

    internal void NotifyAgentKidnappedBySearchers()
    {
        if (resolved)
            return;

        FailQuest("LastAutumn_GrayAccompliceFailKidnappedLabel", "LastAutumn_GrayAccompliceFailKidnappedText",
            makeAgentLeave: false);
    }

    private Map ResolveHomeMap() =>
        mapParent?.Map
        ?? agent?.MapHeld
        ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map
        ?? Find.AnyPlayerHomeMap;

    private bool HasActiveSearchersOnMap(Map map)
    {
        if (map?.lordManager?.lords == null)
            return false;

        List<Lord> lords = map.lordManager.lords;
        for (int i = 0; i < lords.Count; i++)
        {
            Lord lord = lords[i];
            if (lord?.LordJob is not LordJob_GrayAccompliceSearch search || search.Quest != quest)
                continue;

            if (lord.ownedPawns != null && lord.ownedPawns.Exists(p => p != null && p.Spawned && !p.Dead))
                return true;
        }

        return false;
    }

    private bool IsAgentCarriedBySearcher()
    {
        if (agent?.ParentHolder is not Pawn_CarryTracker carrier || carrier.pawn == null)
            return false;

        return carrier.pawn.GetLord()?.LordJob is LordJob_GrayAccompliceSearch search && search.Quest == quest;
    }

    private void TriggerCommissariatBatch(Map map, int batchIndex)
    {
        if (map == null)
            return;

        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        if (resolvedKingdom?.HostileTo(Faction.OfPlayer) == true)
        {
            TriggerHostileRaid(map, resolvedKingdom);
            return;
        }

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, 0.5f))
            entry = map.Center;

        District entryDistrict = entry.InBounds(map) && map.regionGrid != null ? entry.GetDistrict(map) : null;
        PawnKindDef kind = QuestNode_Deserter.ResolveSearcherPawnKind();
        int count = Rand.RangeInclusive(QuestNode_GrayAccomplice.MinSearcherCount, QuestNode_GrayAccomplice.MaxSearcherCount);
        var searchers = new List<Pawn>(count);

        for (int i = 0; i < count; i++)
        {
            IntVec3 spawnCell = entry;
            if (i > 0 && entry.InBounds(map) && map.regionGrid != null &&
                CellFinder.TryFindRandomCellNear(entry, map, 4,
                    cell => cell != entry && cell.OnEdge(map) && cell.Standable(map) && !cell.Fogged(map) &&
                        cell.GetDistrict(map) == entryDistrict,
                    out IntVec3 nearCell))
            {
                spawnCell = nearCell;
            }

            var request = new PawnGenerationRequest(kind, faction: resolvedKingdom, tile: map.Tile,
                forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult);
            Pawn searcher = PawnGenerator.GeneratePawn(request);
            GenSpawn.Spawn(searcher, spawnCell, map);
            searchers.Add(searcher);
        }

        if (searchers.Count == 0)
            return;

        var lordJob = new LordJob_GrayAccompliceSearch(
            resolvedKingdom, searchers[0], agent, QuestNode_GrayAccomplice.SearchDurationTicks, quest, ResolvedAgentName);
        LordMaker.MakeNewLord(resolvedKingdom, lordJob, map, searchers);

        string labelKey = batchIndex <= 1
            ? "LastAutumn_GrayAccompliceSearchersLetterLabel"
            : "LastAutumn_GrayAccompliceSearchersSecondLetterLabel";
        string textKey = batchIndex <= 1
            ? "LastAutumn_GrayAccompliceSearchersLetterText"
            : "LastAutumn_GrayAccompliceSearchersSecondLetterText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(ResolvedAgentName),
            LetterDefOf.ThreatSmall,
            new LookTargets(searchers),
            relatedFaction: resolvedKingdom,
            quest: quest);
    }

    private void TriggerHostileRaid(Map map, Faction raidFaction)
    {
        float points = raidPoints > 0f ? raidPoints : StorytellerUtility.DefaultThreatPointsNow(map);
        float minPoints = raidFaction?.def?.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) ?? 100f;
        string factionName = raidFaction?.Name ?? "";

        var parms = new IncidentParms
        {
            target = map,
            forced = true,
            faction = raidFaction,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
            points = Mathf.Max(points, minPoints),
            quest = quest,
            customLetterLabel = "LastAutumn_GrayAccompliceRaidLetterLabel".Translate(factionName, ResolvedAgentName),
            customLetterText = "LastAutumn_GrayAccompliceRaidLetterText".Translate(factionName, ResolvedAgentName)
        };

        IncidentDefOf.RaidEnemy?.Worker?.TryExecute(parms);
    }

    private void CompleteQuestSuccess(Map map)
    {
        if (resolved)
            return;

        resolved = true;

        // Make the temporary agent leave BEFORE ending the quest so ExtraFaction restores them to the Rebel Army.
        if (agent != null && !agent.Dead && !agent.Destroyed)
            LeaveQuestPartUtility.MakePawnsLeave(Gen.YieldSingle(agent), sendLetter: false, quest, wakeUp: true);

        TargetInfo dropLookTarget = TargetInfo.Invalid;
        string rewardSummary;
        if (ShouldGrantPrefabricatedMaterialBlueprint(out ThingDef techprintDef))
        {
            Thing blueprint = ThingMaker.MakeThing(techprintDef);
            rewardSummary = blueprint.LabelCap;
            if (map != null && TryDropRewardThings(map, Gen.YieldSingle(blueprint), out IntVec3 landingCell))
                dropLookTarget = new TargetInfo(landingCell, map);
            else
                blueprint.Destroy();
        }
        else
        {
            int count = QuestNode_GrayAccomplice.FallbackComponentSpacerCount;
            List<Thing> components = MakeStacks(ThingDefOf.ComponentSpacer, count);
            rewardSummary = $"{ThingDefOf.ComponentSpacer.label} x{count}";
            if (map != null && components.Count > 0 && TryDropRewardThings(map, components, out IntVec3 landingCell))
            {
                dropLookTarget = new TargetInfo(landingCell, map);
            }
            else
            {
                for (int i = 0; i < components.Count; i++)
                    components[i].Destroy();
            }
        }

        LookTargets lookTargets = dropLookTarget.IsValid
            ? new LookTargets(dropLookTarget)
            : (agent?.Spawned == true ? new LookTargets(agent) : LookTargets.Invalid);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_GrayAccompliceSuccessLabel".Translate(),
            "LastAutumn_GrayAccompliceSuccessText".Translate(ResolvedAgentName, rewardSummary),
            LetterDefOf.PositiveEvent,
            lookTargets,
            relatedFaction: rebels ?? LastAutumnCampaign.FindRebelFaction(),
            quest: quest);

        NotifyCampaignResolvedOnce(succeeded: true);
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Success, sendLetter: false);
        Disable();
    }

    private void FailQuest(string labelKey, string textKey, bool makeAgentLeave)
    {
        if (resolved)
            return;

        resolved = true;

        if (makeAgentLeave && agent != null && !agent.Dead && !agent.Destroyed &&
            agent.Faction == Faction.OfPlayer && !agent.IsPrisoner)
        {
            LeaveQuestPartUtility.MakePawnsLeave(Gen.YieldSingle(agent), sendLetter: false, quest, wakeUp: true);
        }

        LookTargets look = agent != null && !agent.Destroyed && agent.Spawned
            ? new LookTargets(agent)
            : LookTargets.Invalid;

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(ResolvedAgentName),
            LetterDefOf.NegativeEvent,
            look,
            relatedFaction: rebels ?? LastAutumnCampaign.FindRebelFaction(),
            quest: quest);

        ApplyFailureGoodwillPenaltyOnce(expiredWithoutAccept: false);
        NotifyCampaignResolvedOnce();
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        Disable();
    }

    private void ApplyFailureGoodwillPenaltyOnce(bool expiredWithoutAccept)
    {
        if (failGoodwillPenaltyApplied)
            return;

        failGoodwillPenaltyApplied = true;
        HistoryEventDef reason = expiredWithoutAccept
            ? (LastAutumnDefs.LastAutumn_GrayAccompliceExpired
                ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_GrayAccompliceExpired")
                ?? LastAutumnDefs.LastAutumn_GrayAccompliceFailed)
            : (LastAutumnDefs.LastAutumn_GrayAccompliceFailed
                ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_GrayAccompliceFailed"));
        GlobalTargetInfo? look = agent != null && !agent.Destroyed && agent.Spawned
            ? (GlobalTargetInfo?)new GlobalTargetInfo(agent)
            : null;
        LastAutumnCampaign.TryAffectRebelGoodwill(
            -QuestNode_GrayAccomplice.FailGoodwillPenalty,
            reason,
            look,
            rebels);
    }

    internal static bool ShouldGrantPrefabricatedMaterialBlueprint(out ThingDef techprintDef)
    {
        techprintDef = null;
        if (!ModsConfig.RoyaltyActive)
            return false;

        ResearchProjectDef research = LastAutumnDefs.ResolvePrefabricatedMaterialResearch();
        if (research == null || research.IsFinished || research.TechprintRequirementMet)
            return false;

        techprintDef = LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef();
        return techprintDef != null;
    }

    private static List<Thing> MakeStacks(ThingDef def, int totalCount)
    {
        var result = new List<Thing>();
        if (def == null || totalCount <= 0)
            return result;

        int stackLimit = Mathf.Max(1, def.stackLimit);
        int remaining = totalCount;
        while (remaining > 0)
        {
            int stackSize = Mathf.Min(remaining, stackLimit);
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = stackSize;
            result.Add(thing);
            remaining -= stackSize;
        }
        return result;
    }

    private static bool TryDropRewardThings(Map map, IEnumerable<Thing> things, out IntVec3 landingCell)
    {
        landingCell = IntVec3.Invalid;
        if (map == null)
            return false;

        landingCell = DropCellFinder.TradeDropSpot(map);
        if (!landingCell.IsValid)
            landingCell = DropCellFinder.RandomDropSpot(map);
        if (!landingCell.IsValid)
            return false;

        DropPodUtility.DropThingsNear(
            landingCell,
            map,
            things,
            openDelay: 110,
            canInstaDropDuringInit: false,
            leaveSlag: false,
            canRoofPunch: true,
            forbid: false);
        return true;
    }

    private void NotifyCampaignResolvedOnce(bool succeeded = false)
    {
        if (campaignNotified)
            return;

        campaignNotified = true;
        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyGrayAccompliceResolved(quest, succeeded);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (!resolved && agent != null && !agent.Dead && !agent.Destroyed &&
            agent.Faction == Faction.OfPlayer && !agent.IsPrisoner)
        {
            LeaveQuestPartUtility.MakePawnsLeave(Gen.YieldSingle(agent), sendLetter: false, quest, wakeUp: true);
        }

        // Always mark resolved when the quest ends (including offer expiry or failure) so subsequent rebel quests unlock.
        if (quest != null && (quest.State == QuestState.EndedOfferExpired || quest.State == QuestState.EndedFailed))
            ApplyFailureGoodwillPenaltyOnce(expiredWithoutAccept: quest.State == QuestState.EndedOfferExpired);

        if (quest != null && quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted)
            NotifyCampaignResolvedOnce();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_References.Look(ref agent, "agent");
        Scribe_Values.Look(ref agentName, "agentName");
        Scribe_Values.Look(ref raidPoints, "raidPoints");
        Scribe_Values.Look(ref firstBatchDelayTicks, "firstBatchDelayTicks", QuestNode_GrayAccomplice.MinFirstBatchDelayTicks);
        Scribe_Values.Look(ref secondBatchDelayTicks, "secondBatchDelayTicks",
            QuestNode_GrayAccomplice.MinFirstBatchDelayTicks + QuestNode_GrayAccomplice.MinBatchGapTicks);
        Scribe_Values.Look(ref inSignalAgentDestroyed, "inSignalAgentDestroyed");
        Scribe_Values.Look(ref inSignalAgentKidnapped, "inSignalAgentKidnapped");
        Scribe_Values.Look(ref inSignalAgentArrested, "inSignalAgentArrested");
        Scribe_Values.Look(ref inSignalAgentLeftMap, "inSignalAgentLeftMap");
        Scribe_Values.Look(ref inSignalAgentLeftBehind, "inSignalAgentLeftBehind");
        Scribe_Values.Look(ref inSignalAgentBanished, "inSignalAgentBanished");
        Scribe_Values.Look(ref inSignalAgentSurgeryViolation, "inSignalAgentSurgeryViolation");
        Scribe_Values.Look(ref inSignalAgentRanWild, "inSignalAgentRanWild");
        Scribe_Values.Look(ref inSignalAgentChangedFaction, "inSignalAgentChangedFaction");
        Scribe_Values.Look(ref firstBatchTriggered, "firstBatchTriggered");
        Scribe_Values.Look(ref secondBatchTriggered, "secondBatchTriggered");
        Scribe_Values.Look(ref resolved, "resolved");
        Scribe_Values.Look(ref campaignNotified, "campaignNotified");
        Scribe_Values.Look(ref failGoodwillPenaltyApplied, "failGoodwillPenaltyApplied");
    }
}

public sealed class LordJob_GrayAccompliceSearch : LordJob, ISearchVisionProvider
{
    internal const int BribeCost = 1000;
    internal const float SpotRadius = 12f;
    internal const string SpottedMemo = "LastAutumn_GrayAccompliceSpotted";
    internal const string LeaveMemo = "LastAutumn_GrayAccompliceSearchLeave";

    private Faction faction;
    private Pawn speaker;
    private Pawn agent;
    private string agentName;
    private int searchDurationTicks = QuestNode_GrayAccomplice.SearchDurationTicks;
    private Quest quest;
    private bool bribed;
    private bool agentSpotted;
    private bool agentKidnapped;

    public LordJob_GrayAccompliceSearch()
    {
    }

    public LordJob_GrayAccompliceSearch(Faction faction, Pawn speaker, Pawn agent, int searchDurationTicks,
        Quest quest = null, string agentName = null)
    {
        this.faction = faction;
        this.speaker = speaker;
        this.agent = agent;
        this.agentName = !string.IsNullOrEmpty(agentName)
            ? agentName
            : (agent?.Name?.ToStringShort ?? agent?.LabelShort ?? "");
        this.searchDurationTicks = searchDurationTicks > 0
            ? searchDurationTicks
            : QuestNode_GrayAccomplice.SearchDurationTicks;
        this.quest = quest;
    }

    private string ResolvedAgentName =>
        !string.IsNullOrEmpty(agentName) ? agentName : (agent?.Name?.ToStringShort ?? agent?.LabelShort ?? "");

    internal Quest Quest => quest;
    internal Pawn Agent => agent;
    internal bool Bribed => bribed;
    internal bool AgentSpotted => agentSpotted;
    internal bool AgentKidnapped => agentKidnapped;

    internal Pawn Speaker
    {
        get
        {
            if (speaker?.Spawned == true && !speaker.Downed && !speaker.Dead && !speaker.InMentalState)
                return speaker;
            if (lord?.ownedPawns != null)
            {
                for (int i = 0; i < lord.ownedPawns.Count; i++)
                {
                    Pawn candidate = lord.ownedPawns[i];
                    if (candidate?.Spawned == true && !candidate.Downed && !candidate.Dead && !candidate.InMentalState)
                        return candidate;
                }
            }
            return speaker;
        }
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var searchToil = new LordToil_SearchForGrayAccomplice();
        graph.StartingToil = searchToil;

        var captureToil = new LordToil_CaptureGrayAccomplice();
        graph.AddToil(captureToil);

        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: true, interruptCurrentJob: true);
        graph.AddToil(exitToil);

        var assaultToil = new LordToil_AssaultColony(attackDownedIfStarving: false);
        graph.AddToil(assaultToil);

        var spotted = new Transition(searchToil, captureToil);
        spotted.AddTrigger(new Trigger_Memo(SpottedMemo));
        spotted.AddPostAction(new TransitionAction_WakeAll());
        spotted.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(spotted);

        var leave = new Transition(searchToil, exitToil);
        leave.AddSource(captureToil);
        leave.AddTrigger(new Trigger_Memo(LeaveMemo));
        leave.AddPostAction(new TransitionAction_WakeAll());
        leave.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(leave);

        var timeout = new Transition(searchToil, exitToil);
        timeout.AddTrigger(new Trigger_TicksPassed(searchDurationTicks > 0
            ? searchDurationTicks
            : QuestNode_GrayAccomplice.SearchDurationTicks));
        timeout.AddPreAction(new TransitionAction_Custom(NotifySearchTimedOut));
        timeout.AddPostAction(new TransitionAction_WakeAll());
        timeout.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(timeout);

        var dangerousTemp = new Transition(searchToil, exitToil);
        dangerousTemp.AddSource(captureToil);
        dangerousTemp.AddTrigger(new Trigger_PawnExperiencingDangerousTemperatures());
        dangerousTemp.AddPostAction(new TransitionAction_WakeAll());
        dangerousTemp.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(dangerousTemp);

        var anomalousWeather = new Transition(searchToil, exitToil);
        anomalousWeather.AddSource(captureToil);
        anomalousWeather.AddTrigger(new Trigger_PawnExperiencingAnomalousWeather());
        anomalousWeather.AddPostAction(new TransitionAction_WakeAll());
        anomalousWeather.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(anomalousWeather);

        var becameHostile = new Transition(searchToil, assaultToil);
        becameHostile.AddSource(captureToil);
        becameHostile.AddSource(exitToil);
        becameHostile.AddTrigger(new Trigger_BecamePlayerEnemy());
        becameHostile.AddPostAction(new TransitionAction_WakeAll());
        becameHostile.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(becameHostile);

        return graph;
    }

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (bribed || agentSpotted || agent == null || agent.Dead ||
            lord?.CurLordToil is not LordToil_SearchForGrayAccomplice)
        {
            return;
        }

        SearchVisionOverlayUtility.CollectLordPawns(lord, map, SpotRadius, results);
    }

    internal bool TrySpotAgent(out Pawn spotter)
    {
        spotter = null;
        if (bribed || agentSpotted || agent == null || !agent.Spawned || agent.Dead ||
            lord?.ownedPawns == null || Map == null || agent.Map != Map)
        {
            return false;
        }

        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn searcher = lord.ownedPawns[i];
            if (SearchVisionOverlayUtility.CanPawnSeePawn(searcher, Map, agent, SpotRadius))
            {
                spotter = searcher;
                return true;
            }
        }

        return false;
    }

    internal void NotifyAgentSpotted(Pawn spotter)
    {
        if (agentSpotted || bribed)
            return;

        agentSpotted = true;
        string spotterName = spotter?.Name?.ToStringShort ?? spotter?.LabelShort ?? "";
        Messages.Message("LastAutumn_GrayAccompliceSpotted".Translate(spotterName, ResolvedAgentName),
            new LookTargets(spotter, agent), MessageTypeDefOf.ThreatSmall);
        lord?.ReceiveMemo(SpottedMemo);
    }

    internal void NotifyAgentKidnapped()
    {
        if (agentKidnapped)
            return;

        agentKidnapped = true;
        Messages.Message("LastAutumn_GrayAccompliceKidnapped".Translate(ResolvedAgentName), MessageTypeDefOf.NegativeEvent);
        lord?.ReceiveMemo(LeaveMemo);
        quest?.GetFirstPartOfType<QuestPart_GrayAccomplice>()?.NotifyAgentKidnappedBySearchers();
    }

    private void NotifySearchTimedOut()
    {
        Messages.Message("LastAutumn_GrayAccompliceSearchersLeaving".Translate(ResolvedAgentName), MessageTypeDefOf.PositiveEvent);
    }

    internal bool IsCarriedBySearcher(Pawn target)
    {
        if (target?.ParentHolder is not Pawn_CarryTracker tracker || tracker.pawn == null)
            return false;

        return lord?.ownedPawns?.Contains(tracker.pawn) == true;
    }

    internal bool CanTalkTo(Pawn target) =>
        target != null && target == Speaker && target.Spawned && !target.Downed && !target.InMentalState &&
        !bribed && !agentSpotted && (faction == null || !faction.HostileTo(Faction.OfPlayer)) &&
        lord?.CurLordToil is LordToil_SearchForGrayAccomplice;

    internal void OpenDialogue(Pawn colonist)
    {
        Pawn activeSpeaker = Speaker;
        if (activeSpeaker == null)
            return;

        string speakerName = activeSpeaker.Name?.ToStringShort ?? activeSpeaker.LabelShort ?? "";
        var node = new DiaNode("LastAutumn_GrayAccompliceSearcherDialogue".Translate(speakerName, ResolvedAgentName));
        var bribeOption = new DiaOption("LastAutumn_DeserterSearcherBribe".Translate(BribeCost))
        {
            action = () => TryPayBribe(colonist),
            resolveTree = true
        };
        if (!LordJob_DeserterSearch.TryFindBribeSilver(colonist, out _))
            bribeOption.Disable("LastAutumn_DeserterSearcherInsufficientSilver".Translate());
        node.options.Add(bribeOption);
        node.options.Add(new DiaOption("LastAutumn_DeserterSearcherCancel".Translate())
        {
            resolveTree = true
        });
        Find.WindowStack.Add(new Dialog_NodeTree(node, title: "LastAutumn_GrayAccompliceSearchersLetterLabel".Translate())
        {
            closeOnCancel = true
        });
    }

    internal bool TryPayBribe(Pawn colonist)
    {
        Pawn activeSpeaker = Speaker;
        if (!LordJob_DeserterSearch.CanTalk(colonist) || !CanTalkTo(activeSpeaker) || colonist.Map != Map)
            return false;

        if (!LordJob_DeserterSearch.TryFindBribeSilver(colonist, out List<Thing> silver))
        {
            Messages.Message("LastAutumn_DeserterSearcherInsufficientSilver".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }

        OrbitalQuestDelivery.TransferCargo(silver, BribeCost);
        bribed = true;
        Messages.Message("LastAutumn_DeserterSearcherBribed".Translate(), activeSpeaker, MessageTypeDefOf.PositiveEvent);
        lord?.ReceiveMemo(LeaveMemo);
        return true;
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        if (condition == PawnLostCondition.ExitedMap && agent != null && p?.carryTracker?.CarriedThing == agent)
            NotifyAgentKidnapped();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_References.Look(ref speaker, "speaker");
        Scribe_References.Look(ref agent, "agent");
        Scribe_Values.Look(ref agentName, "agentName");
        Scribe_Values.Look(ref searchDurationTicks, "searchDurationTicks", QuestNode_GrayAccomplice.SearchDurationTicks);
        Scribe_References.Look(ref quest, "quest");
        Scribe_Values.Look(ref bribed, "bribed");
        Scribe_Values.Look(ref agentSpotted, "agentSpotted");
        Scribe_Values.Look(ref agentKidnapped, "agentKidnapped");
    }
}

public sealed class LordToil_SearchForGrayAccomplice : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_SearchForDeserter
            ?? DefDatabase<DutyDef>.GetNamedSilentFail("LastAutumn_SearchForDeserter")
            ?? DutyDefOf.WanderClose;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }

    public override void LordToilTick()
    {
        if (lord.ticksInToil % 15 != 0)
            return;

        if (lord.LordJob is LordJob_GrayAccompliceSearch search && search.TrySpotAgent(out Pawn spotter))
            search.NotifyAgentSpotted(spotter);
    }
}

public sealed class LordToil_CaptureGrayAccomplice : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_CaptureGrayAccomplice
            ?? DefDatabase<DutyDef>.GetNamedSilentFail("LastAutumn_CaptureGrayAccomplice")
            ?? DutyDefOf.ExitMapBest;
        Pawn target = (lord.LordJob as LordJob_GrayAccompliceSearch)?.Agent;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = target != null ? new PawnDuty(dutyDef, target) : new PawnDuty(dutyDef);
        }
    }

    public override void LordToilTick()
    {
        if (lord.ticksInToil % 30 != 0 || lord.LordJob is not LordJob_GrayAccompliceSearch search)
            return;

        Pawn agent = search.Agent;
        if (agent == null || agent.Dead || (!agent.Spawned && !search.IsCarriedBySearcher(agent)))
            lord.ReceiveMemo(LordJob_GrayAccompliceSearch.LeaveMemo);
    }
}

public sealed class JobGiver_CaptureGrayAccomplice : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn?.Map == null || pawn.GetLord()?.LordJob is not LordJob_GrayAccompliceSearch search)
            return null;

        Pawn agent = search.Agent;
        if (agent == null || agent.Dead)
            return null;

        if (agent.ParentHolder is Pawn_CarryTracker carrier && carrier.pawn != null)
        {
            if (carrier.pawn == pawn)
            {
                if (RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 carrierExit))
                {
                    Job exitJob = JobMaker.MakeJob(JobDefOf.Goto, carrierExit);
                    exitJob.exitMapOnArrival = true;
                    exitJob.locomotionUrgency = LocomotionUrgency.Jog;
                    return exitJob;
                }
                return null;
            }

            if (carrier.pawn.Spawned && carrier.pawn.Map == pawn.Map)
            {
                Job followJob = JobMaker.MakeJob(JobDefOf.FollowClose, carrier.pawn);
                followJob.expiryInterval = 200;
                followJob.checkOverrideOnExpire = true;
                return followJob;
            }

            return null;
        }

        if (!agent.Spawned || agent.Map != pawn.Map)
            return null;

        if (!agent.Downed)
        {
            if (!pawn.CanReach(agent, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
                return null;

            Job attackJob = JobMaker.MakeJob(JobDefOf.AttackMelee, agent);
            attackJob.maxNumMeleeAttacks = 1;
            attackJob.expiryInterval = Rand.Range(300, 600);
            attackJob.attackDoorIfTargetLost = true;
            attackJob.killIncappedTarget = false;
            return attackJob;
        }

        if (pawn.CanReserveAndReach(agent, PathEndMode.OnCell, Danger.Deadly) &&
            RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exitSpot))
        {
            Job kidnapJob = JobMaker.MakeJob(JobDefOf.Kidnap, agent, exitSpot);
            kidnapJob.count = 1;
            return kidnapJob;
        }

        return null;
    }
}

public sealed class FloatMenuOptionProvider_TalkToGrayAccompliceSearcher : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_GrayAccompliceSearch search || !search.CanTalkTo(clickedPawn))
            return null;

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_DeserterSearcherTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_DeserterSearch.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate() + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToGrayAccompliceSearcher
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_TalkToGrayAccompliceSearcher");
        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToGrayAccompliceSearcher : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_DeserterSearch.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_GrayAccompliceSearch search || !search.CanTalkTo(target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_GrayAccompliceSearch search && search.CanTalkTo(target))
                search.OpenDialogue(pawn);
        });
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class GrayAccomplicePatches
{
    static GrayAccomplicePatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(GrayAccomplicePatches)).Patch();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttack(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && pawn.GetLord()?.LordJob is LordJob_GrayAccompliceSearch)
            __result = true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static bool PreventLethalCapture(Pawn __instance, DamageInfo? dinfo)
    {
        if (dinfo?.Instigator is Pawn attacker &&
            attacker.GetLord()?.LordJob is LordJob_GrayAccompliceSearch search &&
            search.Agent == __instance &&
            !__instance.Dead)
        {
            HealthUtility.AdjustSeverity(__instance, HediffDefOf.Anesthetic, 1f);
            return false;
        }
        return true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(JobDriver_Kidnap), nameof(JobDriver_Kidnap.GetReport))]
    private static void UseKidnapReport(JobDriver_Kidnap __instance, ref string __result)
    {
        if (__instance.pawn?.GetLord()?.LordJob is LordJob_GrayAccompliceSearch &&
            __instance.job?.targetA.Thing is Pawn victim &&
            JobDefOf.Kidnap?.reportString != null)
        {
            __result = JobUtility.GetResolvedJobReport(JobDefOf.Kidnap.reportString, victim);
        }
    }
}
