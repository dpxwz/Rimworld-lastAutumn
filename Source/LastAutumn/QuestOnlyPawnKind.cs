using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using RimWorld.BaseGen;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

/// <summary>
/// Marks a <see cref="PawnKindDef"/> as reserved for explicit quest spawns and excluded from random pawn generation pools.
/// </summary>
public sealed class QuestOnlyPawnKind : DefModExtension
{
    internal static bool IsExcluded(PawnKindDef kind) =>
        kind?.HasModExtension<QuestOnlyPawnKind>() == true;
}

[StaticConstructorOnStartup]
internal static class QuestOnlyPawnKindPatches
{
    static QuestOnlyPawnKindPatches()
    {
        var harmony = new Harmony("alan.lastautumn");
        harmony.CreateClassProcessor(typeof(RandomPawnKindPoolPatches)).Patch();
        harmony.CreateClassProcessor(typeof(PawnGenOptionPatch)).Patch();
    }

    internal static List<PawnKindDef> GetRandomPoolPawnKinds() =>
        DefDatabase<PawnKindDef>.AllDefsListForReading.FindAll(static kind =>
            kind != LastAutumnDefs.LastAutumn_BlizzardSniper && !QuestOnlyPawnKind.IsExcluded(kind));

    [HarmonyPatch]
    private static class RandomPawnKindPoolPatches
    {
        private static readonly MethodInfo AllPawnKindsGetter =
            AccessTools.PropertyGetter(typeof(DefDatabase<PawnKindDef>), nameof(DefDatabase<PawnKindDef>.AllDefsListForReading));

        private static readonly MethodInfo FilteredPawnKindsGetter =
            AccessTools.Method(typeof(QuestOnlyPawnKindPatches), nameof(GetRandomPoolPawnKinds));

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var targets = new MethodBase[]
            {
                AccessTools.Method(typeof(SymbolResolver_SinglePawn), nameof(SymbolResolver_SinglePawn.Resolve),
                    new[] { typeof(ResolveParams) }),
                AccessTools.Method(typeof(QuestGen_Pawns), "GeneratePawn",
                    new[] { typeof(QuestGen_Pawns.GetPawnParms), typeof(Faction) }),
                AccessTools.Method(typeof(QuestNode_GetPawn), "GeneratePawn",
                    new[] { typeof(Slate), typeof(Faction) }),
                AccessTools.Method(typeof(TaleData_Pawn), nameof(TaleData_Pawn.GenerateRandom),
                    new[] { typeof(bool) })
            };

            foreach (MethodBase target in targets)
            {
                if (target != null)
                    yield return target;
                else
                    Log.Warning("[LastAutumn] Failed to resolve target method for QuestOnlyPawnKind transpiler.");
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(AllPawnKindsGetter))
                {
                    yield return new CodeInstruction(OpCodes.Call, FilteredPawnKindsGetter).MoveLabelsFrom(instruction);
                    replaced++;
                }
                else
                {
                    yield return instruction;
                }
            }

            if (replaced == 0)
            {
                Log.Warning($"[LastAutumn] QuestOnlyPawnKind transpiler found no AllDefsListForReading call in {original?.DeclaringType?.Name}.{original?.Name}.");
            }
        }
    }

    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.PawnGenOptionValid))]
    private static class PawnGenOptionPatch
    {
        private static void Postfix(PawnGenOption o, PawnGroupMakerParms groupParms, ref bool __result)
        {
            if (!__result)
                return;
            if (QuestOnlyPawnKind.IsExcluded(o?.kind))
                __result = false;
            else if (o?.kind != null && o.kind == LastAutumnDefs.LastAutumn_BlizzardSniper)
                __result = groupParms?.raidStrategy != null &&
                    groupParms.groupKind == PawnGroupKindDefOf.Combat &&
                    groupParms.faction?.def == LastAutumnDefs.LastAutumn_RatkinRebelArmy &&
                    Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter?.number == 5 &&
                    groupParms.faction.HostileTo(Faction.OfPlayer);
        }
    }
}
