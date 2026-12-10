using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed class Dialog_KingdomRecruitment : Window
{
    private enum RecruitmentTab
    {
        Basic,
        Advanced
    }

    private static readonly Texture2D SkillBarFillTex =
        SolidColorMaterials.NewSolidColorTexture(new Color(1f, 1f, 1f, 0.16f));
    private static readonly Texture2D SkillBarHighlightTex =
        SolidColorMaterials.NewSolidColorTexture(new Color(0.85f, 0.72f, 0.25f, 0.35f));
    private static readonly Texture2D SelectedCardTintTex =
        SolidColorMaterials.NewSolidColorTexture(new Color(0.22f, 0.65f, 0.35f, 0.14f));
    private static readonly Texture2D TargetSkillRowBgTex =
        SolidColorMaterials.NewSolidColorTexture(new Color(0.85f, 0.72f, 0.25f, 0.14f));
    private static readonly Color SelectedBorderColor = new Color(0.35f, 0.88f, 0.48f);
    private static readonly Color TargetSkillBorderColor = new Color(0.92f, 0.78f, 0.30f, 0.85f);
    private static readonly Color MutedTextColor = new Color(0.70f, 0.70f, 0.70f);

    private readonly Map map;
    private readonly Action onBackToComms;
    private readonly List<SkillDef> orderedSkills;

    private RecruitmentTab activeTab;
    private SkillDef selectedSkill;
    private Vector2 skillGridScroll;
    private Vector2 cardsScroll;

    public Dialog_KingdomRecruitment(Map map, Action onBackToComms = null)
    {
        this.map = map;
        this.onBackToComms = onBackToComms;
        orderedSkills = KingdomRecruitmentUtility.OrderedSkills();
        selectedSkill = SkillDefOf.Shooting ?? (orderedSkills.Count > 0 ? orderedSkills[0] : null);

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign?.ActiveAdvancedOffer != null && campaign.ActiveBasicOffer == null)
            activeTab = RecruitmentTab.Advanced;
        else
            activeTab = RecruitmentTab.Basic;

        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnAccept = false;
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(1100f, UI.screenWidth - 40f),
        Mathf.Min(740f, UI.screenHeight - 40f));

    public override void DoWindowContents(Rect inRect)
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null || LastAutumnCampaign.KingdomIsHostile ||
            KingdomGoodwillPenalties.AreAllContributionExchangesBlocked)
        {
            Close();
            return;
        }

        float headerHeight = 36f;
        DrawHeader(new Rect(inRect.x, inRect.y, inRect.width, headerHeight), campaign);

        float footerHeight = 32f;
        DrawFooter(new Rect(inRect.x, inRect.yMax - footerHeight, inRect.width, footerHeight));

        float tabTop = inRect.y + headerHeight + TabDrawer.TabHeight + 6f;
        Rect bodyRect = new Rect(inRect.x, tabTop, inRect.width, inRect.yMax - footerHeight - 10f - tabTop);
        Widgets.DrawMenuSection(bodyRect);

        var tabs = new List<TabRecord>
        {
            new TabRecord(GetBasicTabLabel(campaign), () => activeTab = RecruitmentTab.Basic, activeTab == RecruitmentTab.Basic),
            new TabRecord(GetAdvancedTabLabel(campaign), () => activeTab = RecruitmentTab.Advanced, activeTab == RecruitmentTab.Advanced)
        };
        TabDrawer.DrawTabs(bodyRect, tabs, maxTabWidth: 280f);

        Rect contentRect = bodyRect.ContractedBy(12f);
        if (activeTab == RecruitmentTab.Basic)
            DrawBasicTab(contentRect, campaign);
        else
            DrawAdvancedTab(contentRect, campaign);

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private string GetBasicTabLabel(LastAutumnCampaign campaign)
    {
        if (campaign.ActiveBasicOffer != null)
            return "LastAutumn_RecruitBasicTabPending".Translate();
        if (campaign.IsBasicRecruitmentFree)
            return "LastAutumn_RecruitBasicTabFree".Translate();
        return "LastAutumn_RecruitBasicTabCost".Translate(KingdomRecruitmentUtility.EffectiveBasicCost);
    }

    private string GetAdvancedTabLabel(LastAutumnCampaign campaign)
    {
        if (campaign.ActiveAdvancedOffer != null)
            return "LastAutumn_RecruitAdvancedTabPending".Translate();
        return "LastAutumn_RecruitAdvancedTabCost".Translate(KingdomRecruitmentUtility.EffectiveAdvancedCost);
    }

    private void DrawHeader(Rect rect, LastAutumnCampaign campaign)
    {
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;

        float rightX = rect.xMax;
        string balanceText = "LastAutumn_KingdomRadioExchangeBalance".Translate(campaign.KingdomContribution);
        float balanceWidth = Text.CalcSize(balanceText).x + 16f;
        Rect balanceRect = new Rect(rightX - balanceWidth, rect.y + 4f, balanceWidth, rect.height - 8f);
        Widgets.DrawHighlight(balanceRect);
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(balanceRect, balanceText);
        rightX = balanceRect.x - 10f;

        if (campaign.PendingRecruitArrivals.Count > 0)
        {
            int incomingCount = 0;
            int minTicks = int.MaxValue;
            int now = Find.TickManager.TicksGame;
            var tooltipLines = new List<string>();
            foreach (PendingRecruitArrival arrival in campaign.PendingRecruitArrivals)
            {
                if (arrival == null || arrival.pawns.Count == 0)
                    continue;

                incomingCount += arrival.pawns.Count;
                int remaining = Mathf.Max(0, arrival.arrivalTick - now);
                if (remaining < minTicks)
                    minTicks = remaining;

                string names = KingdomRecruitmentUtility.FormatPawnNames(arrival.pawns, full: false);
                tooltipLines.Add("LastAutumn_RecruitInTransitLine".Translate(names, remaining.ToStringTicksToPeriod()));
            }

            if (incomingCount > 0)
            {
                string etaText = minTicks.ToStringTicksToPeriod();
                string badgeText = "LastAutumn_RecruitInTransitBadge".Translate(incomingCount, etaText);
                float badgeWidth = Text.CalcSize(badgeText).x + 16f;
                Rect badgeRect = new Rect(rightX - badgeWidth, rect.y + 4f, badgeWidth, rect.height - 8f);
                GUI.color = new Color(0.75f, 0.95f, 0.78f);
                Widgets.DrawBoxSolidWithOutline(badgeRect, new Color(0.15f, 0.35f, 0.2f, 0.45f), new Color(0.35f, 0.75f, 0.45f, 0.7f));
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(badgeRect, badgeText);
                GUI.color = Color.white;
                TooltipHandler.TipRegion(badgeRect, string.Join("\n", tooltipLines));
                rightX = badgeRect.x - 10f;
            }
        }

        KingdomGoodwillPenaltyTier penaltyTier = KingdomGoodwillPenalties.GetCurrentTier();
        if (penaltyTier != KingdomGoodwillPenaltyTier.None)
        {
            bool severe = penaltyTier >= KingdomGoodwillPenaltyTier.Tier2;
            string penaltyText = "LastAutumn_RecruitPenaltySurchargeBadge".Translate(
                KingdomGoodwillPenalties.ContributionSurchargePercent);
            float penaltyWidth = Text.CalcSize(penaltyText).x + 16f;
            Rect penaltyRect = new Rect(rightX - penaltyWidth, rect.y + 4f, penaltyWidth, rect.height - 8f);
            Color bgColor = severe
                ? new Color(0.32f, 0.10f, 0.10f, 0.75f)
                : new Color(0.30f, 0.22f, 0.08f, 0.75f);
            Color borderColor = severe
                ? new Color(0.96f, 0.40f, 0.38f, 0.85f)
                : new Color(0.95f, 0.72f, 0.28f, 0.85f);
            Widgets.DrawBoxSolidWithOutline(penaltyRect, bgColor, borderColor);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = severe ? new Color(1f, 0.52f, 0.50f) : new Color(1f, 0.84f, 0.42f);
            Widgets.Label(penaltyRect, penaltyText);
            GUI.color = Color.white;
            TooltipHandler.TipRegion(penaltyRect, KingdomGoodwillPenalties.BuildInspectSummary(penaltyTier));
            rightX = penaltyRect.x - 10f;
        }

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(rect.x, rect.y, Mathf.Max(140f, rightX - rect.x), rect.height),
            "LastAutumn_RecruitWindowTitle".Translate());

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawFooter(Rect rect)
    {
        Text.Font = GameFont.Small;
        if (onBackToComms != null)
        {
            Rect backRect = new Rect(rect.x, rect.y, 130f, rect.height);
            if (Widgets.ButtonText(backRect, "LastAutumn_KingdomRadioBack".Translate()))
            {
                Close();
                onBackToComms();
                return;
            }
        }

        Rect closeRect = new Rect(rect.xMax - 120f, rect.y, 120f, rect.height);
        if (Widgets.ButtonText(closeRect, "CloseButton".Translate()))
            Close();
    }

    private void DrawBasicTab(Rect rect, LastAutumnCampaign campaign)
    {
        if (campaign.ActiveBasicOffer != null)
        {
            DrawOfferSelection(rect, campaign, campaign.ActiveBasicOffer);
            return;
        }

        float cardWidth = Mathf.Min(640f, rect.width);
        float cardHeight = 290f;
        Rect panel = new Rect(
            rect.center.x - cardWidth * 0.5f,
            rect.y + Mathf.Max(16f, (rect.height - cardHeight) * 0.35f),
            cardWidth,
            cardHeight);
        Widgets.DrawMenuSection(panel);
        Rect inner = panel.ContractedBy(20f);

        float curY = inner.y;
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(new Rect(inner.x, curY, inner.width, 32f), "LastAutumn_RecruitBasicTitle".Translate());
        curY += 40f;

        int basicCost = KingdomRecruitmentUtility.EffectiveBasicCost;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        string desc = "LastAutumn_RecruitBasicDesc".Translate(
            basicCost,
            KingdomRecruitmentUtility.BasicCandidateCount,
            KingdomRecruitmentUtility.BasicMaxSelections);
        float descHeight = Text.CalcHeight(desc, inner.width);
        Widgets.Label(new Rect(inner.x, curY, inner.width, descHeight), desc);
        curY += descHeight + 16f;

        bool isFree = campaign.IsBasicRecruitmentFree;
        string statusText = isFree
            ? "LastAutumn_RecruitFreeReady".Translate().Resolve()
            : "LastAutumn_RecruitFreeCooldown".Translate(
                campaign.FreeBasicRecruitCooldownRemaining.ToStringTicksToPeriod(),
                basicCost).Resolve();
        Rect statusRect = new Rect(inner.x, curY, inner.width, 32f);
        Widgets.DrawBoxSolidWithOutline(
            statusRect,
            isFree ? new Color(0.15f, 0.35f, 0.2f, 0.35f) : new Color(0.25f, 0.25f, 0.25f, 0.35f),
            isFree ? new Color(0.35f, 0.8f, 0.45f, 0.7f) : new Color(0.55f, 0.55f, 0.55f, 0.6f));
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = isFree ? new Color(0.65f, 1f, 0.72f) : Color.white;
        Widgets.Label(statusRect, statusText);
        GUI.color = Color.white;
        curY += 48f;

        bool canAfford = isFree || campaign.KingdomContribution >= basicCost;
        string buttonLabel = isFree
            ? "LastAutumn_RecruitBasicStartFree".Translate(KingdomRecruitmentUtility.BasicCandidateCount)
            : "LastAutumn_RecruitBasicStartPaid".Translate(
                basicCost,
                KingdomRecruitmentUtility.BasicCandidateCount);

        Rect buttonRect = new Rect(inner.center.x - 160f, inner.yMax - 42f, 320f, 40f);
        if (!canAfford)
            GUI.color = MutedTextColor;

        if (Widgets.ButtonText(buttonRect, buttonLabel))
        {
            if (KingdomRecruitmentUtility.TryStartBasicRecruitment(map, campaign, out string failReason))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            else if (!failReason.NullOrEmpty())
            {
                Messages.Message(failReason, MessageTypeDefOf.RejectInput, historical: false);
            }
        }
        GUI.color = Color.white;
    }

    private void DrawAdvancedTab(Rect rect, LastAutumnCampaign campaign)
    {
        if (campaign.ActiveAdvancedOffer != null)
        {
            DrawOfferSelection(rect, campaign, campaign.ActiveAdvancedOffer);
            return;
        }

        float curY = rect.y;
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.Label(new Rect(rect.x, curY, rect.width, 30f), "LastAutumn_RecruitAdvancedTitle".Translate());
        curY += 34f;

        int advancedCost = KingdomRecruitmentUtility.EffectiveAdvancedCost;

        Text.Font = GameFont.Small;
        string desc = "LastAutumn_RecruitAdvancedDesc".Translate(
            advancedCost,
            KingdomRecruitmentUtility.AdvancedCandidateCount,
            KingdomRecruitmentUtility.AdvancedMinSkillLevel,
            KingdomRecruitmentUtility.AdvancedMaxSkillLevel);
        float descHeight = Text.CalcHeight(desc, rect.width);
        Widgets.Label(new Rect(rect.x, curY, rect.width, descHeight), desc);
        curY += descHeight + 12f;

        Text.Font = GameFont.Small;
        GUI.color = ColoredText.SubtleGrayColor;
        Widgets.Label(new Rect(rect.x, curY, rect.width, 22f), "LastAutumn_RecruitPickSkillPrompt".Translate());
        GUI.color = Color.white;
        curY += 26f;

        float bottomBarHeight = 56f;
        Rect gridOuterRect = new Rect(rect.x, curY, rect.width, rect.yMax - bottomBarHeight - curY - 8f);
        DrawSkillSelectorGrid(gridOuterRect);

        bool canAfford = campaign.KingdomContribution >= advancedCost;
        string skillName = selectedSkill?.skillLabel.CapitalizeFirst() ?? "-";
        Rect ctaRect = new Rect(rect.center.x - 190f, rect.yMax - 44f, 380f, 40f);

        if (!canAfford)
        {
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = ColorLibrary.RedReadable;
            Widgets.Label(new Rect(rect.x, ctaRect.y - 20f, rect.width, 18f),
                "LastAutumn_RecruitNeedMoreContribution".Translate(
                    advancedCost, campaign.KingdomContribution));
            GUI.color = MutedTextColor;
        }

        Text.Font = GameFont.Small;
        if (Widgets.ButtonText(ctaRect, "LastAutumn_RecruitAdvancedStart".Translate(
            advancedCost, skillName, KingdomRecruitmentUtility.AdvancedCandidateCount)))
        {
            if (KingdomRecruitmentUtility.TryStartAdvancedRecruitment(map, campaign, selectedSkill, out string failReason))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            else if (!failReason.NullOrEmpty())
            {
                Messages.Message(failReason, MessageTypeDefOf.RejectInput, historical: false);
            }
        }

        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawSkillSelectorGrid(Rect outerRect)
    {
        const int columns = 4;
        const float gap = 10f;
        const float cellHeight = 56f;

        int rows = Mathf.CeilToInt(orderedSkills.Count / (float)columns);
        float totalHeight = rows * cellHeight + Mathf.Max(0, rows - 1) * gap;
        bool needsScroll = totalHeight > outerRect.height;
        float contentWidth = needsScroll ? outerRect.width - 18f : outerRect.width;
        float cellWidth = (contentWidth - (columns - 1) * gap) / columns;

        if (needsScroll)
            Widgets.BeginScrollView(outerRect, ref skillGridScroll, new Rect(0f, 0f, contentWidth, totalHeight));

        float baseX = needsScroll ? 0f : outerRect.x;
        float baseY = needsScroll ? 0f : outerRect.y;

        for (int i = 0; i < orderedSkills.Count; i++)
        {
            SkillDef skill = orderedSkills[i];
            int col = i % columns;
            int row = i / columns;
            Rect tile = new Rect(
                baseX + col * (cellWidth + gap),
                baseY + row * (cellHeight + gap),
                cellWidth,
                cellHeight);

            bool isSelected = skill == selectedSkill;
            Widgets.DrawBoxSolidWithOutline(
                tile,
                isSelected ? new Color(0.24f, 0.45f, 0.28f, 0.55f) : new Color(0.16f, 0.17f, 0.19f, 0.75f),
                isSelected ? SelectedBorderColor : new Color(0.38f, 0.40f, 0.43f, 0.8f),
                isSelected ? 2 : 1);

            if (Mouse.IsOver(tile))
                Widgets.DrawHighlight(tile);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = isSelected ? new Color(0.85f, 1f, 0.85f) : Color.white;
            string label = isSelected ? "✓ " + skill.skillLabel.CapitalizeFirst() : skill.skillLabel.CapitalizeFirst();
            Widgets.Label(tile.ContractedBy(6f), label);
            GUI.color = Color.white;

            if (!skill.description.NullOrEmpty())
                TooltipHandler.TipRegion(tile, skill.skillLabel.CapitalizeFirst() + "\n\n" + skill.description);

            if (Widgets.ButtonInvisible(tile))
            {
                selectedSkill = skill;
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        if (needsScroll)
            Widgets.EndScrollView();

        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawOfferSelection(Rect rect, LastAutumnCampaign campaign, KingdomRecruitOffer offer)
    {
        int maxSelections = offer.MaxSelections;
        int selectedCount = offer.selectedIndices.Count;

        float topBarHeight = 28f;
        Rect topBar = new Rect(rect.x, rect.y, rect.width, topBarHeight);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        string headerPrompt = offer.isAdvanced && offer.targetSkill != null
            ? "LastAutumn_RecruitAdvancedSelectPrompt".Translate(
                offer.targetSkill.skillLabel.CapitalizeFirst(),
                KingdomRecruitmentUtility.AdvancedMinSkillLevel,
                KingdomRecruitmentUtility.AdvancedMaxSkillLevel,
                selectedCount,
                maxSelections)
            : "LastAutumn_RecruitBasicSelectPrompt".Translate(
                offer.candidates.Count,
                selectedCount,
                maxSelections);
        Widgets.Label(topBar, headerPrompt);

        float bottomActionHeight = 40f;
        Rect actionBar = new Rect(rect.x, rect.yMax - bottomActionHeight, rect.width, bottomActionHeight);
        DrawSelectionActionBar(actionBar, campaign, offer, selectedCount, maxSelections);

        Rect cardsOuter = new Rect(rect.x, topBar.yMax + 6f, rect.width, actionBar.y - (topBar.yMax + 6f) - 8f);
        DrawCandidateCards(cardsOuter, offer);
    }

    private void DrawSelectionActionBar(Rect rect, LastAutumnCampaign campaign, KingdomRecruitOffer offer,
        int selectedCount, int maxSelections)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = ColoredText.SubtleGrayColor;
        Widgets.Label(new Rect(rect.x, rect.y, rect.width - 370f, rect.height),
            "LastAutumn_RecruitArrivalHint".Translate());
        GUI.color = Color.white;

        Text.Font = GameFont.Small;
        Rect confirmRect = new Rect(rect.xMax - 190f, rect.y + 3f, 190f, 34f);
        Rect abandonRect = new Rect(confirmRect.x - 160f, rect.y + 3f, 150f, 34f);

        if (Widgets.ButtonText(abandonRect, "LastAutumn_RecruitAbandonButton".Translate()))
        {
            offer.selectedIndices.Clear();
            KingdomRecruitmentUtility.ConfirmOffer(map, campaign, offer);
            SoundDefOf.Click.PlayOneShotOnCamera();
            return;
        }

        if (selectedCount == 0)
        {
            GUI.color = MutedTextColor;
            TooltipHandler.TipRegion(confirmRect, "LastAutumn_RecruitConfirmNeedSelection".Translate());
        }

        if (Widgets.ButtonText(confirmRect, "LastAutumn_RecruitConfirmButton".Translate(selectedCount, maxSelections)))
        {
            if (selectedCount == 0)
            {
                Messages.Message("LastAutumn_RecruitConfirmNeedSelection".Translate(),
                    MessageTypeDefOf.RejectInput, historical: false);
            }
            else
            {
                KingdomRecruitmentUtility.ConfirmOffer(map, campaign, offer);
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
            }
        }
        GUI.color = Color.white;
    }

    private void DrawCandidateCards(Rect outerRect, KingdomRecruitOffer offer)
    {
        int count = offer.candidates.Count;
        if (count == 0)
            return;

        float gap = offer.isAdvanced ? 14f : 8f;
        float rowHeight = offer.isAdvanced ? 22f : 20f;
        float skillsBlockHeight = orderedSkills.Count * rowHeight;
        float requiredCardHeight = 68f + 78f + skillsBlockHeight + 44f;

        bool needsScroll = requiredCardHeight > outerRect.height;
        float contentWidth = needsScroll ? outerRect.width - 18f : outerRect.width;
        float cardHeight = Mathf.Max(requiredCardHeight, outerRect.height);

        float maxCardWidth = offer.isAdvanced ? 310f : 240f;
        float rawCardWidth = (contentWidth - (count - 1) * gap) / count;
        float cardWidth = Mathf.Min(maxCardWidth, rawCardWidth);
        float totalCardsWidth = count * cardWidth + (count - 1) * gap;
        float startX = (needsScroll ? 0f : outerRect.x) + Mathf.Max(0f, (contentWidth - totalCardsWidth) * 0.5f);
        float startY = needsScroll ? 0f : outerRect.y;

        if (needsScroll)
            Widgets.BeginScrollView(outerRect, ref cardsScroll, new Rect(0f, 0f, contentWidth, cardHeight));

        for (int i = 0; i < count; i++)
        {
            Pawn pawn = offer.candidates[i];
            if (pawn == null)
                continue;

            Rect cardRect = new Rect(startX + i * (cardWidth + gap), startY, cardWidth, cardHeight);
            DrawSingleCandidateCard(cardRect, offer, i, pawn, rowHeight);
        }

        if (needsScroll)
            Widgets.EndScrollView();
    }

    private void DrawSingleCandidateCard(Rect cardRect, KingdomRecruitOffer offer, int index, Pawn pawn, float skillRowHeight)
    {
        bool isSelected = offer.selectedIndices.Contains(index);
        Widgets.DrawMenuSection(cardRect);
        if (isSelected)
        {
            GUI.DrawTexture(cardRect, SelectedCardTintTex);
            GUI.color = SelectedBorderColor;
            Widgets.DrawBox(cardRect, 2);
            GUI.color = Color.white;
        }
        else if (Mouse.IsOver(cardRect))
        {
            Widgets.DrawHighlight(cardRect);
        }

        Rect inner = cardRect.ContractedBy(8f);
        float curY = inner.y;

        // 1. Header: Portrait + Name/Age/Backstory + Info button
        float portraitSize = offer.isAdvanced ? 60f : 52f;
        Rect portraitRect = new Rect(inner.x, curY, portraitSize, portraitSize);
        GUI.DrawTexture(portraitRect, PortraitsCache.Get(
            pawn, new Vector2(portraitSize, portraitSize), Rot4.South, default, 1f));

        Rect infoBtnRect = new Rect(inner.xMax - 24f, curY, 24f, 24f);
        bool clickedInfo = Widgets.InfoCardButton(infoBtnRect.x, infoBtnRect.y, pawn);

        float textLeft = portraitRect.xMax + 6f;
        float nameWidth = infoBtnRect.x - textLeft - 2f;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        string shortName = pawn.Name?.ToStringShort ?? pawn.LabelShort;
        Rect nameRect = new Rect(textLeft, curY, nameWidth, 22f);
        GUI.color = isSelected ? new Color(0.75f, 1f, 0.80f) : Color.white;
        Widgets.Label(nameRect, shortName.Truncate(nameWidth));
        GUI.color = Color.white;
        if (pawn.Name != null)
            TooltipHandler.TipRegion(nameRect, pawn.Name.ToStringFull);

        Text.Font = GameFont.Tiny;
        GUI.color = MutedTextColor;
        string ageGender = "LastAutumn_RecruitAgeGender".Translate(
            pawn.ageTracker.AgeBiologicalYears,
            pawn.GetGenderLabel());
        Widgets.Label(new Rect(textLeft, curY + 21f, inner.xMax - textLeft, 18f), ageGender);

        string backstoryTitle = pawn.story?.TitleCap ?? string.Empty;
        Rect storyRect = new Rect(textLeft, curY + 38f, inner.xMax - textLeft, 18f);
        Widgets.Label(storyRect, backstoryTitle.Truncate(storyRect.width));
        GUI.color = Color.white;
        if (!backstoryTitle.NullOrEmpty())
            TooltipHandler.TipRegion(storyRect, BuildBackstoryTooltip(pawn));

        curY += Mathf.Max(portraitSize, 58f) + 6f;

        // 2. Traits, work disables, and health summary
        DrawTraitsAndStatus(new Rect(inner.x, curY, inner.width, 74f), pawn);
        curY += 76f;

        // 3. Skills list
        float skillsTotalHeight = orderedSkills.Count * skillRowHeight;
        DrawSkillsBlock(new Rect(inner.x, curY, inner.width, skillsTotalHeight), pawn, offer, skillRowHeight);

        // 4. Bottom select toggle button
        Rect buttonRect = new Rect(inner.x, inner.yMax - 30f, inner.width, 30f);
        string btnLabel;
        if (isSelected)
        {
            btnLabel = "LastAutumn_RecruitCardSelected".Translate();
            GUI.color = new Color(0.65f, 1f, 0.72f);
        }
        else if (!offer.isAdvanced && offer.selectedIndices.Count >= offer.MaxSelections)
        {
            btnLabel = "LastAutumn_RecruitCardLimitReached".Translate(offer.selectedIndices.Count, offer.MaxSelections);
            GUI.color = MutedTextColor;
        }
        else if (offer.isAdvanced && offer.selectedIndices.Count > 0)
        {
            btnLabel = "LastAutumn_RecruitCardSwitch".Translate();
        }
        else
        {
            btnLabel = "LastAutumn_RecruitCardSelect".Translate();
        }

        bool clickedButton = Widgets.ButtonText(buttonRect, btnLabel);
        GUI.color = Color.white;

        // Click anywhere on card (excluding InfoCard button) or on bottom button to toggle selection.
        bool clickedCard = !clickedInfo && !Mouse.IsOver(infoBtnRect) &&
            Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
            Mouse.IsOver(cardRect) && !Mouse.IsOver(buttonRect);
        if (clickedCard)
            Event.current.Use();

        if (clickedButton || clickedCard)
            ToggleCandidateSelection(offer, index);
    }

    private void DrawTraitsAndStatus(Rect rect, Pawn pawn)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        float curY = rect.y;

        // Traits
        List<Trait> traits = pawn.story?.traits?.allTraits;
        string traitsLine;
        if (traits != null && traits.Count > 0)
        {
            var traitLabels = new List<string>(traits.Count);
            for (int i = 0; i < traits.Count; i++)
                traitLabels.Add(traits[i].LabelCap);
            traitsLine = "LastAutumn_RecruitTraitsLine".Translate(traitLabels.ToCommaList());
        }
        else
        {
            traitsLine = "LastAutumn_RecruitTraitsNone".Translate();
        }
        Rect traitsRect = new Rect(rect.x, curY, rect.width, 32f);
        Widgets.Label(traitsRect, traitsLine.Truncate(rect.width * 1.9f));
        if (traits != null && traits.Count > 0)
        {
            var tipParts = new List<string>(traits.Count);
            for (int i = 0; i < traits.Count; i++)
                tipParts.Add(traits[i].LabelCap + "\n" + traits[i].TipString(pawn));
            TooltipHandler.TipRegion(traitsRect, string.Join("\n\n", tipParts));
        }
        curY += 34f;

        // Disabled work
        string disabledText = FormatDisabledWorkTags(pawn);
        Rect workRect = new Rect(rect.x, curY, rect.width, 18f);
        if (!disabledText.NullOrEmpty())
        {
            GUI.color = new Color(1f, 0.68f, 0.45f);
            string line = "LastAutumn_RecruitIncapableLine".Translate(disabledText);
            Widgets.Label(workRect, line.Truncate(rect.width));
            TooltipHandler.TipRegion(workRect, line);
            GUI.color = Color.white;
        }
        else
        {
            GUI.color = MutedTextColor;
            Widgets.Label(workRect, "LastAutumn_RecruitIncapableNone".Translate());
            GUI.color = Color.white;
        }
        curY += 19f;

        // Health summary
        var visibleHediffs = new List<Hediff>();
        List<Hediff> allHediffs = pawn.health?.hediffSet?.hediffs;
        if (allHediffs != null)
        {
            for (int i = 0; i < allHediffs.Count; i++)
            {
                if (allHediffs[i].Visible)
                    visibleHediffs.Add(allHediffs[i]);
            }
        }
        Rect healthRect = new Rect(rect.x, curY, rect.width, 18f);
        if (visibleHediffs.Count > 0)
        {
            GUI.color = new Color(1f, 0.78f, 0.45f);
            Widgets.Label(healthRect, "LastAutumn_RecruitHealthIssues".Translate(visibleHediffs.Count));
            var healthLines = new List<string>(visibleHediffs.Count);
            for (int i = 0; i < visibleHediffs.Count; i++)
            {
                Hediff h = visibleHediffs[i];
                healthLines.Add(h.Part != null ? $"{h.LabelCap} ({h.Part.LabelCap})" : h.LabelCap.ToString());
            }
            TooltipHandler.TipRegion(healthRect, string.Join("\n", healthLines));
            GUI.color = Color.white;
        }
        else
        {
            GUI.color = new Color(0.65f, 0.88f, 0.70f);
            Widgets.Label(healthRect, "LastAutumn_RecruitHealthGood".Translate());
            GUI.color = Color.white;
        }
    }

    private void DrawSkillsBlock(Rect rect, Pawn pawn, KingdomRecruitOffer offer, float rowHeight)
    {
        if (pawn.skills == null)
            return;

        float labelWidth = offer.isAdvanced ? 96f : Mathf.Clamp(rect.width * 0.44f, 62f, 84f);
        float passionSize = 16f;
        float levelWidth = 24f;

        for (int i = 0; i < orderedSkills.Count; i++)
        {
            SkillDef skillDef = orderedSkills[i];
            SkillRecord skill = pawn.skills.GetSkill(skillDef);
            if (skill == null)
                continue;

            Rect row = new Rect(rect.x, rect.y + i * rowHeight, rect.width, rowHeight);
            bool isTarget = offer.isAdvanced && skillDef == offer.targetSkill;

            if (isTarget)
            {
                GUI.DrawTexture(row, TargetSkillRowBgTex);
                GUI.color = TargetSkillBorderColor;
                Widgets.DrawBox(row, 1);
                GUI.color = Color.white;
            }
            else if (Mouse.IsOver(row))
            {
                GUI.DrawTexture(row, TexUI.HighlightTex);
            }

            Text.Font = offer.isAdvanced ? GameFont.Small : GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = skill.TotallyDisabled
                ? MutedTextColor
                : (isTarget ? new Color(1f, 0.94f, 0.65f) : Color.white);

            Rect labelRect = new Rect(row.x + 3f, row.y, labelWidth, row.height);
            Widgets.Label(labelRect, skillDef.skillLabel.CapitalizeFirst().Truncate(labelWidth));

            Rect passionRect = new Rect(labelRect.xMax + 2f, row.y + (row.height - passionSize) * 0.5f, passionSize, passionSize);
            if (!skill.TotallyDisabled && skill.passion > Passion.None)
            {
                Texture2D icon = skill.passion == Passion.Major ? SkillUI.PassionMajorIcon : SkillUI.PassionMinorIcon;
                if (icon != null)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(passionRect, icon);
                }
            }

            float barLeft = passionRect.xMax + 3f;
            float barWidth = Mathf.Max(20f, row.xMax - barLeft - 2f);
            Rect barRect = new Rect(barLeft, row.y + 2f, barWidth, row.height - 4f);
            int level = skill.GetLevel();
            if (!skill.TotallyDisabled)
            {
                float fill = Mathf.Max(0.02f, level / 20f);
                Texture2D fillTex = isTarget || level >= 10 ? SkillBarHighlightTex : SkillBarFillTex;
                Widgets.FillableBar(barRect, fill, fillTex, null, doBorder: false);
            }

            Rect numRect = new Rect(row.xMax - levelWidth - 3f, row.y, levelWidth, row.height);
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = skill.TotallyDisabled
                ? MutedTextColor
                : (isTarget ? new Color(1f, 0.94f, 0.65f) : (level >= 10 ? new Color(0.75f, 0.98f, 0.78f) : Color.white));
            Widgets.Label(numRect, skill.TotallyDisabled ? "-" : level.ToStringCached());

            GUI.color = Color.white;
            TooltipHandler.TipRegion(row, BuildSkillTooltip(skill));
        }

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
    }

    private static void ToggleCandidateSelection(KingdomRecruitOffer offer, int index)
    {
        if (offer.selectedIndices.Contains(index))
        {
            offer.selectedIndices.Remove(index);
            SoundDefOf.Checkbox_TurnedOff.PlayOneShotOnCamera();
            return;
        }

        if (offer.isAdvanced)
        {
            offer.selectedIndices.Clear();
            offer.selectedIndices.Add(index);
            SoundDefOf.Checkbox_TurnedOn.PlayOneShotOnCamera();
            return;
        }

        if (offer.selectedIndices.Count >= offer.MaxSelections)
        {
            Messages.Message("LastAutumn_RecruitLimitExceeded".Translate(offer.MaxSelections),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        offer.selectedIndices.Add(index);
        SoundDefOf.Checkbox_TurnedOn.PlayOneShotOnCamera();
    }

    private static string BuildBackstoryTooltip(Pawn pawn)
    {
        var lines = new List<string>();
        if (pawn.story?.Childhood != null)
            lines.Add(pawn.story.Childhood.TitleCapFor(pawn.gender) + ": " + pawn.story.Childhood.FullDescriptionFor(pawn).Resolve());
        if (pawn.story?.Adulthood != null)
            lines.Add(pawn.story.Adulthood.TitleCapFor(pawn.gender) + ": " + pawn.story.Adulthood.FullDescriptionFor(pawn).Resolve());
        return string.Join("\n\n", lines);
    }

    private static string FormatDisabledWorkTags(Pawn pawn)
    {
        WorkTags disabled = pawn.CombinedDisabledWorkTags;
        if (disabled == WorkTags.None)
            return string.Empty;

        var labels = new List<string>();
        foreach (WorkTags tag in Enum.GetValues(typeof(WorkTags)))
        {
            int bits = (int)tag;
            if (bits == 0 || (bits & (bits - 1)) != 0)
                continue;
            if ((disabled & tag) != 0)
                labels.Add(tag.LabelTranslated().CapitalizeFirst());
        }
        return labels.ToCommaList();
    }

    private static string BuildSkillTooltip(SkillRecord skill)
    {
        string header = $"{skill.def.skillLabel.CapitalizeFirst()}: ";
        if (skill.TotallyDisabled)
            return header + "DisabledLower".Translate() + "\n\n" + skill.def.description;

        string passionLabel = skill.passion.GetLabel();
        string levelLine = $"{header}{skill.GetLevel()} ({passionLabel})";
        if (skill.Aptitude != 0)
            levelLine += $"\n{"StatsReport_BaseValue".Translate()}: {skill.levelInt} ({(skill.Aptitude > 0 ? "+" : "")}{skill.Aptitude})";

        return levelLine + "\n\n" + skill.def.description;
    }
}
