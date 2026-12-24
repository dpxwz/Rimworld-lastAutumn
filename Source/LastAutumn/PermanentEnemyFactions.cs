using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class PermanentEnemyFactions : DefModExtension
{
    public List<FactionDef> factions = new List<FactionDef>();

    internal static bool ArePermanentlyHostile(FactionDef a, FactionDef b)
    {
        if (a == null || b == null || a == b)
            return false;

        return HasPermanentEnemy(a, b) || HasPermanentEnemy(b, a);
    }

    internal static bool IsRebelLockedHostileToPlayer(Faction a, Faction b)
    {
        if (a == null || b == null || a == b)
            return false;

        if (!(Current.Game?.GetComponent<LastAutumnCampaign>()?.RebelPermanentlyHostileToPlayer == true))
            return false;

        FactionDef rebelDef = LastAutumnDefs.LastAutumn_RatkinRebelArmy
            ?? DefDatabase<FactionDef>.GetNamedSilentFail("LastAutumn_RatkinRebelArmy");
        if (rebelDef == null)
            return false;

        return (a.IsPlayer && b.def == rebelDef) || (b.IsPlayer && a.def == rebelDef);
    }

    internal static bool IsKingdomLockedHostileToPlayer(Faction a, Faction b)
    {
        if (a == null || b == null || a == b)
            return false;

        if (!(Current.Game?.GetComponent<LastAutumnCampaign>()?.KingdomPermanentlyHostileToPlayer == true))
            return false;

        FactionDef kingdomDef = LastAutumnDefs.Rakinia
            ?? DefDatabase<FactionDef>.GetNamedSilentFail("Rakinia");
        if (kingdomDef == null)
            return false;

        return (a.IsPlayer && b.def == kingdomDef) || (b.IsPlayer && a.def == kingdomDef);
    }

    internal static bool ArePermanentlyHostile(Faction a, Faction b) =>
        a != null && b != null && a != b &&
        (ArePermanentlyHostile(a.def, b.def) ||
         IsRebelLockedHostileToPlayer(a, b) ||
         IsKingdomLockedHostileToPlayer(a, b));

    private static bool HasPermanentEnemy(FactionDef source, FactionDef target)
    {
        List<FactionDef> enemies = source.GetModExtension<PermanentEnemyFactions>()?.factions;
        return enemies != null && enemies.Contains(target);
    }

    internal static void EnforceHostileRelation(Faction a, Faction b)
    {
        if (!ArePermanentlyHostile(a, b))
            return;

        FactionRelation relA = a.RelationWith(b, allowNull: true);
        FactionRelation relB = b.RelationWith(a, allowNull: true);
        if (relA == null || relB == null)
        {
            a.SetRelation(new FactionRelation(b, FactionRelationKind.Hostile) { baseGoodwill = -100 });
            relA = a.RelationWith(b, allowNull: true);
            relB = b.RelationWith(a, allowNull: true);
        }

        if (relA != null)
        {
            relA.baseGoodwill = -100;
            relA.kind = FactionRelationKind.Hostile;
        }

        if (relB != null)
        {
            relB.baseGoodwill = -100;
            relB.kind = FactionRelationKind.Hostile;
        }

        if (Current.ProgramState == ProgramState.Playing && (a.IsPlayer || b.IsPlayer))
        {
            Faction other = a.IsPlayer ? b : a;
            if (other == LastAutumnCampaign.FindKingdom())
                KingdomCommissarUtility.HandleKingdomBecameHostile(other);
        }
    }

    internal static void EnforceAllHostileRelations()
    {
        List<Faction> allFactions = Find.FactionManager?.AllFactionsListForReading;
        if (allFactions == null)
            return;

        for (int i = 0; i < allFactions.Count; i++)
        {
            Faction a = allFactions[i];
            if (a == null)
                continue;

            for (int j = i + 1; j < allFactions.Count; j++)
            {
                Faction b = allFactions[j];
                if (b != null && ArePermanentlyHostile(a, b))
                    EnforceHostileRelation(a, b);
            }
        }
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class PermanentEnemyFactionsPatches
{
    static PermanentEnemyFactionsPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(PermanentEnemyFactionsPatches)).Patch();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FactionDef), nameof(FactionDef.PermanentlyHostileTo))]
    private static void PermanentlyHostileToPostfix(FactionDef __instance, FactionDef otherFactionDef, ref bool __result)
    {
        if (!__result && PermanentEnemyFactions.ArePermanentlyHostile(__instance, otherFactionDef))
            __result = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryMakeInitialRelationsWith))]
    private static void TryMakeInitialRelationsWithPostfix(Faction __instance, Faction other)
    {
        if (PermanentEnemyFactions.ArePermanentlyHostile(__instance, other))
            PermanentEnemyFactions.EnforceHostileRelation(__instance, other);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.CanChangeGoodwillFor))]
    private static void CanChangeGoodwillForPostfix(Faction __instance, Faction other, ref bool __result)
    {
        if (__result && PermanentEnemyFactions.ArePermanentlyHostile(__instance, other))
            __result = false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.SetRelation))]
    private static void SetRelationPrefix(Faction __instance, FactionRelation relation)
    {
        if (relation != null && PermanentEnemyFactions.ArePermanentlyHostile(__instance, relation.other))
        {
            relation.baseGoodwill = -100;
            relation.kind = FactionRelationKind.Hostile;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.SetRelation))]
    private static void SetRelationPostfix(Faction __instance, FactionRelation relation)
    {
        if (relation?.other != null && PermanentEnemyFactions.ArePermanentlyHostile(__instance, relation.other))
        {
            FactionRelation reverse = relation.other.RelationWith(__instance, allowNull: true);
            if (reverse != null)
            {
                reverse.baseGoodwill = -100;
                reverse.kind = FactionRelationKind.Hostile;
            }
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.SetRelationDirect))]
    private static bool SetRelationDirectPrefix(Faction __instance, Faction other, FactionRelationKind kind)
    {
        return kind == FactionRelationKind.Hostile || !PermanentEnemyFactions.ArePermanentlyHostile(__instance, other);
    }
}
