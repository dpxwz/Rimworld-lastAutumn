using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using static LastAutumn.RailwayTuning;

namespace LastAutumn;

// Vanilla caravan and pod arrival paths otherwise request Site's fixed 200x200 map on re-entry.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Site), nameof(Site.PreferredMapSize), MethodType.Getter)]
internal static class RailwaySiteSize
{
    static RailwaySiteSize() => new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RailwaySiteSize)).Patch();

    private static void Postfix(Site __instance, ref IntVec3 __result)
    {
        if (__instance is Site_KingdomRailwayGun) __result = new IntVec3(MapSize, 1, MapSize);
    }
}

internal sealed class RailwayBuildingState : IExposable
{
    internal ThingDef def;
    internal IntVec3 position;
    internal int hp;
    internal float fuel = -1;
    public void ExposeData()
    {
        Scribe_Defs.Look(ref def, "def");
        Scribe_Values.Look(ref position, "position");
        Scribe_Values.Look(ref hp, "hp");
        Scribe_Values.Look(ref fuel, "fuel", -1);
    }
}

public sealed class Site_KingdomRailwayGun : Site
{
    internal bool beta, saving;
    internal int keepMapAliveUntilTick;
    // The site owns a deployed Project 144 train even after the quest map is gone.
    internal RailwayGunUnit projectTrain;
    internal RailwayGunUnit Unit => projectTrain ?? GameComponent_KingdomRailwayGunBoss.Instance.Unit(beta);
    public override AcceptanceReport CanBeSettled => false;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref beta, "beta");
        Scribe_Deep.Look(ref projectTrain, "projectTrain");
        Scribe_Values.Look(ref keepMapAliveUntilTick, "keepMapAliveUntilTick");
    }

    internal Map Load()
    {
        keepMapAliveUntilTick = Find.TickManager.TicksGame + ImpactObservationTicks;
        return Map ?? GetOrGenerateMapUtility.GetOrGenerateMap(Tile, PreferredMapSize, null);
    }

    internal void Reveal(IntVec3 center)
    {
        foreach (var c in GenRadial.RadialCellsAround(center, RevealRadius, true))
            if (c.InBounds(Map)) Map.fogGrid.Unfog(c);
        foreach (var c in CellRect.CenteredOn(Map.Center, 32, 10).ClipInsideMap(Map))
            Map.fogGrid.Unfog(c);
    }

    public override string GetInspectString() => base.GetInspectString() + "\n" + Unit.Name + " · " + Unit.Countdown;

    protected override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (projectTrain is { Hostile: false } && !HasMap && Spawned)
        {
            Destroy();
            return;
        }
        if (!HasMap || !Unit.generated || Unit.terminal == null || Unit.captured) return;
        bool clear = Unit.terminal.Clear;
        if (doorsAlwaysOpenForPlayerPawns == clear) return;
        doorsAlwaysOpenForPlayerPawns = clear;
        Map.reachability.ClearCache();
        if (clear) Reveal(Unit.terminal.Position);
    }

    public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
    {
        alsoRemoveWorldObject = false;
        if (!HasMap || Map.mapPawns.AnyPawnBlockingMapRemoval || Map.AnyBuildingBlockingMapRemoval ||
            TransporterUtility.IncomingTransporterPreventingMapRemoval(Map) ||
            (projectTrain == null && GameComponent_KingdomRailwayGunBoss.Instance.Incoming(beta)) ||
            Find.TickManager.TicksGame < keepMapAliveUntilTick || Find.CurrentMap == Map)
            return false;
        return true;
    }

    // ShouldRemoveMapNow is also queried outside the actual deinit path.
    public override void Notify_MyMapAboutToBeRemoved()
    {
        base.Notify_MyMapAboutToBeRemoved();
        if (projectTrain is { Hostile: false }) return;
        saving = true;
        RailwayGunUnit u = Unit;
        u.buildings.Clear();
        u.roofs.Clear();
        var rect = GenStep_KingdomRailwayGun.Area(Map, beta);
        foreach (Thing thing in Map.listerThings.AllThings)
            if (thing is Building b && b.Spawned && rect.Contains(b.Position))
                u.buildings.Add(new RailwayBuildingState
                {
                    def = b.def, position = b.Position, hp = b.HitPoints,
                    fuel = b.TryGetComp<CompRefuelable>()?.Fuel ?? -1
                });
        foreach (var cell in rect)
            if (cell.Roofed(Map)) u.roofs.Add(cell);
        foreach (Pawn p in Map.mapPawns.AllPawnsSpawned)
            if (p.Faction == Faction && !u.gunners.Contains(p) && !u.guards.Contains(p))
                u.guards.Add(p);
        GameComponent_KingdomCounterBattery.PreserveSurvivingPawnsForReentry(u.gunners, Map, Faction);
        GameComponent_KingdomCounterBattery.PreserveSurvivingPawnsForReentry(u.guards, Map, Faction);
        u.gun = null;
        u.terminal = null;
    }
}

public sealed class GenStep_KingdomRailwayGun : GenStep
{
    public override int SeedPart => 14355;
    internal static CellRect Area(Map map, bool beta) => CellRect.CenteredOn(map.Center, beta ? 35 : 23, 10);

    public override void Generate(Map map, GenStepParams parms)
    {
        var site = (Site_KingdomRailwayGun)map.Parent;
        var u = site.Unit;
        var boss = GameComponent_KingdomRailwayGunBoss.Instance;
        var prefab = DefDatabase<PrefabDef>.GetNamed(u.beta ? "LastAutumn_RailwayBetaPrefab" : "LastAutumn_RailwayAlphaPrefab");
        bool restore = u.generated;
        site.saving = true;
        RailwayBuildingState Saved(ThingDef def, IntVec3 pos) =>
            u.buildings.Find(b => b.position == pos && b.def == def);
        bool Spawn(PrefabThingData data, IntVec3 cell, Rot4 rot)
        {
            if (restore) return Saved(data.def, cell) != null;
            int dz = Math.Abs(cell.z - map.Center.z);
            if (dz > 3 && u.ambushed && !u.beta) return false;
            if (data.def.defName == "Turret_MiniTurret")
            {
                if (!u.beta) return !u.Nuclear && boss.shift == FactionPowerShift.Empowered;
                if (cell.x < map.Center.x && cell.z < map.Center.z && boss.shift == FactionPowerShift.Weakened)
                    return false;
            }
            return true;
        }
        void Register(Thing thing)
        {
            if (thing is Building_KingdomRailwayGun gun) u.gun = gun;
            if (thing is Building_RailwayGunCommandTerminal terminal) u.terminal = terminal;
            if (restore && thing.def.useHitPoints && Saved(thing.def, thing.Position) is { } state)
                thing.HitPoints = Math.Min(state.hp, thing.MaxHitPoints);
            if (u.captured && thing is Building_RailwayCore or Building_Door)
                thing.SetFaction(Faction.OfPlayer);
            if (thing.TryGetComp<CompRefuelable>() is { } fuel)
            {
                float amount = restore ? Saved(thing.def, thing.Position).fuel : fuel.Props.fuelCapacity;
                if (fuel.Fuel > amount) fuel.ConsumeFuel(fuel.Fuel - amount);
                else if (fuel.Fuel < amount)
                    fuel.Refuel((amount - fuel.Fuel) / fuel.Props.FuelMultiplierCurrentDifficulty);
            }
            if (thing is Building_TurretGun) thing.TryGetComp<CompCanBeDormant>()?.WakeUp();
        }

        var rect = FixedPrefabUtility.SpawnFixedPrefab(map, prefab, map.Center, Rot4.North, site.Faction,
            autoRoofEnclosedRooms: !restore, clearMargin: 3, shouldSpawn: Spawn, onSpawned: Register);
        FixedPrefabUtility.EnsureSolidGround(map, rect.ExpandedBy(3));
        SnowpiercerTrack.Lay(map, rect.minX - 15, 15, .55f);
        SnowpiercerTrack.Lay(map, rect.maxX + 1, 15, .55f);
        RoofDef roof = u.beta ? DefDatabase<RoofDef>.GetNamed("LastAutumn_RailwayArmor") : RoofDefOf.RoofConstructed;
        if (restore)
            foreach (IntVec3 c in u.roofs) map.roofGrid.SetRoof(c, roof);
        else if (u.beta)
            foreach (IntVec3 c in rect)
                if (c.GetRoof(map) == RoofDefOf.RoofConstructed) map.roofGrid.SetRoof(c, roof);
        foreach (var c in rect)
            if (c.Roofed(map)) map.snowGrid.SetDepth(c, 0);

        if (!u.Nuclear) SnowpiercerUtility.EnsurePermanentWhiteout(map);
        Crew(map, u, site.Faction, boss);
        MapGenerator.PlayerStartSpot = map.Center + new IntVec3(0, 0, -12);
        u.generated = true;
        site.saving = false;
    }

    private static void Crew(Map map, RailwayGunUnit u, Faction kingdom, GameComponent_KingdomRailwayGunBoss boss)
    {
        var crew = new List<Pawn>();
        var guards = new List<Pawn>();
        var anchors = new Dictionary<Pawn, IntVec3>();
        int commissars = 0;
        void Place(Pawn pawn, bool gunner)
        {
            if (pawn == null) return;
            var near = map.Center + new IntVec3(gunner ? 8 : Rand.Chance(.5f) ? 15 : -15, 0,
                gunner ? (crew.Count % 2 == 0 ? 3 : -3) : u.ambushed ? 0 : Rand.Chance(.5f) ? 6 : -6);
            if (!CellFinder.TryFindRandomCellNear(near, map, gunner ? 3 : 7,
                c => c.Standable(map) && c.GetFirstPawn(map) == null &&
                    (!u.ambushed || gunner || c.Roofed(map)), out var cell))
                cell = CellFinder.RandomClosewalkCellNear(map.Center, map, 18);
            GenStep_KingdomArtilleryBattery.RespawnPreservedPawn(pawn, cell, map);
            if (gunner)
            {
                anchors[pawn] = cell;
                crew.Add(pawn);
            }
            else
            {
                guards.Add(pawn);
                if (pawn.kindDef == LastAutumnDefs.LastAutumn_KingdomEliteCommissar) commissars++;
            }
        }

        if (u.generated)
        {
            foreach (Pawn p in u.gunners)
                if (GenStep_KingdomArtilleryBattery.CanRespawnPreservedPawn(p, kingdom)) Place(p, true);
            foreach (Pawn p in u.guards)
                if (GenStep_KingdomArtilleryBattery.CanRespawnPreservedPawn(p, kingdom)) Place(p, false);
        }
        else
        {
            int budget = u.Nuclear ? 0 : (int)(boss.points * (u.beta ? 1 - AlphaShare : AlphaShare));
            void Recruit(PawnKindDef kind, bool gunner = false)
            {
                budget -= Math.Max(1, KingdomCommissarPushTuning.GetUnitPointCost(kind));
                Place(GenStep_KingdomArtilleryBattery.GenerateArtilleryPawn(kind, kingdom, map.Tile), gunner);
            }
            PawnKindDef soldier = LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
            for (int i = 0; i < (u.beta ? 4 : 2); i++) Recruit(soldier, true);
            if (u.beta)
            {
                int count = 4 + (int)boss.shift;
                for (int i = 0; i < count; i++) Recruit(LastAutumnDefs.LastAutumn_KingdomEliteCommissar);
                for (int i = 0; i < 48 && (i < 5 || budget > 0); i++)
                    Recruit(DefDatabase<PawnKindDef>.GetNamedSilentFail(i % 3 == 0 ? "RatkinKnight" : "RatkinEliteSoldier") ?? soldier);
            }
            else
            {
                int count = Mathf.Clamp(budget / Math.Max(1, KingdomCommissarPushTuning.GetUnitPointCost(soldier)), 3, 16);
                int total = u.Nuclear ? u.projectGuards : count + 2 * (int)boss.shift;
                for (int i = 0; i < total; i++) Recruit(soldier);
            }
        }

        u.gunners = crew;
        u.guards = guards;
        var all = new List<Pawn>(crew);
        all.AddRange(guards);
        TravelWarmth.Equip(map, all, caravan: false, durationTicksOverride: 30 * GenDate.TicksPerDay, maintainInsulation: true);
        if (commissars > 0)
            LordMaker.MakeNewLord(kingdom, new LordJob_KingdomCommissarPush(kingdom, map.uniqueID, commissars), map, guards);
        else
            crew = all;
        if (crew.Count > 0)
            LordMaker.MakeNewLord(kingdom, new LordJob_ArtilleryBatteryDefense(map.Center, anchors), map, crew);
    }
}
