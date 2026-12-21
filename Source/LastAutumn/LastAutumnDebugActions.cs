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

        var project144Menu = new DebugActionNode("Project 144...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 10,
            labelGetter = () => "LastAutumn_DevProject144Menu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        project144Menu.AddChild(new DebugActionNode("Trigger Entry A")
        {
            labelGetter = () => "LastAutumn_DevProject144TriggerA".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerProject144EntryForDebug(Project144EntryVariant.EntryA)
        });
        project144Menu.AddChild(new DebugActionNode("Trigger Entry B")
        {
            labelGetter = () => "LastAutumn_DevProject144TriggerB".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerProject144EntryForDebug(Project144EntryVariant.EntryB)
        });
        project144Menu.AddChild(new DebugActionNode("Trigger Entry C")
        {
            labelGetter = () => "LastAutumn_DevProject144TriggerC".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerProject144EntryForDebug(Project144EntryVariant.EntryC)
        });
        project144Menu.AddChild(new DebugActionNode("Trigger Entry D")
        {
            labelGetter = () => "LastAutumn_DevProject144TriggerD".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerProject144EntryForDebug(Project144EntryVariant.EntryD)
        });
        project144Menu.AddChild(new DebugActionNode("Print Persistent Flags")
        {
            labelGetter = () => "LastAutumn_DevProject144PrintFlags".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = PrintProject144PersistentFlags
        });
        yield return project144Menu;

        // Direct one-click button to trigger Kingdom Counter-Battery Ops (K-E1).
        yield return new DebugActionNode("LastAutumn_TriggerCounterBatteryOps")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 11,
            labelGetter = () => "LastAutumn_DevTriggerCounterBattery".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TriggerCounterBatteryForDebug
        };

        var counterBatteryMenu = new DebugActionNode("Counter-Battery Ops Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 12,
            labelGetter = () => "LastAutumn_DevCounterBatteryMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        counterBatteryMenu.AddChild(new DebugActionNode("Trigger Budget 805 (Min / 1 Site / 2 Guns)")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryBudget805".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCounterBatteryPresetForDebug(805, forceFirst: true)
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Trigger Budget 2200 (1 Site / 2 Guns / 4 Guards / 16 Shells)")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryBudget2200".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCounterBatteryPresetForDebug(2200, forceFirst: true)
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Trigger Budget 4400 (1 Site / 3 Guns / 8 Guards / 33 Shells)")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryBudget4400".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCounterBatteryPresetForDebug(4400, forceFirst: false)
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Trigger Budget 8800 (2 Sites / 4 Guns / 18 Guards / 67 Shells)")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryBudget8800".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCounterBatteryPresetForDebug(8800, forceFirst: false)
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Fast-Forward to 0.5h Telegraph")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryFastForwardTelegraph".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = FastForwardCounterBatteryTelegraphForDebug
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Fast-Forward to Barrage (3s)")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryFastForwardFire".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = FastForwardCounterBatteryFireForDebug
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Test High-Altitude Salvo at Camera (4 Shells)")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryTestSalvo".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TestHighAltitudeSalvoAtCameraForDebug
        });
        counterBatteryMenu.AddChild(new DebugActionNode("Print Counter-Battery Status")
        {
            labelGetter = () => "LastAutumn_DevCounterBatteryPrintStatus".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = PrintCounterBatteryStatusForDebug
        });
        yield return counterBatteryMenu;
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

    private static void TriggerProject144EntryForDebug(Project144EntryVariant variant)
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null)
            return;

        Map map = ResolveTargetMap();
        bool ok = campaign.TriggerProject144Entry(variant, map, resetForDebug: true);
        Messages.Message(
            ok
                ? $"[Project 144 Debug] Triggered {variant}."
                : $"[Project 144 Debug] Failed to trigger {variant}.",
            ok ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput,
            historical: false);
    }

    private static void PrintProject144PersistentFlags()
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null)
            return;

        string summary = campaign.FormatProject144PersistentFlagsSummary();
        Log.Message("[Last Autumn]\n" + summary);
        Find.WindowStack?.Add(new Dialog_MessageBox(summary, "OK".Translate(), title: "Project 144 Persistent Flags"));
    }

    private static void TriggerCounterBatteryForDebug()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return;

        Map map = ResolveTargetMap();
        if (manager.TryTriggerCounterBatteryOps(map, waveMultiplier: 1.0f, spawnFlares: true,
                out CounterBatteryWave wave, out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevCounterBatteryTriggered".Translate(
                    wave.waveId, wave.finalPoints, wave.allocatedBudget, wave.sites.Count),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevCounterBatteryTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void TriggerCounterBatteryPresetForDebug(int budget, bool forceFirst)
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return;

        Map map = ResolveTargetMap();
        if (manager.TryTriggerWithBudget(
                map,
                rawPoints: budget / LastAutumnThreatPoints.Chapter5WhiteoutConcealmentMult,
                waveMultiplier: 1.0f,
                powerShiftMultiplier: 1.0f,
                finalPoints: budget,
                allocatedBudget: budget,
                forceFirstOverride: forceFirst,
                spawnFlares: true,
                out CounterBatteryWave wave,
                out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevCounterBatteryTriggered".Translate(
                    wave.waveId, wave.finalPoints, wave.allocatedBudget, wave.sites.Count),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevCounterBatteryTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void FastForwardCounterBatteryTelegraphForDebug()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return;

        bool ok = manager.DebugFastForwardToTelegraph(out string msg);
        Messages.Message(msg, ok ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput, historical: false);
    }

    private static void FastForwardCounterBatteryFireForDebug()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return;

        bool ok = manager.DebugFastForwardToImmediateFire(out string msg);
        Messages.Message(msg, ok ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput, historical: false);
    }

    private static void TestHighAltitudeSalvoAtCameraForDebug()
    {
        Map map = Find.CurrentMap ?? ResolveTargetMap();
        if (map == null)
            return;

        MapComponent_CounterBatteryVisuals visuals = map.GetComponent<MapComponent_CounterBatteryVisuals>();
        if (visuals == null)
        {
            visuals = new MapComponent_CounterBatteryVisuals(map);
            map.components.Add(visuals);
        }

        IntVec3 center = Find.CameraDriver != null
            ? Find.CameraDriver.MapPosition.ClampInsideMap(map)
            : map.Center;
        visuals.QueueArtillerySalvo(center, shellCount: 4, siteTile: PlanetTile.Invalid, siteIndex: 0);
        Messages.Message("LastAutumn_DevCounterBatteryTestSalvoFired".Translate(),
            new LookTargets(center, map), MessageTypeDefOf.ThreatBig, historical: false);
    }

    private static void PrintCounterBatteryStatusForDebug()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return;

        string summary = manager.BuildDebugSummary();
        Log.Message("[Last Autumn][Counter-Battery]\n" + summary);
        Find.WindowStack?.Add(new Dialog_MessageBox(summary, "OK".Translate(), title: "Counter-Battery Status"));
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
