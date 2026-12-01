using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

public sealed class Building_WeatherMonitoringDevice : Building
{
    // Placeholder work duration (5 seconds at 60 ticks/sec); saves progress across interruptions.
    private const float InstallWorkRequired = 300f;

    private float installWorkDone;
    private bool relayInstalled;

    public bool RelayInstalled => relayInstalled;
    public float InstallProgress => InstallWorkRequired <= 0f ? 1f : Math.Min(1f, installWorkDone / InstallWorkRequired);

    internal bool DoInstallWork(Pawn worker, int ticks)
    {
        if (relayInstalled)
            return true;

        installWorkDone = Math.Min(InstallWorkRequired, installWorkDone + Math.Max(1, ticks));
        if (installWorkDone < InstallWorkRequired)
            return false;

        installWorkDone = InstallWorkRequired;
        relayInstalled = true;
        SoundDefOf.Building_Complete.PlayOneShot(new TargetInfo(Position, Map));
        Messages.Message("LastAutumn_WeatherDeviceRelayInstalledMsg".Translate(), this, MessageTypeDefOf.PositiveEvent);
        Map?.GetComponent<MapComponent_BorderWeatherStation>()?.NotifyRelayInstalled();
        return true;
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        Map prevMap = Map;
        bool shouldNotifyDestroyed = !relayInstalled && mode != DestroyMode.Vanish;
        base.Destroy(mode);

        if (shouldNotifyDestroyed)
            prevMap?.GetComponent<MapComponent_BorderWeatherStation>()?.NotifyDeviceDestroyed();
    }

    public override string GetInspectString()
    {
        var sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
            sb.AppendLine(baseText);

        if (relayInstalled)
        {
            sb.Append("LastAutumn_WeatherDeviceStatusInstalled".Translate());
        }
        else
        {
            sb.Append("LastAutumn_WeatherDeviceStatusUninstalled".Translate());
            if (installWorkDone > 0f)
            {
                sb.AppendLine();
                sb.Append("LastAutumn_WeatherDeviceInstallProgress".Translate(InstallProgress.ToStringPercent()));
            }
        }

        return sb.ToString().TrimEndNewlines();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref installWorkDone, "installWorkDone", 0f);
        Scribe_Values.Look(ref relayInstalled, "relayInstalled", false);
    }
}

public sealed class FloatMenuOptionProvider_InstallSignalRelay : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_WeatherMonitoringDevice { RelayInstalled: false } device ||
            pawn == null || !pawn.IsColonistPlayerControlled)
        {
            return null;
        }

        string label = "LastAutumn_InstallSignalRelay".Translate();
        if (!pawn.CanReach(device, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
                pawn.jobs.TryTakeOrderedJob(
                    JobMaker.MakeJob(LastAutumnDefs.LastAutumn_InstallSignalRelay, device),
                    JobTag.Misc)),
            pawn, device);
    }
}

public sealed class JobDriver_InstallSignalRelay : JobDriver
{
    private bool activelyInstalling;

    internal bool IsActivelyInstalling =>
        activelyInstalling &&
        !ended &&
        job?.targetA.Thing is Building_WeatherMonitoringDevice { Spawned: true, RelayInstalled: false };

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        job.targetA.Thing is Building_WeatherMonitoringDevice { RelayInstalled: false } &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var device = (Building_WeatherMonitoringDevice)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => device.RelayInstalled);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil install = ToilMaker.MakeToil();
        install.defaultCompleteMode = ToilCompleteMode.Never;
        install.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        install.WithProgressBar(TargetIndex.A, () => device.InstallProgress);
        install.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
        install.initAction = () => activelyInstalling = true;
        install.AddFinishAction(() => activelyInstalling = false);
        install.tickIntervalAction = delta =>
        {
            pawn.rotationTracker.FaceTarget(device);
            if (device.DoInstallWork(pawn, delta))
                ReadyForNextToil();
        };
        yield return install;
    }
}
