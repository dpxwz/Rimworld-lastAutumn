using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Verb_XueStrike : Verb_CastAbility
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
        XueKnockbackFlyer.Start(pawn, victim, XueStrike.Direction(d, turn), turn, XueStrike.Distance(victim.BodySize), true);
        return true;
    }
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
    private readonly List<IntVec3> reachable = new();
    private int previewTick = -1;
    private IntVec3 previewFrom;

    public override bool MultiSelect => false;
    public override float EffectiveRange => WallRoute.Reach + WallRoute.Range;

    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ) =>
        targ.IsValid && !targ.HasThing && root == caster.Position &&
        WallRoute.Best(CasterPawn, targ.Cell, WallRoute.Supports(CasterPawn), out _);

    public override void DrawHighlight(LocalTargetInfo target)
    {
        var options = WallRoute.Supports(CasterPawn);
        if (previewFrom != caster.Position || previewTick < 0 || GenTicks.TicksGame - previewTick >= 12)
        {
            previewTick = GenTicks.TicksGame;
            previewFrom = caster.Position;
            reachable.Clear();
            int count = GenRadial.NumCellsInRadius(EffectiveRange);
            for (int i = 1; i < count && options.Count > 0; i++)
            {
                IntVec3 c = previewFrom + GenRadial.RadialPattern[i];
                if (WallRoute.Best(CasterPawn, c, options, out _))
                    reachable.Add(c);
            }
        }
        if (reachable.Count > 0)
            GenDraw.DrawFieldEdges(reachable, Color.cyan);
        if (!target.IsValid || !WallRoute.Best(CasterPawn, target.Cell, options, out WallRoute route))
            return;
        GenDraw.DrawTargetHighlight(route.wall);
        XueStrike.Line(caster.Position, route.foot, SimpleColor.Cyan);
        XueStrike.Line(route.foot, route.end, SimpleColor.Yellow);
        GenDraw.DrawTargetHighlight(route.end);
    }

    protected override bool TryCastShot()
    {
        if (!ability.CanCast || !WallRoute.Best(CasterPawn, currentTarget.Cell, WallRoute.Supports(CasterPawn), out WallRoute route)
            || !base.TryCastShot())
            return false;
        XueJumpFlyer.Start(CasterPawn, route);
        return true;
    }
}
