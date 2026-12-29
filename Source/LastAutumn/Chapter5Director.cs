using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using static LastAutumn.Chapter5Schedule;

namespace LastAutumn;

internal sealed class Chapter5Director : IExposable
{
    private Map home;
    private Chapter5Branch branch;
    private Chapter5Ending ending;
    private List<Chapter5Wave> waves;
    private HashSet<int> attackers = new();
    private Chapter5RoyalParty court;
    private Pawn xue;
    private bool demandSent, defied, delayed;

    internal Chapter5Branch Branch => branch;
    internal Chapter5Ending Outcome => ending;
    internal Chapter5RoyalParty Court => court;
    internal bool Active => ending == Chapter5Ending.None && home?.IsPlayerHome == true &&
        home.gameConditionManager.GetActiveCondition<GameCondition_Whiteout>() != null;

    public void ExposeData()
    {
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref branch, "branch");
        Scribe_Values.Look(ref ending, "ending");
        Scribe_Collections.Look(ref waves, "waves", LookMode.Deep);
        Scribe_Collections.Look(ref attackers, "attackers", LookMode.Value);
        Scribe_Deep.Look(ref court, "court");
        Scribe_References.Look(ref xue, "xue");
        Scribe_Values.Look(ref demandSent, "demandSent");
        Scribe_Values.Look(ref defied, "defied");
        Scribe_Values.Look(ref delayed, "delayed");
    }

    internal void Start(LastAutumnCampaign campaign, Map map, Chapter5Branch forced = Chapter5Branch.None,
        int elapsed = 0, bool previousDemand = false)
    {
        home = map;
        branch = forced != Chapter5Branch.None ? forced : Select(LastAutumnCampaign.KingdomIsHostile,
            LastAutumnCampaign.KingdomIsAlly, LastAutumnCampaign.RebelsAreHostile,
            campaign.EffectiveProject144EndgameTrack == Project144EndgameTrack.Rebel);
        if (branch != Chapter5Branch.RebelAligned)
            campaign.LockRebelsPermanentlyHostileToPlayer();
        if (branch is Chapter5Branch.RebelAligned or Chapter5Branch.BothHostile)
            campaign.LockKingdomPermanentlyHostileToPlayer();
        if (branch == Chapter5Branch.KingdomAlly) court = new();
        waves = Build(branch);
        demandSent = previousDemand;
        if (previousDemand && LastAutumnCampaign.KingdomIsHostile) Defy();

        // A save from the railway-only version must not receive weeks of raids on load.
        foreach (var w in waves)
            if (!w.Final && w.due < elapsed) w.status = Chapter5Status.Skipped;

        Find.LetterStack.ReceiveLetter("LA_C5_Brief".Translate(),
            ("LA_C5_" + branch).Translate() + "\n\n" + "LA_C5_Balance".Translate(
                ("LA_C5_" + campaign.Project144KingdomPowerShift).Translate(),
                ("LA_C5_" + campaign.Project144RebelPowerShift).Translate()),
            LetterDefOf.NeutralEvent, home.Parent);
    }

    internal void Defy()
    {
        if (branch != Chapter5Branch.KingdomNonAlly || defied || ending != Chapter5Ending.None) return;
        defied = true;
        AddDualOffensive(waves);
    }

    internal void Surrender()
    {
        if (branch == Chapter5Branch.KingdomNonAlly) ending = Chapter5Ending.HostileTakeover;
    }

    internal void DebugAdvance(LastAutumnCampaign campaign)
    {
        var storm = home.gameConditionManager.GetActiveCondition<GameCondition_Whiteout>();
        int elapsed = storm.TicksPassed;
        if (branch == Chapter5Branch.KingdomNonAlly && demandSent && !defied)
        {
            Messages.Message("LA_C5_Answer".Translate(), MessageTypeDefOf.RejectInput);
            return;
        }
        int next = End;
        if (court != null)
        {
            if (elapsed < RelocationDay * GenDate.TicksPerDay) next = RelocationDay * GenDate.TicksPerDay;
            else if (elapsed < ArrivalDay * GenDate.TicksPerDay) next = ArrivalDay * GenDate.TicksPerDay;
        }
        if (branch == Chapter5Branch.KingdomNonAlly && !demandSent) next = DemandDay * GenDate.TicksPerDay;
        foreach (var wave in waves)
            if (wave.status == Chapter5Status.Pending)
                next = System.Math.Min(next, System.Math.Max(wave.due, wave.retryAt));
        if (next > elapsed) storm.startTick -= next - elapsed;
        Tick(campaign, home, storm);
    }

    internal void Tick(LastAutumnCampaign campaign, Map map, GameCondition_Whiteout storm)
    {
        if (home != map || ending != Chapter5Ending.None) return;
        int elapsed = storm.TicksPassed;
        if (elapsed % 60 != 0 && storm.TicksLeft > 0) return;
        if (campaign.Tower?.Map != home || campaign.Tower.Faction != Faction.OfPlayer ||
            !home.IsPlayerHome || Current.Game.gameEnder.gameEnding) return;

        court?.Tick(home, campaign.Tower.Position, elapsed);
        if (branch == Chapter5Branch.KingdomNonAlly && !demandSent && elapsed >= DemandDay * GenDate.TicksPerDay)
        {
            demandSent = true;
            if (LastAutumnCampaign.KingdomIsHostile) RefuseDemand();
            else ChoiceLetter_RailwayDemand.Send(home);
        }

        foreach (var wave in waves)
        {
            if (wave.status != Chapter5Status.Pending || elapsed < wave.due || elapsed < wave.retryAt) continue;
            if (Find.Storyteller.difficulty.threatScale <= 0f)
            {
                wave.status = Chapter5Status.Skipped;
                continue;
            }
            // No event can be replayed after a partial launch. Only retry bosses before any spawn.
            wave.status = Chapter5Status.Skipped;
            if (Launch(wave))
                wave.status = Chapter5Status.Launched;
            else if (wave.Final && elapsed < End)
            {
                wave.status = Chapter5Status.Pending;
                wave.retryAt = System.Math.Min(End, elapsed + GenDate.TicksPerDay);
            }
            else if (wave.attack == Chapter5Attack.Railway)
            {
                // An island with no legal pair of routes still receives a final ground assault.
                if (LaunchRailwayFallback(wave.multiplier))
                    wave.status = Chapter5Status.Launched;
            }
        }
        if (elapsed < End) return;

        if (CombatActive())
        {
            storm.TicksLeft = GenDate.TicksPerHour;
            if (!delayed)
            {
                delayed = true;
                Find.LetterStack.ReceiveLetter("LA_C5_Hold".Translate(), "LA_C5_HoldText".Translate(),
                    LetterDefOf.ThreatBig, home.Parent);
            }
            return;
        }

        storm.TicksLeft = 0;
        if (!HasSurvivors()) return;
        ending = Ending(branch, court?.Intact == true);
        court?.Release();
        string key = "LA_C5_" + ending;
        Find.LetterStack.ReceiveLetter(key.Translate(), (key + "Text").Translate(),
            ending == Chapter5Ending.RoyalLoss ? LetterDefOf.NegativeEvent : LetterDefOf.PositiveEvent, home.Parent);
    }

    internal static void RefuseDemand()
    {
        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        Faction.OfPlayer.TryAffectGoodwillWith(LastAutumnCampaign.GetOrCreateKingdom(), -200);
        campaign.LockKingdomPermanentlyHostileToPlayer();
        campaign.Director?.Defy();
        Messages.Message("LA_RG_Defied".Translate(), MessageTypeDefOf.ThreatBig);
    }

    private bool HasSurvivors()
    {
        foreach (var p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
            if (p.IsFreeColonist && court?.Members.Contains(p) != true) return true;
        return false;
    }

    private bool LaunchRailwayFallback(float multiplier)
    {
        if (!Current.Game.GetComponent<GameComponent_KingdomCommissarPush>()
            .TryTriggerCommissarPush(home, multiplier, true, out var assault, out _)) return false;
        Track(assault.spawnedPawns);
        return true;
    }

    // Share the launch code without advancing the live schedule or replacing its tracked boss.
    internal static bool DebugLaunch(Map map, Chapter5Wave wave, KingdomArms arms, bool railwayFallback)
    {
        var live = Current.Game.GetComponent<LastAutumnCampaign>()?.Director;
        var director = new Chapter5Director { home = map, court = live?.home == map ? live.court : null };
        if (railwayFallback)
            return director.LaunchRailwayFallback(wave.multiplier);
        if (wave.attack == Chapter5Attack.Railway)
            return GameComponent_KingdomRailwayGunBoss.Instance.Start(map, true);
        return director.Launch(wave, arms);
    }

    private bool Launch(Chapter5Wave wave, KingdomArms debugArms = KingdomArms.None)
    {
        switch (wave.attack)
        {
            case Chapter5Attack.Assassins:
                var worker = (IncidentWorker_RebelSilentAssassination)LastAutumnDefs.LastAutumn_RebelSilentAssassination.Worker;
                return worker.TryTrigger(home, wave.multiplier, wave.Day == 4 ? 2 : wave.Day == 12 ? 3 : 4,
                    wave.Day == 4 ? 3 : 4, court?.Members, director: this);
            case Chapter5Attack.Snipers:
                return BlizzardSniperAssault.TryTrigger(home, out _, wave.multiplier, director: this);
            case Chapter5Attack.Railway:
                var guns = GameComponent_KingdomRailwayGunBoss.Instance;
                return guns.alpha != null || guns.Start(home, false);
            case Chapter5Attack.Xue:
                xue = RebelXueAssault.Spawn(home, LastAutumnCampaign.FindRebelFaction());
                if (xue == null) return false;
                Find.LetterStack.ReceiveLetter("LA_C5_Xue".Translate(), "LA_C5_XueText".Translate(),
                    LetterDefOf.ThreatBig, xue);
                LaunchInfantry(wave);
                return true;
            case Chapter5Attack.Infantry:
                return LaunchInfantry(wave);
            default:
                wave.plan = new();
                return wave.plan.Launch(home, wave, this, debugArms);
        }
    }

    private bool LaunchInfantry(Chapter5Wave wave)
    {
        if (!Current.Game.GetComponent<GameComponent_RebelSuicideAssault>().TryTriggerRebelSuicideAssault(
                home, wave.multiplier, allowSuicideBombers: wave.Day > 2, sendLetter: true, ensureHostile: false,
                out var assault, out _)) return false;
        Track(assault.mainForcePawns);
        Track(assault.bomberPawns);
        return true;
    }

    internal void Track(List<Pawn> team)
    {
        foreach (var pawn in team) attackers.Add(pawn.thingIDNumber);
    }

    internal static bool Fighting(Pawn p, Map map) =>
        p is { Dead: false, Downed: false, IsPrisoner: false } && p.MapHeld == map && p.HostileTo(Faction.OfPlayer)
        && (p.Spawned || p.ParentHolder is PawnFlyer) && p.MentalStateDef != MentalStateDefOf.PanicFlee
        && p.GetLord()?.CurLordToil is not (LordToil_PanicFlee or LordToil_ExitMap or LordToil_ExitMapTraderFighting);

    private bool CombatActive()
    {
        if ((branch is Chapter5Branch.RebelAligned or Chapter5Branch.BothHostile || defied)
            && GameComponent_KingdomRailwayGunBoss.Instance.Active) return true;
        if (Fighting(xue, home)) return true;
        foreach (var p in home.mapPawns.AllPawnsSpawned)
            if (attackers.Contains(p.thingIDNumber) && Fighting(p, home)) return true;
        foreach (var w in waves)
            if (w.status == Chapter5Status.Pending || w.plan?.DrillActive(home) == true) return true;
        return false;
    }
}

// Scheduled attacks invoke their own budgeted workers directly, outside the storyteller.
[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class Chapter5ThreatFilter
{
    static Chapter5ThreatFilter() =>
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(Chapter5ThreatFilter)).Patch();

    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(IncidentWorker), nameof(IncidentWorker.CanFireNow));
        yield return AccessTools.Method(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute));
    }

    [HarmonyPrefix]
    private static bool Allow(IncidentWorker __instance)
    {
        var category = __instance.def.category;
        if (category != IncidentCategoryDefOf.ThreatBig && category != IncidentCategoryDefOf.ThreatSmall) return true;
        return Current.Game?.GetComponent<LastAutumnCampaign>()?.Director?.Active != true;
    }
}
