using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using static LastAutumn.RailwayTuning;

namespace LastAutumn;

public abstract class Building_RailwayCore : Building
{
    internal RailwayGunUnit Unit => (Map?.Parent as Site_KingdomRailwayGun)?.Unit;
    internal bool Usable => Spawned && !Destroyed && HitPoints > MaxHitPoints * Disabled;
    internal bool Clear
    {
        get
        {
            foreach (var p in Map.mapPawns.AllPawnsSpawned)
                if (p.Faction == Map.Parent.Faction && !p.Dead && !p.Downed && !p.IsPrisoner) return false;
            return true;
        }
    }

    public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        if (Unit?.beta == true && dinfo.Def.armorCategory != null && dinfo.ArmorPenetrationInt < 1f)
            dinfo.SetAmount(dinfo.Amount * .55f);
        base.PreApplyDamage(ref dinfo, out absorbed);
    }

    public override void PostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        base.PostApplyDamage(dinfo, totalDamageDealt);
        if (!Usable && Spawned) GameComponent_KingdomRailwayGunBoss.Instance.CheckDamage(Unit);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        var u = Unit;
        base.Destroy(mode);
        if (u == null) return;
        if (u.gun == this) u.gun = null;
        if (u.terminal == this) u.terminal = null;
        GameComponent_KingdomRailwayGunBoss.Instance.CheckDamage(u);
    }

    public override string GetInspectString()
    {
        var u = Unit;
        if (u == null) return base.GetInspectString();
        if (u.Nuclear) return (base.GetInspectString() + "\n" + u.Name + " · " + u.Countdown).Trim();
        return (base.GetInspectString() + "\n" + u.Name + " · " + u.Countdown + "\n" +
            (!Usable ? "LA_RG_Repair".Translate() : u.captured ? "LA_RG_Controlled".Translate() :
                Clear ? "LA_RG_Capture".Translate() : "LA_RG_Clear".Translate())).Trim();
    }

    internal static bool Supplies(Pawn pawn, bool consume)
    {
        var stacks = new List<Thing>();
        foreach (Thing item in pawn.inventory.innerContainer) stacks.Add(item);
        foreach (var def in new[] { ThingDefOf.Steel, ThingDefOf.ComponentIndustrial })
            foreach (Thing item in pawn.Map.listerThings.ThingsOfDef(def))
                if (pawn.CanReach(item, PathEndMode.Touch, Danger.Deadly) && !item.IsForbidden(pawn))
                    stacks.Add(item);
        int steel = Steel, components = Components;
        var used = new List<(Thing stack, int count)>();
        foreach (var stack in stacks)
        {
            int count = Math.Min(stack.stackCount, stack.def == ThingDefOf.Steel ? steel :
                stack.def == ThingDefOf.ComponentIndustrial ? components : 0);
            if (count <= 0) continue;
            if (stack.def == ThingDefOf.Steel) steel -= count;
            else components -= count;
            used.Add((stack, count));
        }
        if (steel + components != 0) return false;
        if (consume)
            foreach (var pair in used) pair.stack.SplitOff(pair.count).Destroy();
        return true;
    }

    internal void Repair(Pawn pawn)
    {
        if (Unit?.Nuclear == true || Usable || !Clear || !Supplies(pawn, true)) return;
        HitPoints = MaxHitPoints / 2;
        if (Unit.captured && Unit.Ready) Unit.control = TrainControl.HijackedByPlayer;
    }
}

public sealed class Building_KingdomRailwayGun : Building_RailwayCore
{
    private int fired = -100;
    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref fired, "fired", -100);
    }

    internal int ShotAge => Find.TickManager.TicksGame - fired;

    internal void Flash(float azimuth, bool player)
    {
        if (!Spawned) return;
        fired = Find.TickManager.TicksGame;
        RailwayGunRendering.Fire(this, azimuth, player);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        RailwayGunRendering.Draw(this, drawLoc, Unit?.azimuth ?? 90f, ShotAge);
    }
}

public sealed class Building_RailwayGunCommandTerminal : Building_RailwayCore
{
    internal void Capture()
    {
        var u = Unit;
        if (u.Nuclear || !Clear || !u.Ready || u.captured) return;
        u.captured = true;
        u.control = TrainControl.HijackedByPlayer;
        u.aim = IntVec3.Invalid;
        var doors = new List<Building_Door>();
        foreach (var thing in Map.listerThings.AllThings)
            if (thing is Building_Door door && door.Faction == Map.Parent.Faction) doors.Add(door);
        foreach (var door in doors) door.SetFaction(Faction.OfPlayer);
        u.gun.SetFaction(Faction.OfPlayer);
        SetFaction(Faction.OfPlayer);
        Messages.Message("LA_RG_Captured".Translate(u.Name), this, MessageTypeDefOf.PositiveEvent);
        GameComponent_KingdomRailwayGunBoss.Instance.CheckVictory();
    }

    internal void Open()
    {
        if (Unit is { captured: true, Ready: true, HasCrew: true } u &&
            GameComponent_KingdomRailwayGunBoss.Instance.Active)
            Find.WindowStack.Add(new Dialog_RailwayGunFireControl(u));
        else Messages.Message("LA_RG_NoCrew".Translate(), MessageTypeDefOf.RejectInput);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var gizmo in base.GetGizmos()) yield return gizmo;
        if (Unit?.captured == true && GameComponent_KingdomRailwayGunBoss.Instance.Active)
            yield return new Command_Action
            {
                icon = def.uiIcon, defaultLabel = "LA_RG_Open".Translate(),
                defaultDesc = "LA_RG_NoCrew".Translate(), action = Open
            };
    }

    internal void OrderShot()
    {
        var u = Unit;
        if (u.loadRemaining > 0 || u.overheated || !u.Ready || !u.captured || !Clear) return;
        foreach (var p in Map.mapPawns.FreeColonistsSpawned)
        {
            if (!RailwayGunUnit.CanOperate(p) || !p.CanReserveAndReach(this, PathEndMode.Touch, Danger.Deadly)) continue;
            var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("LastAutumn_RailwayFire"), this);
            job.count = ++u.orderId;
            u.loadRemaining = u.loadTotal = RailwayBallistics.Load(u.charge, u.kind, u.Crew);
            if (p.jobs.TryTakeOrderedJob(job, JobTag.Misc)) return;
            u.loadRemaining = 0;
        }
        Messages.Message("LA_RG_NoCrew".Translate(), MessageTypeDefOf.RejectInput);
    }
}

public sealed class FloatMenuOptionProvider_RailwayGun : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn p = context.FirstSelectedPawn;
        if (clickedThing is not Building_RailwayCore core || core.Unit is not { Nuclear: false } u || !RailwayGunUnit.CanOperate(p))
            return null;
        if (!core.Clear) return new FloatMenuOption("LA_RG_Clear".Translate(), null);
        if (core.Usable && core is not Building_RailwayGunCommandTerminal) return null;
        if (core.Usable && !u.Ready) return new FloatMenuOption("LA_RG_Damaged".Translate(), null);
        if (core.Usable && u.captured)
            return new FloatMenuOption("LA_RG_Open".Translate(), ((Building_RailwayGunCommandTerminal)core).Open);
        if (!p.CanReach(core, PathEndMode.Touch, Danger.Deadly)) return new FloatMenuOption("NoPath".Translate(), null);
        bool repair = !core.Usable;
        string label = (repair ? "LA_RG_Repair" : "LA_RG_Capture").Translate();
        if (repair && !Building_RailwayCore.Supplies(p, false))
            return new FloatMenuOption(label + " · " + "LA_RG_Need".Translate(), null);
        return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(
                repair ? "LastAutumn_RailwayRepair" : "LastAutumn_RailwayCapture"), core), JobTag.Misc)), p, core);
    }
}

public sealed class JobDriver_RailwayGun : JobDriver
{
    private Building_RailwayCore Core => job.targetA.Thing as Building_RailwayCore;
    private bool Firing => job.def.defName == "LastAutumn_RailwayFire";
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        AddFinishAction(_ =>
        {
            if (Firing && Core?.Unit is { } u && job.count == u.orderId) u.loadRemaining = 0;
        });
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !RailwayGunUnit.CanOperate(pawn) || Core.Unit == null || !Core.Clear);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        if (Firing)
        {
            this.FailOn(() => !Core.Unit.Ready || !Core.Unit.captured || Core.Unit.orderId != job.count ||
                !GameComponent_KingdomRailwayGunBoss.Instance.Active);
            var work = ToilMaker.MakeToil();
            work.defaultCompleteMode = ToilCompleteMode.Never;
            work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            work.tickAction = () =>
            {
                var u = Core.Unit;
                u.azimuth = Mathf.MoveTowardsAngle(u.azimuth, u.bearing, 1f / TraverseTicksPerDegree);
                if (Mathf.Abs(Mathf.DeltaAngle(u.azimuth, u.bearing)) > .001f) return;
                if (--u.loadRemaining <= 0)
                {
                    GameComponent_KingdomRailwayGunBoss.Instance.Shoot(u);
                    ReadyForNextToil();
                }
            };
            yield return work;
            yield break;
        }

        bool repair = job.def.defName == "LastAutumn_RailwayRepair";
        var wait = Toils_General.Wait(repair ? RepairTicks : CaptureTicks, TargetIndex.A);
        wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        wait.WithProgressBarToilDelay(TargetIndex.A);
        yield return wait;
        yield return Toils_General.Do(() =>
        {
            if (repair) Core.Repair(pawn);
            else (Core as Building_RailwayGunCommandTerminal)?.Capture();
        });
    }
}

public sealed class RailwayGunIncomingShell : IncomingArtilleryShell
{
    private RailwayShellKind kind;
    private bool high, fromPlayer;
    private int number;
    private PlanetTile origin = PlanetTile.Invalid;
    private Vector2 endpoint;

    internal RailwayFlight Flight
    {
        get
        {
            if (!origin.Valid || !Spawned) return default;
            // Hostile salvos already use the local descent as their entire flight clock.
            // Player shells have already reached the target tile when descent starts.
            return new RailwayFlight(origin, endpoint, fromPlayer ? 1f : (float)age / descentTicks,
                descentTicks - age, number, !fromPlayer);
        }
    }
    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref kind, "kind");
        Scribe_Values.Look(ref high, "high");
        Scribe_Values.Look(ref fromPlayer, "fromPlayer");
        Scribe_Values.Look(ref number, "number");
        Scribe_Values.Look(ref origin, "origin", PlanetTile.Invalid);
        Scribe_Values.Look(ref endpoint.x, "endEast");
        Scribe_Values.Look(ref endpoint.y, "endNorth");
    }

    internal static void Drop(Map map, IntVec3 cell, RailwayShellKind kind, float angle, bool high, bool player,
        PlanetTile origin, int number, Vector2? landing = null)
    {
        var shell = (RailwayGunIncomingShell)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("LastAutumn_RailwayIncoming"));
        shell.kind = kind;
        shell.high = high;
        shell.fromPlayer = player;
        shell.origin = origin;
        var error = cell - map.Center;
        shell.endpoint = landing ?? RailwayGunUnit.Offset(origin, map.Tile) + new Vector2(error.x, error.z) * ImpactMetersPerCell;
        shell.number = number;
        shell.descentTicks = Descent;
        shell.startHeight = 100f;
        shell.lateralOffsetX = -Mathf.Sin(angle * Mathf.Deg2Rad) * 40;
        GenSpawn.Spawn(shell, cell, map);
        if (map.Parent is Site_KingdomRailwayGun site)
            site.keepMapAliveUntilTick = Find.TickManager.TicksGame + ImpactObservationTicks;
    }

    protected override void ImpactAndDestroy()
    {
        Map map = Map;
        var pos = Position;
        Destroy();
        bool ap = kind == RailwayShellKind.AP, spot = kind == RailwayShellKind.Spotting;
        if (ap)
            foreach (var c in CellRect.CenteredOn(pos, 1).ClipInsideMap(map))
                if (c.GetRoof(map) is { isNatural: false }) map.roofGrid.SetRoof(c, null);

        bool blocked = pos.GetRoof(map)?.isThickRoof == true;
        var direct = pos.GetEdifice(map) as Building_RailwayCore;
        if (!blocked)
        {
            if (ap && direct != null)
                direct.TakeDamage(new DamageInfo(DamageDefOf.Bomb, ApCoreDamage * (high ? HighAngleBonus : 1), 5));
            GenExplosion.DoExplosion(pos, map, spot ? SpotRadius : ap ? ApRadius : HeRadius,
                DamageDefOf.Bomb, null, damAmount: spot ? SpotDamage : ap ? ApDamage : HeDamage,
                armorPenetration: ap ? 5 : .65f, chanceToStartFire: kind == RailwayShellKind.HE ? .38f : 0,
                damageFalloff: true);
        }
        else FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 4, Color.gray);
        if (fromPlayer && map.Parent is Site_KingdomRailwayGun target)
        {
            var boss = GameComponent_KingdomRailwayGunBoss.Instance;
            var report = boss.Unit(!target.beta).logs.Find(r => r.number == number);
            if (report != null)
                report.detail = blocked ? "LA_RG_Blocked" : direct is Building_KingdomRailwayGun ? "LA_RG_GunHit" :
                    direct is Building_RailwayGunCommandTerminal ? "LA_RG_TerminalHit" : null;
            boss.Impact(target.Unit);
        }
    }
}
