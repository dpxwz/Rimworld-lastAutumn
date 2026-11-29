using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class RatkinArmsCrateExtension : DefModExtension
{
    public GraphicData openGraphicData;
    // Placeholder trap explosion parameters.
    public float explosionRadius = 2.9f;
    public int explosionDamage = 35;
    public int openWorkTicks = 60;
}

public sealed class Building_RatkinArmsCrate : Building
{
    private const float FallbackExplosionRadius = 2.9f;
    private const int FallbackExplosionDamage = 35;
    private const int FallbackOpenWorkTicks = 60;

    private bool isOpened;
    private int linkedQuestId = -1;

    public bool IsOpened => isOpened;
    public int LinkedQuestId => linkedQuestId;

    private RatkinArmsCrateExtension Extension => def.GetModExtension<RatkinArmsCrateExtension>();

    public int OpenWorkTicks => Extension != null && Extension.openWorkTicks > 0
        ? Extension.openWorkTicks
        : FallbackOpenWorkTicks;

    public override Graphic Graphic =>
        isOpened && Extension?.openGraphicData != null
            ? Extension.openGraphicData.GraphicColoredFor(this)
            : base.Graphic;

    internal void SetLinkedQuestId(int questId) => linkedQuestId = questId;

    internal void OpenAndDetonate(Pawn opener)
    {
        if (isOpened)
            return;

        isOpened = true;
        Map map = MapHeld;
        IntVec3 center = PositionHeld;

        if (Spawned && Map != null)
            DirtyMapMesh(Map);
        else if (ParentHolder is MinifiedRatkinArmsCrate minified)
            minified.RefreshGraphic();

        if (map != null && center.IsValid)
        {
            float radius = Extension != null && Extension.explosionRadius > 0f
                ? Extension.explosionRadius
                : FallbackExplosionRadius;
            int damage = Extension != null && Extension.explosionDamage > 0
                ? Extension.explosionDamage
                : FallbackExplosionDamage;

            var ignored = CollectProtectedCrateThings(map, center, radius);
            GenExplosion.DoExplosion(
                center: center,
                map: map,
                radius: radius,
                damType: DamageDefOf.Bomb,
                instigator: null,
                damAmount: damage,
                ignoredThings: ignored);

            TargetInfo lookTarget = Spawned ? new TargetInfo(this) : new TargetInfo(center, map);
            Messages.Message("LastAutumn_RatkinArmsCrateExploded".Translate(), lookTarget, MessageTypeDefOf.ThreatSmall);
        }
    }

    private List<Thing> CollectProtectedCrateThings(Map map, IntVec3 center, float radius)
    {
        var ignored = new List<Thing> { this };
        if (ParentHolder is MinifiedThing selfMinified)
            ignored.Add(selfMinified);

        float checkRadius = radius + 2f;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, checkRadius, useCenter: true))
        {
            if (!cell.InBounds(map))
                continue;

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing == null || ignored.Contains(thing))
                    continue;

                if (thing is Building_RatkinArmsCrate ||
                    (thing is MinifiedThing minified && minified.InnerThing is Building_RatkinArmsCrate))
                {
                    ignored.Add(thing);
                }
            }
        }

        return ignored;
    }

    internal string GetStateInspectLine() =>
        (isOpened ? "LastAutumn_RatkinArmsCrateState_Open" : "LastAutumn_RatkinArmsCrateState_Closed").Translate().RawText;

    public override string GetInspectString()
    {
        var sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
            sb.AppendLine(baseText);

        sb.Append(GetStateInspectLine());
        return sb.ToString().TrimEndNewlines();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isOpened, "isOpened", false);
        Scribe_Values.Look(ref linkedQuestId, "linkedQuestId", -1);
    }

    internal static Building_RatkinArmsCrate Unwrap(Thing thing) =>
        thing switch
        {
            Building_RatkinArmsCrate crate => crate,
            MinifiedThing minified when minified.InnerThing is Building_RatkinArmsCrate inner => inner,
            _ => null
        };
}

public sealed class MinifiedRatkinArmsCrate : MinifiedThing
{
    internal void RefreshGraphic()
    {
        cachedGraphic = null;
        if (Spawned && Map != null)
            DirtyMapMesh(Map);
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        if (InnerThing is Building_RatkinArmsCrate crate)
        {
            string stateLine = crate.GetStateInspectLine();
            if (!stateLine.NullOrEmpty())
                return baseText.NullOrEmpty() ? stateLine : baseText + "\n" + stateLine;
        }
        return baseText;
    }
}

public sealed class FloatMenuOptionProvider_RatkinArmsCrate : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        Building_RatkinArmsCrate crate = Building_RatkinArmsCrate.Unwrap(clickedThing);
        if (crate == null || crate.IsOpened || pawn == null || !pawn.IsColonistPlayerControlled)
            return null;

        string label = "LastAutumn_RatkinArmsCrateOpen".Translate();
        if (!pawn.CanReach(clickedThing, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        JobDef openJobDef = LastAutumnDefs.LastAutumn_OpenRatkinArmsCrate
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_OpenRatkinArmsCrate");
        if (openJobDef == null)
            return null;

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(openJobDef, clickedThing), JobTag.Misc)),
            pawn, clickedThing);
    }
}

public sealed class JobDriver_OpenRatkinArmsCrate : JobDriver
{
    private Building_RatkinArmsCrate TargetCrate => Building_RatkinArmsCrate.Unwrap(job.targetA.Thing);

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        TargetCrate is { IsOpened: false } &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => TargetCrate is not { IsOpened: false });

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        int openTicks = TargetCrate?.OpenWorkTicks ?? 60;
        Toil wait = Toils_General.Wait(openTicks, TargetIndex.A);
        wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        wait.WithProgressBarToilDelay(TargetIndex.A);
        yield return wait;

        yield return Toils_General.Do(() =>
        {
            Building_RatkinArmsCrate crate = TargetCrate;
            if (crate is { IsOpened: false } && job.targetA.Thing is { Spawned: true })
                crate.OpenAndDetonate(pawn);
        });
    }
}
