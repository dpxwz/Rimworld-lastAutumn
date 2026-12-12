using HarmonyLib;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Pawn), nameof(Pawn.ShouldShowQuestionMark))]
internal static class QuestDialogueMarker
{
    static QuestDialogueMarker()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(QuestDialogueMarker)).Patch();
    }

    [HarmonyPostfix]
    private static void ShowForDialogueTarget(Pawn __instance, ref bool __result)
    {
        if (__result)
            return;

        __result = __instance.GetLord()?.LordJob switch
        {
            LordJob_InteractiveVisitors visit => visit.CanTalkTo(__instance),
            LordJob_DeserterSearch search => search.CanTalkTo(__instance),
            LordJob_GrayAccompliceSearch accompliceSearch => accompliceSearch.CanTalkTo(__instance),
            LordJob_GhostParcelSearch parcelSearch => parcelSearch.CanTalkTo(__instance),
            LordJob_GhostParcelCourier parcelCourier => parcelCourier.CanTalkTo(__instance),
            LordJob_WinterTaxAuditor audit => audit.CanTalkTo(__instance),
            LordJob_TransferStationGuard station => station.CanTalkTo(__instance),
            LordJob_SnowpiercerPassengers => SnowpiercerUtility.FindActiveQuestPartForUnrescuedPassenger(__instance) != null,
            LordJob_Project141RebelNegotiation negotiation => negotiation.CanTalkTo(__instance),
            LordJob_Project141WaitingEngineer => Project141Utility.FindActiveQuestPartForWaitingEngineer(__instance) != null,
            _ => false
        };
    }
}
