using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;

namespace LastAutumn;

internal interface IDebugForceExecutableIncident
{
    bool ForceExecuteForDebug(IncidentParms parms);
}

internal static class LastAutumnDebugActions
{
    private const string Category = "The Last Autumn";
    private const int QuestDisplayPriority = -10;
    private const int IncidentDisplayPriority = -20;

    [DebugActionYielder]
    private static IEnumerable<DebugActionNode> YieldTriggerActions()
    {
        ModContentPack modPack = ResolveModContentPack();

        List<QuestScriptDef> quests = DefDatabase<QuestScriptDef>.AllDefsListForReading
            .FindAll(def => BelongsToMod(def, modPack));
        quests.Sort((a, b) => string.Compare(a.defName, b.defName, StringComparison.Ordinal));
        foreach (QuestScriptDef questDef in quests)
        {
            QuestScriptDef localDef = questDef;
            yield return new DebugActionNode(localDef.defName)
            {
                category = Category,
                displayPriority = QuestDisplayPriority,
                labelGetter = () => "LastAutumn_DevTriggerQuest".Translate(ResolveQuestLabel(localDef)),
                visibilityGetter = CanTriggerInCurrentGameState,
                action = () => TriggerQuestBypassingPreconditions(localDef)
            };
        }

        List<IncidentDef> incidents = DefDatabase<IncidentDef>.AllDefsListForReading
            .FindAll(def => BelongsToMod(def, modPack));
        incidents.Sort((a, b) => string.Compare(a.defName, b.defName, StringComparison.Ordinal));
        foreach (IncidentDef incidentDef in incidents)
        {
            IncidentDef localDef = incidentDef;
            yield return new DebugActionNode(localDef.defName)
            {
                category = Category,
                displayPriority = IncidentDisplayPriority,
                labelGetter = () => "LastAutumn_DevTriggerIncident".Translate(ResolveIncidentLabel(localDef)),
                visibilityGetter = CanTriggerInCurrentGameState,
                action = () => TriggerIncidentBypassingPreconditions(localDef)
            };
        }

        yield return new DebugActionNode("LastAutumn_ReplayWhiteoutArrival")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 5,
            labelGetter = () => "LastAutumn_DevReplayWhiteoutArrival".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = ReplayWhiteoutArrivalSweep
        };

        yield return new DebugActionNode("LastAutumn_TriggerWhiteoutGust")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 6,
            labelGetter = () => "LastAutumn_DevTriggerWhiteoutGust".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TriggerWhiteoutGustSurge
        };
    }

    private static void ReplayWhiteoutArrivalSweep()
    {
        Map map = ResolveTargetMap();
        if (map == null)
            return;

        if (map.weatherManager.curWeather != LastAutumnDefs.LastAutumn_Whiteout)
            map.weatherManager.TransitionTo(LastAutumnDefs.LastAutumn_Whiteout);

        map.GetComponent<MapComponent_WhiteoutVisuals>()?.StartArrivalSweep();
    }

    private static void TriggerWhiteoutGustSurge()
    {
        Map map = ResolveTargetMap();
        map?.GetComponent<MapComponent_WhiteoutVisuals>()?.TriggerForcedGustSurge();
    }

    internal static Quest TriggerQuestBypassingPreconditions(QuestScriptDef questDef)
    {
        Map map = ResolveTargetMap();
        if (questDef == null || map == null)
            return null;

        var slate = new RimWorld.QuestGen.Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        slate.Set("discoveryMethod", "QuestDiscoveredFromDebug".Translate());

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
        if (quest == null)
        {
            Messages.Message("LastAutumn_DevTriggerFailed".Translate(ResolveQuestLabel(questDef)),
                MessageTypeDefOf.RejectInput, historical: false);
            return null;
        }

        Current.Game?.GetComponent<LastAutumnCampaign>()?.MarkDebugTriggeredQuest(quest.id);
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);

        return quest;
    }

    internal static bool TriggerIncidentBypassingPreconditions(IncidentDef incidentDef)
    {
        Map map = ResolveTargetMap();
        if (incidentDef?.Worker == null || map == null)
            return false;

        IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
        parms.forced = true;
        parms.bypassStorytellerSettings = true;

        bool executed = incidentDef.Worker is IDebugForceExecutableIncident forceable
            ? forceable.ForceExecuteForDebug(parms)
            : incidentDef.Worker.TryExecute(parms);

        if (!executed)
        {
            Messages.Message("LastAutumn_DevTriggerFailed".Translate(ResolveIncidentLabel(incidentDef)),
                MessageTypeDefOf.RejectInput, historical: false);
        }

        return executed;
    }

    private static bool CanTriggerInCurrentGameState() =>
        Current.ProgramState == ProgramState.Playing && ResolveTargetMap() != null;

    private static Map ResolveTargetMap() => Find.CurrentMap ?? Find.AnyPlayerHomeMap;

    private static ModContentPack ResolveModContentPack() =>
        LoadedModManager.RunningModsListForReading.Find(mod =>
            mod.assemblies?.loadedAssemblies?.Contains(typeof(LastAutumnDebugActions).Assembly) == true);

    private static bool BelongsToMod(Def def, ModContentPack modPack)
    {
        if (def == null)
            return false;

        return modPack != null
            ? def.modContentPack == modPack
            : def.defName != null && def.defName.StartsWith("LastAutumn_");
    }

    private static string ResolveQuestLabel(QuestScriptDef questDef)
    {
        if (questDef == null)
            return string.Empty;

        string nameKey = questDef.defName + "Name";
        if (nameKey.TryTranslate(out TaggedString translated) ||
            LanguageDatabase.defaultLanguage?.TryGetTextFromKey(nameKey, out translated) == true)
        {
            return translated.RawText;
        }

        return !questDef.label.NullOrEmpty() ? questDef.LabelCap.ToString() : questDef.defName;
    }

    private static string ResolveIncidentLabel(IncidentDef incidentDef)
    {
        if (incidentDef == null)
            return string.Empty;

        return !incidentDef.label.NullOrEmpty() ? incidentDef.LabelCap.ToString() : incidentDef.defName;
    }
}
