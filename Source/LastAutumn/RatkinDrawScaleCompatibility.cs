using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
internal static class RatkinDrawScaleCompatibility
{
    private static readonly object CacheLock = new object();

    static RatkinDrawScaleCompatibility()
    {
        Type cache = AccessTools.TypeByName("NewRatkin.GeneDrawScaleCache");
        if (cache == null || AccessTools.DeclaredField(cache, "drawScaleByPawn")?.FieldType != typeof(Dictionary<Pawn, float>))
            return;

        MethodInfo get = AccessTools.DeclaredMethod(cache, "Get", new[] { typeof(Pawn) });
        MethodInfo recalculate = AccessTools.DeclaredMethod(cache, "Recalculate", new[] { typeof(Pawn), typeof(float).MakeByRefType() });
        if (get == null || recalculate == null)
            return;

        // RimWorld 1.7 prepares pawn draws in parallel. Both cache reads and writes need the same lock.
        var harmony = new Harmony("alan.lastautumn");
        var prefix = new HarmonyMethod(typeof(RatkinDrawScaleCompatibility), nameof(EnterCache));
        var finalizer = new HarmonyMethod(typeof(RatkinDrawScaleCompatibility), nameof(ExitCache));
        harmony.Patch(get, prefix: prefix, finalizer: finalizer);
        harmony.Patch(recalculate, prefix: prefix, finalizer: finalizer);
    }

    private static void EnterCache(out bool __state)
    {
        __state = false;
        Monitor.Enter(CacheLock, ref __state);
    }

    private static void ExitCache(bool __state)
    {
        if (__state)
            Monitor.Exit(CacheLock);
    }
}
