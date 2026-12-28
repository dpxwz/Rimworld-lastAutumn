using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public class Verb_XueStrike : Verb_CastAbility
{
    private bool Pivot => ability.def == LastAutumnDefs.LastAutumn_XueThrow;
    public override bool MultiSelect => false;

    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ)
    {
        Pawn victim = targ.Pawn;
        return XueStrike.InReach(CasterPawn, root, victim) &&
            (!Pivot || XueStrike.CanTurn(CasterPawn, root, victim, 1) || XueStrike.CanTurn(CasterPawn, root, victim, -1));
    }

    public override void DrawHighlight(LocalTargetInfo target)
    {
        base.DrawHighlight(target);
        if (!CanHitTargetFrom(caster.Position, target))
            return;
        if (!Pivot)
            XueStrike.Preview(CasterPawn, caster.Position, target.Pawn, 0, true);
        else
            XueThrowDirection.DrawOptions(CasterPawn, target.Pawn, LocalTargetInfo.Invalid);
    }

    protected override bool TryCastShot()
    {
        Pawn pawn = CasterPawn;
        Pawn victim = currentTarget.Pawn;
        if (!ability.CanCast || !CanHitTargetFrom(pawn.Position, currentTarget))
            return false;
        IntVec3 d = victim.Position - pawn.Position;
        int turn = 0;
        if (Pivot)
        {
            if (!currentDestination.IsValid)
                return false;
            turn = XueStrike.Turn(d, currentDestination.Cell - pawn.Position);
            if (!XueStrike.CanTurn(pawn, pawn.Position, victim, turn))
                return false;
        }
        if (!base.TryCastShot())
            return false;
        pawn.Drawer.Notify_MeleeAttackOn(victim);
        XueMeleeCounter.WeakPoint(pawn, victim);
        if (victim.Spawned && !victim.Dead)
            Throw(pawn, victim, d, turn);
        return true;
    }

    protected static void Throw(Pawn pawn, Pawn victim, IntVec3 d, int turn) =>
        XueKnockbackFlyer.Start(pawn, victim, XueStrike.Direction(d, turn), turn, XueStrike.Distance(victim.BodySize), true);
}

public sealed class CompProperties_XueThrow : CompProperties_EffectWithDest
{
    public CompProperties_XueThrow() => compClass = typeof(XueThrowDirection);
}

public sealed class XueThrowDirection : CompAbilityEffect_WithDest, ITargetingSource
{
    public override TargetingParameters targetParams => new()
    {
        canTargetLocations = true, canTargetBuildings = false, canTargetPawns = false
    };

    public override bool CanHitTarget(LocalTargetInfo target)
    {
        IntVec3 from = CasterPawn.Position;
        if (!target.IsValid || !XueStrike.InReach(CasterPawn, from, selectedTarget.Pawn))
            return false;
        int turn = XueStrike.Turn(selectedTarget.Cell - from, target.Cell - from);
        return XueStrike.CanTurn(CasterPawn, from, selectedTarget.Pawn, turn);
    }

    // The vanilla destination selector's DrawHighlight is not virtual.
    void ITargetingSource.DrawHighlight(LocalTargetInfo target)
    {
        if (XueStrike.InReach(CasterPawn, CasterPawn.Position, selectedTarget.Pawn))
            DrawOptions(CasterPawn, selectedTarget.Pawn, target);
    }

    internal static void DrawOptions(Pawn pawn, Pawn victim, LocalTargetInfo target)
    {
        IntVec3 from = pawn.Position;
        int choice = target.IsValid ? XueStrike.Turn(victim.Position - from, target.Cell - from) : 0;
        for (int turn = -1; turn <= 1; turn += 2)
        {
            if ((choice == 0 || choice == turn) && XueStrike.CanTurn(pawn, from, victim, turn))
                XueStrike.Preview(pawn, from, victim, turn, true);
        }
    }
}

public sealed class Verb_XueWallJump : Verb_CastAbility
{
    private readonly List<IntVec3>[] reachable = { new(), new(), new() };
    private readonly HashSet<IntVec3> previewCells = new();
    private static readonly Color[] Colors = { Color.green, Color.cyan, new(1f, 0.55f, 0.1f) };
    private int previewTick = -1;
    private IntVec3 previewFrom;
    private Map previewMap;

    public override bool MultiSelect => false;
    public override float EffectiveRange => WallRoute.MaxRange;

    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ) =>
        targ.IsValid && !targ.HasThing && root == caster.Position &&
        new WallJumpSearch(CasterPawn).Best(targ.Cell, out _);

    public override void DrawHighlight(LocalTargetInfo target)
    {
        var search = new WallJumpSearch(CasterPawn);
        if (previewMap != caster.Map || previewFrom != caster.Position || GenTicks.TicksGame - previewTick >= 12)
        {
            previewMap = caster.Map;
            previewTick = GenTicks.TicksGame;
            previewFrom = caster.Position;
            search.Preview(reachable, previewCells);
        }
        for (int i = 0; i < reachable.Length; i++)
            if (reachable[i].Count > 0)
                GenDraw.DrawFieldEdges(reachable[i], Colors[i]);
        if (!target.IsValid || target.HasThing || !search.Best(target.Cell, out WallRoute route))
            return;

        IntVec3 from = caster.Position;
        DrawKick(route.first);
        DrawKick(route.second);
        XueStrike.Line(from, route.end, SimpleColor.Yellow);
        GenDraw.DrawTargetHighlight(route.end);

        void DrawKick(WallKick kick)
        {
            if (!kick.Active)
                return;
            GenDraw.DrawTargetHighlight(kick.wall);
            foreach (IntVec3 offset in GenAdj.CardinalDirections)
                if (kick.SideDoor(kick.wall + offset, caster.Map) is Building_Door door)
                    GenDraw.DrawTargetHighlight(door);
            XueStrike.Line(from, kick.foot, SimpleColor.Cyan);
            from = kick.foot;
        }
    }

    protected override bool TryCastShot()
    {
        if (!ability.CanCast || !new WallJumpSearch(CasterPawn).Best(currentTarget.Cell, out WallRoute route)
            || !base.TryCastShot())
            return false;
        XueJumpFlyer.Start(CasterPawn, route);
        return true;
    }
}
