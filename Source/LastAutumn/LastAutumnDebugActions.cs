using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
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
        if (quests.Count > 0)
        {
            var questMenu = new DebugActionNode("Trigger quest...")
            {
                category = Category,
                displayPriority = QuestDisplayPriority,
                labelGetter = () => "LastAutumn_DevTriggerQuestMenu".Translate(),
                visibilityGetter = CanTriggerInCurrentGameState
            };
            foreach (QuestScriptDef questDef in quests)
            {
                QuestScriptDef localDef = questDef;
                questMenu.AddChild(new DebugActionNode(localDef.defName)
                {
                    labelGetter = () => ResolveQuestLabel(localDef),
                    visibilityGetter = CanTriggerInCurrentGameState,
                    action = () => TriggerQuestBypassingPreconditions(localDef)
                });
            }
            yield return questMenu;
        }

        List<IncidentDef> incidents = DefDatabase<IncidentDef>.AllDefsListForReading
            .FindAll(def => BelongsToMod(def, modPack));
        incidents.Sort((a, b) => string.Compare(a.defName, b.defName, StringComparison.Ordinal));
        if (incidents.Count > 0)
        {
            var incidentMenu = new DebugActionNode("Trigger event...")
            {
                category = Category,
                displayPriority = IncidentDisplayPriority,
                labelGetter = () => "LastAutumn_DevTriggerIncidentMenu".Translate(),
                visibilityGetter = CanTriggerInCurrentGameState
            };
            foreach (IncidentDef incidentDef in incidents)
            {
                IncidentDef localDef = incidentDef;
                incidentMenu.AddChild(new DebugActionNode(localDef.defName)
                {
                    labelGetter = () => ResolveIncidentLabel(localDef),
                    visibilityGetter = CanTriggerInCurrentGameState,
                    action = () => TriggerIncidentBypassingPreconditions(localDef)
                });
            }
            yield return incidentMenu;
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

        yield return new DebugActionNode("LastAutumn_PlayWhiteoutSiren")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 7,
            labelGetter = () => "LastAutumn_DevPlayWhiteoutSiren".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = PlayWhiteoutAirRaidSiren
        };
    }

    [DebugAction(Category, "Reveal mole", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode RevealMole()
    {
        return new DebugActionNode
        {
            action = RevealCurrentMole,
            labelGetter = () => "LastAutumn_DevRevealMole".Translate()
        };
    }

    private static void RevealCurrentMole()
    {
        if (Find.QuestManager == null || LastAutumnDefs.LastAutumn_WhoIsTheMole == null)
            return;

        var ongoing = new List<(Quest quest, Pawn mole)>();
        var pending = new List<(Quest quest, Pawn mole)>();
        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest == null || quest.root != LastAutumnDefs.LastAutumn_WhoIsTheMole)
                continue;

            Pawn mole = quest.GetFirstPartOfType<QuestPart_WhoIsTheMole>()?.Mole;
            if (mole == null)
                continue;

            if (quest.State == QuestState.Ongoing)
                ongoing.Add((quest, mole));
            else if (quest.State == QuestState.NotYetAccepted)
                pending.Add((quest, mole));
        }

        List<(Quest quest, Pawn mole)> targets = ongoing.Count > 0 ? ongoing : pending;
        if (targets.Count == 0)
        {
            Messages.Message("LastAutumn_DevRevealMoleNone".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        bool jumped = false;
        for (int i = 0; i < targets.Count; i++)
        {
            (Quest quest, Pawn mole) = targets[i];
            string moleLabel = mole.Name?.ToStringFull ?? mole.LabelCap.ToString();
            GlobalTargetInfo target = mole.Dead && mole.Corpse != null
                ? new GlobalTargetInfo(mole.Corpse)
                : new GlobalTargetInfo(mole);
            LookTargets lookTargets = target.IsValid ? new LookTargets(target) : LookTargets.Invalid;
            string textKey = quest.State == QuestState.NotYetAccepted
                ? "LastAutumn_DevRevealMolePending"
                : "LastAutumn_DevRevealMoleFound";
            Messages.Message(textKey.Translate(moleLabel), lookTargets,
                MessageTypeDefOf.TaskCompletion, historical: false);

            if (!jumped && CameraJumper.CanJump(target))
            {
                CameraJumper.TryJumpAndSelect(target);
                jumped = true;
            }
        }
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

    private static void PlayWhiteoutAirRaidSiren()
    {
        Map map = ResolveTargetMap();
        map?.GetComponent<MapComponent_WhiteoutVisuals>()?.StartAirRaidSiren(waitForUnpause: false);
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
