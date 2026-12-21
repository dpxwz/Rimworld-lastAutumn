using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
internal static class TravelWarmth
{
    static TravelWarmth()
    {
        var harmony = new Harmony("alan.lastautumn");
        harmony.CreateClassProcessor(typeof(TraderArrival)).Patch();
        harmony.CreateClassProcessor(typeof(EnemyArrival)).Patch();
    }

    [HarmonyPatch(typeof(IncidentWorker_NeutralGroup), "SpawnPawns")]
    private static class TraderArrival
    {
        private static void Postfix(IncidentWorker_NeutralGroup __instance, IncidentParms parms, List<Pawn> __result)
        {
            if (__instance is IncidentWorker_TraderCaravanArrival)
                Equip(parms.target as Map, __result, caravan: true);
        }
    }

    // Both strategy-spawned threats and normal arrival modes return their roster here.
    // Drop pod passengers need protection before they are individually spawned.
    [HarmonyPatch(typeof(IncidentWorker_Raid), nameof(IncidentWorker_Raid.TryGenerateRaidInfo))]
    private static class EnemyArrival
    {
        private static void Postfix(IncidentWorker_Raid __instance, IncidentParms parms, List<Pawn> pawns,
            bool debugTest, bool __result)
        {
            if (__result && !debugTest && __instance is IncidentWorker_RaidEnemy)
                Equip(parms.target as Map, pawns, caravan: false);
        }
    }

    internal static void Equip(Map map, List<Pawn> pawns, bool caravan, int? durationTicksOverride = null)
    {
        HediffDef def = LastAutumnDefs.LastAutumn_TravelWarmth;
        if (map == null || pawns == null || pawns.Count == 0 || def == null)
            return;

        float outdoor = map.mapTemperature.OutdoorTemp;
        bool extremeSnow = HasExtremeSnow(map);
        int durationTicks = durationTicksOverride ?? (caravan ? 24 : 12) * GenDate.TicksPerHour;
        foreach (Pawn pawn in pawns)
        {
            if (pawn?.health?.hediffSet == null || pawn.Dead || pawn.Faction == Faction.OfPlayer ||
                !pawn.RaceProps.IsFlesh || !(pawn.RaceProps.Humanlike || (caravan && pawn.RaceProps.Animal)))
                continue;

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (existing != null)
            {
                if (durationTicksOverride.HasValue)
                {
                    HediffComp_Disappears existingDisappears = existing.TryGetComp<HediffComp_Disappears>();
                    if (existingDisappears != null && existingDisappears.ticksToDisappear < durationTicks)
                        existingDisappears.ticksToDisappear = durationTicks;
                }
                continue;
            }

            float deficit = pawn.SafeTemperatureRange().min - outdoor;
            if (deficit <= 0f && (!extremeSnow || pawn.Flying))
                continue;

            // Pick the smallest sufficient stage, allowing for a further 10°C nighttime drop.
            Hediff warmth = HediffMaker.MakeHediff(def, pawn);
            foreach (HediffStage stage in def.stages)
            {
                warmth.Severity = System.Math.Max(def.initialSeverity, stage.minSeverity);
                if (-stage.statOffsets.GetStatOffsetFromList(StatDefOf.ComfyTemperatureMin) >= deficit + 10f)
                    break;
            }
            pawn.health.AddHediff(warmth);
            HediffComp_Disappears disappears = warmth.TryGetComp<HediffComp_Disappears>();
            if (disappears != null)
                disappears.ticksToDisappear = durationTicks;
        }
    }

    private static bool HasExtremeSnow(Map map)
    {
        var snow = map.GetComponent<MapComponent_DeepSnow>();
        if (snow?.HasAnyExtraSnow != true)
            return false;

        foreach (float depth in snow.RawGrid)
            if (depth >= MapComponent_DeepSnow.ExtremeSnowThreshold)
                return true;
        return false;
    }
}
