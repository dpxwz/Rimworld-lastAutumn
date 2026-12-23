using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

internal static class XueSnowVeil
{
    internal static bool Covered(MapComponent_DeepSnow snow, IntVec3 cell) =>
        snow != null && snow.GetTier(cell) != DeepSnowTier.None;

    internal static void Update(Pawn pawn)
    {
        HediffDef desired = null;
        if (pawn.Spawned && !pawn.Dead && !pawn.Downed && !pawn.stances.stunner.Stunned &&
            Covered(pawn.Map.GetComponent<MapComponent_DeepSnow>(), pawn.Position))
        {
            // Vanilla uses visibleToPlayer for both the sprite and player targeting.
            desired = pawn.Faction?.IsPlayer == true
                ? LastAutumnDefs.LastAutumn_XueSnowVeilPlayer
                : LastAutumnDefs.LastAutumn_XueSnowVeil;
        }
        Set(pawn, desired);
    }

    internal static void Clear(Pawn pawn) => Set(pawn, null);

    private static void Set(Pawn pawn, HediffDef desired)
    {
        Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_XueSnowVeil) ??
            pawn.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_XueSnowVeilPlayer);
        if (current?.def == desired)
            return;
        if (current != null)
            pawn.health.RemoveHediff(current);
        if (desired != null)
            pawn.health.AddHediff(desired);
    }

    // Take cover along the approach without sending a melee fighter away from her target.
    internal static Job Approach(Pawn pawn, MapComponent_DeepSnow snow)
    {
        if (snow == null || !snow.HasAnyExtraSnow || Covered(snow, pawn.Position))
            return null;
        Pawn target = pawn.mindState.enemyTarget as Pawn ?? pawn.CurJob?.targetA.Pawn;
        if (!XueStrike.Enemy(pawn, target))
            return null;
        IntVec3 best = IntVec3.Invalid;
        int distance = pawn.Position.DistanceToSquared(target.Position);
        foreach (IntVec3 step in GenAdj.AdjacentCells)
        {
            IntVec3 cell = pawn.Position + step;
            int d = cell.DistanceToSquared(target.Position);
            if (d >= distance || !Covered(snow, cell) || !XueFlight.Free(cell, pawn.Map) ||
                XueStrike.CornerBlocked(pawn.Position, step, pawn.Map))
                continue;
            best = cell;
            distance = d;
        }
        return best.IsValid ? JobMaker.MakeJob(JobDefOf.Goto, best) : null;
    }
}
