using System.Collections.Generic;
using Verse;

namespace LastAutumn;

// Only present on maps saved before authentication was moved onto the door.
public sealed class Building_VaultAuthTerminal : Building
{
    private List<int> targetStates;
    private List<int> trialStates;
    private int attemptsUsed;
    private int diagnosedMask;
    private Building_VaultDoor linkedDoor;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref targetStates, "targetStates", LookMode.Value);
        Scribe_Collections.Look(ref trialStates, "trialStates", LookMode.Value);
        Scribe_Values.Look(ref attemptsUsed, "attemptsUsed");
        Scribe_Values.Look(ref diagnosedMask, "diagnosedMask");
        Scribe_References.Look(ref linkedDoor, "linkedDoor");
    }

    internal void MigrateToDoor()
    {
        if (linkedDoor is { Spawned: true, IsLocked: true })
            linkedDoor.RestoreLegacyPulse(targetStates, trialStates, attemptsUsed, diagnosedMask);
        DeSpawn();
    }
}
