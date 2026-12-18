using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

internal static class Freezing
{
    internal static readonly float[] Work = { 1f, .85f, .70f, .50f, .30f };
    internal static readonly float[] Breakdown = { 1f, 1.5f, 2f, 3f, 5f };
    internal static readonly float[] Comfort = { 1f, .85f, .65f, .40f, .15f };
    internal static readonly float[] Rest = { 1f, .95f, .85f, .75f, .60f };
    internal static readonly float[] Immunity = { 1f, .95f, .90f, .80f, .70f };
    internal static readonly float[] Surgery = { 1f, .95f, .85f, .70f, .50f };

    internal static int Tier(float temperature) => temperature switch
    {
        < -40f => 4,
        < -20f => 3,
        < -10f => 2,
        < 0f => 1,
        _ => 0
    };

    internal static int Tier(Thing thing) => thing?.Spawned == true
        ? Tier(GenTemperature.GetTemperatureForCell(thing.Position, thing.Map)) : 0;
}

public sealed class StatPart_Freezing : StatPart
{
    private float Factor(StatRequest req)
    {
        if (!req.HasThing || req.Thing is not Building building)
            return 1f;

        int tier = Freezing.Tier(building);
        if (parentStat == StatDefOf.Comfort)
            return Freezing.Comfort[tier];
        if (parentStat == StatDefOf.BedRestEffectiveness)
            return building is Building_Bed ? Freezing.Rest[tier] : 1f;
        if (parentStat == StatDefOf.ImmunityGainSpeedFactor)
            return building is Building_Bed ? Freezing.Immunity[tier] : 1f;
        if (parentStat == StatDefOf.SurgerySuccessChanceFactor)
            return building is Building_Bed ? Freezing.Surgery[tier] : 1f;
        return Freezing.Work[tier];
    }

    public override void TransformValue(StatRequest req, ref float val)
    {
        if (val > 0f)
            val *= Factor(req);
    }

    public override string ExplanationPart(StatRequest req)
    {
        float factor = Factor(req);
        return factor < 1f ? "LastAutumn_FreezingFactor".Translate(factor.ToStringPercent()) : null;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class FreezingPatches
{
    static FreezingPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(FreezingPatches)).Patch();
    }

    // Scale the elapsed ticks passed to the vanilla MTB roll, retaining power and breakdown checks.
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(CompBreakdownable), nameof(CompBreakdownable.CheckForBreakdown))]
    private static IEnumerable<CodeInstruction> BreakdownChance(IEnumerable<CodeInstruction> instructions)
    {
        var roll = AccessTools.Method(typeof(Rand), nameof(Rand.MTBEventOccurs),
            new[] { typeof(float), typeof(float), typeof(float) });
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(roll))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return CodeInstruction.Call(typeof(FreezingPatches), nameof(BreakdownInterval));
            }
            yield return instruction;
        }
    }

    private static float BreakdownInterval(float ticks, CompBreakdownable comp) =>
        ticks * Freezing.Breakdown[Freezing.Tier(comp.parent)];

    // Beds without an explicit rest stat bypass StatWorker. Ground sleep also uses this fallback.
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(Toils_LayDown), "ApplyBedRelatedEffects")]
    private static IEnumerable<CodeInstruction> MissingRestStat(IEnumerable<CodeInstruction> instructions)
    {
        var fallback = AccessTools.Field(typeof(StatDef), nameof(StatDef.valueIfMissing));
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.LoadsField(fallback))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return CodeInstruction.Call(typeof(FreezingPatches), nameof(RestFallback));
            }
        }
    }

    private static float RestFallback(float value, Building_Bed bed) =>
        value * Freezing.Rest[Freezing.Tier(bed)];

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Toils_LayDown), "ApplyBedRelatedEffects")]
    private static void Sleep(Pawn p, Building_Bed bed, bool asleep, int delta)
    {
        if (asleep && bed != null && p.needs.mood != null && p.IsHashIntervalTick(250, delta))
            Remember(p, "LastAutumn_SleptInFreezingBed", Freezing.Tier(bed));
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
    private static void Eat(Thing __instance, Pawn ingester, float __result)
    {
        if (__result > 0f && !__instance.def.IsDrug && ingester.needs?.mood != null)
            Remember(ingester, "LastAutumn_AteInFreezingCold", Freezing.Tier(ingester));
    }

    private static void Remember(Pawn pawn, string name, int tier)
    {
        if (tier == 0)
            return;

        var memories = pawn.needs.mood.thoughts.memories;
        var def = DefDatabase<ThoughtDef>.GetNamed(name);
        var previous = memories.GetFirstMemoryOfDef(def);
        if (previous?.CurStageIndex == tier - 1)
        {
            previous.Renew();
            return;
        }
        memories.RemoveMemoriesOfDef(def);
        memories.TryGainMemory(ThoughtMaker.MakeThought(def, tier - 1));
    }
}
