using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class MapComponent_Project144Raid
{
    private const int Hour = GenDate.TicksPerHour;
    private const int LockLead = 3 * Hour / 2;
    private const int Reload = 8 * Hour;

    private RailwayGunUnit projectTrain;
    private Site_KingdomRailwayGun deployedSite;
    private List<int> railAmbushers;
    private bool projectTrainCleared;

    internal RailwayGunUnit ProjectTrain => projectTrain;
    internal static MapComponent_Project144Raid ActiveBattery
    {
        get
        {
            foreach (var candidate in Find.Maps)
                if (candidate.Parent is Site_Project144 && candidate.GetComponent<MapComponent_Project144Raid>()
                    is { outcomeSettled: false, mapClosing: false, projectTrain.Hostile: true } raid)
                    return raid;
            return null;
        }
    }

    private void ExposeProjectTrain()
    {
        // Before contact the raid owns the unit. After contact the train site owns it,
        // so an occupied train map survives removal of the quest map.
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            // Damage callbacks may disable the gun between raid ticks, just before
            // the now-empty train site despawns. Never save a dangling reference.
            if (projectTrain is { Hostile: false })
            {
                projectTrainCleared = true;
                StandDownTrain();
            }
            deployedSite = projectTrain?.site;
        }
        Scribe_References.Look(ref deployedSite, "projectTrainSite");
        if (Scribe.mode != LoadSaveMode.Saving || deployedSite == null)
            Scribe_Deep.Look(ref projectTrain, "projectTrain");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && deployedSite != null)
            projectTrain = deployedSite.projectTrain;
        Scribe_Collections.Look(ref railAmbushers, "railAmbushers", LookMode.Value);
        Scribe_Values.Look(ref projectTrainCleared, "projectTrainCleared");
        Scribe_Values.Look(ref impactTick, "nuclearImpactTick", -1);
        Scribe_Values.Look(ref impactCenter, "nuclearImpactCenter", IntVec3.Invalid);
    }

    private static int FirstDelay(int disabled, int march) =>
        Math.Max(12 * Hour, march + 4 * Hour) + disabled * LockLead;

    private void DeployProjectTrain(int disabled)
    {
        if (projectTrain != null || projectTrainCleared || kingdomReinforcementsTriggered) return;
        var home = Current.Game.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        var origin = home?.Tile ?? map.Tile;
        var train = RailwayGunRoutePlanner.PlanProject144(map.Tile, origin, out int march);
        // An island may have no rail corridor near 144 reachable from the colony.
        if (train == null && origin != map.Tile)
            train = RailwayGunRoutePlanner.PlanProject144(origin, origin, out march);
        if (train == null)
        {
            Log.Warning("[Last Autumn] No reachable rail position for Project 144. Skipping the battery.");
            projectTrainCleared = true;
            return;
        }
        projectTrain = train;
        railAmbushers = new List<int>();
        train.nextFire = Find.TickManager.TicksGame + FirstDelay(disabled, march);
        int guards = Mathf.Clamp(Mathf.RoundToInt(CalculateKingdomReinforcementPoints() / 300f), 8, 12);
        train.projectGuards = Mathf.RoundToInt(guards * (1f - disabled * .1f));
        for (int i = 0; i < train.route.Count; i++) train.sidings.Add(i);
        Find.LetterStack.ReceiveLetter(train.Name, train.Countdown + "\n\n" + "LA_RG_AmbushDesc".Translate(),
            LetterDefOf.ThreatBig, new GlobalTargetInfo(train.Tile), relatedFaction: Kingdom, quest: GetQuestPart()?.quest);
    }

    internal Command_Toggle AmbushProjectTrain(Caravan caravan) =>
        projectTrain is { Hostile: true, Locked: false } train && train.route.Contains(caravan.Tile)
            ? GameComponent_KingdomRailwayGunBoss.AmbushCommand(caravan, railAmbushers, new[] { train })
            : null;

    private void StandDownTrain()
    {
        if (projectTrain == null) return;
        projectTrain.control = TrainControl.Neutralized;
        projectTrain.aim = IntVec3.Invalid;
        projectTrain = null;
        deployedSite = null;
        railAmbushers = null;
    }

    public override void MapRemoved() => StandDownTrain();

    private void TickProjectTrain(int now)
    {
        var train = projectTrain;
        if (train == null) return;
        if (train.Hostile && train.Locked)
        {
            if (train.site?.Spawned != true) train.control = TrainControl.Neutralized;
            else GameComponent_KingdomRailwayGunBoss.Instance.CheckDamage(train);
        }
        else if (train.Hostile)
        {
            // TickProjectTrain runs every 15 ticks. Move one siding after each strike.
            train.Advance(now, 15);
            if (!train.EnsureFreeTile()) train.control = TrainControl.Neutralized;
            else if (now % 30 == 0) GameComponent_KingdomRailwayGunBoss.Contact(train, railAmbushers);
        }
        if (!train.Hostile)
        {
            projectTrainCleared = true;
            StandDownTrain();
            return;
        }
        if (train.Moving) return;
        if (train.gun?.Spawned == true)
            train.azimuth = train.Tile.Layer.GetHeadingFromTo(train.Tile, map.Tile);
        if (now < train.nextFire - LockLead) return;
        if (!train.aim.IsValid)
        {
            train.aim = SelectNuclearTarget();
            Messages.Message("LA_RG_Warning".Translate(train.Name, train.Countdown),
                new TargetInfo(train.aim, map), MessageTypeDefOf.ThreatBig);
        }
        if (now < train.nextFire) return;

        var center = train.aim;
        train.aim = IntVec3.Invalid;
        train.nextFire = now + Reload;
        train.round++;
        if (!train.Locked && train.route.Count > 1) train.movement = TrainMovement.Moving;
        NuclearImpact(center, now);
    }

    private IntVec3 SelectNuclearTarget()
    {
        var targets = new List<IntVec3>();
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
            if (!p.Dead && !p.Downed && !p.IsPrisoner && (p.IsColonistPlayerControlled || rebelPawns.Contains(p)))
                targets.Add(p.Position);

        var fallback = energyTower?.Spawned == true ? energyTower.Position : map.Center;
        var best = fallback;
        int highest = 1;
        foreach (var c in targets)
        {
            int score = 0;
            foreach (var other in targets)
                if (c.DistanceToSquared(other) <= 12 * 12) score++;
            if (score > highest || (score == highest && score > 1 &&
                c.DistanceToSquared(fallback) < best.DistanceToSquared(fallback)))
            {
                highest = score;
                best = c;
            }
        }
        return best;
    }

    internal void DebugTrain(int lead)
    {
        if (projectTrain is not { Hostile: true } train) return;
        if (train.Moving)
        {
            train.movement = TrainMovement.Anchored;
            train.travel = 0;
        }
        train.nextFire = Find.TickManager.TicksGame + lead;
    }
}

public sealed class Alert_Project144RailwayGun : Alert_Critical
{
    private static MapComponent_Project144Raid Raid => MapComponent_Project144Raid.ActiveBattery;

    public override string GetLabel() =>
        Raid?.ProjectTrain is { } u ? u.Name + " · " + u.Countdown : string.Empty;

    public override TaggedString GetExplanation() => Raid?.ProjectTrain is { } u
        ? (u.aim.IsValid ? "LA_RG_Warning".Translate(u.Name, u.Countdown)
            : "LA_RG_AmbushDesc".Translate()) : TaggedString.Empty;

    public override AlertReport GetReport()
    {
        var raid = Raid;
        if (raid?.ProjectTrain is not { } u) return false;
        var targets = new List<GlobalTargetInfo> { new GlobalTargetInfo(u.Tile) };
        if (u.aim.IsValid) targets.Add(new GlobalTargetInfo(u.aim, raid.map));
        return AlertReport.CulpritsAre(targets);
    }
}
