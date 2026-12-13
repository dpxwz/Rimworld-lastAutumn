using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class KingdomRecruitOffer : IExposable
{
    public bool isAdvanced;
    public SkillDef targetSkill;
    public List<Pawn> candidates = new List<Pawn>();
    public List<int> selectedIndices = new List<int>();

    public int MaxSelections => isAdvanced
        ? KingdomRecruitmentUtility.AdvancedMaxSelections
        : KingdomRecruitmentUtility.BasicMaxSelections;

    public void ExposeData()
    {
        Scribe_Values.Look(ref isAdvanced, "isAdvanced");
        Scribe_Defs.Look(ref targetSkill, "targetSkill");
        Scribe_Collections.Look(ref candidates, "candidates", LookMode.Deep);
        Scribe_Collections.Look(ref selectedIndices, "selectedIndices", LookMode.Value);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            candidates ??= new List<Pawn>();
            candidates.RemoveAll(p => p == null);
            selectedIndices ??= new List<int>();
            selectedIndices.RemoveAll(i => i < 0 || i >= candidates.Count);
        }
    }

    public void DiscardUnselected(HashSet<int> keepIndices = null)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            if (keepIndices != null && keepIndices.Contains(i))
                continue;

            Pawn pawn = candidates[i];
            if (pawn != null && !pawn.Destroyed)
                pawn.Destroy(DestroyMode.Vanish);
        }
        candidates.Clear();
        selectedIndices.Clear();
    }
}

public sealed class PendingRecruitArrival : IExposable
{
    public List<Pawn> pawns = new List<Pawn>();
    public int arrivalTick;
    public MapParent targetMapParent;
    public bool isAdvanced;
    public SkillDef targetSkill;

    public void ExposeData()
    {
        Scribe_Collections.Look(ref pawns, "pawns", LookMode.Deep);
        Scribe_Values.Look(ref arrivalTick, "arrivalTick");
        Scribe_References.Look(ref targetMapParent, "targetMapParent");
        Scribe_Values.Look(ref isAdvanced, "isAdvanced");
        Scribe_Defs.Look(ref targetSkill, "targetSkill");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            pawns ??= new List<Pawn>();
            pawns.RemoveAll(p => p == null);
        }
    }
}

public static class KingdomRecruitmentUtility
{
    public const int BasicCost = 10;
    public static int EffectiveBasicCost => KingdomGoodwillPenalties.AdjustContributionCost(BasicCost);
    public const int BasicFreeCooldownTicks = 7 * GenDate.TicksPerDay;
    public const int BasicCandidateCount = 5;
    public const int BasicMaxSelections = 2;

    public const int AdvancedCost = 50;
    public static int EffectiveAdvancedCost => KingdomGoodwillPenalties.AdjustContributionCost(AdvancedCost);
    public const int AdvancedCandidateCount = 3;
    public const int AdvancedMaxSelections = 1;
    public const int AdvancedMinSkillLevel = 10;
    public const int AdvancedMaxSkillLevel = 15;

    public const int MinArrivalDelayTicks = 1 * GenDate.TicksPerDay;
    public const int MaxArrivalDelayTicks = 2 * GenDate.TicksPerDay;

    public static List<SkillDef> OrderedSkills()
    {
        var list = new List<SkillDef>(DefDatabase<SkillDef>.AllDefsListForReading);
        list.Sort((a, b) => b.listOrder.CompareTo(a.listOrder));
        return list;
    }

    public static bool TryStartBasicRecruitment(Map map, LastAutumnCampaign campaign, out string failureReason)
    {
        failureReason = null;
        if (campaign == null || map == null)
        {
            failureReason = "LastAutumn_KingdomRadioNoMap".Translate();
            return false;
        }
        if (LastAutumnCampaign.KingdomIsHostile || KingdomGoodwillPenalties.AreAllContributionExchangesBlocked)
        {
            failureReason = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }
        if (campaign.ActiveBasicOffer != null)
            return true;

        bool isFree = campaign.IsBasicRecruitmentFree;
        int effectiveCost = EffectiveBasicCost;
        if (!isFree && campaign.KingdomContribution < effectiveCost)
        {
            failureReason = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            return false;
        }

        var offer = new KingdomRecruitOffer { isAdvanced = false };
        for (int i = 0; i < BasicCandidateCount; i++)
        {
            Pawn candidate = GenerateKingdomRatkin(map, isAdvanced: false, targetSkill: null);
            if (candidate != null)
                offer.candidates.Add(candidate);
        }

        if (offer.candidates.Count == 0)
        {
            failureReason = "LastAutumn_RecruitGenerationFailed".Translate();
            return false;
        }

        if (isFree)
            campaign.ResetFreeBasicRecruitmentCooldown();
        else
            campaign.AddKingdomContribution(-effectiveCost);

        campaign.SetActiveBasicOffer(offer);
        return true;
    }

    public static bool TryStartAdvancedRecruitment(Map map, LastAutumnCampaign campaign, SkillDef targetSkill,
        out string failureReason)
    {
        failureReason = null;
        if (campaign == null || map == null)
        {
            failureReason = "LastAutumn_KingdomRadioNoMap".Translate();
            return false;
        }
        if (LastAutumnCampaign.KingdomIsHostile || KingdomGoodwillPenalties.AreAllContributionExchangesBlocked)
        {
            failureReason = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }
        if (campaign.ActiveAdvancedOffer != null)
            return true;

        if (targetSkill == null)
        {
            failureReason = "LastAutumn_RecruitSelectSkillFirst".Translate();
            return false;
        }
        int effectiveCost = EffectiveAdvancedCost;
        if (campaign.KingdomContribution < effectiveCost)
        {
            failureReason = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            return false;
        }

        var offer = new KingdomRecruitOffer
        {
            isAdvanced = true,
            targetSkill = targetSkill
        };
        for (int i = 0; i < AdvancedCandidateCount; i++)
        {
            Pawn candidate = GenerateKingdomRatkin(map, isAdvanced: true, targetSkill);
            if (candidate != null)
                offer.candidates.Add(candidate);
        }

        if (offer.candidates.Count == 0)
        {
            failureReason = "LastAutumn_RecruitGenerationFailed".Translate();
            return false;
        }

        campaign.AddKingdomContribution(-effectiveCost);
        campaign.SetActiveAdvancedOffer(offer);
        return true;
    }

    public static void ConfirmOffer(Map map, LastAutumnCampaign campaign, KingdomRecruitOffer offer)
    {
        if (campaign == null || offer == null)
            return;

        int max = offer.MaxSelections;
        var chosenIndices = new HashSet<int>();
        var chosenPawns = new List<Pawn>();
        foreach (int idx in offer.selectedIndices)
        {
            if (idx >= 0 && idx < offer.candidates.Count && chosenIndices.Add(idx))
            {
                Pawn pawn = offer.candidates[idx];
                if (pawn != null && !pawn.Destroyed)
                    chosenPawns.Add(pawn);
                if (chosenPawns.Count >= max)
                    break;
            }
        }

        offer.DiscardUnselected(chosenIndices);

        if (offer.isAdvanced)
            campaign.SetActiveAdvancedOffer(null);
        else
            campaign.SetActiveBasicOffer(null);

        if (chosenPawns.Count == 0)
        {
            Messages.Message("LastAutumn_RecruitAbandoned".Translate(),
                MessageTypeDefOf.NeutralEvent, historical: false);
            return;
        }

        int delayTicks = Rand.RangeInclusive(MinArrivalDelayTicks, MaxArrivalDelayTicks);
        var arrival = new PendingRecruitArrival
        {
            pawns = chosenPawns,
            arrivalTick = Find.TickManager.TicksGame + delayTicks,
            targetMapParent = (map ?? campaign.Tower?.Map ?? Find.AnyPlayerHomeMap)?.Parent,
            isAdvanced = offer.isAdvanced,
            targetSkill = offer.targetSkill
        };
        campaign.AddPendingRecruitArrival(arrival);

        string names = FormatPawnNames(chosenPawns, full: false);
        Messages.Message("LastAutumn_RecruitDispatched".Translate(
            chosenPawns.Count, names, delayTicks.ToStringTicksToPeriod()),
            MessageTypeDefOf.PositiveEvent, historical: false);
    }

    internal static string FormatPawnNames(List<Pawn> pawns, bool full)
    {
        var names = new List<string>(pawns.Count);
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn p = pawns[i];
            if (p != null)
                names.Add(full ? (p.Name?.ToStringFull ?? p.LabelCap) : (p.Name?.ToStringShort ?? p.LabelShort));
        }
        return names.ToCommaList(useAnd: true);
    }

    public static void ProcessPendingArrivals(LastAutumnCampaign campaign)
    {
        if (campaign == null)
            return;

        List<PendingRecruitArrival> pending = campaign.PendingRecruitArrivals;
        if (pending.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            PendingRecruitArrival entry = pending[i];
            if (entry == null)
            {
                pending.RemoveAt(i);
                continue;
            }
            if (now < entry.arrivalTick)
                continue;

            Map map = entry.targetMapParent?.Map ?? campaign.Tower?.Map ?? Find.AnyPlayerHomeMap ?? Find.CurrentMap;
            if (map == null)
                continue;

            entry.pawns.RemoveAll(p => p == null || p.Destroyed || p.Dead);
            if (entry.pawns.Count == 0)
            {
                pending.RemoveAt(i);
                continue;
            }

            if (TrySpawnArrivingRecruits(map, entry.pawns))
            {
                SendArrivalLetter(entry.pawns, entry.isAdvanced, entry.targetSkill);
                pending.RemoveAt(i);
            }
        }
    }

    private static bool TrySpawnArrivingRecruits(Map map, List<Pawn> pawns)
    {
        foreach (Pawn pawn in pawns)
        {
            PawnKindDef originalKind = pawn.kindDef;
            if (pawn.Faction != Faction.OfPlayer)
                pawn.SetFaction(Faction.OfPlayer);
            if (originalKind != null && pawn.kindDef != originalKind)
                pawn.ChangeKind(originalKind);
            pawn.ClearMind_NewTemp();
        }

        if (RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, map, CellFinder.EdgeRoadChance_Friendly))
        {
            var parms = new IncidentParms
            {
                target = map,
                spawnCenter = entryCell,
                spawnRotation = Rot4.FromAngleFlat((map.Center - entryCell).AngleFlat)
            };
            PawnsArrivalModeDefOf.EdgeWalkIn.Worker.Arrive(pawns, parms);
        }
        else
        {
            IntVec3 dropSpot = DropCellFinder.TradeDropSpot(map);
            if (!dropSpot.IsValid)
                dropSpot = map.Center;
            foreach (Pawn pawn in pawns)
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(dropSpot, map, 4);
                GenSpawn.Spawn(pawn, cell, map);
            }
        }

        for (int i = 0; i < pawns.Count; i++)
            pawns[i].workSettings?.EnableAndInitialize();

        for (int i = 0; i < pawns.Count; i++)
        {
            if (pawns[i].Spawned)
                return true;
        }
        return false;
    }

    private static void SendArrivalLetter(List<Pawn> pawns, bool isAdvanced, SkillDef targetSkill)
    {
        string label;
        string text;
        if (pawns.Count == 1)
        {
            Pawn pawn = pawns[0];
            label = "LastAutumn_RecruitArrivedSingleLabel".Translate(pawn.Named("PAWN"));
            text = isAdvanced && targetSkill != null
                ? "LastAutumn_RecruitArrivedAdvancedText".Translate(pawn.Named("PAWN"), targetSkill.skillLabel)
                : "LastAutumn_RecruitArrivedSingleText".Translate(pawn.Named("PAWN"));
        }
        else
        {
            string names = FormatPawnNames(pawns, full: true);
            label = "LastAutumn_RecruitArrivedMultiLabel".Translate();
            text = "LastAutumn_RecruitArrivedMultiText".Translate(pawns.Count, names);
        }

        Find.LetterStack.ReceiveLetter(label, text, LetterDefOf.PositiveEvent, pawns);
    }

    private static Pawn GenerateKingdomRatkin(Map map, bool isAdvanced, SkillDef targetSkill)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Ideo fixedIdeo = isAdvanced
            ? Faction.OfPlayer?.ideos?.PrimaryIdeo
            : kingdom?.ideos?.PrimaryIdeo;
        PawnKindDef kind = LastAutumnDefs.RatkinColonist
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinColonist")
            ?? Faction.OfPlayer.def.basicMemberKind;
        bool mustBeViolent = targetSkill != null &&
            (targetSkill == SkillDefOf.Shooting || targetSkill == SkillDefOf.Melee);

        Pawn pawn = null;
        for (int attempt = 0; attempt < 25; attempt++)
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
                mustBeCapableOfViolence: mustBeViolent,
                colonistRelationChanceFactor: 0f,
                forceAddFreeWarmLayerIfNeeded: true,
                allowGay: true,
                allowPregnant: false,
                allowFood: true,
                allowAddictions: true,
                validatorPreGear: targetSkill == null
                    ? null
                    : p => p.skills?.GetSkill(targetSkill) is { TotallyDisabled: false },
                fixedIdeo: fixedIdeo,
                developmentalStages: DevelopmentalStage.Adult);

            pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null)
                continue;

            if (fixedIdeo != null && pawn.ideo != null && pawn.Ideo != fixedIdeo)
                pawn.ideo.SetIdeo(fixedIdeo);

            if (targetSkill != null)
            {
                SkillRecord skill = pawn.skills?.GetSkill(targetSkill);
                if (skill == null || skill.TotallyDisabled)
                {
                    pawn.Destroy(DestroyMode.Vanish);
                    pawn = null;
                    continue;
                }

                ApplyAdvancedSkillFloor(skill);
            }

            break;
        }

        return pawn;
    }

    private static void ApplyAdvancedSkillFloor(SkillRecord skill)
    {
        int targetLevel = Rand.RangeInclusive(AdvancedMinSkillLevel, AdvancedMaxSkillLevel);
        skill.levelInt = Mathf.Clamp(targetLevel - skill.Aptitude, 0, 20);
        skill.xpSinceLastLevel = 0f;
        if (skill.passion < Passion.Minor)
            skill.passion = Rand.Value < 0.35f ? Passion.Major : Passion.Minor;
    }
}
