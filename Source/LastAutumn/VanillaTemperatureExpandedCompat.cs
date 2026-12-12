using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
internal static class VanillaTemperatureExpandedCompat
{
    private const string VanillaTemperatureExpandedPackageId = "VanillaExpanded.Temperature";

    static VanillaTemperatureExpandedCompat()
    {
        if (ModLister.GetActiveModWithIdentifier(VanillaTemperatureExpandedPackageId, ignorePostfix: true) == null)
            return;

        var harmony = new Harmony("alan.lastautumn");

        Type modCompatType = AccessTools.TypeByName("ProxyHeat.ModCompatibility");
        MethodInfo shouldWork = modCompatType != null
            ? AccessTools.Method(modCompatType, "ShouldWork", new[] { typeof(Thing) })
            : null;
        if (shouldWork != null)
        {
            harmony.Patch(shouldWork,
                postfix: new HarmonyMethod(typeof(VanillaTemperatureExpandedCompat), nameof(ShouldWorkPostfix)));
        }
        else
        {
            Log.Warning("[LastAutumn] Vanilla Temperature Expanded is active, but ProxyHeat.ModCompatibility.ShouldWork was not found.");
        }

        Type tempSourceType = AccessTools.TypeByName("ProxyHeat.CompTemperatureSource");
        MethodInfo temperatureOutcomeGetter = tempSourceType != null
            ? AccessTools.PropertyGetter(tempSourceType, "TemperatureOutcome")
            : null;
        if (temperatureOutcomeGetter != null)
        {
            harmony.Patch(temperatureOutcomeGetter,
                postfix: new HarmonyMethod(typeof(VanillaTemperatureExpandedCompat), nameof(TemperatureOutcomePostfix)));
        }
        else
        {
            Log.Warning("[LastAutumn] Vanilla Temperature Expanded is active, but ProxyHeat.CompTemperatureSource.TemperatureOutcome was not found.");
        }
    }

    private static void ShouldWorkPostfix(Thing thing, ref bool __result)
    {
        if (__result && thing is Building_SnowMeltHeatingPipe pipe)
            __result = pipe.IsSupplyingProxyHeat;
    }

    private static void TemperatureOutcomePostfix(ThingComp __instance, ref float __result)
    {
        if (__instance?.parent is Building_SnowMeltHeatingPipe pipe && __result != 0f)
            __result *= pipe.CurrentHeatSupplyFraction;
    }
}
