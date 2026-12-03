using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed class OrbitalDeliveryRequirement
{
    internal readonly string Label;
    internal readonly int TargetCount;
    internal readonly int DeliveredCount;
    internal readonly Predicate<Thing> Matches;

    internal int RemainingCount => Math.Max(0, TargetCount - DeliveredCount);

    internal OrbitalDeliveryRequirement(string label, int targetCount, int deliveredCount, Predicate<Thing> matches)
    {
        Label = label;
        TargetCount = targetCount;
        DeliveredCount = deliveredCount;
        Matches = matches;
    }
}

public interface IOrbitalCountDonationQuest
{
    Quest Quest { get; }
    string DialogTitle { get; }
    string RequirementHint { get; }
    string NoMatchingItemsHint { get; }
    string DestinationLabel { get; }
    bool IsSubmissionOpen { get; }
    List<OrbitalDeliveryRequirement> BuildRequirements();
    void RecordBatchDonation(IReadOnlyList<int> donatedPerRequirement, int totalDonatedCount, IntVec3 lastDonatedCell, Map map);
}

internal static class OrbitalCountDonationUtility
{
    internal static void OpenDialog(Map map, IOrbitalCountDonationQuest target)
    {
        if (target?.Quest == null || !target.IsSubmissionOpen)
            return;

        if (map == null)
        {
            Messages.Message("LastAutumn_BeaconDeliveryMapRequired".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        Find.WindowStack.Add(new Dialog_OrbitalCountDonation(map, target));
    }

    internal static string FormatSingleProgress(string itemLabel, int deliveredCount, int targetCount)
    {
        int remaining = Math.Max(0, targetCount - deliveredCount);
        return "LastAutumn_OrbitalCountDonationProgress".Translate(
            itemLabel, deliveredCount, targetCount, remaining);
    }

    internal static string DefaultDestinationLabel(Faction kingdom) =>
        kingdom?.Name ?? "LastAutumn_OrbitalCountDonationDefaultDest".Translate();

    internal static void NotifyPartial(string destinationLabel, int batchCount, string progressSummary)
    {
        Messages.Message(
            "LastAutumn_OrbitalCountDonationPartial".Translate(destinationLabel, batchCount, progressSummary),
            MessageTypeDefOf.PositiveEvent);
    }

    internal static void NotifyCompleted(string destinationLabel, int batchCount)
    {
        Messages.Message(
            "LastAutumn_OrbitalCountDonationCompleted".Translate(destinationLabel, batchCount),
            MessageTypeDefOf.PositiveEvent);
    }
}

public sealed class Dialog_OrbitalCountDonation : Window
{
    private const float HeaderTopPadding = 6f;
    private const float BottomAreaHeight = 55f;
    private static readonly Vector2 ConfirmButtonSize = new Vector2(220f, 40f);
    private static readonly Vector2 SideButtonSize = new Vector2(140f, 40f);

    private readonly Map map;
    private readonly IOrbitalCountDonationQuest target;
    private readonly List<OrbitalDeliveryRequirement> requirements;
    private readonly List<TransferableOneWay> transferables = new List<TransferableOneWay>();
    private readonly Dictionary<TransferableOneWay, int> transferableReqIndex = new Dictionary<TransferableOneWay, int>();
    private readonly int[] selectedPerReq;
    private TransferableOneWayWidget transferablesWidget;
    private bool hasPoweredBeacon;

    internal Dialog_OrbitalCountDonation(Map map, IOrbitalCountDonationQuest target)
    {
        this.map = map;
        this.target = target;
        requirements = target.BuildRequirements() ?? new List<OrbitalDeliveryRequirement>();
        selectedPerReq = new int[requirements.Count];

        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnCancel = true;
        closeOnAccept = false;
        soundAppear = SoundDefOf.CommsWindow_Open;
        soundClose = SoundDefOf.CommsWindow_Close;
        soundAmbient = SoundDefOf.RadioComms_Ambience;

        RebuildTransferables();
    }

    public override Vector2 InitialSize => new Vector2(1024f, UI.screenHeight);

    private void RebuildTransferables()
    {
        transferables.Clear();
        transferableReqIndex.Clear();
        hasPoweredBeacon = false;
        foreach (Building_OrbitalTradeBeacon _ in Building_OrbitalTradeBeacon.AllPowered(map))
        {
            hasPoweredBeacon = true;
            break;
        }

        foreach (Thing thing in OrbitalQuestDelivery.ThingsInPoweredBeaconRange(map))
        {
            if (thing == null || thing.Destroyed || thing.def.category != ThingCategory.Item)
                continue;

            int matchedReq = FindMatchingRequirementIndex(thing);
            if (matchedReq < 0)
                continue;

            TransferableOneWay existing = TransferableUtility.TransferableMatchingDesperate(
                thing, transferables, TransferAsOneMode.Normal);
            if (existing == null)
            {
                existing = new TransferableOneWay();
                transferables.Add(existing);
                transferableReqIndex[existing] = matchedReq;
            }
            existing.things.Add(thing);
        }

        transferablesWidget = new TransferableOneWayWidget(
            transferables,
            sourceLabel: Faction.OfPlayer.Name,
            destinationLabel: target.DestinationLabel,
            sourceCountDesc: "LastAutumn_RoyalHearingDonationBeaconCountDesc".Translate(),
            drawMass: false,
            ignorePawnInventoryMass: IgnorePawnsInventoryMode.Ignore,
            includePawnsMassInMassUsage: false,
            availableMassGetter: null,
            extraHeaderSpace: 0f,
            ignoreSpawnedCorpseGearAndInventoryMass: false,
            tile: map.Tile,
            drawMarketValue: false);
    }

    private int FindMatchingRequirementIndex(Thing thing)
    {
        for (int i = 0; i < requirements.Count; i++)
        {
            OrbitalDeliveryRequirement req = requirements[i];
            if (req.RemainingCount > 0 && req.Matches != null && req.Matches(thing))
                return i;
        }
        return -1;
    }

    private void CalculateSelection(out int totalSelected, out bool anyExceeds, out bool allComplete)
    {
        Array.Clear(selectedPerReq, 0, selectedPerReq.Length);
        totalSelected = 0;
        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay tr = transferables[i];
            int count = tr.CountToTransfer;
            if (count <= 0)
                continue;

            if (transferableReqIndex.TryGetValue(tr, out int reqIdx) &&
                reqIdx >= 0 && reqIdx < selectedPerReq.Length)
            {
                selectedPerReq[reqIdx] += count;
            }
            totalSelected += count;
        }

        anyExceeds = false;
        allComplete = requirements.Count > 0;
        for (int i = 0; i < requirements.Count; i++)
        {
            OrbitalDeliveryRequirement req = requirements[i];
            int projected = req.DeliveredCount + selectedPerReq[i];
            if (selectedPerReq[i] > req.RemainingCount)
                anyExceeds = true;
            if (projected < req.TargetCount)
                allComplete = false;
        }
    }

    private void AutoFillRequired()
    {
        var remaining = new int[requirements.Count];
        for (int i = 0; i < requirements.Count; i++)
            remaining[i] = requirements[i].RemainingCount;

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay tr = transferables[i];
            if (!transferableReqIndex.TryGetValue(tr, out int reqIdx) ||
                reqIdx < 0 || reqIdx >= remaining.Length)
            {
                tr.ForceTo(0);
                continue;
            }

            int take = Math.Min(remaining[reqIdx], tr.GetMaximumToTransfer());
            tr.ForceTo(take);
            remaining[reqIdx] -= take;
        }
    }

    public override void DoWindowContents(Rect inRect)
    {
        if (target?.Quest == null || !target.IsSubmissionOpen || map == null)
        {
            Close();
            return;
        }

        CalculateSelection(out int totalSelected, out bool anyExceeds, out bool allComplete);

        float headerHeight = DrawHeader(inRect, anyExceeds, allComplete);

        Rect widgetRect = new Rect(
            inRect.x,
            inRect.y + headerHeight + HeaderTopPadding,
            inRect.width,
            Mathf.Max(120f, inRect.height - headerHeight - HeaderTopPadding - BottomAreaHeight - 10f));

        Widgets.BeginGroup(widgetRect);
        Rect localWidgetRect = widgetRect.AtZero();
        transferablesWidget.OnGUI(localWidgetRect);

        if (transferables.Count == 0)
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = ColoredText.SubtleGrayColor;
            string emptyMsg = hasPoweredBeacon
                ? target.NoMatchingItemsHint
                : "LastAutumn_RoyalHearingDonationNoPoweredBeacon".Translate();
            Widgets.Label(new Rect(40f, 60f, localWidgetRect.width - 80f, localWidgetRect.height - 80f), emptyMsg);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }
        Widgets.EndGroup();

        DrawBottomButtons(inRect, totalSelected, anyExceeds);

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private float DrawHeader(Rect inRect, bool anyExceeds, bool allComplete)
    {
        float curY = inRect.y;

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(inRect.x, curY, inRect.width, 32f), target.DialogTitle);
        curY += 34f;

        Text.Font = GameFont.Small;
        string progressText = BuildHeaderProgressText();
        float progressHeight = Mathf.Max(22f, Text.CalcHeight(progressText, inRect.width));
        GUI.color = anyExceeds
            ? new Color(1f, 0.45f, 0.42f)
            : (allComplete ? new Color(0.45f, 0.92f, 0.56f) : Color.white);
        Widgets.Label(new Rect(inRect.x, curY, inRect.width, progressHeight), progressText);
        curY += progressHeight + 2f;

        GUI.color = ColoredText.SubtleGrayColor;
        string hintText = target.RequirementHint ?? string.Empty;
        float hintHeight = Mathf.Max(22f, Text.CalcHeight(hintText, inRect.width));
        Widgets.Label(new Rect(inRect.x, curY, inRect.width, hintHeight), hintText);
        curY += hintHeight + 4f;

        GUI.color = Color.white;
        Widgets.DrawLineHorizontal(inRect.x, curY, inRect.width);
        return curY - inRect.y + 1f;
    }

    private string BuildHeaderProgressText()
    {
        if (requirements.Count == 1)
        {
            OrbitalDeliveryRequirement req = requirements[0];
            int selected = selectedPerReq[0];
            int projected = req.DeliveredCount + selected;
            return "LastAutumn_OrbitalCountDonationHeaderProgress".Translate(
                req.DeliveredCount, req.TargetCount, selected, projected);
        }

        var parts = new List<string>(requirements.Count);
        for (int i = 0; i < requirements.Count; i++)
        {
            OrbitalDeliveryRequirement req = requirements[i];
            int selected = selectedPerReq[i];
            int remainingAfter = Math.Max(0, req.RemainingCount - selected);
            string part = selected > 0
                ? "LastAutumn_OrbitalCountDonationMultiLine".Translate(
                    req.Label, req.DeliveredCount, req.TargetCount, selected, remainingAfter)
                : "LastAutumn_OrbitalCountDonationMultiLineZero".Translate(
                    req.Label, req.DeliveredCount, req.TargetCount, req.RemainingCount);
            parts.Add(part);
        }
        return string.Join("  ·  ", parts);
    }

    private void DrawBottomButtons(Rect inRect, int totalSelected, bool anyExceeds)
    {
        float buttonY = inRect.yMax - BottomAreaHeight + 8f;
        const float gap = 10f;
        float totalWidth = SideButtonSize.x * 3f + ConfirmButtonSize.x + gap * 3f;
        float startX = inRect.x + (inRect.width - totalWidth) * 0.5f;

        Rect resetRect = new Rect(startX, buttonY, SideButtonSize.x, SideButtonSize.y);
        Rect autoFillRect = new Rect(resetRect.xMax + gap, buttonY, SideButtonSize.x, SideButtonSize.y);
        Rect confirmRect = new Rect(autoFillRect.xMax + gap, buttonY, ConfirmButtonSize.x, ConfirmButtonSize.y);
        Rect cancelRect = new Rect(confirmRect.xMax + gap, buttonY, SideButtonSize.x, SideButtonSize.y);

        Text.Font = GameFont.Small;
        if (Widgets.ButtonText(resetRect, "ResetButton".Translate()))
        {
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            for (int i = 0; i < transferables.Count; i++)
                transferables[i].ForceTo(0);
        }

        if (Widgets.ButtonText(autoFillRect, "LastAutumn_OrbitalCountDonationAutoFill".Translate()))
        {
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            AutoFillRequired();
        }

        string confirmLabel = totalSelected > 0
            ? "LastAutumn_OrbitalCountDonationConfirmWithCount".Translate(totalSelected)
            : "LastAutumn_RoyalHearingDonationConfirmEmpty".Translate();

        if (Widgets.ButtonText(confirmRect, confirmLabel))
        {
            if (totalSelected <= 0)
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                Messages.Message("LastAutumn_RoyalHearingDonationSelectSomething".Translate(),
                    MessageTypeDefOf.RejectInput, historical: false);
            }
            else if (anyExceeds)
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                NotifyFirstExceededRequirement();
            }
            else
            {
                ExecuteDonation();
            }
        }

        if (Widgets.ButtonText(cancelRect, "CancelButton".Translate()))
            Close();
    }

    private void NotifyFirstExceededRequirement()
    {
        for (int i = 0; i < requirements.Count; i++)
        {
            OrbitalDeliveryRequirement req = requirements[i];
            if (selectedPerReq[i] > req.RemainingCount)
            {
                Messages.Message(
                    "LastAutumn_OrbitalCountDonationExceedsRemaining".Translate(
                        req.Label, selectedPerReq[i], req.RemainingCount),
                    MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
        }
    }

    private void ExecuteDonation()
    {
        var actualPerReq = new int[requirements.Count];
        int actualTotal = 0;
        IntVec3 lastDonatedCell = IntVec3.Invalid;

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay tr = transferables[i];
            int count = tr.CountToTransfer;
            if (count <= 0)
                continue;

            if (!lastDonatedCell.IsValid)
            {
                for (int j = 0; j < tr.things.Count; j++)
                {
                    Thing candidate = tr.things[j];
                    if (candidate != null && !candidate.Destroyed && candidate.SpawnedOrAnyParentSpawned)
                    {
                        lastDonatedCell = candidate.PositionHeld;
                        break;
                    }
                }
            }

            int reqIdx = transferableReqIndex.TryGetValue(tr, out int idx) ? idx : -1;
            TransferableUtility.Transfer(tr.things, count, (thing, _) =>
            {
                if (thing == null || thing.Destroyed)
                    return;

                int used = thing.stackCount;
                actualTotal += used;
                if (reqIdx >= 0 && reqIdx < actualPerReq.Length)
                    actualPerReq[reqIdx] += used;
                thing.Destroy();
            });
        }

        if (actualTotal <= 0)
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
            Messages.Message("LastAutumn_RoyalHearingDonationSelectSomething".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            RebuildTransferables();
            return;
        }

        SoundDefOf.ExecuteTrade.PlayOneShotOnCamera();
        target.RecordBatchDonation(actualPerReq, actualTotal, lastDonatedCell, map);
        Close(doCloseSound: false);
    }
}

public abstract class QuestPart_SingleOrbitalCountDelivery : QuestPart, IOrbitalQuestDelivery, IOrbitalCountDonationQuest
{
    internal Faction kingdom;
    internal int deliveredCount;

    public Quest Quest => quest;
    protected abstract int TargetCount { get; }
    protected virtual int DeliveryDeadlineTicks => 0;
    protected abstract string ItemLabel { get; }
    protected int RemainingCount => Math.Max(0, TargetCount - deliveredCount);

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public virtual bool CanSubmit => quest != null && quest.State == QuestState.Ongoing;

    public virtual bool IsSubmissionOpen =>
        quest != null && quest.State == QuestState.Ongoing &&
        (DeliveryDeadlineTicks <= 0 || quest.TicksSinceAccepted < DeliveryDeadlineTicks);

    public abstract string SubmitButtonLabel { get; }
    public abstract string DialogTitle { get; }
    public virtual string RequirementHint =>
        "LastAutumn_OrbitalCountDonationDefaultHint".Translate(ItemLabel);
    public virtual string NoMatchingItemsHint =>
        "LastAutumn_OrbitalCountDonationNoMatchingItems".Translate(ItemLabel);
    public virtual string DestinationLabel =>
        OrbitalCountDonationUtility.DefaultDestinationLabel(kingdom);

    public override string DescriptionPart => quest?.EverAccepted == true
        ? OrbitalCountDonationUtility.FormatSingleProgress(ItemLabel, deliveredCount, TargetCount)
        : null;

    protected abstract bool MatchesItem(Thing item);
    protected abstract void CompleteDelivery(int batchCount, IntVec3 lastDonatedCell, Map map);

    public void Submit(Map map) => OrbitalCountDonationUtility.OpenDialog(map, this);

    public List<OrbitalDeliveryRequirement> BuildRequirements() =>
        new List<OrbitalDeliveryRequirement>
        {
            new OrbitalDeliveryRequirement(ItemLabel, TargetCount, deliveredCount, MatchesItem)
        };

    public void RecordBatchDonation(IReadOnlyList<int> donatedPerRequirement, int totalDonatedCount, IntVec3 lastDonatedCell, Map map)
    {
        if (totalDonatedCount <= 0 || !IsSubmissionOpen)
            return;

        deliveredCount += totalDonatedCount;
        if (deliveredCount >= TargetCount)
        {
            CompleteDelivery(totalDonatedCount, lastDonatedCell, map);
            return;
        }

        string progress = OrbitalCountDonationUtility.FormatSingleProgress(ItemLabel, deliveredCount, TargetCount);
        OrbitalCountDonationUtility.NotifyPartial(DestinationLabel, totalDonatedCount, progress);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref deliveredCount, "deliveredCount", 0);
    }
}
