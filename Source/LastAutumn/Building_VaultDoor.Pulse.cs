using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Building_VaultDoor
{
    internal const int SampleCount = 64;
    internal const int ChannelCount = 6;
    internal const int MinActiveChannels = 3;
    internal const int MaxActiveChannels = 4;
    internal const int MaxAuthAttempts = 3;
    internal const int AlertGuardCount = 3;
    internal const float AlertConcealmentPenalty = 0.10f;

    private List<int> targetStates = new();
    private List<int> trialStates = new();
    private int attemptsUsed;
    private int diagnosedMask;

    public IReadOnlyList<int> TargetStates => targetStates;
    public IReadOnlyList<int> TrialStates => trialStates;
    public int AttemptsUsed => attemptsUsed;
    public int RemainingAttempts => Math.Max(0, MaxAuthAttempts - attemptsUsed);
    public int DiagnosedMask => diagnosedMask;

    internal void RestoreLegacyPulse(List<int> target, List<int> trial, int used, int mask)
    {
        targetStates = target;
        trialStates = trial;
        attemptsUsed = used;
        diagnosedMask = mask;
        EnsureStateLists();
    }

    internal void EnsureStateLists()
    {
        if (targetStates == null || targetStates.Count != ChannelCount)
            targetStates = GenerateTargetStates();
        if (trialStates == null || trialStates.Count != ChannelCount)
            trialStates = new List<int> { 0, 0, 0, 0, 0, 0 };
    }

    internal static List<int> GenerateTargetStates()
    {
        var states = new List<int> { 0, 0, 0, 0, 0, 0 };
        int activeCount = Rand.RangeInclusive(MinActiveChannels, MaxActiveChannels);

        // Guarantee at least 1 sine channel (0,1,2) and 1 non-sine channel (3,4,5).
        int sinePick = Rand.Range(0, 3);
        int nonSinePick = Rand.Range(3, 6);

        var chosen = new List<int> { sinePick, nonSinePick };
        var remaining = new List<int>();
        for (int k = 0; k < ChannelCount; k++)
        {
            if (k != sinePick && k != nonSinePick)
                remaining.Add(k);
        }
        remaining.Shuffle();
        while (chosen.Count < activeCount && remaining.Count > 0)
        {
            chosen.Add(remaining[0]);
            remaining.RemoveAt(0);
        }

        for (int i = 0; i < chosen.Count; i++)
            states[chosen[i]] = Rand.Bool ? 1 : -1;

        return states;
    }

    public static float EvaluateBasis(int channel, float t)
    {
        const float twoPi = 2f * Mathf.PI;
        return channel switch
        {
            0 => 1.00f * Mathf.Sin(twoPi * t),
            1 => 0.85f * Mathf.Sin(2f * twoPi * t),
            2 => 0.55f * Mathf.Sin(4f * twoPi * t),
            3 => 0.80f * (Mathf.Sin(twoPi * t) >= 0f ? 1f : -1f),
            4 => 0.55f * (Mathf.Sin(2f * twoPi * t) >= 0f ? 1f : -1f),
            5 => 0.75f * (1f - 4f * Mathf.Abs(t - 0.5f)),
            _ => 0f
        };
    }

    public static void ComputeWave(IReadOnlyList<int> states, float[] buffer)
    {
        for (int n = 0; n < SampleCount; n++)
        {
            float t = n / (float)SampleCount;
            float sum = 0f;
            for (int k = 0; k < ChannelCount; k++)
            {
                int s = k < states.Count ? states[k] : 0;
                if (s != 0)
                    sum += s * EvaluateBasis(k, t);
            }
            buffer[n] = sum;
        }
    }

    public static float ComputeRmsError(IReadOnlyList<int> trial, IReadOnlyList<int> target)
    {
        double sqSum = 0.0;
        for (int n = 0; n < SampleCount; n++)
        {
            float t = n / (float)SampleCount;
            double diff = 0.0;
            for (int k = 0; k < ChannelCount; k++)
            {
                int ds = (k < trial.Count ? trial[k] : 0) - (k < target.Count ? target[k] : 0);
                if (ds != 0)
                    diff += ds * EvaluateBasis(k, t);
            }
            sqSum += diff * diff;
        }
        return (float)Math.Sqrt(sqSum / SampleCount);
    }

    internal static bool VerifyPulseMathInvariants(out string summary)
    {
        // 1. Build 6x6 Gram matrix G[i,j] = sum_n B_i(t_n) * B_j(t_n) and verify Cholesky positive-definiteness (rank 6).
        double[,] G = new double[ChannelCount, ChannelCount];
        for (int n = 0; n < SampleCount; n++)
        {
            float t = n / (float)SampleCount;
            double[] b = new double[ChannelCount];
            for (int k = 0; k < ChannelCount; k++)
                b[k] = EvaluateBasis(k, t);
            for (int i = 0; i < ChannelCount; i++)
                for (int j = 0; j < ChannelCount; j++)
                    G[i, j] += b[i] * b[j];
        }

        double[,] L = new double[ChannelCount, ChannelCount];
        double minPivot = double.MaxValue;
        for (int i = 0; i < ChannelCount; i++)
        {
            for (int j = 0; j <= i; j++)
            {
                double sum = G[i, j];
                for (int k = 0; k < j; k++)
                    sum -= L[i, k] * L[j, k];

                if (i == j)
                {
                    if (sum <= 1e-6)
                    {
                        summary = $"Gram matrix rank deficient at pivot {i} (val={sum:F6})";
                        return false;
                    }
                    L[i, j] = Math.Sqrt(sum);
                    if (L[i, j] < minPivot) minPivot = L[i, j];
                }
                else
                {
                    L[i, j] = sum / L[j, j];
                }
            }
        }

        // 2. Verify all 3^6 = 729 ternary combinations are unique (no collision).
        const int totalCombos = 729;
        float[][] waves = new float[totalCombos][];
        int[] s = new int[ChannelCount];
        for (int idx = 0; idx < totalCombos; idx++)
        {
            int tmp = idx;
            for (int k = 0; k < ChannelCount; k++)
            {
                s[k] = (tmp % 3) - 1;
                tmp /= 3;
            }
            waves[idx] = new float[SampleCount];
            ComputeWave(s, waves[idx]);
        }

        float minRms = float.MaxValue;
        for (int a = 0; a < totalCombos; a++)
        {
            for (int b = a + 1; b < totalCombos; b++)
            {
                double sq = 0.0;
                for (int n = 0; n < SampleCount; n++)
                {
                    double d = waves[a][n] - waves[b][n];
                    sq += d * d;
                }
                float rms = (float)Math.Sqrt(sq / SampleCount);
                if (rms < minRms) minRms = rms;
                if (rms < 1e-3f)
                {
                    summary = $"Waveform collision between combo {a} and {b} (RMS={rms:F6})";
                    return false;
                }
            }
        }

        summary = $"6-ch basis rank=6 (min Cholesky pivot={minPivot:F3}), all 729 ternary states distinct (min pairwise RMS={minRms:F3}).";
        return true;
    }

    public bool IsChannelDiagnosed(int ch) =>
        ch >= 0 && ch < ChannelCount && (diagnosedMask & (1 << ch)) != 0;

    public int DiagnosedCount()
    {
        int count = 0;
        for (int k = 0; k < ChannelCount; k++)
            if (IsChannelDiagnosed(k)) count++;
        return count;
    }

    public static int MaxDiagnosesFor(Pawn pawn)
    {
        int level = pawn?.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0;
        if (level >= 14) return 2;
        if (level >= 8) return 1;
        return 0;
    }

    public int RemainingDiagnosesFor(Pawn pawn) =>
        Math.Max(0, MaxDiagnosesFor(pawn) - DiagnosedCount());

    public bool IsExactMatch()
    {
        EnsureStateLists();
        for (int k = 0; k < ChannelCount; k++)
        {
            if (trialStates[k] != targetStates[k])
                return false;
        }
        return true;
    }

    public void SetTrialState(int ch, int state)
    {
        EnsureStateLists();
        if (ch < 0 || ch >= ChannelCount || IsChannelDiagnosed(ch) || !isLocked || forceBreachEnabled)
            return;
        trialStates[ch] = Math.Clamp(state, -1, 1);
    }

    public void ResetUnlockedTrials()
    {
        EnsureStateLists();
        if (!isLocked || forceBreachEnabled)
            return;
        for (int k = 0; k < ChannelCount; k++)
        {
            if (!IsChannelDiagnosed(k))
                trialStates[k] = 0;
        }
    }

    public bool TryRunDiagnosis(Pawn pawn, out int diagnosedChannel)
    {
        diagnosedChannel = -1;
        EnsureStateLists();
        if (!isLocked || forceBreachEnabled || RemainingDiagnosesFor(pawn) <= 0)
            return false;

        // Priority 1: undiagnosed channel where target != 0 and trial != target
        var pool = new List<int>();
        for (int k = 0; k < ChannelCount; k++)
        {
            if (!IsChannelDiagnosed(k) && targetStates[k] != 0 && trialStates[k] != targetStates[k])
                pool.Add(k);
        }
        // Priority 2: any undiagnosed channel where trial != target
        if (pool.Count == 0)
        {
            for (int k = 0; k < ChannelCount; k++)
            {
                if (!IsChannelDiagnosed(k) && trialStates[k] != targetStates[k])
                    pool.Add(k);
            }
        }
        // Priority 3: any undiagnosed channel where target != 0
        if (pool.Count == 0)
        {
            for (int k = 0; k < ChannelCount; k++)
            {
                if (!IsChannelDiagnosed(k) && targetStates[k] != 0)
                    pool.Add(k);
            }
        }
        // Priority 4: any undiagnosed channel
        if (pool.Count == 0)
        {
            for (int k = 0; k < ChannelCount; k++)
            {
                if (!IsChannelDiagnosed(k))
                    pool.Add(k);
            }
        }

        if (pool.Count == 0)
            return false;

        diagnosedChannel = pool[Rand.Range(0, pool.Count)];
        trialStates[diagnosedChannel] = targetStates[diagnosedChannel];
        diagnosedMask |= 1 << diagnosedChannel;
        return true;
    }

    public bool TryInjectPulse(out string dominantBandKey)
    {
        dominantBandKey = null;
        EnsureStateLists();
        if (!isLocked || forceBreachEnabled)
            return !isLocked;

        if (IsExactMatch())
        {
            UnlockByAuth();
            return true;
        }

        attemptsUsed++;

        // Identify dominant mismatch band: Low (CH-A, CH-D), Mid (CH-B, CH-E), High (CH-C, CH-F)
        float lowErr = Math.Abs(trialStates[0] - targetStates[0]) * 1.00f
                     + Math.Abs(trialStates[3] - targetStates[3]) * 0.80f;
        float midErr = Math.Abs(trialStates[1] - targetStates[1]) * 0.85f
                     + Math.Abs(trialStates[4] - targetStates[4]) * 0.55f;
        float highErr = Math.Abs(trialStates[2] - targetStates[2]) * 0.55f
                      + Math.Abs(trialStates[5] - targetStates[5]) * 0.75f;

        if (lowErr >= midErr && lowErr >= highErr)
            dominantBandKey = "LastAutumn_PulseBandLow";
        else if (midErr >= highErr)
            dominantBandKey = "LastAutumn_PulseBandMid";
        else
            dominantBandKey = "LastAutumn_PulseBandHigh";

        if (attemptsUsed >= MaxAuthAttempts)
            TriggerLockoutAndAlert();

        return false;
    }

    private void TriggerLockoutAndAlert()
    {
        forceBreachEnabled = true;

        if (!Spawned)
            return;

        for (int i = 0; i < 6; i++)
            FleckMaker.ThrowMicroSparks(DrawPos, Map);
        LetterDefOf.ThreatBig?.arriveSound?.PlayOneShotOnCamera();

        LastAutumnRebelIntel.DrainConcealment(AlertConcealmentPenalty);
        SpawnAlertReinforcements();
        Messages.Message("LastAutumn_VaultDoorLockoutAlertMsg".Translate(), this, MessageTypeDefOf.ThreatBig);
    }

    private void SpawnAlertReinforcements()
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        PawnKindDef guardKind = LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
        if (kingdom == null || guardKind == null)
            return;

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, Map, CellFinder.EdgeRoadChance_Hostile))
            entryCell = CellFinder.RandomEdgeCell(Map);

        var spawnedGuards = new List<Pawn>(AlertGuardCount);
        for (int i = 0; i < AlertGuardCount; i++)
        {
            var req = new PawnGenerationRequest(
                kind: guardKind,
                faction: kingdom,
                context: PawnGenerationContext.NonPlayer,
                tile: Map.Tile,
                forceGenerateNewPawn: true,
                allowDead: false,
                allowDowned: false,
                canGeneratePawnRelations: false,
                mustBeCapableOfViolence: true,
                colonistRelationChanceFactor: 0f);
            Pawn guard = PawnGenerator.GeneratePawn(req);
            IntVec3 cell = CellFinder.StandableCellNear(entryCell, Map, 5f);
            if (!cell.IsValid || !cell.InBounds(Map))
                cell = entryCell;
            GenSpawn.Spawn(guard, cell, Map, Rot4.Random);
            spawnedGuards.Add(guard);
        }

        if (spawnedGuards.Count > 0)
        {
            Map.GetComponent<MapComponent_DecoderVault>()?.RegisterAlertGuards(spawnedGuards);
            LordMaker.MakeNewLord(
                kingdom,
                new LordJob_AssaultColony(kingdom, canKidnap: false, canTimeoutOrFlee: false, sappers: false, useAvoidGridSmart: true, canSteal: false),
                Map,
                spawnedGuards);
        }
    }
}

public sealed class JobDriver_OperateVaultTerminal : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        job.targetA.Thing is Building_VaultDoor { Spawned: true, IsLocked: true, ForceBreachEnabled: false } &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        if (job.targetA.Thing is not Building_VaultDoor door)
            yield break;

        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !door.IsLocked || door.ForceBreachEnabled);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil openDialog = ToilMaker.MakeToil("OpenVaultPulseAuth");
        openDialog.defaultCompleteMode = ToilCompleteMode.Instant;
        openDialog.initAction = () =>
        {
            pawn.rotationTracker.FaceTarget(door);
            Find.WindowStack.Add(new Dialog_VaultPulseAuth(door, pawn));
        };
        yield return openDialog;
    }
}
