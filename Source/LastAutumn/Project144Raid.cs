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
using Verse.Sound;

namespace LastAutumn;

public sealed class QuestNode_Project144Raid : QuestNode
{
    // Placeholder reward / penalty values for betrayal, victory, and failure.
    internal const int BetrayalContributionReward = 500;
    internal const int BetrayalKingdomGoodwillReward = 50;
    internal const int VictoryRebelGoodwillReward = 30;
    internal const int FailureRebelGoodwillPenalty = 20;
    internal const int RadioExposedKingdomGoodwillPenalty = 200;

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_RatkinRebelArmy != null &&
        LastAutumnDefs.LastAutumn_Project144Site != null &&
        LastAutumnDefs.LastAutumn_Project144Part != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        slate.Set("resolvedQuestName", "LastAutumn_Project144RaidName".Translate().RawText);
        slate.Set("resolvedQuestDescription",
            "LastAutumn_Project144RaidDescription".Translate(Faction.OfPlayer?.Name ?? "Project 143").RawText);

        var part = QuestGen.quest.AddPart<QuestPart_Project144Raid>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        part.kingdom = kingdom;
        part.rebels = rebels;
    }
}

public sealed class QuestPart_Project144Raid : QuestPartActivable
{
    internal string siteTag;
    internal Faction kingdom;
    internal Faction rebels;
    internal Site_Project144 site;

    private bool siteEntered;
    private bool betrayalExecuted;

    internal bool HasEnteredSiteMap => siteEntered || site?.HasMap == true;

    internal bool CanBetrayToKingdom
    {
        get
        {
            if (quest?.State != QuestState.Ongoing || betrayalExecuted || HasEnteredSiteMap)
                return false;

            if (LastAutumnCampaign.KingdomIsHostile)
                return false;

            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            if (campaign?.CurrentChapter?.number >= 5)
                return false;

            return true;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site?.Spawned == true)
                yield return site;
        }
    }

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

    public override string DescriptionPart
    {
        get
        {
            if (quest?.State != QuestState.Ongoing)
                return null;

            MapComponent_Project144Raid comp = site?.HasMap == true
                ? site.Map.GetComponent<MapComponent_Project144Raid>()
                : null;
            return comp?.GetStatusInspectString();
        }
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        TrySpawnSite();
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (quest?.State != QuestState.Ongoing)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (ticks % 30 == 0)
        {
            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            if (campaign?.CurrentChapter?.number >= 5)
            {
                NotifyChapter5Expired();
                return;
            }
        }

        if (site == null && (ticks - EnableTick) % GenDate.TicksPerHour == 0)
            TrySpawnSite();
    }

    private void TrySpawnSite()
    {
        if (site != null)
            return;

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null || !TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 2, 10,
                selectLandmarkChance: 0f,
                validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                    Find.WorldReachability.CanReach(home.Tile, t)))
        {
            return;
        }

        site = (Site_Project144)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_Project144Part,
            tile,
            faction: null,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_Project144Site);
        site.doorsAlwaysOpenForPlayerPawns = true;
        site.linkedQuest = quest;
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
    }

    internal void NotifySiteMapEntered()
    {
        siteEntered = true;
    }

    internal bool ExecuteBetrayal(out int actualGoodwillGain)
    {
        actualGoodwillGain = 0;
        if (!CanBetrayToKingdom)
            return false;

        betrayalExecuted = true;
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();

        campaign?.AddKingdomContribution(QuestNode_Project144Raid.BetrayalContributionReward);

        if (resolvedKingdom != null && Faction.OfPlayer != null)
        {
            int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                resolvedKingdom,
                QuestNode_Project144Raid.BetrayalKingdomGoodwillReward,
                reason: LastAutumnDefs.LastAutumn_Project144BetrayedRebels,
                canSendMessage: true,
                canSendHostilityLetter: false);
            actualGoodwillGain = Math.Max(0, actualDelta);
        }

        campaign?.LockRebelsPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_Project144BetrayedRebelsHostile);

        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
        }

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144BetrayalLetterLabel".Translate(),
            "LastAutumn_Project144BetrayalLetterText".Translate(
                QuestNode_Project144Raid.BetrayalContributionReward,
                actualGoodwillGain),
            LetterDefOf.NeutralEvent,
            LookTargets.Invalid,
            relatedFaction: resolvedKingdom,
            quest: quest);

        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Fail, sendLetter: false);

        return true;
    }

    internal void NotifyChapter5Expired()
    {
        if (quest == null || (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted))
            return;

        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
        }

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144ExpiredChapter5Label".Translate(),
            "LastAutumn_Project144ExpiredChapter5Text".Translate(),
            LetterDefOf.NegativeEvent,
            site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
            relatedFaction: rebels,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal void NotifyVictory(GlobalTargetInfo? lookTarget)
    {
        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
        }

        if (quest?.State != QuestState.Ongoing)
            return;

        Faction resolvedRebels = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        int actualDelta = LastAutumnCampaign.TryAffectRebelGoodwill(
            QuestNode_Project144Raid.VictoryRebelGoodwillReward,
            LastAutumnDefs.LastAutumn_Project144RaidSuccess,
            lookTarget,
            resolvedRebels);
        int actualGain = Math.Max(0, actualDelta);

        LookTargets look = lookTarget.HasValue && lookTarget.Value.IsValid
            ? new LookTargets(lookTarget.Value)
            : (site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144VictoryLabel".Translate(),
            "LastAutumn_Project144VictoryText".Translate(actualGain),
            LetterDefOf.PositiveEvent,
            look,
            relatedFaction: resolvedRebels,
            quest: quest);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal void NotifyFailure(string labelKey, string textKey, GlobalTargetInfo? lookTarget, bool allowReform)
    {
        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            if (allowReform)
                site.allowCaravanReform = true;
        }

        if (quest?.State != QuestState.Ongoing)
            return;

        Faction resolvedRebels = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        LastAutumnCampaign.TryAffectRebelGoodwill(
            -QuestNode_Project144Raid.FailureRebelGoodwillPenalty,
            LastAutumnDefs.LastAutumn_Project144RaidFailed,
            lookTarget,
            resolvedRebels);

        LookTargets look = lookTarget.HasValue && lookTarget.Value.IsValid
            ? new LookTargets(lookTarget.Value)
            : (site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid);

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(QuestNode_Project144Raid.FailureRebelGoodwillPenalty),
            LetterDefOf.NegativeEvent,
            look,
            relatedFaction: resolvedRebels,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (site == null)
            return;

        site.questEndedAwaitingExit = true;
        site.allowCaravanReform = true;
        if (!site.HasMap)
            QuestPart_DestroyWorldObject.TryRemove(site);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref siteTag, "siteTag");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_References.Look(ref site, "site");
        Scribe_Values.Look(ref siteEntered, "siteEntered", false);
        Scribe_Values.Look(ref betrayalExecuted, "betrayalExecuted", false);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && site != null)
            site.linkedQuest = quest;
    }
}

public sealed class Site_Project144 : Site
{
    internal Quest linkedQuest;
    internal bool questEndedAwaitingExit;
    internal bool allowCaravanReform;

    public override AcceptanceReport CanBeSettled => false;

    internal bool CanAllowCaravanReform =>
        allowCaravanReform ||
        (HasMap && Map.GetComponent<MapComponent_Project144Raid>()?.AllowsCaravanReform == true);

    internal QuestPart_Project144Raid FindQuestPart()
    {
        if (linkedQuest != null && linkedQuest.TryGetFirstPartOfType(out QuestPart_Project144Raid part))
            return part;

        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].TryGetFirstPartOfType(out QuestPart_Project144Raid candidate) &&
                    candidate.site == this)
                {
                    linkedQuest = quests[i];
                    return candidate;
                }
            }
        }

        return null;
    }

    public override void PostMapGenerate()
    {
        base.PostMapGenerate();
        FindQuestPart()?.NotifySiteMapEntered();
    }

    public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
    {
        alsoRemoveWorldObject = false;
        if (!HasMap)
            return false;

        if (Map.mapPawns.AnyPawnBlockingMapRemoval ||
            Map.AnyBuildingBlockingMapRemoval ||
            TransporterUtility.IncomingTransporterPreventingMapRemoval(Map))
        {
            return false;
        }

        MapComponent_Project144Raid comp = Map.GetComponent<MapComponent_Project144Raid>();
        comp?.MarkMapClosing();
        comp?.NotifyAllPlayerColonistsLeftMap();

        alsoRemoveWorldObject = true;
        return true;
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        MapComponent_Project144Raid comp = HasMap ? Map.GetComponent<MapComponent_Project144Raid>() : null;
        string extra = comp?.GetStatusInspectString();
        if (extra.NullOrEmpty())
            return baseText;

        return baseText.NullOrEmpty() ? extra : baseText + "\n" + extra;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref linkedQuest, "linkedQuest");
        Scribe_Values.Look(ref questEndedAwaitingExit, "questEndedAwaitingExit", false);
        Scribe_Values.Look(ref allowCaravanReform, "allowCaravanReform", false);
    }
}

public sealed class Building_Project144EnergyTower : Building
{
    private bool allowDetonation;

    public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        if (!allowDetonation)
        {
            absorbed = true;
            return;
        }

        base.PreApplyDamage(ref dinfo, out absorbed);
    }

    internal void DetonateAndDestroy()
    {
        if (Destroyed || !Spawned || Map == null)
            return;

        Map map = Map;
        IntVec3 pos = Position;
        allowDetonation = true;

        Find.CameraDriver?.shaker?.DoShake(4f);
        GenExplosion.DoExplosion(
            center: pos,
            map: map,
            radius: 13.5f,
            damType: DamageDefOf.Bomb,
            instigator: this,
            damAmount: 250,
            armorPenetration: 1f,
            applyDamageToExplosionCellsNeighbors: true,
            chanceToStartFire: 0.45f,
            damageFalloff: true);

        IntVec3[] blastOffsets =
        {
            new IntVec3(-3, 0, -3),
            new IntVec3(3, 0, -3),
            new IntVec3(-3, 0, 3),
            new IntVec3(3, 0, 3)
        };
        for (int i = 0; i < blastOffsets.Length; i++)
        {
            IntVec3 c = pos + blastOffsets[i];
            if (c.InBounds(map))
            {
                GenExplosion.DoExplosion(
                    center: c,
                    map: map,
                    radius: 5.5f,
                    damType: DamageDefOf.Flame,
                    instigator: this,
                    damAmount: 60,
                    chanceToStartFire: 0.6f);
            }
        }

        if (!Destroyed)
            Destroy(DestroyMode.KillFinalize);
    }
}

public sealed class Apparel_DeadMansSwitch : Apparel
{
    private Pawn assignedCarrier;
    private bool consumedByTrigger;

    internal Pawn AssignedCarrier => assignedCarrier;

    internal void AssignCarrier(Pawn pawn)
    {
        assignedCarrier = pawn;
    }

    internal void ConsumeOnTrigger()
    {
        consumedByTrigger = true;
        if (!Destroyed)
            Destroy(DestroyMode.Vanish);
    }

    public override void Notify_Unequipped(Pawn pawn)
    {
        base.Notify_Unequipped(pawn);
        if (consumedByTrigger || pawn == null || pawn != assignedCarrier)
            return;

        Map resolvedMap = pawn.MapHeld ?? MapHeld;
        resolvedMap?.GetComponent<MapComponent_Project144Raid>()?.TriggerDeadMansSwitch(detached: true);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (!consumedByTrigger && assignedCarrier != null)
        {
            Map resolvedMap = assignedCarrier.MapHeld ?? MapHeld;
            resolvedMap?.GetComponent<MapComponent_Project144Raid>()?.TriggerDeadMansSwitch(detached: true);
        }

        base.Destroy(mode);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref assignedCarrier, "assignedCarrier");
        Scribe_Values.Look(ref consumedByTrigger, "consumedByTrigger", false);
    }
}

[StaticConstructorOnStartup]
public sealed class Project144TunnelSpawner : ThingWithComps
{
    private static readonly FloatRange DigDelayRangeSeconds = new FloatRange(12f, 16f);
    private static readonly Material TunnelMaterial =
        MaterialPool.MatFrom("Things/Filth/Grainy/GrainyA", ShaderDatabase.Transparent, new Color(0.47f, 0.38f, 0.32f, 0.7f));
    private static readonly ThingDef[] TunnelFilthDefs =
    {
        ThingDefOf.Filth_Dirt,
        ThingDefOf.Filth_Dirt,
        ThingDefOf.Filth_Dirt,
        ThingDefOf.Filth_RubbleRock
    };

    public float reinforcementPoints;
    private int emergeTick;
    private Sustainer sustainer;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (!respawningAfterLoad)
            emergeTick = Find.TickManager.TicksGame + DigDelayRangeSeconds.RandomInRange.SecondsToTicks();
        CreateSustainer();
    }

    protected override void Tick()
    {
        if (!Spawned)
            return;

        sustainer?.Maintain();
        Vector3 drawPos = Position.ToVector3Shifted();

        if (Rand.MTBEventOccurs(0.3f, 1f, 1.TicksToSeconds()) &&
            CellFinder.TryFindRandomReachableNearbyCell(
                Position, Map, 3f,
                TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Deadly, false),
                null, null, out IntVec3 filthCell))
        {
            FilthMaker.TryMakeFilth(filthCell, Map, TunnelFilthDefs.RandomElement(), 1);
        }

        if (Rand.MTBEventOccurs(0.2f, 1f, 1.TicksToSeconds()))
        {
            FleckMaker.ThrowDustPuffThick(
                new Vector3(drawPos.x, AltitudeLayer.MoteOverhead.AltitudeFor(), drawPos.z),
                Map,
                Rand.Range(1.5f, 3f),
                new Color(1f, 1f, 1f, 2.5f));
        }

        if (Find.TickManager.TicksGame >= emergeTick)
        {
            sustainer?.End();
            sustainer = null;
            Map map = Map;
            IntVec3 pos = Position;
            float pts = reinforcementPoints;
            Destroy(DestroyMode.Vanish);

            if (LastAutumnDefs.LastAutumn_Project144DrillTunnel != null)
            {
                Thing tunnel = GenSpawn.Spawn(
                    ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_Project144DrillTunnel),
                    pos, map, WipeMode.Vanish);
                Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
                if (kingdom != null && tunnel.def.CanHaveFaction)
                    tunnel.SetFactionDirect(kingdom);
            }

            map?.GetComponent<MapComponent_Project144Raid>()?.SpawnKingdomReinforcementsFromTunnel(pos, pts);
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        sustainer?.End();
        sustainer = null;
        base.DeSpawn(mode);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        Rand.PushState();
        Rand.Seed = thingIDNumber;
        for (int i = 0; i < 6; i++)
            DrawDustPart(Rand.Range(0f, 360f), Rand.Range(0.9f, 1.1f) * Rand.Sign * 4f, Rand.Range(1f, 1.5f));
        Rand.PopState();
    }

    private void DrawDustPart(float initialAngle, float speedMultiplier, float scale)
    {
        float seconds = (Find.TickManager.TicksGame - emergeTick).TicksToSeconds();
        Vector3 pos = Position.ToVector3ShiftedWithAltitude(AltitudeLayer.Filth);
        pos.y += 0.046875f * Rand.Range(0f, 1f);

        Matrix4x4 matrix = Matrix4x4.TRS(
            pos,
            Quaternion.Euler(0f, initialAngle + speedMultiplier * seconds, 0f),
            Vector3.one * scale);
        GenDraw.DrawMeshNowOrLater(MeshPool.plane10, matrix, TunnelMaterial, drawNow: false);
    }

    private void CreateSustainer()
    {
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            if (Spawned)
                sustainer = SoundDefOf.Tunnel.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
        });
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref reinforcementPoints, "reinforcementPoints", 0f);
        Scribe_Values.Look(ref emergeTick, "emergeTick", 0);
    }
}

public sealed class MapComponent_Project144Raid : MapComponent
{
    internal const float SpotRadius = 12f;
    internal const int IllegalActionWarnIntervalTicks = 60;
    internal const int IllegalActionGoodwillPenalty = 5;
    internal const int RebelAssaultDelayTicks = 12 * GenDate.TicksPerHour;
    internal const int RebelVodkaDurationTicks = 12 * GenDate.TicksPerHour;
    internal const int KingdomReinforcementDelayTicks = GenDate.TicksPerHour;
    internal const int RebelNormalCount = 15;
    internal const int RebelEliteCount = 5;

    private bool isProject144Map;
    private bool mapClosing;
    private Faction kingdom;
    private Faction rebelsFaction;
    private Building_Project144EnergyTower energyTower;
    private List<Building_OutpostKingdomRadio> outpostRadios = new();
    private List<Pawn> defenders = new();
    private Pawn switchCarrier;
    private Apparel_DeadMansSwitch deadMansSwitch;
    private List<IntVec3> patrolPoints = new();

    private bool entryBriefingShown;
    private int entryTick = -1;
    private int rebelAssaultTick = -1;

    private bool defendersHostileToPlayer;
    private int lastIllegalActionWarnTick = -1000;
    private readonly Dictionary<int, int> recentBuildingAttackTicks = new();

    private bool deadMansSwitchTriggered;
    private bool towerDestroyed;

    private bool rebelAssaultSpawned;
    private List<Pawn> rebelPawns = new();

    private bool kingdomReinforcementsTriggered;
    private int kingdomReinforcementsTick = -1;
    private bool tunnelSpawnerActive;
    private bool kingdomReinforcementsSpawned;
    private List<Pawn> kingdomReinforcementPawns = new();

    private bool outcomeSettled;
    private bool victoryAchieved;
    private bool allowCaravanReform;

    public MapComponent_Project144Raid(Map map) : base(map)
    {
    }

    internal bool IsProject144Map => isProject144Map || map?.Parent is Site_Project144;
    internal Faction Kingdom => kingdom ??= LastAutumnCampaign.GetOrCreateKingdom();
    internal Faction RebelsFaction => rebelsFaction ??= LastAutumnCampaign.GetOrCreateRebelFaction();
    internal bool IsKingdomHostile => Kingdom != null && Kingdom.HostileTo(Faction.OfPlayer);
    internal bool AreDefendersHostileToPlayer => defendersHostileToPlayer || IsKingdomHostile;
    internal bool AllowsCaravanReform => allowCaravanReform;
    internal bool RebelAssaultSpawned => rebelAssaultSpawned;
    internal bool OutcomeSettled => outcomeSettled;
    internal bool IsEntryBriefingShown => entryBriefingShown;
    internal int RebelAssaultTicksRemaining =>
        !entryBriefingShown || rebelAssaultSpawned || rebelAssaultTick < 0
            ? 0
            : Math.Max(0, rebelAssaultTick - Find.TickManager.TicksGame);
    internal bool IsKingdomReinforcementWarningActive =>
        IsProject144Map && !mapClosing && kingdomReinforcementsTriggered && !kingdomReinforcementsSpawned;
    internal int KingdomReinforcementTicksRemaining =>
        !kingdomReinforcementsTriggered || kingdomReinforcementsTick < 0
            ? 0
            : Math.Max(0, kingdomReinforcementsTick - Find.TickManager.TicksGame);
    internal Building_Project144EnergyTower EnergyTower => energyTower;
    internal IReadOnlyList<Pawn> Defenders => defenders;
    internal IReadOnlyList<Pawn> RebelPawns => rebelPawns;
    internal IReadOnlyList<Pawn> KingdomReinforcementPawns => kingdomReinforcementPawns;
    internal IReadOnlyList<IntVec3> PatrolPoints => patrolPoints;

    internal void InitializeCompound(
        Faction compoundKingdom,
        Building_Project144EnergyTower tower,
        List<Building_OutpostKingdomRadio> radios,
        List<Pawn> compoundDefenders,
        Pawn carrier,
        Apparel_DeadMansSwitch switchItem,
        List<IntVec3> waypoints)
    {
        isProject144Map = true;
        kingdom = compoundKingdom;
        rebelsFaction = LastAutumnCampaign.GetOrCreateRebelFaction();
        energyTower = tower;
        outpostRadios = radios != null ? new List<Building_OutpostKingdomRadio>(radios) : new List<Building_OutpostKingdomRadio>();
        defenders = compoundDefenders != null ? new List<Pawn>(compoundDefenders) : new List<Pawn>();
        switchCarrier = carrier;
        deadMansSwitch = switchItem;
        patrolPoints = waypoints != null ? new List<IntVec3>(waypoints) : new List<IntVec3>();
    }

    internal bool IsOriginalDefender(Pawn pawn) =>
        pawn != null && IsProject144Map && defenders.Contains(pawn);

    internal bool IsNoFleeProject144Pawn(Pawn pawn) =>
        pawn != null && IsProject144Map &&
        (defenders.Contains(pawn) || rebelPawns.Contains(pawn) || kingdomReinforcementPawns.Contains(pawn));

    internal void MarkMapClosing()
    {
        mapClosing = true;
    }

    internal int CountFunctionalRadios()
    {
        int count = 0;
        for (int i = 0; i < outpostRadios.Count; i++)
        {
            if (outpostRadios[i]?.IsFunctional == true)
                count++;
        }
        return count;
    }

    internal bool AreAllRadiosDisabled() => CountFunctionalRadios() == 0;

    internal List<GlobalTargetInfo> GetActiveRadioTargets()
    {
        var list = new List<GlobalTargetInfo>();
        for (int i = 0; i < outpostRadios.Count; i++)
        {
            if (outpostRadios[i]?.IsFunctional == true)
                list.Add(outpostRadios[i]);
        }

        if (list.Count == 0 && energyTower?.Spawned == true)
            list.Add(energyTower);

        return list;
    }

    internal LordJob_Project144Defenders FindDefenderLordJob()
    {
        if (map?.lordManager?.lords == null)
            return null;

        for (int i = 0; i < map.lordManager.lords.Count; i++)
        {
            if (map.lordManager.lords[i]?.LordJob is LordJob_Project144Defenders job)
                return job;
        }
        return null;
    }

    internal LordJob_Project144Rebels FindRebelLordJob()
    {
        if (map?.lordManager?.lords == null)
            return null;

        for (int i = 0; i < map.lordManager.lords.Count; i++)
        {
            if (map.lordManager.lords[i]?.LordJob is LordJob_Project144Rebels job)
                return job;
        }
        return null;
    }

    internal void OnBuildingAttackedByPlayer(Pawn attacker)
    {
        if (attacker != null && IsProject144Map)
            recentBuildingAttackTicks[attacker.thingIDNumber] = Find.TickManager.TicksGame;
    }

    internal void OnDefenderAttackedByPlayer(Pawn defender, DamageInfo dinfo)
    {
        if (!IsProject144Map || defender == null)
            return;

        if (!defendersHostileToPlayer)
        {
            defendersHostileToPlayer = true;
            RefreshAttackTargetsForDefenders();
        }

        FindDefenderLordJob()?.TransitionToCombat();
    }

    internal void TransitionDefendersToCombat()
    {
        RefreshAttackTargetsForDefenders();
        FindDefenderLordJob()?.TransitionToCombat();
    }

    internal void RefreshAttackTargetsForDefenders()
    {
        if (map?.attackTargetsCache == null)
            return;

        for (int i = 0; i < defenders.Count; i++)
        {
            if (defenders[i]?.Spawned == true)
                map.attackTargetsCache.UpdateTarget(defenders[i]);
        }

        List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
                map.attackTargetsCache.UpdateTarget(playerPawns[i]);
        }
    }

    internal bool CanGuardSeePawn(Pawn guard, Pawn target) =>
        SearchVisionOverlayUtility.CanPawnSeePawn(guard, map, target, SpotRadius);

    internal bool TryFindSeeingDefenderForPawn(Pawn target, out Pawn spotter)
    {
        spotter = null;
        for (int i = 0; i < defenders.Count; i++)
        {
            Pawn guard = defenders[i];
            if (CanGuardSeePawn(guard, target))
            {
                spotter = guard;
                return true;
            }
        }
        return false;
    }

    internal void CheckSightDetections()
    {
        if (!IsProject144Map || IsKingdomHostile || defendersHostileToPlayer)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (ticks - lastIllegalActionWarnTick < IllegalActionWarnIntervalTicks)
            return;

        List<Pawn> colonists = map.mapPawns?.FreeColonistsSpawned;
        if (colonists == null)
            return;

        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn colonist = colonists[i];
            if (!IsPerformingIllegalAction(colonist, ticks))
                continue;

            if (TryFindSeeingDefenderForPawn(colonist, out Pawn spotter))
            {
                lastIllegalActionWarnTick = ticks;
                string spotterName = spotter.Name?.ToStringShort ?? spotter.LabelShort ?? "";
                string colonistName = colonist.Name?.ToStringShort ?? colonist.LabelShort ?? "";
                Faction fac = Kingdom;

                int actualDrop = 0;
                if (fac != null)
                {
                    int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                        fac,
                        -IllegalActionGoodwillPenalty,
                        reason: LastAutumnDefs.LastAutumn_Project144CaughtTampering,
                        canSendMessage: true,
                        canSendHostilityLetter: true,
                        lookTarget: colonist);
                    actualDrop = Math.Max(0, -actualDelta);
                }

                Messages.Message(
                    "LastAutumn_Project144CaughtTamperingMsg".Translate(spotterName, colonistName, actualDrop),
                    new LookTargets(spotter, colonist),
                    MessageTypeDefOf.ThreatSmall);

                if (IsKingdomHostile)
                {
                    defendersHostileToPlayer = true;
                    TransitionDefendersToCombat();
                }
                return;
            }
        }
    }

    private bool IsPerformingIllegalAction(Pawn colonist, int ticksNow)
    {
        if (colonist == null || !colonist.Spawned || colonist.Dead || colonist.Downed)
            return false;

        Job curJob = colonist.CurJob;
        if (curJob != null)
        {
            JobDef def = curJob.def;
            if (def == JobDefOf.Hack && curJob.targetA.Thing is Building_OutpostKingdomRadio)
                return true;

            if ((def == JobDefOf.AttackMelee || def == JobDefOf.AttackStatic) &&
                curJob.targetA.Thing is Building)
            {
                return true;
            }
        }

        if (recentBuildingAttackTicks.TryGetValue(colonist.thingIDNumber, out int lastAttackTick) &&
            ticksNow - lastAttackTick <= 65)
        {
            return true;
        }

        return false;
    }

    internal void TriggerDeadMansSwitch(bool detached)
    {
        if (!IsProject144Map || mapClosing || deadMansSwitchTriggered || towerDestroyed)
            return;

        deadMansSwitchTriggered = true;
        towerDestroyed = true;

        deadMansSwitch?.ConsumeOnTrigger();

        IntVec3 towerPos = energyTower?.Spawned == true ? energyTower.Position : map.Center;
        energyTower?.DetonateAndDestroy();

        if (!outcomeSettled)
        {
            outcomeSettled = true;
            allowCaravanReform = true;
            string textKey = detached
                ? "LastAutumn_Project144FailTowerDetachedText"
                : "LastAutumn_Project144FailTowerCarrierDeadText";
            GetQuestPart()?.NotifyFailure(
                "LastAutumn_Project144FailTowerDestroyedLabel",
                textKey,
                new GlobalTargetInfo(towerPos, map),
                allowReform: true);
        }
        else
        {
            // Even after mission victory, the switch remains armed until leaving the map.
            string textKey = detached
                ? "LastAutumn_Project144PostVictoryDetachedText"
                : "LastAutumn_Project144PostVictoryCarrierDeadText";
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144FailTowerDestroyedLabel".Translate(),
                textKey.Translate(),
                LetterDefOf.ThreatBig,
                new LookTargets(towerPos, map),
                relatedFaction: RebelsFaction);
        }
    }

    internal void CheckDeadMansSwitchIntegrity()
    {
        if (deadMansSwitchTriggered || towerDestroyed || mapClosing)
            return;

        if (switchCarrier == null)
        {
            TriggerDeadMansSwitch(detached: false);
            return;
        }

        // If the player peacefully transported the living carrier off the map still wearing the switch, do not detonate.
        if (switchCarrier.MapHeld != map &&
            !switchCarrier.Dead &&
            !switchCarrier.Destroyed &&
            deadMansSwitch != null &&
            !deadMansSwitch.Destroyed &&
            deadMansSwitch.Wearer == switchCarrier)
        {
            return;
        }

        if (switchCarrier.Dead || switchCarrier.Destroyed)
        {
            TriggerDeadMansSwitch(detached: false);
            return;
        }

        if (deadMansSwitch == null || deadMansSwitch.Destroyed || deadMansSwitch.Wearer != switchCarrier)
        {
            TriggerDeadMansSwitch(detached: true);
        }
    }

    public override void MapComponentTick()
    {
        if (!IsProject144Map || mapClosing)
            return;

        int ticks = Find.TickManager.TicksGame;

        if (!entryBriefingShown && map.mapPawns?.FreeColonistsSpawnedCount > 0)
            HandlePlayerEnteredMap(ticks);

        if (ticks % 5 == 0)
            CheckDeadMansSwitchIntegrity();

        if (!entryBriefingShown || ticks % 15 != 0)
            return;

        if (outcomeSettled)
            return;

        // Check if Chapter 5 started while on the map.
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign?.CurrentChapter?.number >= 5)
        {
            outcomeSettled = true;
            allowCaravanReform = true;
            GetQuestPart()?.NotifyChapter5Expired();
            return;
        }

        // 1. Check 12-hour rebel assault trigger.
        if (!rebelAssaultSpawned && rebelAssaultTick >= 0 && ticks >= rebelAssaultTick)
            LaunchRebelAssault(ticks);

        // 2. Check 1-hour Kingdom reinforcement trigger.
        if (kingdomReinforcementsTriggered && !tunnelSpawnerActive && !kingdomReinforcementsSpawned &&
            kingdomReinforcementsTick >= 0 && ticks >= kingdomReinforcementsTick)
        {
            SpawnKingdomTunnelSpawner();
        }

        // 3. Check failure: all rebels dead/downed.
        if (rebelAssaultSpawned && AreAllRebelsIncapacitated())
        {
            HandleRebelsWipedOut();
            return;
        }

        // 4. Check victory:
        //    - Before 12h assault: all 15 defenders neutralized AND all 4 radios already disabled -> immediate victory.
        //    - After 12h assault: all 15 defenders AND all triggered Kingdom reinforcements neutralized -> victory.
        if (AreAllOriginalDefendersNeutralized())
        {
            if (!rebelAssaultSpawned && AreAllRadiosDisabled())
            {
                HandleVictory();
                return;
            }

            if (rebelAssaultSpawned && AreAllKingdomReinforcementsNeutralized())
            {
                HandleVictory();
                return;
            }
        }

        // 5. Check failure: all player colonists left the map prematurely.
        if (map.mapPawns.FreeColonistsSpawnedCount == 0 && !AnyPlayerColonistIncomingOrCarried())
            NotifyAllPlayerColonistsLeftMap();
    }

    private void HandlePlayerEnteredMap(int ticks)
    {
        entryBriefingShown = true;
        entryTick = ticks;
        rebelAssaultTick = ticks + RebelAssaultDelayTicks;

        GetQuestPart()?.NotifySiteMapEntered();

        string label = "LastAutumn_Project144EntryBriefingLabel".Translate().RawText;
        string text = "LastAutumn_Project144EntryBriefingText".Translate().RawText;
        LookTargets look = energyTower?.Spawned == true ? new LookTargets(energyTower) : LookTargets.Invalid;

        Find.LetterStack?.ReceiveLetter(
            label,
            text,
            LetterDefOf.NeutralEvent,
            look,
            relatedFaction: RebelsFaction,
            quest: GetQuestPart()?.quest);

        Find.WindowStack?.Add(new Dialog_MessageBox(text, "OK".Translate(), title: label));
    }

    private void LaunchRebelAssault(int ticks)
    {
        rebelAssaultSpawned = true;
        Faction rebels = RebelsFaction;

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, map, CellFinder.EdgeRoadChance_Hostile))
            CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map), map, CellFinder.EdgeRoadChance_Hostile, out entryCell);

        if (!entryCell.IsValid)
            entryCell = map.Center;

        PawnKindDef rebelKind = LastAutumnDefs.RatkinRebel
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebel")
            ?? LastAutumnDefs.RatkinSoldier;
        PawnKindDef eliteKind = LastAutumnDefs.RatkinRebelElite
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebelElite")
            ?? rebelKind;

        rebelPawns.Clear();
        SpawnRebelBatch(rebelKind, RebelNormalCount, rebels, entryCell);
        SpawnRebelBatch(eliteKind, RebelEliteCount, rebels, entryCell);

        if (rebelPawns.Count > 0 && rebels != null)
        {
            IntVec3 holdPoint = energyTower?.Spawned == true ? energyTower.Position : map.Center;
            var lordJob = new LordJob_Project144Rebels(rebels, holdPoint);
            LordMaker.MakeNewLord(rebels, lordJob, map, rebelPawns);
        }

        // Defenders enter combat immediately to engage the rebel assault force.
        TransitionDefendersToCombat();

        int activeRadios = CountFunctionalRadios();
        if (activeRadios > 0)
        {
            kingdomReinforcementsTriggered = true;
            kingdomReinforcementsTick = ticks + KingdomReinforcementDelayTicks;
            defendersHostileToPlayer = true;
            RefreshAttackTargetsForDefenders();

            ForceKingdomGoodwillDropOnExposure();

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144AssaultExposedLabel".Translate(),
                "LastAutumn_Project144AssaultExposedText".Translate(activeRadios),
                LetterDefOf.ThreatBig,
                rebelPawns.Count > 0 ? new LookTargets(rebelPawns[0]) : LookTargets.Invalid,
                relatedFaction: Kingdom,
                quest: GetQuestPart()?.quest);
        }
        else
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144AssaultStartedLabel".Translate(),
                "LastAutumn_Project144AssaultStartedText".Translate(),
                LetterDefOf.PositiveEvent,
                rebelPawns.Count > 0 ? new LookTargets(rebelPawns[0]) : LookTargets.Invalid,
                relatedFaction: rebels,
                quest: GetQuestPart()?.quest);
        }
    }

    private void SpawnRebelBatch(PawnKindDef kind, int count, Faction faction, IntVec3 entryCell)
    {
        if (kind == null || count <= 0)
            return;

        HediffDef vodkaWarmth = LastAutumnDefs.LastAutumn_RatkinVodkaWarmth
            ?? DefDatabase<HediffDef>.GetNamedSilentFail("LastAutumn_RatkinVodkaWarmth");

        for (int i = 0; i < count; i++)
        {
            var request = new PawnGenerationRequest(
                kind,
                faction: faction,
                tile: map.Tile,
                mustBeCapableOfViolence: true,
                allowDowned: false,
                forceGenerateNewPawn: true,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn rebel = PawnGenerator.GeneratePawn(request);

            if (vodkaWarmth != null && rebel.health != null)
            {
                Hediff hediff = rebel.health.AddHediff(vodkaWarmth);
                HediffComp_Disappears disappears = hediff?.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                    disappears.ticksToDisappear = RebelVodkaDurationTicks;
            }

            IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(entryCell, map, 6);
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
                spawnCell = entryCell;

            GenSpawn.Spawn(rebel, spawnCell, map, Rot4.Random);
            rebelPawns.Add(rebel);
        }
    }

    private void ForceKingdomGoodwillDropOnExposure()
    {
        Faction fac = Kingdom;
        if (fac == null || fac.IsPlayer || Faction.OfPlayer == null)
            return;

        // Apply -200 goodwill change and ensure the Kingdom is definitively hostile.
        Faction.OfPlayer.TryAffectGoodwillWith(
            fac,
            -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
            canSendMessage: true,
            canSendHostilityLetter: true,
            reason: LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);

        if (!fac.HostileTo(Faction.OfPlayer))
        {
            Faction.OfPlayer.TryAffectGoodwillWith(
                fac,
                -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
                canSendMessage: false,
                canSendHostilityLetter: false,
                reason: LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);
        }
    }

    private void SpawnKingdomTunnelSpawner()
    {
        tunnelSpawnerActive = true;

        if (!TryFindTunnelCellMatchingGuerrillaFormula(out IntVec3 tunnelCell))
            tunnelCell = map.Center;

        float points = CalculateKingdomReinforcementPoints();
        var spawner = (Project144TunnelSpawner)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_Project144TunnelSpawner);
        spawner.reinforcementPoints = points;
        GenSpawn.Spawn(spawner, tunnelCell, map, WipeMode.FullRefund);

        Find.TickManager?.slower?.SignalForceNormalSpeedShort();
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144TunnelIncomingLabel".Translate(),
            "LastAutumn_Project144TunnelIncomingText".Translate(),
            LetterDefOf.ThreatBig,
            new LookTargets(spawner),
            relatedFaction: Kingdom,
            quest: GetQuestPart()?.quest);
    }

    // Matches NewRatkin.RatkinTunnelCellFinder.FindPowerPlantNearCell:
    // finds an indoor standable cell within radius 3 of any CompPowerTrader on a PowerNet,
    // with safe indoor/courtyard fallbacks if all powered fixtures were destroyed.
    private bool TryFindTunnelCellMatchingGuerrillaFormula(out IntVec3 result)
    {
        var candidates = new List<IntVec3>();
        List<PowerNet> nets = map.powerNetManager?.AllNetsListForReading;
        if (nets != null)
        {
            for (int i = 0; i < nets.Count; i++)
            {
                List<CompPowerTrader> powerComps = nets[i]?.powerComps;
                if (powerComps == null)
                    continue;

                for (int j = 0; j < powerComps.Count; j++)
                {
                    Thing parent = powerComps[j]?.parent;
                    if (parent == null || !parent.Spawned)
                        continue;

                    if (CellFinder.TryFindRandomCellNear(
                            parent.Position, map, 3,
                            vec => vec.InBounds(map) && !vec.UsesOutdoorTemperature(map) && vec.Standable(map),
                            out IntVec3 temp))
                    {
                        candidates.Add(temp);
                    }
                }
            }
        }

        if (candidates.Count > 0)
        {
            result = candidates.RandomElement();
            return true;
        }

        IntVec3 anchor = energyTower?.Spawned == true ? energyTower.Position : map.Center;
        if (CellFinder.TryFindRandomCellNear(
                anchor, map, 22,
                vec => vec.InBounds(map) && !vec.UsesOutdoorTemperature(map) && vec.Standable(map),
                out result))
        {
            return true;
        }

        return CellFinder.TryFindRandomCellNear(
            anchor, map, 16,
            vec => vec.InBounds(map) && vec.Standable(map),
            out result);
    }

    private float CalculateKingdomReinforcementPoints()
    {
        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        float localPoints = StorytellerUtility.DefaultThreatPointsNow(map);
        float homePoints = home != null ? StorytellerUtility.DefaultThreatPointsNow(home) * 0.75f : localPoints;
        float combined = Mathf.Max(localPoints, homePoints);
        return Mathf.Clamp(combined, 1200f, 3500f);
    }

    internal void SpawnKingdomReinforcementsFromTunnel(IntVec3 tunnelCell, float points)
    {
        tunnelSpawnerActive = false;
        kingdomReinforcementsSpawned = true;

        Faction fac = Kingdom;
        if (fac == null)
            return;

        float minPoints = fac.def?.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) ?? 400f;
        var groupParms = new PawnGroupMakerParms
        {
            groupKind = PawnGroupKindDefOf.Combat,
            tile = map.Tile,
            faction = fac,
            points = Mathf.Max(points, minPoints),
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            inhabitants = false
        };

        var generated = new List<Pawn>(PawnGroupMakerUtility.GeneratePawns(groupParms, warnOnZeroResults: false));
        if (generated.Count == 0)
        {
            PawnKindDef soldier = LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
            for (int i = 0; i < 8; i++)
            {
                generated.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    soldier, fac, tile: map.Tile, mustBeCapableOfViolence: true, allowDowned: false,
                    forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult)));
            }
        }

        kingdomReinforcementPawns.Clear();
        for (int i = 0; i < generated.Count; i++)
        {
            Pawn pawn = generated[i];
            if (pawn == null)
                continue;

            IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(tunnelCell, map, 3);
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
                spawnCell = tunnelCell;

            GenSpawn.Spawn(pawn, spawnCell, map, Rot4.Random);
            SoundDefOf.CryptosleepCasket_Eject.PlayOneShot(new TargetInfo(tunnelCell, map));
            kingdomReinforcementPawns.Add(pawn);
        }

        if (kingdomReinforcementPawns.Count > 0)
        {
            var lordJob = new LordJob_Project144KingdomReinforcements(fac);
            LordMaker.MakeNewLord(fac, lordJob, map, kingdomReinforcementPawns);
        }
    }

    internal bool IsEnemyNeutralized(Pawn pawn) =>
        pawn == null ||
        pawn.Destroyed ||
        pawn.Dead ||
        pawn.Downed ||
        pawn.IsPrisoner ||
        !pawn.Spawned ||
        pawn.Map != map;

    private bool AreAllOriginalDefendersNeutralized()
    {
        for (int i = 0; i < defenders.Count; i++)
        {
            if (!IsEnemyNeutralized(defenders[i]))
                return false;
        }
        return true;
    }

    private bool AreAllKingdomReinforcementsNeutralized()
    {
        if (!kingdomReinforcementsTriggered)
            return true;

        if (tunnelSpawnerActive || !kingdomReinforcementsSpawned)
            return false;

        for (int i = 0; i < kingdomReinforcementPawns.Count; i++)
        {
            if (!IsEnemyNeutralized(kingdomReinforcementPawns[i]))
                return false;
        }
        return true;
    }

    private bool AreAllRebelsIncapacitated()
    {
        if (rebelPawns.Count == 0)
            return true;

        for (int i = 0; i < rebelPawns.Count; i++)
        {
            Pawn p = rebelPawns[i];
            if (p != null && !p.Destroyed && !p.Dead && !p.Downed && p.Spawned && p.Map == map)
                return false;
        }
        return true;
    }

    private bool AnyPlayerColonistIncomingOrCarried()
    {
        if (TransporterUtility.IncomingTransporterPreventingMapRemoval(map))
            return true;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns != null)
        {
            for (int i = 0; i < allPawns.Count; i++)
            {
                if (allPawns[i]?.carryTracker?.CarriedThing is Pawn carried && carried.IsFreeColonist)
                    return true;
            }
        }
        return false;
    }

    private void HandleVictory()
    {
        if (outcomeSettled)
            return;

        outcomeSettled = true;
        victoryAchieved = true;
        allowCaravanReform = true;

        FindRebelLordJob()?.TransitionToHold();

        GlobalTargetInfo? look = energyTower?.Spawned == true
            ? (GlobalTargetInfo?)new GlobalTargetInfo(energyTower)
            : (map.Parent != null ? (GlobalTargetInfo?)new GlobalTargetInfo(map.Parent) : null);
        GetQuestPart()?.NotifyVictory(look);
    }

    private void HandleRebelsWipedOut()
    {
        if (outcomeSettled)
            return;

        outcomeSettled = true;
        allowCaravanReform = true;

        GlobalTargetInfo? look = energyTower?.Spawned == true
            ? (GlobalTargetInfo?)new GlobalTargetInfo(energyTower)
            : (map.Parent != null ? (GlobalTargetInfo?)new GlobalTargetInfo(map.Parent) : null);
        GetQuestPart()?.NotifyFailure(
            "LastAutumn_Project144FailRebelsWipedLabel",
            "LastAutumn_Project144FailRebelsWipedText",
            look,
            allowReform: true);
    }

    internal void NotifyAllPlayerColonistsLeftMap()
    {
        if (!IsProject144Map || !entryBriefingShown || outcomeSettled)
            return;

        outcomeSettled = true;
        GetQuestPart()?.NotifyFailure(
            "LastAutumn_Project144FailAbandonedLabel",
            "LastAutumn_Project144FailAbandonedText",
            map.Parent != null ? (GlobalTargetInfo?)new GlobalTargetInfo(map.Parent) : null,
            allowReform: false);
    }

    internal Pawn FindNearestHostileForDefender(Pawn searcher)
    {
        if (searcher == null || !searcher.Spawned)
            return null;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns == null)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn candidate = allPawns[i];
            if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                candidate.IsPrisoner || !candidate.Spawned)
            {
                continue;
            }

            bool hostile = searcher.HostileTo(candidate) ||
                           (AreDefendersHostileToPlayer && candidate.Faction == Faction.OfPlayer);
            if (!hostile)
                continue;

            float distSq = (candidate.Position - searcher.Position).LengthHorizontalSquared;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = candidate;
            }
        }
        return best;
    }

    internal Pawn FindNearestTargetForRebel(Pawn searcher)
    {
        if (searcher == null || !searcher.Spawned)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;

        CheckList(defenders);
        CheckList(kingdomReinforcementPawns);

        if (best != null)
            return best;

        // Fallback: any other standing hostile pawn on map.
        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns != null)
        {
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn candidate = allPawns[i];
                if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                    candidate.IsPrisoner || !candidate.Spawned || !searcher.HostileTo(candidate))
                {
                    continue;
                }

                float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = candidate;
                }
            }
        }

        return best;

        void CheckList(List<Pawn> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Pawn candidate = list[i];
                if (IsEnemyNeutralized(candidate))
                    continue;

                float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = candidate;
                }
            }
        }
    }

    internal Pawn FindNearestTargetForReinforcement(Pawn searcher)
    {
        if (searcher == null || !searcher.Spawned)
            return null;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns == null)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn candidate = allPawns[i];
            if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                candidate.IsPrisoner || !candidate.Spawned)
            {
                continue;
            }

            bool target = candidate.Faction == Faction.OfPlayer ||
                          candidate.Faction == RebelsFaction ||
                          searcher.HostileTo(candidate);
            if (!target)
                continue;

            float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = candidate;
            }
        }

        return best;
    }

    internal string GetStatusInspectString()
    {
        if (!IsProject144Map || !entryBriefingShown)
            return null;

        if (victoryAchieved)
            return "LastAutumn_Project144StatusVictory".Translate();

        if (outcomeSettled)
            return "LastAutumn_Project144StatusFailed".Translate();

        if (IsKingdomReinforcementWarningActive)
        {
            return "LastAutumn_Project144StatusReinforcementCountdown".Translate(
                KingdomReinforcementTicksRemaining.ToStringTicksToPeriod());
        }

        if (!rebelAssaultSpawned)
        {
            return "LastAutumn_Project144StatusAssaultCountdown".Translate(
                RebelAssaultTicksRemaining.ToStringTicksToPeriod(),
                CountFunctionalRadios());
        }

        return "LastAutumn_Project144StatusAssaultActive".Translate();
    }

    private QuestPart_Project144Raid GetQuestPart() =>
        (map?.Parent as Site_Project144)?.FindQuestPart();

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isProject144Map, "isProject144Map", false);
        Scribe_Values.Look(ref mapClosing, "mapClosing", false);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebelsFaction, "rebelsFaction");
        Scribe_References.Look(ref energyTower, "energyTower");
        Scribe_Collections.Look(ref outpostRadios, "outpostRadios", LookMode.Reference);
        Scribe_Collections.Look(ref defenders, "defenders", LookMode.Reference);
        Scribe_References.Look(ref switchCarrier, "switchCarrier");
        Scribe_References.Look(ref deadMansSwitch, "deadMansSwitch");
        Scribe_Collections.Look(ref patrolPoints, "patrolPoints", LookMode.Value);
        Scribe_Values.Look(ref entryBriefingShown, "entryBriefingShown", false);
        Scribe_Values.Look(ref entryTick, "entryTick", -1);
        Scribe_Values.Look(ref rebelAssaultTick, "rebelAssaultTick", -1);
        Scribe_Values.Look(ref defendersHostileToPlayer, "defendersHostileToPlayer", false);
        Scribe_Values.Look(ref lastIllegalActionWarnTick, "lastIllegalActionWarnTick", -1000);
        Scribe_Values.Look(ref deadMansSwitchTriggered, "deadMansSwitchTriggered", false);
        Scribe_Values.Look(ref towerDestroyed, "towerDestroyed", false);
        Scribe_Values.Look(ref rebelAssaultSpawned, "rebelAssaultSpawned", false);
        Scribe_Collections.Look(ref rebelPawns, "rebelPawns", LookMode.Reference);
        Scribe_Values.Look(ref kingdomReinforcementsTriggered, "kingdomReinforcementsTriggered", false);
        Scribe_Values.Look(ref kingdomReinforcementsTick, "kingdomReinforcementsTick", -1);
        Scribe_Values.Look(ref tunnelSpawnerActive, "tunnelSpawnerActive", false);
        Scribe_Values.Look(ref kingdomReinforcementsSpawned, "kingdomReinforcementsSpawned", false);
        Scribe_Collections.Look(ref kingdomReinforcementPawns, "kingdomReinforcementPawns", LookMode.Reference);
        Scribe_Values.Look(ref outcomeSettled, "outcomeSettled", false);
        Scribe_Values.Look(ref victoryAchieved, "victoryAchieved", false);
        Scribe_Values.Look(ref allowCaravanReform, "allowCaravanReform", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            outpostRadios ??= new List<Building_OutpostKingdomRadio>();
            outpostRadios.RemoveAll(r => r == null);
            defenders ??= new List<Pawn>();
            defenders.RemoveAll(p => p == null);
            patrolPoints ??= new List<IntVec3>();
            rebelPawns ??= new List<Pawn>();
            rebelPawns.RemoveAll(p => p == null);
            kingdomReinforcementPawns ??= new List<Pawn>();
            kingdomReinforcementPawns.RemoveAll(p => p == null);
        }
    }
}

public sealed class LordJob_Project144Defenders : LordJob, ISearchVisionProvider
{
    internal const string CombatMemo = "LastAutumn_Project144DefenderCombat";

    private Faction faction;

    public LordJob_Project144Defenders()
    {
    }

    public LordJob_Project144Defenders(Faction faction)
    {
        this.faction = faction;
    }

    // Defenders fight to the last pawn and never flee.
    public override bool AddFleeToil => false;

    internal MapComponent_Project144Raid RaidComp => Map?.GetComponent<MapComponent_Project144Raid>();

    internal void TransitionToCombat() => lord?.ReceiveMemo(CombatMemo);

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (lord?.CurLordToil is not LordToil_Project144DefenderPatrol)
            return;

        MapComponent_Project144Raid comp = RaidComp;
        if (comp == null || !comp.IsProject144Map || comp.AreDefendersHostileToPlayer)
            return;

        IReadOnlyList<Pawn> guards = comp.Defenders;
        if (guards == null)
            return;

        for (int i = 0; i < guards.Count; i++)
        {
            Pawn guard = guards[i];
            if (SearchVisionOverlayUtility.CanPawnSee(guard, map))
                results.Add(new SearchSightSource(guard, MapComponent_Project144Raid.SpotRadius));
        }
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var patrolToil = new LordToil_Project144DefenderPatrol();
        graph.StartingToil = patrolToil;

        var combatToil = new LordToil_Project144DefenderCombat();
        graph.AddToil(combatToil);

        var toCombat = new Transition(patrolToil, combatToil);
        toCombat.AddTrigger(new Trigger_Memo(CombatMemo));
        toCombat.AddTrigger(new Trigger_BecamePlayerEnemy());
        toCombat.AddPostAction(new TransitionAction_WakeAll());
        toCombat.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toCombat);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
    }
}

public sealed class LordToil_Project144DefenderPatrol : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144DefenderPatrol ?? DutyDefOf.WanderClose;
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

        MapComponent_Project144Raid comp = Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return;

        if (comp.AreDefendersHostileToPlayer || comp.RebelAssaultSpawned)
        {
            comp.TransitionDefendersToCombat();
            return;
        }

        comp.CheckSightDetections();
    }
}

public sealed class LordToil_Project144DefenderCombat : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;
    public override bool ForceHighStoryDanger => true;

    public override void Init()
    {
        base.Init();
        Map?.GetComponent<MapComponent_Project144Raid>()?.RefreshAttackTargetsForDefenders();
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144DefenderCombat ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }

        Map?.GetComponent<MapComponent_Project144Raid>()?.RefreshAttackTargetsForDefenders();
    }
}

public sealed class LordJob_Project144Rebels : LordJob
{
    internal const string HoldMemo = "LastAutumn_Project144RebelHold";

    private Faction faction;
    private IntVec3 holdSpot;

    public LordJob_Project144Rebels()
    {
    }

    public LordJob_Project144Rebels(Faction faction, IntVec3 holdSpot)
    {
        this.faction = faction;
        this.holdSpot = holdSpot;
    }

    // Rebels fight to the last pawn and never flee.
    public override bool AddFleeToil => false;

    internal void TransitionToHold() => lord?.ReceiveMemo(HoldMemo);

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var assaultToil = new LordToil_Project144RebelAssault(holdSpot);
        graph.StartingToil = assaultToil;

        var holdToil = new LordToil_Project144RebelHold(holdSpot);
        graph.AddToil(holdToil);

        var toHold = new Transition(assaultToil, holdToil);
        toHold.AddTrigger(new Trigger_Memo(HoldMemo));
        toHold.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toHold);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_Values.Look(ref holdSpot, "holdSpot");
    }
}

public sealed class LordToil_Project144RebelAssault : LordToil
{
    private readonly IntVec3 targetSpot;

    public LordToil_Project144RebelAssault(IntVec3 targetSpot)
    {
        this.targetSpot = targetSpot;
    }

    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144RebelAssault ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef, targetSpot);
        }
    }
}

public sealed class LordToil_Project144RebelHold : LordToil
{
    private readonly IntVec3 holdSpot;

    public LordToil_Project144RebelHold(IntVec3 holdSpot)
    {
        this.holdSpot = holdSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144RebelHold ?? DutyDefOf.Defend;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef, holdSpot, 14f);
        }
    }
}

public sealed class LordJob_Project144KingdomReinforcements : LordJob
{
    private Faction faction;

    public LordJob_Project144KingdomReinforcements()
    {
    }

    public LordJob_Project144KingdomReinforcements(Faction faction)
    {
        this.faction = faction;
    }

    public override bool AddFleeToil => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.StartingToil = new LordToil_Project144KingdomReinforcements();
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
    }
}

public sealed class LordToil_Project144KingdomReinforcements : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;
    public override bool ForceHighStoryDanger => true;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144KingdomReinforcement ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }
}

public sealed class JobGiver_Project144DefenderPatrol : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        MapComponent_Project144Raid comp = map?.GetComponent<MapComponent_Project144Raid>();
        if (map == null || comp == null)
            return null;

        IReadOnlyList<IntVec3> points = comp.PatrolPoints;
        if (points != null && points.Count > 0)
        {
            for (int i = 0; i < 8; i++)
            {
                IntVec3 candidate = points[Rand.Range(0, points.Count)];
                if (candidate.InBounds(map) && candidate.Standable(map) &&
                    pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some))
                {
                    Job job = JobMaker.MakeJob(JobDefOf.GotoWander, candidate);
                    job.locomotionUrgency = LocomotionUrgency.Walk;
                    job.expiryInterval = Rand.RangeInclusive(220, 420);
                    return job;
                }
            }
        }
        return null;
    }
}

public sealed class JobGiver_Project144DefenderEngageHostiles : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn hostile = comp.FindNearestHostileForDefender(pawn);
        if (hostile == null)
            return null;

        return Project144CombatUtility.MakeEngageJob(pawn, hostile);
    }
}

public sealed class JobGiver_Project144DefenderHuntTargets : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn target = comp.FindNearestHostileForDefender(pawn);
        return Project144CombatUtility.MakeChaseJob(pawn, target);
    }
}

public sealed class JobGiver_Project144RebelHuntEnemies : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn target = comp.FindNearestTargetForRebel(pawn);
        if (target == null)
            return null;

        return Project144CombatUtility.MakeEngageJob(pawn, target)
            ?? Project144CombatUtility.MakeChaseJob(pawn, target);
    }
}

public sealed class JobGiver_Project144ReinforcementHunt : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn target = comp.FindNearestTargetForReinforcement(pawn);
        if (target == null)
            return null;

        return Project144CombatUtility.MakeEngageJob(pawn, target)
            ?? Project144CombatUtility.MakeChaseJob(pawn, target);
    }
}

internal static class Project144CombatUtility
{
    internal static Job MakeEngageJob(Pawn pawn, Pawn hostile)
    {
        if (pawn == null || hostile == null || !hostile.Spawned)
            return null;

        Verb verb = pawn.TryGetAttackVerb(hostile, allowManualCastWeapons: true);
        if (verb != null && !verb.verbProps.IsMeleeAttack && verb.CanHitTarget(hostile))
        {
            pawn.pather?.StopDead();
            Job shoot = JobMaker.MakeJob(JobDefOf.AttackStatic, hostile);
            shoot.expiryInterval = 180;
            shoot.checkOverrideOnExpire = true;
            return shoot;
        }

        if (pawn.CanReach(hostile, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
        {
            Job attack = JobMaker.MakeJob(JobDefOf.AttackMelee, hostile);
            attack.expiryInterval = 240;
            attack.checkOverrideOnExpire = true;
            attack.attackDoorIfTargetLost = true;
            return attack;
        }

        return null;
    }

    internal static Job MakeChaseJob(Pawn pawn, Pawn target)
    {
        if (pawn == null || target == null || !target.Spawned)
            return null;

        if (!pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
            return null;

        Job job = JobMaker.MakeJob(JobDefOf.Goto, target);
        job.locomotionUrgency = LocomotionUrgency.Jog;
        job.expiryInterval = 180;
        job.checkOverrideOnExpire = true;
        job.canBashDoors = true;
        return job;
    }
}

public sealed class Alert_Project144KingdomReinforcements : Alert_Critical
{
    public Alert_Project144KingdomReinforcements()
    {
        defaultPriority = AlertPriority.Critical;
    }

    private MapComponent_Project144Raid FindActiveComp()
    {
        List<Map> maps = Find.Maps;
        if (maps == null)
            return null;

        for (int i = 0; i < maps.Count; i++)
        {
            MapComponent_Project144Raid comp = maps[i]?.GetComponent<MapComponent_Project144Raid>();
            if (comp != null && comp.IsKingdomReinforcementWarningActive)
                return comp;
        }
        return null;
    }

    public override string GetLabel()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return string.Empty;

        return "LastAutumn_Project144ReinforcementAlertLabel".Translate(
            comp.KingdomReinforcementTicksRemaining.ToStringTicksToPeriod());
    }

    public override TaggedString GetExplanation()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return TaggedString.Empty;

        return "LastAutumn_Project144ReinforcementAlertDesc".Translate(
            comp.KingdomReinforcementTicksRemaining.ToStringTicksToPeriod());
    }

    public override AlertReport GetReport()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return false;

        List<GlobalTargetInfo> culprits = comp.GetActiveRadioTargets();
        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Active;
    }
}

public sealed class Alert_Project144AssaultCountdown : Alert
{
    public Alert_Project144AssaultCountdown()
    {
        defaultPriority = AlertPriority.Medium;
    }

    private MapComponent_Project144Raid FindActiveComp()
    {
        List<Map> maps = Find.Maps;
        if (maps == null)
            return null;

        for (int i = 0; i < maps.Count; i++)
        {
            MapComponent_Project144Raid comp = maps[i]?.GetComponent<MapComponent_Project144Raid>();
            if (comp != null && comp.IsProject144Map && comp.IsEntryBriefingShown &&
                !comp.RebelAssaultSpawned && !comp.OutcomeSettled)
            {
                return comp;
            }
        }
        return null;
    }

    public override string GetLabel()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return string.Empty;

        return "LastAutumn_Project144AssaultAlertLabel".Translate(
            comp.RebelAssaultTicksRemaining.ToStringTicksToPeriod());
    }

    public override TaggedString GetExplanation()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return TaggedString.Empty;

        return "LastAutumn_Project144AssaultAlertDesc".Translate(
            comp.RebelAssaultTicksRemaining.ToStringTicksToPeriod(),
            comp.CountFunctionalRadios());
    }

    public override AlertReport GetReport()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return false;

        return comp.EnergyTower?.Spawned == true
            ? AlertReport.CulpritIs(comp.EnergyTower)
            : AlertReport.Active;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class Project144RaidPatches
{
    static Project144RaidPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(Project144RaidPatches)).Patch();
    }

    // Block caravan reformation on Project 144 until mission victory, rebel wipeout, tower destruction, or expiration.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanFormOrReformCaravanNow), MethodType.Getter)]
    private static void BlockCaravanReformProperty(FormCaravanComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Site_Project144 site && !site.CanAllowCaravanReform)
            __result = false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanReformNow))]
    private static void BlockCaravanReformMethod(FormCaravanComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Site_Project144 site && !site.CanAllowCaravanReform)
            __result = false;
    }

    // Attacking the 15 Project 144 defenders causes zero faction goodwill loss, but turns them hostile to the player.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool HandleDefenderDamaged(Pawn member, DamageInfo dinfo)
    {
        MapComponent_Project144Raid comp = member?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsOriginalDefender(member))
            return true;

        if (dinfo.Instigator?.Faction == Faction.OfPlayer && dinfo.Def.ExternalViolenceFor(member))
            comp.OnDefenderAttackedByPlayer(member, dinfo);

        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressDefenderDeathGoodwill(Pawn member, Map map)
    {
        Map resolvedMap = map ?? member?.MapHeld;
        MapComponent_Project144Raid comp = resolvedMap?.GetComponent<MapComponent_Project144Raid>();
        return comp == null || !comp.IsOriginalDefender(member);
    }

    // Suppress normal goodwill loss when attacking buildings on Project 144; patrol sight checks handle penalties.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_BuildingTookDamage))]
    private static bool HandleBuildingDamaged(Building building, DamageInfo dinfo)
    {
        MapComponent_Project144Raid comp = building?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map)
            return true;

        if (dinfo.Instigator is Pawn attacker && attacker.Faction == Faction.OfPlayer &&
            dinfo.Def.ExternalViolenceFor(building))
        {
            comp.OnBuildingAttackedByPlayer(attacker);
        }

        return false;
    }

    // Allow drafted player colonists to target Project 144 defenders even while Kingdom is neutral/allied.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttackOnDefenders(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn &&
            pawn.Map?.GetComponent<MapComponent_Project144Raid>()?.IsOriginalDefender(pawn) == true)
        {
            __result = true;
        }
    }

    // Local combat hostility between Project 144 defenders and player pawns without requiring Kingdom hostility.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    private static void LocalCombatHostility(Thing a, Thing b, ref bool __result)
    {
        if (__result || a == null || b == null || a.Destroyed || b.Destroyed)
            return;

        if (IsLocalCombatDefenderVsPlayer(a, b) || IsLocalCombatDefenderVsPlayer(b, a))
            __result = true;
    }

    private static bool IsLocalCombatDefenderVsPlayer(Thing maybeDefender, Thing maybePlayer)
    {
        if (maybeDefender is not Pawn defender || maybePlayer.Faction?.IsPlayer != true || defender.IsPrisoner)
            return false;

        MapComponent_Project144Raid comp = defender.Map?.GetComponent<MapComponent_Project144Raid>();
        return comp != null && comp.AreDefendersHostileToPlayer && comp.IsOriginalDefender(defender);
    }

    // Ensure AttackTargetsCache sees local-combat targets when Kingdom is still non-hostile.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    private static void IncludeLocalCombatTargets(IAttackTargetSearcher th, List<IAttackTarget> __result)
    {
        Thing searcher = th?.Thing;
        Map map = searcher?.Map;
        MapComponent_Project144Raid comp = map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map || !comp.AreDefendersHostileToPlayer || comp.IsKingdomHostile)
            return;

        if (searcher is Pawn defender && comp.IsOriginalDefender(defender))
        {
            List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (playerPawns != null)
            {
                for (int i = 0; i < playerPawns.Count; i++)
                {
                    Pawn target = playerPawns[i];
                    if (target != null && !target.Dead && !__result.Contains(target))
                        __result.Add(target);
                }
            }
        }
        else if (searcher.Faction == Faction.OfPlayer)
        {
            IReadOnlyList<Pawn> guards = comp.Defenders;
            for (int i = 0; i < guards.Count; i++)
            {
                Pawn guardTarget = guards[i];
                if (guardTarget != null && guardTarget.Spawned && !guardTarget.Dead &&
                    !guardTarget.IsPrisoner && !__result.Contains(guardTarget))
                {
                    __result.Add(guardTarget);
                }
            }
        }
    }

    private static readonly AccessTools.FieldRef<MentalStateHandler, Pawn> MentalStateHandlerPawn =
        AccessTools.FieldRefAccess<MentalStateHandler, Pawn>("pawn");

    // Defenders, rebels, and Kingdom reinforcements on Project 144 never panic-flee.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState))]
    private static bool PreventPanicFlee(MentalStateHandler __instance, MentalStateDef stateDef, ref bool __result)
    {
        if (stateDef != MentalStateDefOf.PanicFlee)
            return true;

        Pawn pawn = MentalStateHandlerPawn(__instance);
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp != null && comp.IsNoFleeProject144Pawn(pawn))
        {
            __result = false;
            return false;
        }

        return true;
    }

    // Immediate detonation if the Dead Man's Switch carrier dies on the map.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void CheckDeadMansSwitchCarrierKilled(Pawn __instance)
    {
        Map resolvedMap = __instance?.MapHeld;
        MapComponent_Project144Raid comp = resolvedMap?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map)
            return;

        if (__instance.Dead && comp.IsOriginalDefender(__instance))
            comp.CheckDeadMansSwitchIntegrity();
    }

    // Mark Project 144 map as closing before teardown destroys things so the Dead Man's Switch doesn't false-fire.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapDeiniter), nameof(MapDeiniter.Deinit))]
    private static void MarkMapClosingBeforeDeinit(Map map)
    {
        map?.GetComponent<MapComponent_Project144Raid>()?.MarkMapClosing();
    }
}
