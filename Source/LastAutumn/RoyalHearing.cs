using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;
using Verse.Sound;

namespace LastAutumn;

public enum RoyalHearingDepartment
{
    None = 0,
    Interior = 1,
    Inspectorate = 2,
    Engineering = 3
}

internal static class RoyalHearingUtility
{
    internal const int FinalContributionReward = 40;
    // Market value thresholds for Interior Ministry (sculptures) and Inspectorate (weapons); 2000 + 2000 matches 40 contribution (4000 silver).
    internal const float InteriorTargetMarketValue = 2000f;
    internal const float InspectorateTargetMarketValue = 2000f;

    internal static string ThreeSealsDescription =>
        "LastAutumn_RoyalHearingThreeSealsDescription".Translate(FinalContributionReward).RawText;

    internal static MonumentMarker CreateOverloadedSteamHubMonumentMarker()
    {
        var sketch = new Sketch();
        sketch.AddThing(LastAutumnDefs.LastAutumn_OverloadedSteamHub, IntVec3.Zero, Rot4.North);
        var marker = (MonumentMarker)ThingMaker.MakeThing(ThingDefOf.MonumentMarker);
        marker.sketch = sketch;
        return marker;
    }

    internal static bool SketchContainsOverloadedSteamHub(Sketch sketch)
    {
        if (sketch == null || LastAutumnDefs.LastAutumn_OverloadedSteamHub == null)
            return false;

        List<SketchThing> things = sketch.Things;
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i]?.def == LastAutumnDefs.LastAutumn_OverloadedSteamHub)
                return true;
        }
        return false;
    }

    internal static bool HasMatchingMonumentMarkerForOverloadedHub(Map map, IntVec3 loc)
    {
        if (map == null || LastAutumnDefs.LastAutumn_OverloadedSteamHub == null)
            return false;

        List<Thing> markers = map.listerThings.ThingsOfDef(ThingDefOf.MonumentMarker);
        for (int i = 0; i < markers.Count; i++)
        {
            if (markers[i] is not MonumentMarker { Spawned: true } marker || marker.sketch == null)
                continue;

            List<SketchThing> things = marker.sketch.Things;
            for (int j = 0; j < things.Count; j++)
            {
                SketchThing entry = things[j];
                if (entry?.def == LastAutumnDefs.LastAutumn_OverloadedSteamHub &&
                    marker.Position + entry.pos == loc)
                {
                    return true;
                }
            }
        }
        return false;
    }

    internal static bool HasAnotherOverloadedHubOrProject(Map map, IntVec3 loc, Thing thingToIgnore)
    {
        ThingDef hubDef = LastAutumnDefs.LastAutumn_OverloadedSteamHub;
        if (map == null || hubDef == null)
            return false;

        List<Thing> existing = map.listerThings.ThingsOfDef(hubDef);
        for (int i = 0; i < existing.Count; i++)
        {
            Thing item = existing[i];
            if (item != null && !item.Destroyed && item != thingToIgnore && item.Position != loc)
                return true;
        }

        if (hubDef.blueprintDef != null)
        {
            List<Thing> blueprints = map.listerThings.ThingsOfDef(hubDef.blueprintDef);
            for (int i = 0; i < blueprints.Count; i++)
            {
                Thing bp = blueprints[i];
                if (bp != null && !bp.Destroyed && bp != thingToIgnore && bp.Position != loc)
                    return true;
            }
        }

        if (hubDef.frameDef != null)
        {
            List<Thing> frames = map.listerThings.ThingsOfDef(hubDef.frameDef);
            for (int i = 0; i < frames.Count; i++)
            {
                Thing frame = frames[i];
                if (frame != null && !frame.Destroyed && frame != thingToIgnore && frame.Position != loc)
                    return true;
            }
        }

        return false;
    }

    internal static void NotifyOverloadedSteamHubSpawned(Building_OverloadedSteamHub hub)
    {
        if (hub == null || Find.QuestManager == null)
            return;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest?.State != QuestState.Ongoing)
                continue;

            if (quest.TryGetFirstPartOfType(out QuestPart_RoyalHearingEngineering engineering))
                engineering.TryBindHub(hub);
        }
    }

    internal static string GetOverloadedSteamHubInspectProgress(Building_OverloadedSteamHub hub)
    {
        if (hub == null || Find.QuestManager == null)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest?.State != QuestState.Ongoing)
                continue;

            if (quest.TryGetFirstPartOfType(out QuestPart_RoyalHearingEngineering engineering) &&
                (engineering.ActiveHub == hub || engineering.ActiveHub == null))
            {
                return engineering.FormatHubInspectString(hub);
            }
        }

        return null;
    }

    internal static IntVec3 ResolveDropSpot(Map map)
    {
        IntVec3 spot = DropCellFinder.TradeDropSpot(map);
        if (spot.IsValid && spot.InBounds(map))
            return spot;
        return DropCellFinder.RandomDropSpot(map);
    }

    internal static bool DropThing(Map map, Thing thing, out IntVec3 landingCell)
    {
        landingCell = IntVec3.Invalid;
        if (map == null || thing == null)
            return false;

        landingCell = ResolveDropSpot(map);
        if (!landingCell.IsValid)
            return false;

        DropPodUtility.DropThingsNear(
            landingCell,
            map,
            Gen.YieldSingle(thing),
            openDelay: 110,
            canInstaDropDuringInit: false,
            leaveSlag: false,
            canRoofPunch: true,
            forbid: false);
        return true;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(MonumentMarker))]
internal static class MonumentMarkerOverloadedSteamHubPatches
{
    static MonumentMarkerOverloadedSteamHubPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(MonumentMarkerOverloadedSteamHubPatches)).Patch();
    }

    [HarmonyPrefix]
    [HarmonyPatch("PlaceBlueprint")]
    private static bool PlaceOverloadedHubBlueprint(MonumentMarker __instance, SketchEntity entity)
    {
        if (entity is not SketchThing sketchThing || sketchThing.def != LastAutumnDefs.LastAutumn_OverloadedSteamHub)
            return true;

        if (__instance == null || !__instance.Spawned || __instance.Map == null)
            return false;

        IntVec3 targetCell = entity.pos + __instance.Position;
        if (!entity.IsSameSpawnedOrBlueprintOrFrame(targetCell, __instance.Map) &&
            !entity.IsSpawningBlocked(targetCell, __instance.Map))
        {
            entity.Spawn(targetCell, __instance.Map, Faction.OfPlayer, Sketch.SpawnMode.Blueprint);
        }

        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(MonumentMarker.GetGizmos))]
    private static IEnumerable<Gizmo> AddOverloadedHubPlaceBlueprintsGizmo(
        IEnumerable<Gizmo> gizmos, MonumentMarker __instance)
    {
        string placeAllLabel = "CommandPlaceBlueprints".Translate();
        bool hasPlaceAllGizmo = false;
        foreach (Gizmo gizmo in gizmos)
        {
            if (gizmo is Command_Action cmd && cmd.defaultLabel == placeAllLabel)
                hasPlaceAllGizmo = true;
            yield return gizmo;
        }

        if (hasPlaceAllGizmo || __instance == null || !__instance.Spawned || __instance.AllDone ||
            __instance.sketch == null)
        {
            yield break;
        }

        SketchThing unplacedHub = null;
        List<SketchThing> things = __instance.sketch.Things;
        for (int i = 0; i < things.Count; i++)
        {
            SketchThing entry = things[i];
            if (entry?.def == LastAutumnDefs.LastAutumn_OverloadedSteamHub &&
                !entry.IsSameSpawnedOrBlueprintOrFrame(entry.pos + __instance.Position, __instance.Map) &&
                !entry.IsSpawningBlocked(entry.pos + __instance.Position, __instance.Map))
            {
                unplacedHub = entry;
                break;
            }
        }

        if (unplacedHub == null)
            yield break;

        yield return new Command_Action
        {
            defaultLabel = placeAllLabel,
            defaultDesc = "CommandPlaceBlueprintsDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("UI/Commands/PlaceBlueprints"),
            action = () =>
            {
                if (!__instance.Spawned || __instance.Map == null)
                    return;

                IntVec3 targetCell = unplacedHub.pos + __instance.Position;
                if (!unplacedHub.IsSameSpawnedOrBlueprintOrFrame(targetCell, __instance.Map) &&
                    !unplacedHub.IsSpawningBlocked(targetCell, __instance.Map))
                {
                    unplacedHub.Spawn(targetCell, __instance.Map, Faction.OfPlayer, Sketch.SpawnMode.Blueprint);
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
            }
        };
    }
}

public sealed class Reward_BoilerBlueprint : Reward
{
    private static ThingDef Blueprint => LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler;

    public override float TotalMarketValue => Blueprint?.BaseMarketValue ?? 0f;

    public override IEnumerable<GenUI.AnonymousStackElement> StackElements
    {
        get
        {
            if (Blueprint == null)
                yield break;

            var blueprint = new Reward_Items.RememberedItem(
                new ThingStuffPairWithQuality(Blueprint, null, QualityCategory.Normal), 1, Blueprint.label);
            foreach (GenUI.AnonymousStackElement element in QuestPartUtility.GetRewardStackElementsForThings(new[] { blueprint }))
                yield return element;
        }
    }

    public override void InitFromValue(float rewardValue, RewardsGeneratorParams parms, out float valueActuallyUsed) =>
        valueActuallyUsed = TotalMarketValue;

    public override IEnumerable<QuestPart> GenerateQuestParts(int index, RewardsGeneratorParams parms,
        string customLetterLabel, string customLetterText, RulePack customLetterLabelRules, RulePack customLetterTextRules) =>
        Array.Empty<QuestPart>();

    public override string GetDescription(RewardsGeneratorParams parms) =>
        Blueprint != null ? Blueprint.LabelCap.ToString() : string.Empty;
}

public sealed class QuestNode_RoyalHearingThreeSeals : QuestNode
{
    protected override bool TestRunInt(Slate slate) => LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        slate.Set("resolvedQuestName", "LastAutumn_RoyalHearingThreeSealsName".Translate().RawText);
        slate.Set("resolvedQuestDescription", RoyalHearingUtility.ThreeSealsDescription);

        var part = quest.AddPart<QuestPart_RoyalHearingThreeSeals>();
        part.kingdom = kingdom;

        var choice = new QuestPart_Choice.Choice();
        choice.rewards.Add(new Reward_BoilerBlueprint());
        choice.rewards.Add(new Reward_KingdomContribution { amount = RoyalHearingUtility.FinalContributionReward });

        var choices = new QuestPart_Choice();
        choices.choices.Add(choice);
        quest.AddPart(choices);

        Current.Game?.GetComponent<LastAutumnCampaign>()?.UnlockRoyalHearingFromQuest();
    }
}

public sealed class QuestPart_RoyalHearingThreeSeals : QuestPart
{
    internal Faction kingdom;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override string DescriptionPart
    {
        get
        {
            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            if (campaign == null)
                return null;

            string interiorStatus = FormatSealStatus(campaign, RoyalHearingDepartment.Interior);
            string inspectorateStatus = FormatSealStatus(campaign, RoyalHearingDepartment.Inspectorate);
            string engineeringStatus = FormatSealStatus(campaign, RoyalHearingDepartment.Engineering);

            return "LastAutumn_RoyalHearingThreeSealsProgress".Translate(
                interiorStatus, inspectorateStatus, engineeringStatus);
        }
    }

    private static string FormatSealStatus(LastAutumnCampaign campaign, RoyalHearingDepartment department)
    {
        if (campaign.IsRoyalHearingDepartmentCompleted(department))
            return "LastAutumn_RoyalHearingSealObtained".Translate();
        if (campaign.FindRoyalHearingSubQuest(department, activeOnly: true) != null)
            return "LastAutumn_RoyalHearingSealInProgress".Translate();
        return "LastAutumn_RoyalHearingSealNotStarted".Translate();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(MainTabWindow_Quests), "DoDescription")]
internal static class RoyalHearingQuestTabPatches
{
    private const float ButtonWidth = 400f;
    private const float ButtonHeight = 36f;
    private const float ButtonSpacing = 6f;

    private static readonly RoyalHearingDepartment[] OrderedDepartments =
    {
        RoyalHearingDepartment.Interior,
        RoyalHearingDepartment.Inspectorate,
        RoyalHearingDepartment.Engineering
    };

    static RoyalHearingQuestTabPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RoyalHearingQuestTabPatches)).Patch();
    }

    private static void Postfix(MainTabWindow_Quests __instance, Quest ___selected, Rect innerRect, ref float curY)
    {
        if (___selected == null || ___selected.State != QuestState.Ongoing)
            return;

        if (!___selected.TryGetFirstPartOfType(out QuestPart_RoyalHearingThreeSeals _))
            return;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null)
            return;

        float width = Mathf.Min(innerRect.width, ButtonWidth);
        for (int i = 0; i < OrderedDepartments.Length; i++)
        {
            RoyalHearingDepartment department = OrderedDepartments[i];
            var buttonRect = new Rect(innerRect.x, curY, width, ButtonHeight);
            DrawDepartmentButton(__instance, campaign, department, buttonRect);
            curY += ButtonHeight + ButtonSpacing;
        }

        curY += 4f;
    }

    private static void DrawDepartmentButton(
        MainTabWindow_Quests window,
        LastAutumnCampaign campaign,
        RoyalHearingDepartment department,
        Rect rect)
    {
        if (campaign.IsRoyalHearingDepartmentCompleted(department))
        {
            Color prevColor = GUI.color;
            GUI.color = new Color(0.55f, 0.92f, 0.62f);
            Widgets.ButtonText(rect, GetDoneButtonLabel(department), active: false);
            GUI.color = prevColor;
            return;
        }

        Quest activeSubQuest = campaign.FindRoyalHearingSubQuest(department, activeOnly: true);
        if (activeSubQuest != null)
        {
            if (Widgets.ButtonText(rect, GetViewButtonLabel(department)))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                window?.Select(activeSubQuest);
            }
            return;
        }

        if (Widgets.ButtonText(rect, GetStartButtonLabel(department)))
        {
            Map preferredMap = Find.CurrentMap is { IsPlayerHome: true } currentHome ? currentHome : null;
            Quest started = campaign.TryStartRoyalHearingSubQuest(department, preferredMap);
            if (started != null)
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                Messages.Message(
                    "LastAutumn_RoyalHearingSubQuestStarted".Translate(started.name),
                    MessageTypeDefOf.PositiveEvent,
                    historical: false);
            }
            else
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                Messages.Message(
                    "LastAutumn_RoyalHearingSubQuestUnavailable".Translate(),
                    MessageTypeDefOf.RejectInput,
                    historical: false);
            }
        }
    }

    private static string GetStartButtonLabel(RoyalHearingDepartment department) => department switch
    {
        RoyalHearingDepartment.Interior => "LastAutumn_RoyalHearingStartInteriorButton".Translate(),
        RoyalHearingDepartment.Inspectorate => "LastAutumn_RoyalHearingStartInspectorateButton".Translate(),
        RoyalHearingDepartment.Engineering => "LastAutumn_RoyalHearingStartEngineeringButton".Translate(),
        _ => string.Empty
    };

    private static string GetViewButtonLabel(RoyalHearingDepartment department) => department switch
    {
        RoyalHearingDepartment.Interior => "LastAutumn_RoyalHearingViewInteriorButton".Translate(),
        RoyalHearingDepartment.Inspectorate => "LastAutumn_RoyalHearingViewInspectorateButton".Translate(),
        RoyalHearingDepartment.Engineering => "LastAutumn_RoyalHearingViewEngineeringButton".Translate(),
        _ => string.Empty
    };

    private static string GetDoneButtonLabel(RoyalHearingDepartment department) => department switch
    {
        RoyalHearingDepartment.Interior => "LastAutumn_RoyalHearingDoneInteriorButton".Translate(),
        RoyalHearingDepartment.Inspectorate => "LastAutumn_RoyalHearingDoneInspectorateButton".Translate(),
        RoyalHearingDepartment.Engineering => "LastAutumn_RoyalHearingDoneEngineeringButton".Translate(),
        _ => string.Empty
    };
}

public sealed class QuestNode_RoyalHearingInterior : QuestNode
{
    protected override bool TestRunInt(Slate slate) => LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        float targetValue = RoyalHearingUtility.InteriorTargetMarketValue;
        slate.Set("resolvedQuestName", "LastAutumn_RoyalHearingInteriorName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_RoyalHearingInteriorDescription".Translate(
            targetValue.ToStringMoney()).RawText);

        var part = quest.AddPart<QuestPart_RoyalHearingDonation>();
        part.department = RoyalHearingDepartment.Interior;
        part.kingdom = kingdom;
        part.targetMarketValue = targetValue;
    }
}

public sealed class QuestNode_RoyalHearingInspectorate : QuestNode
{
    protected override bool TestRunInt(Slate slate) => LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        float targetValue = RoyalHearingUtility.InspectorateTargetMarketValue;
        slate.Set("resolvedQuestName", "LastAutumn_RoyalHearingInspectorateName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_RoyalHearingInspectorateDescription".Translate(
            targetValue.ToStringMoney()).RawText);

        var part = quest.AddPart<QuestPart_RoyalHearingDonation>();
        part.department = RoyalHearingDepartment.Inspectorate;
        part.kingdom = kingdom;
        part.targetMarketValue = targetValue;
    }
}

public sealed class QuestPart_RoyalHearingDonation : QuestPart, IOrbitalQuestDelivery
{
    internal RoyalHearingDepartment department;
    internal Faction kingdom;
    internal float targetMarketValue;
    internal float deliveredMarketValue;

    public float RemainingMarketValue => Mathf.Max(0f, targetMarketValue - deliveredMarketValue);

    public string DepartmentLabel => department == RoyalHearingDepartment.Interior
        ? "LastAutumn_RoyalHearingDepartmentInterior".Translate()
        : "LastAutumn_RoyalHearingDepartmentInspectorate".Translate();

    public string DialogTitle => department == RoyalHearingDepartment.Interior
        ? "LastAutumn_RoyalHearingInteriorDialogTitle".Translate()
        : "LastAutumn_RoyalHearingInspectorateDialogTitle".Translate();

    public string RequirementHint => department == RoyalHearingDepartment.Interior
        ? "LastAutumn_RoyalHearingInteriorDialogHint".Translate()
        : "LastAutumn_RoyalHearingInspectorateDialogHint".Translate();

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override string DescriptionPart
    {
        get
        {
            string key = department == RoyalHearingDepartment.Interior
                ? "LastAutumn_RoyalHearingInteriorProgress"
                : "LastAutumn_RoyalHearingInspectorateProgress";
            return key.Translate(
                deliveredMarketValue.ToStringMoney(),
                targetMarketValue.ToStringMoney(),
                RemainingMarketValue.ToStringMoney());
        }
    }

    public bool CanSubmit => quest != null && quest.State == QuestState.Ongoing;

    public string SubmitButtonLabel => department == RoyalHearingDepartment.Interior
        ? "LastAutumn_RoyalHearingInteriorSubmitButton".Translate()
        : "LastAutumn_RoyalHearingInspectorateSubmitButton".Translate();

    public void Submit(Map map)
    {
        if (quest == null || quest.State != QuestState.Ongoing)
            return;

        if (map == null || !map.IsPlayerHome)
        {
            Messages.Message("LastAutumn_BeaconDeliveryMapRequired".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        Find.WindowStack.Add(new Dialog_RoyalHearingDonation(map, this));
    }

    public bool MatchesItem(Thing item)
    {
        if (item == null || item.Destroyed)
            return false;

        Thing inner = item.GetInnerIfMinified();
        if (inner == null || CompBiocodable.IsBiocoded(inner))
            return false;

        if (!inner.TryGetQuality(out QualityCategory quality) || quality < QualityCategory.Normal)
            return false;

        if (inner.MarketValue <= 0f)
            return false;

        return department switch
        {
            RoyalHearingDepartment.Interior =>
                ThingCategoryDefOf.BuildingsArt != null &&
                ThingCategoryDefOf.BuildingsArt.ContainedInThisOrDescendant(inner.def),
            RoyalHearingDepartment.Inspectorate =>
                inner.def.IsWeapon &&
                ThingCategoryDefOf.Weapons != null &&
                ThingCategoryDefOf.Weapons.ContainedInThisOrDescendant(inner.def),
            _ => false
        };
    }

    internal void RecordDonation(float batchValue, int donatedCount, Map map)
    {
        if (batchValue <= 0f || quest == null || quest.State != QuestState.Ongoing)
            return;

        deliveredMarketValue += batchValue;
        if (deliveredMarketValue >= targetMarketValue)
        {
            Messages.Message(
                "LastAutumn_RoyalHearingDonationCompleted".Translate(
                    DepartmentLabel,
                    batchValue.ToStringMoney(),
                    deliveredMarketValue.ToStringMoney()),
                MessageTypeDefOf.PositiveEvent);

            quest.End(QuestEndOutcome.Success, sendLetter: true);
            Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyRoyalHearingDepartmentCompleted(department, map);
            return;
        }

        Messages.Message(
            "LastAutumn_RoyalHearingDonationPartial".Translate(
                DepartmentLabel,
                donatedCount,
                batchValue.ToStringMoney(),
                deliveredMarketValue.ToStringMoney(),
                targetMarketValue.ToStringMoney(),
                RemainingMarketValue.ToStringMoney()),
            MessageTypeDefOf.PositiveEvent);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref department, "department", RoyalHearingDepartment.None);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref targetMarketValue, "targetMarketValue", 0f);
        Scribe_Values.Look(ref deliveredMarketValue, "deliveredMarketValue", 0f);
    }
}

public sealed class Dialog_RoyalHearingDonation : Window
{
    private const float HeaderHeight = 86f;
    private const float BottomAreaHeight = 55f;
    private static readonly Vector2 ConfirmButtonSize = new Vector2(240f, 40f);
    private static readonly Vector2 SideButtonSize = new Vector2(160f, 40f);

    private readonly Map map;
    private readonly QuestPart_RoyalHearingDonation questPart;
    private readonly List<TransferableOneWay> transferables = new List<TransferableOneWay>();
    private TransferableOneWayWidget transferablesWidget;
    private bool hasPoweredBeacon;

    public Dialog_RoyalHearingDonation(Map map, QuestPart_RoyalHearingDonation questPart)
    {
        this.map = map;
        this.questPart = questPart;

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
        hasPoweredBeacon = false;
        foreach (Building_OrbitalTradeBeacon _ in Building_OrbitalTradeBeacon.AllPowered(map))
        {
            hasPoweredBeacon = true;
            break;
        }

        foreach (Thing thing in TradeUtility.AllLaunchableThingsForTrade(map))
        {
            if (!questPart.MatchesItem(thing))
                continue;

            TransferableOneWay existing = TransferableUtility.TransferableMatchingDesperate(
                thing, transferables, TransferAsOneMode.Normal);
            if (existing == null)
            {
                existing = new TransferableOneWay();
                transferables.Add(existing);
            }
            existing.things.Add(thing);
        }

        transferablesWidget = new TransferableOneWayWidget(
            transferables,
            sourceLabel: Faction.OfPlayer.Name,
            destinationLabel: questPart.DepartmentLabel,
            sourceCountDesc: "LastAutumn_RoyalHearingDonationBeaconCountDesc".Translate(),
            drawMass: false,
            ignorePawnInventoryMass: IgnorePawnsInventoryMode.Ignore,
            includePawnsMassInMassUsage: false,
            availableMassGetter: null,
            extraHeaderSpace: 0f,
            ignoreSpawnedCorpseGearAndInventoryMass: false,
            tile: map.Tile,
            drawMarketValue: true);
    }

    private void CalculateSelection(out float selectedValue, out int selectedCount)
    {
        selectedValue = 0f;
        selectedCount = 0;
        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay tr = transferables[i];
            int count = tr.CountToTransfer;
            if (count <= 0)
                continue;

            int remaining = count;
            for (int j = 0; j < tr.things.Count && remaining > 0; j++)
            {
                Thing thing = tr.things[j];
                if (thing == null || thing.Destroyed)
                    continue;

                int take = Math.Min(remaining, thing.stackCount);
                selectedValue += thing.GetInnerIfMinified().MarketValue * take;
                selectedCount += take;
                remaining -= take;
            }
        }
    }

    public override void DoWindowContents(Rect inRect)
    {
        if (questPart?.quest == null || questPart.quest.State != QuestState.Ongoing || map == null)
        {
            Close();
            return;
        }

        CalculateSelection(out float selectedValue, out int selectedCount);
        float projectedTotal = questPart.deliveredMarketValue + selectedValue;
        bool willComplete = projectedTotal >= questPart.targetMarketValue;

        // Top summary header
        Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
        DrawHeader(headerRect, selectedValue, projectedTotal, willComplete);

        // Main vanilla-style transferable list (grouped so TransferableOneWayWidget's sorters/searcher align at 0,0)
        Rect widgetRect = new Rect(
            inRect.x,
            headerRect.yMax + 6f,
            inRect.width,
            Mathf.Max(120f, inRect.height - HeaderHeight - BottomAreaHeight - 16f));

        Widgets.BeginGroup(widgetRect);
        Rect localWidgetRect = widgetRect.AtZero();
        transferablesWidget.OnGUI(localWidgetRect);

        if (transferables.Count == 0)
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = ColoredText.SubtleGrayColor;
            string emptyMsg = hasPoweredBeacon
                ? "LastAutumn_RoyalHearingDonationNoMatchingItems".Translate()
                : "LastAutumn_RoyalHearingDonationNoPoweredBeacon".Translate();
            Widgets.Label(new Rect(40f, 60f, localWidgetRect.width - 80f, localWidgetRect.height - 80f), emptyMsg);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }
        Widgets.EndGroup();

        // Bottom buttons (Reset / Confirm Free Donation / Cancel)
        float buttonY = inRect.yMax - BottomAreaHeight + 8f;
        Rect confirmRect = new Rect(
            inRect.x + inRect.width * 0.5f - ConfirmButtonSize.x * 0.5f,
            buttonY,
            ConfirmButtonSize.x,
            ConfirmButtonSize.y);
        Rect resetRect = new Rect(
            confirmRect.x - 10f - SideButtonSize.x,
            buttonY,
            SideButtonSize.x,
            SideButtonSize.y);
        Rect cancelRect = new Rect(
            confirmRect.xMax + 10f,
            buttonY,
            SideButtonSize.x,
            SideButtonSize.y);

        Text.Font = GameFont.Small;
        if (Widgets.ButtonText(resetRect, "ResetButton".Translate()))
        {
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            for (int i = 0; i < transferables.Count; i++)
                transferables[i].ForceTo(0);
        }

        string confirmLabel = selectedCount > 0
            ? "LastAutumn_RoyalHearingDonationConfirmWithValue".Translate(selectedValue.ToStringMoney())
            : "LastAutumn_RoyalHearingDonationConfirmEmpty".Translate();

        if (Widgets.ButtonText(confirmRect, confirmLabel))
        {
            if (selectedCount <= 0 || selectedValue <= 0f)
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                Messages.Message("LastAutumn_RoyalHearingDonationSelectSomething".Translate(),
                    MessageTypeDefOf.RejectInput, historical: false);
            }
            else
            {
                ExecuteDonation();
            }
        }

        if (Widgets.ButtonText(cancelRect, "CancelButton".Translate()))
            Close();

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawHeader(Rect rect, float selectedValue, float projectedTotal, bool willComplete)
    {
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, 32f), questPart.DialogTitle);

        Text.Font = GameFont.Small;
        GUI.color = willComplete ? new Color(0.45f, 0.92f, 0.56f) : Color.white;
        string progressText = "LastAutumn_RoyalHearingDonationHeaderProgress".Translate(
            questPart.deliveredMarketValue.ToStringMoney(),
            questPart.targetMarketValue.ToStringMoney(),
            selectedValue.ToStringMoney(),
            projectedTotal.ToStringMoney());
        Widgets.Label(new Rect(rect.x, rect.y + 34f, rect.width, 24f), progressText);

        GUI.color = ColoredText.SubtleGrayColor;
        Widgets.Label(new Rect(rect.x, rect.y + 58f, rect.width, 26f), questPart.RequirementHint);

        GUI.color = Color.white;
        Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, rect.width);
    }

    private void ExecuteDonation()
    {
        float actualValue = 0f;
        int actualCount = 0;

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay tr = transferables[i];
            int count = tr.CountToTransfer;
            if (count <= 0)
                continue;

            TransferableUtility.Transfer(tr.things, count, (thing, _) =>
            {
                if (thing == null || thing.Destroyed)
                    return;

                actualValue += thing.GetInnerIfMinified().MarketValue * thing.stackCount;
                actualCount += thing.stackCount;
                thing.Destroy();
            });
        }

        if (actualCount <= 0 || actualValue <= 0f)
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
            Messages.Message("LastAutumn_RoyalHearingDonationSelectSomething".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            RebuildTransferables();
            return;
        }

        SoundDefOf.ExecuteTrade.PlayOneShotOnCamera();
        questPart.RecordDonation(actualValue, actualCount, map);
        Close(doCloseSound: false);
    }
}

public sealed class QuestNode_RoyalHearingEngineering : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_OverloadedSteamHub != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        slate.Set("resolvedQuestName", "LastAutumn_RoyalHearingEngineeringName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_RoyalHearingEngineeringDescription".Translate(
            QuestPart_RoyalHearingEngineering.RequiredRunHours).RawText);

        var part = quest.AddPart<QuestPart_RoyalHearingEngineering>();
        part.inSignalEnable = quest.InitiateSignal;
        part.kingdom = kingdom;
        part.mapParent = map?.Parent;
    }
}

public sealed class QuestPart_RoyalHearingEngineering : QuestPartActivable
{
    internal const int RequiredRunHours = 48;
    internal const int RequiredRunTicks = RequiredRunHours * GenDate.TicksPerHour;

    internal Faction kingdom;
    internal MapParent mapParent;
    private MonumentMarker monumentMarker;
    private Building_OverloadedSteamHub activeHub;
    private int elapsedRunTicks;
    private bool initialDropSent;

    internal Building_OverloadedSteamHub ActiveHub => activeHub;
    internal int ElapsedRunTicks => elapsedRunTicks;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (activeHub?.Spawned == true)
            {
                yield return activeHub;
                yield break;
            }

            if (monumentMarker != null && !monumentMarker.Destroyed)
            {
                if (monumentMarker.Spawned)
                {
                    yield return monumentMarker;
                }
                else if (monumentMarker.ParentHolder is Thing holder && holder.Spawned)
                {
                    yield return holder;
                }
                else if (monumentMarker.ParentHolder is Thing inner && inner.ParentHolder is Thing outer && outer.Spawned)
                {
                    yield return outer;
                }
            }
        }
    }

    public override string DescriptionPart
    {
        get
        {
            string hoursDone = (elapsedRunTicks / (float)GenDate.TicksPerHour).ToString("F1");
            string status;
            if (activeHub == null || activeHub.Destroyed || !activeHub.Spawned)
            {
                status = "LastAutumn_RoyalHearingEngineeringStatusAwaitingBuild".Translate();
            }
            else if (!activeHub.IsSwitchedOn)
            {
                status = "LastAutumn_RoyalHearingEngineeringStatusPausedOff".Translate();
            }
            else if (!activeHub.HasCoal)
            {
                status = "LastAutumn_RoyalHearingEngineeringStatusPausedNoCoal".Translate();
            }
            else
            {
                status = "LastAutumn_RoyalHearingEngineeringStatusRunning".Translate();
            }

            return "LastAutumn_RoyalHearingEngineeringProgress".Translate(hoursDone, RequiredRunHours, status);
        }
    }

    internal string FormatHubInspectString(Building_OverloadedSteamHub hub)
    {
        string hoursDone = (elapsedRunTicks / (float)GenDate.TicksPerHour).ToString("F1");
        string status;
        if (!hub.IsSwitchedOn)
            status = "LastAutumn_RoyalHearingEngineeringStatusPausedOff".Translate();
        else if (!hub.HasCoal)
            status = "LastAutumn_RoyalHearingEngineeringStatusPausedNoCoal".Translate();
        else
            status = "LastAutumn_RoyalHearingEngineeringStatusRunning".Translate();

        return "LastAutumn_RoyalHearingEngineeringInspect".Translate(hoursDone, RequiredRunHours, status);
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        if (!initialDropSent)
            TryDropMonumentMarker(isReplacement: false, hubWasDestroyed: false);
    }

    internal void TryBindHub(Building_OverloadedSteamHub hub)
    {
        if (hub == null || hub.Destroyed || !hub.Spawned || hub.Faction != Faction.OfPlayer)
            return;

        if (quest == null || quest.State != QuestState.Ongoing)
            return;

        if (activeHub == null || activeHub.Destroyed)
            activeHub = hub;
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (quest == null || quest.State != QuestState.Ongoing)
            return;

        if (!initialDropSent)
        {
            TryDropMonumentMarker(isReplacement: false, hubWasDestroyed: false);
            return;
        }

        if (activeHub == null)
        {
            TryFindExistingHub();
            if (activeHub == null && (monumentMarker == null || monumentMarker.Destroyed))
                TryDropMonumentMarker(isReplacement: true, hubWasDestroyed: false);
            return;
        }

        if (activeHub.Destroyed)
        {
            activeHub = null;
            if (monumentMarker != null && !monumentMarker.Destroyed)
                monumentMarker.Destroy();
            monumentMarker = null;

            TryDropMonumentMarker(isReplacement: true, hubWasDestroyed: true);
            return;
        }

        if (activeHub.Spawned && activeHub.IsActive)
        {
            elapsedRunTicks++;
            if (elapsedRunTicks >= RequiredRunTicks)
            {
                Map completionMap = activeHub.Map ?? ResolveMap();
                if (monumentMarker != null && !monumentMarker.Destroyed)
                    monumentMarker.Destroy();
                monumentMarker = null;

                Disable();
                quest.End(QuestEndOutcome.Success, sendLetter: true);
                Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyRoyalHearingDepartmentCompleted(
                    RoyalHearingDepartment.Engineering, completionMap);
            }
        }
    }

    private void TryFindExistingHub()
    {
        Map map = monumentMarker?.MapHeld ?? ResolveMap();
        if (map == null || LastAutumnDefs.LastAutumn_OverloadedSteamHub == null)
            return;

        List<Thing> hubs = map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_OverloadedSteamHub);
        for (int i = 0; i < hubs.Count; i++)
        {
            if (hubs[i] is Building_OverloadedSteamHub { Spawned: true, Destroyed: false } hub &&
                hub.Faction == Faction.OfPlayer)
            {
                activeHub = hub;
                return;
            }
        }
    }

    private bool TryDropMonumentMarker(bool isReplacement, bool hubWasDestroyed)
    {
        Map map = ResolveMap();
        if (map == null)
            return false;

        MonumentMarker marker = RoyalHearingUtility.CreateOverloadedSteamHubMonumentMarker();
        MinifiedThing minified = marker.MakeMinified();
        if (!RoyalHearingUtility.DropThing(map, minified, out IntVec3 landingCell))
        {
            minified.Destroy();
            return false;
        }

        monumentMarker = marker;
        initialDropSent = true;

        if (isReplacement)
        {
            string labelKey = hubWasDestroyed
                ? "LastAutumn_RoyalHearingEngineeringHubDestroyedLabel"
                : "LastAutumn_RoyalHearingEngineeringMarkerLostLabel";
            string textKey = hubWasDestroyed
                ? "LastAutumn_RoyalHearingEngineeringHubDestroyedText"
                : "LastAutumn_RoyalHearingEngineeringMarkerLostText";

            Find.LetterStack?.ReceiveLetter(
                labelKey.Translate(),
                textKey.Translate(),
                LetterDefOf.NeutralEvent,
                new TargetInfo(landingCell, map),
                relatedFaction: kingdom,
                quest: quest);
        }

        return true;
    }

    private Map ResolveMap()
    {
        if (mapParent?.HasMap == true && mapParent.Map.IsPlayerHome)
            return mapParent.Map;

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home != null)
            mapParent = home.Parent;
        return home;
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (monumentMarker != null && !monumentMarker.Destroyed)
            QuestPart_DestroyThingsOrPassToWorld.Destroy(monumentMarker);
        monumentMarker = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref monumentMarker, "monumentMarker");
        Scribe_References.Look(ref activeHub, "activeHub");
        Scribe_Values.Look(ref elapsedRunTicks, "elapsedRunTicks", 0);
        Scribe_Values.Look(ref initialDropSent, "initialDropSent", false);
    }
}
