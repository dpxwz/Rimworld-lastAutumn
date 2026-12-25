using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class IncidentWorker_Whiteout : IncidentWorker_MakeGameCondition, IDebugForceExecutableIncident
{
    protected override bool CanFireNowSub(IncidentParms parms)
    {
        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        return campaign.CurrentChapter == LastAutumnDefs.LastAutumn_Chapter5 &&
               campaign.HasRandomIncident(def) &&
               parms.target is Map map && map.IsPlayerHome && !map.generatorDef.isUnderground &&
               !GameCondition.MapExcludedByFilter(def.gameCondition, map) && base.CanFireNowSub(parms);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        return CanFireNowSub(parms) && base.TryExecuteWorker(parms);
    }

    internal bool TryTriggerFromCampaign(IncidentParms parms)
    {
        if (parms?.target is not Map map || !map.IsPlayerHome || map.generatorDef.isUnderground ||
            GameCondition.MapExcludedByFilter(def.gameCondition, map))
        {
            return false;
        }

        GameCondition existing = map.gameConditionManager.GetActiveCondition(def.gameCondition);
        if (existing != null)
        {
            existing.suppressEndMessage = true;
            existing.End();
        }

        return base.TryExecuteWorker(parms);
    }

    public bool ForceExecuteForDebug(IncidentParms parms)
    {
        if (parms?.target is not Map map)
            return false;

        GameCondition existing = map.gameConditionManager.GetActiveCondition(def.gameCondition);
        if (existing != null)
        {
            existing.suppressEndMessage = true;
            existing.End();
        }

        return base.TryExecuteWorker(parms);
    }
}

public sealed class GameCondition_Whiteout : GameCondition
{
    private const int ExposureCheckInterval = 30;
    private static readonly SkyColorSet GustPeakSkyColors = new(
        new Color(0.62f, 0.71f, 0.80f),
        new Color(0.86f, 0.90f, 0.94f),
        new Color(0.82f, 0.88f, 0.95f),
        0.42f);

    private bool watchingPawns;
    private bool royalDemandSent;
    private bool battleScheduled;
    private int retryBattle;

    private void TickRailwayBattle()
    {
        if (Permanent || !SingleMap.IsPlayerHome) return;
        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        if (!campaign.Chapter5WhiteoutTriggered || campaign.CurrentChapter?.number != 5 ||
            SingleMap != GameComponent_KingdomCounterBattery.ResolveHomeTargetMap()) return;
        var boss = GameComponent_KingdomRailwayGunBoss.Instance;
        if (!battleScheduled)
        {
            battleScheduled = true;
            kingdomEnemy = LastAutumnCampaign.KingdomIsHostile;
            nonAlly = !kingdomEnemy && !LastAutumnCampaign.KingdomIsAlly;
            if (kingdomEnemy) campaign.LockKingdomPermanentlyHostileToPlayer();
            if (!LastAutumnCampaign.RebelsAreHostile &&
                (!kingdomEnemy || campaign.EffectiveProject144EndgameTrack != Project144EndgameTrack.Rebel))
                campaign.LockRebelsPermanentlyHostileToPlayer();
        }
        if (nonAlly && !royalDemandSent && TicksPassed >= 6 * GenDate.TicksPerDay)
        {
            royalDemandSent = true;
            if (!LastAutumnCampaign.KingdomIsHostile) ChoiceLetter_RailwayDemand.Send(SingleMap);
        }
        if (nonAlly && royalDemandSent && LastAutumnCampaign.KingdomIsHostile)
            kingdomEnemy = true;
        if (!kingdomEnemy || TicksPassed < RailwayTuning.StartDay * GenDate.TicksPerDay ||
            Find.Storyteller.difficulty.threatScale <= 0) return;
        if (boss.alpha == null && TicksPassed >= retryBattle)
        {
            retryBattle = TicksPassed + GenDate.TicksPerDay;
            boss.Start(SingleMap, false);
        }
        if (TicksPassed < RailwayTuning.EndDay * GenDate.TicksPerDay) return;
        if (!boss.Active)
        {
            if (boss.delayed) TicksLeft = 0;
            return;
        }
        if (!boss.delayed)
        {
            boss.delayed = true;
            Find.LetterStack.ReceiveLetter("LA_RG_Title".Translate(), "LA_RG_Delayed".Translate(),
                LetterDefOf.ThreatBig, SingleMap.Parent);
        }
        // Keep the original weather and exposure state. End on the first tick after both threats cease.
        TicksLeft = GenDate.TicksPerHour;
    }

    private bool kingdomEnemy, nonAlly;
    private bool roofCollapseWarningSent;
    private int roofCollapseNoticeTick = -1;
    private int lastRoofCollapseTick = -1;

    public override float TemperatureOffset() => def.temperatureOffset;
    public override WeatherDef ForcedWeather() => def.weatherDef;

    public override SkyTarget? SkyTarget(Map map) =>
        new SkyTarget(1f, GustPeakSkyColors, 1f, 1f);

    public override float SkyTargetLerpFactor(Map map)
    {
        float gust = map?.GetComponent<MapComponent_WhiteoutVisuals>()?.CurrentGust ?? 0f;
        return Mathf.Clamp01(gust * 0.35f) * GameConditionUtility.LerpInOutValue(this, 600f);
    }

    public override void Init()
    {
        base.Init();
        if (SingleMap != null)
        {
            SingleMap.weatherManager.TransitionTo(ForcedWeather());
            MapComponent_WhiteoutVisuals visuals = SingleMap.GetComponent<MapComponent_WhiteoutVisuals>();
            visuals?.StartArrivalSweep();
            if (SingleMap.IsPlayerHome && !Permanent)
                visuals?.StartAirRaidSiren();
            WatchPawns();
        }
    }

    public override void GameConditionTick()
    {
        if (SingleMap == null)
            return;

        TickRailwayBattle();

        // RimWorld restores saved conditions without calling Init again.
        if (!watchingPawns)
            WatchPawns();
        else if (TicksPassed % ExposureCheckInterval == 0)
            UpdateExposure();

        if (TicksPassed % WhiteoutRoofCollapseUtility.CheckIntervalTicks == 0)
            TickRoofCollapse();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref battleScheduled, "battleScheduled");
        Scribe_Values.Look(ref kingdomEnemy, "kingdomEnemy");
        Scribe_Values.Look(ref nonAlly, "nonAlly");
        Scribe_Values.Look(ref royalDemandSent, "royalDemandSent");
        Scribe_Values.Look(ref retryBattle, "retryBattle");
        Scribe_Values.Look(ref roofCollapseWarningSent, "roofCollapseWarningSent", false);
        Scribe_Values.Look(ref roofCollapseNoticeTick, "roofCollapseNoticeTick", -1);
        Scribe_Values.Look(ref lastRoofCollapseTick, "lastRoofCollapseTick", -1);
    }

    private void TickRoofCollapse()
    {
        if (SingleMap == null || !SingleMap.IsPlayerHome || SingleMap.generatorDef.isUnderground)
            return;

        if (TicksPassed < WhiteoutRoofCollapseUtility.GracePeriodTicks)
            return;

        if (!roofCollapseWarningSent)
        {
            roofCollapseWarningSent = true;
            roofCollapseNoticeTick = TicksPassed;
            WhiteoutRoofCollapseUtility.SendRoofCollapseRiskLetter(SingleMap);
            return;
        }

        if (roofCollapseNoticeTick >= 0 &&
            TicksPassed - roofCollapseNoticeTick < WhiteoutRoofCollapseUtility.PostNoticeBufferTicks)
        {
            return;
        }

        if (lastRoofCollapseTick >= 0 &&
            TicksPassed - lastRoofCollapseTick < WhiteoutRoofCollapseUtility.MinCooldownTicks)
        {
            return;
        }

        if (Rand.MTBEventOccurs(
                WhiteoutRoofCollapseUtility.CollapseMtbDays,
                GenDate.TicksPerDay,
                WhiteoutRoofCollapseUtility.CheckIntervalTicks))
        {
            if (WhiteoutRoofCollapseUtility.TryTriggerCollapse(SingleMap))
                lastRoofCollapseTick = TicksPassed;
        }
    }

    private void WatchPawns()
    {
        SingleMap.events.ThingDespawned += OnThingDespawned;
        watchingPawns = true;
        UpdateExposure();
    }

    private void UpdateExposure()
    {
        var pawns = SingleMap.mapPawns.AllPawnsSpawned;
        for (int i = pawns.Count - 1; i >= 0; i--)
        {
            Pawn pawn = pawns[i];
            bool outdoors = pawn.GetRoom()?.UsesOutdoorTemperature ?? !pawn.Position.Roofed(SingleMap);
            SetExposure(pawn, outdoors);
        }
    }

    private static void OnThingDespawned(Thing thing)
    {
        if (thing is Pawn pawn)
            SetExposure(pawn, false);
    }

    private static void SetExposure(Pawn pawn, bool exposed)
    {
        HediffDef wind = LastAutumnDefs.LastAutumn_HowlingWind;
        Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(wind);
        if (exposed && existing == null)
            pawn.health.AddHediff(wind);
        else if (!exposed && existing != null)
            pawn.health.RemoveHediff(existing);
    }

    public override void End()
    {
        base.End();
        if (SingleMap == null)
            return;

        SingleMap.events.ThingDespawned -= OnThingDespawned;
        var pawns = SingleMap.mapPawns.AllPawnsSpawned;
        for (int i = pawns.Count - 1; i >= 0; i--)
            SetExposure(pawns[i], false);

        SingleMap.GetComponent<MapComponent_WhiteoutVisuals>()?.ResetForWhiteoutEnd();
        if (SingleMap.weatherManager.curWeather == ForcedWeather())
            SingleMap.weatherDecider.StartNextWeather();
    }
}

// Other conditions and devices can request weather transitions directly.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(WeatherManager), nameof(WeatherManager.TransitionTo))]
internal static class WhiteoutWeatherLock
{
    static WhiteoutWeatherLock()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(WhiteoutWeatherLock)).Patch();
    }

    private static void Prefix(Map ___map, ref WeatherDef newWeather)
    {
        var whiteout = ___map.gameConditionManager.GetActiveCondition<GameCondition_Whiteout>();
        if (whiteout != null && whiteout.CanApplyOnMap(___map))
            newWeather = whiteout.ForcedWeather();
    }
}
