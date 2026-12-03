using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

public sealed class CompProperties_AbilityCicadaShell : CompProperties_AbilityEffect
{
    public HediffDef invisibilityHediff;
    public int invisibilityDurationTicks = 300;
    public ThingDef decoyThingDef;
    public int decoyDurationTicks = 600;

    public CompProperties_AbilityCicadaShell()
    {
        compClass = typeof(CompAbilityEffect_CicadaShell);
    }
}

public sealed class CompAbilityEffect_CicadaShell : CompAbilityEffect
{
    public new CompProperties_AbilityCicadaShell Props => (CompProperties_AbilityCicadaShell)props;

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        Pawn caster = parent?.pawn;
        Map map = caster?.Map;
        if (caster == null || !caster.Spawned || map == null || !target.IsValid)
            return false;

        IntVec3 dest = target.Cell;
        if (!dest.InBounds(map) || dest.Fogged(map))
        {
            if (throwMessages)
                Messages.Message("LastAutumn_CicadaShellInvalidCell".Translate(), caster, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (!dest.Standable(map) || dest.GetFirstPawn(map) != null)
        {
            if (throwMessages)
                Messages.Message("LastAutumn_CicadaShellBlockedCell".Translate(), new TargetInfo(dest, map), MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (!GenSight.LineOfSight(caster.Position, dest, map, skipFirstCell: true))
        {
            if (throwMessages)
                Messages.Message("LastAutumn_CicadaShellNoLineOfSight".Translate(), new TargetInfo(dest, map), MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        return base.Valid(target, throwMessages);
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);

        Pawn caster = parent?.pawn;
        Map map = caster?.Map;
        if (caster == null || !caster.Spawned || map == null || !target.IsValid)
            return;

        IntVec3 targetCell = target.Cell;
        if (!targetCell.InBounds(map) || !targetCell.Standable(map))
            return;

        IntVec3 originCell = caster.Position;
        Rot4 originFacing = caster.Rotation.IsValid ? caster.Rotation : Rot4.South;

        FleckMaker.Static(originCell.ToVector3Shifted(), map, FleckDefOf.PsycastSkipFlashEntry);
        FleckMaker.ThrowSmoke(originCell.ToVector3Shifted(), map, 1.5f);
        SoundDefOf.Psycast_Skip_Entry.PlayOneShot(new TargetInfo(originCell, map));

        caster.Position = targetCell;
        caster.pather?.StopDead();
        caster.Notify_Teleported(endCurrentJob: true, resetTweenedPos: true);
        if ((caster.Faction == Faction.OfPlayer || caster.IsPlayerControlled) && targetCell.Fogged(map))
            FloodFillerFog.FloodUnfog(targetCell, map);

        FleckMaker.Static(targetCell.ToVector3Shifted(), map, FleckDefOf.PsycastSkipInnerExit);
        FleckMaker.ThrowSmoke(targetCell.ToVector3Shifted(), map, 1.2f);
        SoundDefOf.Psycast_Skip_Exit.PlayOneShot(new TargetInfo(targetCell, map));

        ApplyCloakHediff(caster);
        SpawnDecoy(caster, map, originCell, originFacing);
    }

    private void ApplyCloakHediff(Pawn caster)
    {
        HediffDef cloakDef = Props.invisibilityHediff ?? LastAutumnDefs.LastAutumn_CicadaShellCloak;
        if (cloakDef == null || caster.health?.hediffSet == null)
            return;

        Hediff existing = caster.health.hediffSet.GetFirstHediffOfDef(cloakDef);
        if (existing != null)
            caster.health.RemoveHediff(existing);

        Hediff hediff = HediffMaker.MakeHediff(cloakDef, caster);
        HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
        if (disappears != null && Props.invisibilityDurationTicks > 0)
            disappears.ticksToDisappear = Props.invisibilityDurationTicks;

        caster.health.AddHediff(hediff);
    }

    private void SpawnDecoy(Pawn caster, Map map, IntVec3 originCell, Rot4 originFacing)
    {
        ThingDef decoyDef = Props.decoyThingDef ?? LastAutumnDefs.LastAutumn_StealthDecoy;
        if (decoyDef == null || !originCell.InBounds(map))
            return;

        if (ThingMaker.MakeThing(decoyDef) is not StealthDecoy decoy)
            return;

        decoy.Initialize(caster, originFacing, Props.decoyDurationTicks > 0 ? Props.decoyDurationTicks : 600);
        if (caster.Faction != null)
            decoy.SetFactionDirect(caster.Faction);

        GenSpawn.Spawn(decoy, originCell, map, Rot4.North, WipeMode.Vanish);
    }
}

public sealed class StealthDecoy : ThingWithComps, IAttackTarget, ILoadReferenceable
{
    private const int DefaultDurationTicks = 600;
    private const int FadeOutTicks = 60;
    private const int SmokePulseIntervalTicks = 20;

    private static readonly HashSet<Map> MapsWithDecoys = new();

    private Pawn sourcePawn;
    private Rot4 decoyFacing = Rot4.South;
    private int ticksRemaining = DefaultDurationTicks;

    [Unsaved]
    private PawnRenderTree decoyRenderTree;

    public Thing Thing => this;
    public LocalTargetInfo TargetCurrentlyAimingAt => LocalTargetInfo.Invalid;
    public float TargetPriorityFactor => float.MaxValue;
    public bool ThreatDisabled(IAttackTargetSearcher disabledFor) => false;

    internal static bool HasDecoyOnMap(Map map) => map != null && MapsWithDecoys.Contains(map);

    internal static bool HasHostileDecoyOnMap(Pawn viewer)
    {
        Map map = viewer?.Map;
        if (map == null || !MapsWithDecoys.Contains(map))
            return false;

        ThingDef decoyDef = LastAutumnDefs.LastAutumn_StealthDecoy;
        List<Thing> things = decoyDef != null ? map.listerThings?.ThingsOfDef(decoyDef) : null;
        if (things == null)
            return false;

        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is StealthDecoy decoy && !decoy.Destroyed && decoy.Spawned && viewer.HostileTo(decoy))
                return true;
        }

        return false;
    }

    internal void Initialize(Pawn caster, Rot4 facing, int durationTicks)
    {
        sourcePawn = caster;
        decoyFacing = facing.IsValid ? facing : Rot4.South;
        ticksRemaining = Math.Max(1, durationTicks);
        decoyRenderTree = null;
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (map == null)
            return;

        MapsWithDecoys.Add(map);

        if (!respawningAfterLoad)
            InterruptHostilePawns(map);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        base.DeSpawn(mode);

        if (map != null && !HasAnyOtherDecoyOnMap(map))
            MapsWithDecoys.Remove(map);
    }

    protected override void Tick()
    {
        base.Tick();

        ticksRemaining--;
        if (ticksRemaining <= 0)
        {
            if (Spawned && Map != null)
                FleckMaker.ThrowSmoke(DrawPos, Map, 1.2f);

            Destroy(DestroyMode.Vanish);
            return;
        }

        if (ticksRemaining % SmokePulseIntervalTicks == 0 && Spawned && Map != null)
        {
            FleckMaker.ThrowDustPuffThick(DrawPos, Map, 0.7f, new Color(0.14f, 0.16f, 0.22f, 0.45f));
        }
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        if (sourcePawn == null || sourcePawn.Destroyed || sourcePawn.ageTracker == null)
            return;

        const PawnRenderFlags flags = PawnRenderFlags.Clothes | PawnRenderFlags.Headgear;
        decoyRenderTree ??= new PawnRenderTree(sourcePawn);
        decoyRenderTree.EnsureInitialized(flags);
        if (!decoyRenderTree.Resolved)
            return;

        float fade = ticksRemaining < FadeOutTicks
            ? Mathf.Clamp01((float)ticksRemaining / FadeOutTicks)
            : 1f;

        Vector3 offset = sourcePawn.ageTracker.CurLifeStage?.bodyDrawOffset ?? Vector3.zero;
        var parms = new PawnDrawParms
        {
            pawn = sourcePawn,
            matrix = Matrix4x4.TRS(drawLoc + offset, Quaternion.identity, Vector3.one),
            facing = decoyFacing.IsValid ? decoyFacing : Rot4.South,
            rotDrawMode = RotDrawMode.Fresh,
            posture = PawnPosture.Standing,
            flags = flags,
            tint = new Color(0.22f, 0.26f, 0.34f, 0.82f * fade),
            dead = false,
            crawling = false,
            swimming = false
        };

        decoyRenderTree.ParallelPreDraw(parms);
        decoyRenderTree.Draw(parms);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref sourcePawn, "sourcePawn");
        Scribe_Values.Look(ref decoyFacing, "decoyFacing", Rot4.South);
        Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", DefaultDurationTicks);
    }

    private void InterruptHostilePawns(Map map)
    {
        Faction faction = Faction ?? sourcePawn?.Faction;
        if (faction == null || map?.attackTargetsCache == null)
            return;

        var hostilePawns = new List<Pawn>();
        foreach (IAttackTarget target in map.attackTargetsCache.TargetsHostileToFaction(faction))
        {
            if (target?.Thing is Pawn hostile && hostile.Spawned && !hostile.Dead && !hostile.Downed)
                hostilePawns.Add(hostile);
        }

        for (int i = 0; i < hostilePawns.Count; i++)
        {
            Pawn hostile = hostilePawns[i];
            bool targetingCaster = sourcePawn != null &&
                (hostile.mindState?.enemyTarget == sourcePawn ||
                 hostile.CurJob?.targetA.Thing == sourcePawn);

            if (hostile.mindState != null && targetingCaster)
                hostile.mindState.enemyTarget = null;

            JobDef curJobDef = hostile.CurJobDef;
            if (hostile.jobs != null &&
                (targetingCaster || curJobDef == JobDefOf.Wait_Combat || curJobDef == JobDefOf.Goto))
            {
                hostile.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: true, canReturnToPool: true);
            }
        }
    }

    private bool HasAnyOtherDecoyOnMap(Map map)
    {
        List<Thing> things = map?.listerThings?.ThingsOfDef(def);
        if (things == null)
            return false;

        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is StealthDecoy other && other != this && !other.Destroyed && other.Spawned)
                return true;
        }

        return false;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class StealthDecoyPatches
{
    static StealthDecoyPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(StealthDecoyPatches)).Patch();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestAttackTarget))]
    private static bool BestAttackTarget_Prefix(
        IAttackTargetSearcher searcher,
        TargetScanFlags flags,
        Predicate<Thing> validator,
        float minDist,
        float maxDist,
        IntVec3 locus,
        float maxTravelRadiusFromLocus,
        ref IAttackTarget __result)
    {
        Thing searcherThing = searcher?.Thing;
        Map map = searcherThing?.MapHeld;
        if (searcherThing == null || !searcherThing.Spawned || !StealthDecoy.HasDecoyOnMap(map))
            return true;

        List<IAttackTarget> potentialTargets = map.attackTargetsCache?.GetPotentialTargetsFor(searcher);
        if (potentialTargets == null || potentialTargets.Count == 0)
            return true;

        float minDistSq = minDist * minDist;
        float maxDistSq = maxDist >= 9999f ? float.MaxValue : maxDist * maxDist;
        float maxLocusDistSq = float.MaxValue;
        bool checkLocus = locus.IsValid && maxTravelRadiusFromLocus < 9999f;
        if (checkLocus)
        {
            float effectiveRange = searcher.CurrentEffectiveVerb?.EffectiveRange ?? 0f;
            float maxLocusDist = maxTravelRadiusFromLocus + effectiveRange;
            maxLocusDistSq = maxLocusDist * maxLocusDist;
        }

        bool needLos = (flags & TargetScanFlags.NeedLOSToAll) != TargetScanFlags.None;

        StealthDecoy bestDecoy = null;
        float bestDistSq = float.MaxValue;
        IntVec3 searcherPos = searcherThing.Position;

        for (int i = 0; i < potentialTargets.Count; i++)
        {
            if (potentialTargets[i] is not StealthDecoy decoy || decoy.Destroyed || !decoy.Spawned || decoy.Map != map)
                continue;

            float distSq = (decoy.Position - searcherPos).LengthHorizontalSquared;
            if (distSq < minDistSq || distSq > maxDistSq)
                continue;

            if (checkLocus && (decoy.Position - locus).LengthHorizontalSquared > maxLocusDistSq)
                continue;

            if (validator != null && !validator(decoy))
                continue;

            if (needLos && !GenSight.LineOfSight(searcherPos, decoy.Position, map, skipFirstCell: true))
                continue;

            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestDecoy = decoy;
            }
        }

        if (bestDecoy == null)
            return true;

        __result = bestDecoy;
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "UpdateEnemyTarget")]
    private static void UpdateEnemyTarget_Prefix(Pawn pawn)
    {
        if (pawn?.mindState?.enemyTarget is { } enemyTarget &&
            enemyTarget is not StealthDecoy &&
            pawn.Spawned &&
            StealthDecoy.HasHostileDecoyOnMap(pawn))
        {
            pawn.mindState.enemyTarget = null;
        }
    }
}
