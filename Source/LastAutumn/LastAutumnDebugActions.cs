using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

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
        foreach (int lead in new[] { 3 * GenDate.TicksPerHour / 2, 0 })
        {
            project144Menu.AddChild(new DebugActionNode(lead == 0 ? "144 / Nuclear impact" : "144 / Lock target")
            {
                action = () => MapComponent_Project144Raid.ActiveBattery?.DebugTrain(lead)
            });
        }
        yield return project144Menu;

        var schedule = new DebugActionNode("Chapter 5 Whiteout...")
        {
            category = Category, displayPriority = IncidentDisplayPriority - 8,
            labelGetter = () => "LA_C5_Debug".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        foreach (var branch in Enum.GetValues<Chapter5Branch>())
        {
            if (branch == Chapter5Branch.None) continue;
            schedule.AddChild(new DebugActionNode("Start " + branch)
            {
                labelGetter = () => ("LA_C5_Start" + branch).Translate(),
                visibilityGetter = () => Current.Game.GetComponent<LastAutumnCampaign>() is
                    { Chapter5WhiteoutTriggered: false, Tower.Spawned: true },
                action = () => Current.Game.GetComponent<LastAutumnCampaign>().DebugStartWhiteout(branch)
            });
        }
        schedule.AddChild(new DebugActionNode("Next Whiteout Event")
        {
            labelGetter = () => "LA_C5_Next".Translate(),
            visibilityGetter = () => Current.Game.GetComponent<LastAutumnCampaign>().Director?.Active == true,
            action = () =>
            {
                var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
                campaign.Director.DebugAdvance(campaign);
            }
        });
        yield return schedule;

        yield return new DebugActionNode("LastAutumn_RailwayBoss")
        {
            category = Category, displayPriority = IncidentDisplayPriority - 9,
            labelGetter = () => "LA_RG_DebugStart".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => GameComponent_KingdomRailwayGunBoss.Instance.Start(
                GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(ResolveTargetMap()), true)
        };
        var railway = new DebugActionNode("Chapter 5 Railway Guns...")
        {
            category = Category, displayPriority = IncidentDisplayPriority - 10,
            labelGetter = () => "LA_RG_DebugMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        foreach (string test in new[] { "Take", "Wind", "Hit", "Warn", "Fire" })
            railway.AddChild(new DebugActionNode("Railway " + test)
            {
                labelGetter = () => ("LA_RG_Debug" + test).Translate(),
                action = () => GameComponent_KingdomRailwayGunBoss.Instance.DebugTest(test)
            });
        yield return railway;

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

        // Direct one-click button to trigger Kingdom Commissar-Driven Push (K-E2).
        yield return new DebugActionNode("LastAutumn_TriggerCommissarPush")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 13,
            labelGetter = () => "LastAutumn_DevTriggerCommissarPush".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TriggerCommissarPushForDebug
        };

        var rebelIntelMenu = new DebugActionNode("Rebel Intel Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 15,
            labelGetter = () => "LastAutumn_DevRebelIntelMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        rebelIntelMenu.AddChild(new DebugActionNode("Open Rebel Intercept Window")
        {
            labelGetter = () => "LastAutumn_DevRebelIntelOpenWindow".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                Map map = Find.CurrentMap ?? Find.AnyPlayerHomeMap;
                if (map != null)
                    Find.WindowStack.Add(new Dialog_RebelIntercept(map));
            }
        });
        foreach (int ch in new[]{2,5,7})
            foreach (bool capture in new[]{false,true})
                rebelIntelMenu.AddChild(new DebugActionNode((capture?"Capture ":"Broadcast ")+"CH-0"+ch)
                {
                    action = () =>
                    {
                        var p = Current.Game.GetComponent<LastAutumnRebelIntel>().Spawn(ch);
                        if (capture) p.MarkCaptured();
                        string detail = ch == 5
                            ? $" · Cycle #{p.cycleId:00} ({p.RotorOrderName} / {p.Key4})"
                            : "";
                        Messages.Message($"[DEV] {p.ChannelCode} #{p.InterceptId:000} · {p.DtgStamp} · {p.Band}{detail}",
                            MessageTypeDefOf.NeutralEvent, historical: false);
                    }
                });
        foreach (bool capture in new[]{false,true})
            rebelIntelMenu.AddChild(new DebugActionNode((capture?"Capture ":"Broadcast ") + "Bait CH-05 (8119)")
            {
                action = () =>
                {
                    var p = Current.Game.GetComponent<LastAutumnRebelIntel>().SpawnBaitCh05("8119");
                    if (capture) p.MarkCaptured();
                    Messages.Message($"[DEV] BAIT {p.ChannelCode} #{p.InterceptId:000} · Cycle #{p.cycleId:00} ({p.RotorOrderName} / {p.Key4}) · Bait #{p.baitPos + 1}=8119",
                        MessageTypeDefOf.PositiveEvent, historical: false);
                }
            });
        rebelIntelMenu.AddChild(new DebugActionNode("Rotate CH-05 Key Cycle")
        {
            action = () =>
            {
                string msg = Current.Game.GetComponent<LastAutumnRebelIntel>().DebugRotateCh05Cycle();
                Log.Message("[Last Autumn] " + msg);
                Messages.Message(msg, MessageTypeDefOf.NeutralEvent, historical: false);
            }
        });
        rebelIntelMenu.AddChild(new DebugActionNode("Print CH-05 Cycle Key")
        {
            action = () =>
            {
                string msg = "[DEV] " + Current.Game.GetComponent<LastAutumnRebelIntel>().DebugCh05CycleSummary();
                Log.Message("[Last Autumn] " + msg);
                Messages.Message(msg, MessageTypeDefOf.NeutralEvent, historical: false);
            }
        });
        rebelIntelMenu.AddChild(new DebugActionNode("Verify CH-07 Unique-Diff Pools (200x)")
        {
            action = () =>
            {
                string msg = LastAutumnRebelIntel.DebugVerifyCh07Pools(200);
                Log.Message("[Last Autumn] " + msg);
                Messages.Message(msg, msg.Contains("FAILED") ? MessageTypeDefOf.RejectInput : MessageTypeDefOf.PositiveEvent, historical: false);
            }
        });
        foreach (int ch in new[] { 2, 5, 7 })
        {
            int localCh = ch;
            rebelIntelMenu.AddChild(new DebugActionNode($"Start Intercept Tutorial: CH-0{ch}")
            {
                visibilityGetter = CanTriggerInCurrentGameState,
                action = () =>
                {
                    Map map = Find.CurrentMap ?? Find.AnyPlayerHomeMap;
                    if (map != null)
                        Find.WindowStack.Add(new Dialog_RebelIntercept(map, onBackToComms: null, initialTutorialChannel: localCh));
                }
            });
        }
        rebelIntelMenu.AddChild(new DebugActionNode("Reset Intercept Tutorial Progress")
        {
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                Current.Game?.GetComponent<LastAutumnRebelIntel>()?.ResetTutorialProgressForDebug();
                Messages.Message("[DEV] Reset CH-02/05/07 intercept tutorial progress.", MessageTypeDefOf.NeutralEvent, historical: false);
            }
        });
        rebelIntelMenu.AddChild(new DebugActionNode("Verify Tutorial Payloads (CH-02/05/07)")
        {
            action = () =>
            {
                string msg = LastAutumnRebelIntel.DebugVerifyTutorialPayloads();
                Log.Message("[Last Autumn] " + msg);
                Messages.Message(msg, msg.Contains("FAILED") ? MessageTypeDefOf.RejectInput : MessageTypeDefOf.PositiveEvent, historical: false);
            }
        });
        string[] actions = {"Schedule now","Expire signals","Clear inbox","Unlock codebook","Reset signals and book","Signal status"};
        for (int i=0;i<actions.Length;i++)
        {
            int op=i;
            rebelIntelMenu.AddChild(new DebugActionNode(actions[i])
            {
                action = () => Current.Game.GetComponent<LastAutumnRebelIntel>().DebugSignal(op)
            });
        }
        rebelIntelMenu.AddChild(new DebugActionNode("Add +25 Rebel Intel")
        {
            labelGetter = () => "LastAutumn_DevRebelIntelAdd25".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
                if (intel != null)
                {
                    intel.AddRebelIntel(25);
                    Messages.Message($"Rebel Intel: {intel.RebelIntel}", MessageTypeDefOf.PositiveEvent, historical: false);
                }
            }
        });
        rebelIntelMenu.AddChild(new DebugActionNode("Reset Kingdom Codebook Copies")
        {
            labelGetter = () => "LastAutumn_DevRebelIntelResetDocs".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                Current.Game?.GetComponent<LastAutumnRebelIntel>()?.ResetKingdomDocsCopiedForDebug();
                Messages.Message("Reset Kingdom codebook copy state.", MessageTypeDefOf.NeutralEvent, historical: false);
            }
        });
        yield return rebelIntelMenu;

        var decoderVaultMenu = new DebugActionNode("Decoder Vault Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 16,
            labelGetter = () => "LastAutumn_DevDecoderVaultMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        decoderVaultMenu.AddChild(new DebugActionNode("Unlock & Spawn CH-00 (Telemetry)")
        {
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
                if (intel == null) return;
                InterceptMessage p = intel.DebugUnlockAndSpawnCh00(capture: false);
                Messages.Message($"[DEV] Spawned {p.ChannelCode} #{p.InterceptId:000} · {p.Band} (freq {p.TargetFrequency:F2} MHz)",
                    MessageTypeDefOf.PositiveEvent, historical: false);
            }
        });
        decoderVaultMenu.AddChild(new DebugActionNode("Capture CH-00 (Telemetry)")
        {
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
                if (intel == null) return;
                InterceptMessage p = intel.DebugUnlockAndSpawnCh00(capture: true);
                Messages.Message($"[DEV] Captured {p.ChannelCode} #{p.InterceptId:000} · {p.Band}",
                    MessageTypeDefOf.PositiveEvent, historical: false);
            }
        });
        decoderVaultMenu.AddChild(new DebugActionNode("Spawn Decoder Blueprint Vault Site")
        {
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
                if (intel == null) return;
                if (intel.TrySpawnDecoderVaultSite(out Site_DecoderVault site, sendLetter: true))
                {
                    Messages.Message($"[DEV] Spawned Royal Academy Protocol Vault at tile {site.Tile}.",
                        new LookTargets(site), MessageTypeDefOf.PositiveEvent, historical: false);
                }
                else
                {
                    Messages.Message("[DEV] Failed to find valid tile for Decoder Vault site.",
                        MessageTypeDefOf.RejectInput, historical: false);
                }
            }
        });
        decoderVaultMenu.AddChild(new DebugActionNode("Open Pulse Auth Dialog (Test)")
        {
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                Map map = Find.CurrentMap;
                if (map == null || LastAutumnDefs.LastAutumn_VaultDoor == null) return;
                List<Thing> doors = map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_VaultDoor);
                if (doors.Count == 0 || doors[0] is not Building_VaultDoor { IsLocked: true, ForceBreachEnabled: false } door)
                {
                    Messages.Message("[DEV] No vault door awaiting authentication on current map.", MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
                Pawn pawn = colonists.Count > 0 ? colonists[0] : null;
                Find.WindowStack.Add(new Dialog_VaultPulseAuth(door, pawn));
            }
        });
        decoderVaultMenu.AddChild(new DebugActionNode("Force Unlock Vault Door")
        {
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () =>
            {
                Map map = Find.CurrentMap;
                if (map == null || LastAutumnDefs.LastAutumn_VaultDoor == null) return;
                List<Thing> doors = map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_VaultDoor);
                int unlocked = 0;
                for (int i = 0; i < doors.Count; i++)
                {
                    if (doors[i] is Building_VaultDoor door && door.IsLocked)
                    {
                        door.UnlockByAuth();
                        unlocked++;
                    }
                }
                Messages.Message(unlocked > 0 ? $"[DEV] Force unlocked {unlocked} vault door(s)." : "[DEV] No locked vault door on current map.",
                    MessageTypeDefOf.PositiveEvent, historical: false);
            }
        });
        decoderVaultMenu.AddChild(new DebugActionNode("Verify CH-00 & Pulse Math")
        {
            action = () =>
            {
                const int samples = 100;
                int ch00Passed = 0;
                string ch00Err = null;
                for (int i = 0; i < samples; i++)
                {
                    InterceptMessage m = InterceptMessage.CreateCh00(20000 + i);
                    if (!m.VerifyCh00Invariants(out ch00Err))
                        break;
                    ch00Passed++;
                }

                bool pulseOk = Building_VaultDoor.VerifyPulseMathInvariants(out string pulseSummary);
                string report = ch00Passed == samples && pulseOk
                    ? $"[DEV] Math OK: CH-00 {ch00Passed}/{samples} unique-solution verified | {pulseSummary}"
                    : $"[DEV] Math FAILED: CH-00 {ch00Passed}/{samples} ({ch00Err ?? "OK"}) | Pulse: {pulseSummary}";
                Log.Message("[Last Autumn] " + report);
                Messages.Message(report, ch00Passed == samples && pulseOk ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.RejectInput, historical: false);
            }
        });
        yield return decoderVaultMenu;

        var commissarPushMenu = new DebugActionNode("Commissar Push Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 14,
            labelGetter = () => "LastAutumn_DevCommissarPushMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        commissarPushMenu.AddChild(new DebugActionNode("Trigger Budget 715 (Fallback / Regular Infantry)")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushBudget715".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCommissarPushPresetForDebug(715)
        });
        commissarPushMenu.AddChild(new DebugActionNode("Trigger Budget 990 (Min / 2 Commissars + 8 Soldiers)")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushBudget990".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCommissarPushPresetForDebug(990)
        });
        commissarPushMenu.AddChild(new DebugActionNode("Trigger Budget 2760 (K-E0 3-Way Frontline Example)")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushBudget2760".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCommissarPushPresetForDebug(2760)
        });
        commissarPushMenu.AddChild(new DebugActionNode("Trigger Budget 3000 (K-E2 Composition Example)")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushBudget3000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCommissarPushPresetForDebug(3000)
        });
        commissarPushMenu.AddChild(new DebugActionNode("Trigger Budget 6000 (High Budget / 6 Commissars Cap)")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushBudget6000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerCommissarPushPresetForDebug(6000)
        });
        commissarPushMenu.AddChild(new DebugActionNode("Down All Active Elite Commissars")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushDownAllCommissars".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = DownAllCommissarsForDebug
        });
        commissarPushMenu.AddChild(new DebugActionNode("Print Commissar Push Status")
        {
            labelGetter = () => "LastAutumn_DevCommissarPushPrintStatus".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = PrintCommissarPushStatusForDebug
        });
        yield return commissarPushMenu;

        // Direct one-click button to trigger Kingdom Multi-Point Subterranean Assault (K-E3).
        yield return new DebugActionNode("LastAutumn_TriggerSubterraneanAssault")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 15,
            labelGetter = () => "LastAutumn_DevTriggerSubterraneanAssault".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TriggerSubterraneanAssaultForDebug
        };

        var subterraneanMenu = new DebugActionNode("Subterranean Assault Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 16,
            labelGetter = () => "LastAutumn_DevSubterraneanMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        subterraneanMenu.AddChild(new DebugActionNode("Trigger Budget 120 (1 Exit / Single Trooper)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanBudget120".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSubterraneanPresetForDebug(120, maxExits: 1)
        });
        subterraneanMenu.AddChild(new DebugActionNode("Trigger Budget 200 (1 Exit / 2 Troopers Min)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanBudget200".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSubterraneanPresetForDebug(200, maxExits: 1)
        });
        subterraneanMenu.AddChild(new DebugActionNode("Trigger Budget 480 (2 Exits / Standard)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanBudget480".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSubterraneanPresetForDebug(480, maxExits: 2)
        });
        subterraneanMenu.AddChild(new DebugActionNode("Trigger Budget 960 (2 Exits / P=4000 Example)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanBudget960".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSubterraneanPresetForDebug(960, maxExits: 2)
        });
        subterraneanMenu.AddChild(new DebugActionNode("Trigger Budget 1440 (3 Exits / P=6000 Example)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanBudget1440".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSubterraneanPresetForDebug(1440, maxExits: 3)
        });
        subterraneanMenu.AddChild(new DebugActionNode("Trigger Budget 2400 (3 Exits / High Points)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanBudget2400".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSubterraneanPresetForDebug(2400, maxExits: 3)
        });
        subterraneanMenu.AddChild(new DebugActionNode("Fast-Forward Active Drill Warning (2s)")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanFastForward".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = FastForwardSubterraneanForDebug
        });
        subterraneanMenu.AddChild(new DebugActionNode("Print Subterranean Assault Status")
        {
            labelGetter = () => "LastAutumn_DevSubterraneanPrintStatus".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = PrintSubterraneanStatusForDebug
        });
        yield return subterraneanMenu;

        // Direct one-click button to trigger Rebel Suicide Bomber Assault (R-E2).
        yield return new DebugActionNode("LastAutumn_TriggerRebelSuicideAssault")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 17,
            labelGetter = () => "LastAutumn_DevTriggerRebelSuicideAssault".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TriggerRebelSuicideAssaultForDebug
        };

        var suicideBomberMenu = new DebugActionNode("Rebel Suicide Bomber Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 18,
            labelGetter = () => "LastAutumn_DevSuicideAssaultMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        suicideBomberMenu.AddChild(new DebugActionNode("Trigger Budget 800 (0 Bombers / Main Force Only)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultBudget800".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerRebelSuicidePresetForDebug(800)
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Trigger Budget 1000 (1 Bomber / 150 + 850 Main)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultBudget1000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerRebelSuicidePresetForDebug(1000)
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Trigger Budget 3000 (3 Bombers / 450 + 2550 Main)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultBudget3000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerRebelSuicidePresetForDebug(3000)
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Trigger Budget 6000 (6 Bombers / 900 + 5100 Main)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultBudget6000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerRebelSuicidePresetForDebug(6000)
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Trigger Budget 15000 (15 Bombers Cap / 2250 + 12750 Main)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultBudget15000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerRebelSuicidePresetForDebug(15000)
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Trigger Budget 20000 (15 Bombers Cap / 2250 + 17750 Main)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultBudget20000".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerRebelSuicidePresetForDebug(20000)
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Down All Active Suicide Bombers (Test MakeDowned Detonation)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultDownAll".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = DownAllSuicideBombersForDebug
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Instant-Kill All Active Suicide Bombers (Test Kill Detonation)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultKillAll".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = KillAllSuicideBombersForDebug
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Force-Strip Vest on All Active Bombers (Test Unequip Detonation)")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultStripAll".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = StripAllSuicideBombersForDebug
        });
        suicideBomberMenu.AddChild(new DebugActionNode("Print Rebel Suicide Assault Status")
        {
            labelGetter = () => "LastAutumn_DevSuicideAssaultPrintStatus".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = PrintRebelSuicideAssaultStatusForDebug
        });
        yield return suicideBomberMenu;

        yield return new DebugActionNode("LastAutumn_TriggerRebelAssassination")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 19,
            labelGetter = () => "LastAutumn_DevAssassination".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerIncidentBypassingPreconditions(LastAutumnDefs.LastAutumn_RebelSilentAssassination)
        };

        yield return new DebugActionNode("LastAutumn_TriggerBlizzardSniperAssault")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 19,
            labelGetter = () => "LastAutumn_DevSnipersTrigger".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => TriggerSnipersForDebug(0)
        };
        var snipers = new DebugActionNode("Blizzard Sniper Debug...")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 20,
            labelGetter = () => "LastAutumn_DevSnipersMenu".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState
        };
        foreach (int count in new[] { 1, 3, 5 })
            snipers.AddChild(new DebugActionNode($"Trigger {count} snipers")
            {
                labelGetter = () => "LastAutumn_DevSnipersCount".Translate(count),
                action = () => TriggerSnipersForDebug(count)
            });
        foreach (string command in new[] { "Withdraw", "Expire", "Status" })
            snipers.AddChild(new DebugActionNode(command)
            {
                labelGetter = () => ("LastAutumn_DevSnipers" + command).Translate(),
                action = () => ManageSnipersForDebug(command)
            });
        yield return snipers;

        yield return new DebugActionNode("LastAutumn_TriggerXueAssault")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 21,
            labelGetter = () => "LastAutumn_DevXueAssault".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = TriggerXueAssaultForDebug
        };
        yield return new DebugActionNode("LastAutumn_XueHuntScores")
        {
            category = Category,
            displayPriority = IncidentDisplayPriority - 22,
            labelGetter = () => "LastAutumn_HuntScores".Translate(),
            visibilityGetter = CanTriggerInCurrentGameState,
            action = () => MapComponent_XueHunt.ShowScores(ResolveTargetMap())
        };
    }

    private static void TriggerXueAssaultForDebug()
    {
        Map map = ResolveTargetMap();

        // Keep friendly rebel relations intact when testing outside the hostile route.
        Faction attackers = LastAutumnCampaign.FindRebelFaction();
        if (attackers?.HostileTo(Faction.OfPlayer) != true)
            attackers = Faction.OfAncientsHostile;
        if (attackers?.HostileTo(Faction.OfPlayer) != true)
        {
            Messages.Message("LastAutumn_DevXueNoEnemy".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        Pawn xue = RebelXueAssault.Spawn(map, attackers);
        if (xue == null)
        {
            Messages.Message("LastAutumn_DevXueNoSpawn".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }
        Messages.Message("LastAutumn_DevXueAssaultStarted".Translate(attackers.Name), xue,
            MessageTypeDefOf.ThreatBig, historical: false);
    }

    private static void TriggerSnipersForDebug(int count)
    {
        if (!BlizzardSniperAssault.TryTrigger(ResolveTargetMap(), out string failure, debug: true, preset: count))
            Messages.Message(failure, MessageTypeDefOf.RejectInput, historical: false);
    }

    private static void ManageSnipersForDebug(string command)
    {
        Map home = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(ResolveTargetMap());
        var squads = BlizzardSniperAssault.Squads(home);
        if (squads.Count == 0)
        {
            Messages.Message("LastAutumn_DevSnipersNone".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }
        if (command == "Status")
        {
            string status = string.Join("\n", squads.ConvertAll(s => s.Summary()));
            Log.Message("[Last Autumn] Blizzard snipers\n" + status);
            Find.WindowStack.Add(new Dialog_MessageBox(status));
            return;
        }
        foreach (var squad in squads)
            squad.Withdraw(expire: command == "Expire");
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

    private static void TriggerCommissarPushForDebug()
    {
        GameComponent_KingdomCommissarPush manager = Current.Game?.GetComponent<GameComponent_KingdomCommissarPush>();
        if (manager == null)
            return;

        Map map = ResolveTargetMap();
        if (manager.TryTriggerCommissarPush(map, waveMultiplier: 1.0f, spawnFlares: true,
                out CommissarPushResult result, out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevCommissarPushTriggered".Translate(
                    result.waveId,
                    result.finalPoints,
                    result.frontBudget,
                    result.spentPoints,
                    result.commissarCount,
                    result.escortCount,
                    result.CommissarShare.ToStringPercent("F1")),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevCommissarPushTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void TriggerCommissarPushPresetForDebug(int frontBudget)
    {
        GameComponent_KingdomCommissarPush manager = Current.Game?.GetComponent<GameComponent_KingdomCommissarPush>();
        if (manager == null)
            return;

        Map map = ResolveTargetMap();
        if (manager.TryTriggerWithBudget(
                map,
                rawPoints: frontBudget / LastAutumnThreatPoints.Chapter5WhiteoutConcealmentMult,
                waveMultiplier: 1.0f,
                powerShiftMultiplier: 1.0f,
                finalPoints: frontBudget,
                frontBudget: frontBudget,
                allowCommissars: true,
                spawnFlares: true,
                sendLetter: true,
                ensureHostile: true,
                out CommissarPushResult result,
                out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevCommissarPushTriggered".Translate(
                    result.waveId,
                    result.finalPoints,
                    result.frontBudget,
                    result.spentPoints,
                    result.commissarCount,
                    result.escortCount,
                    result.CommissarShare.ToStringPercent("F1")),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevCommissarPushTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void DownAllCommissarsForDebug()
    {
        int downed = GameComponent_KingdomCommissarPush.DebugDownAllStandingCommissars();
        if (downed > 0)
        {
            Messages.Message(
                "LastAutumn_DevCommissarPushDownedCount".Translate(downed),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevCommissarPushNoActiveCommissars".Translate(),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void PrintCommissarPushStatusForDebug()
    {
        string summary = GameComponent_KingdomCommissarPush.BuildDebugSummary();
        Log.Message("[Last Autumn][Commissar Push]\n" + summary);
        Find.WindowStack?.Add(new Dialog_MessageBox(summary, "OK".Translate(), title: "Commissar Push Status"));
    }

    private static void EnsureKingdomHostileForDebugCombat()
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom != null && !kingdom.HostileTo(Faction.OfPlayer))
        {
            kingdom.TryAffectGoodwillWith(Faction.OfPlayer, -200, canSendMessage: false, canSendHostilityLetter: false);
            Log.Message("[Last Autumn][Subterranean Debug] Set Ratkin Kingdom hostile to player so debug drill troopers engage immediately.");
        }
    }

    private static void TriggerSubterraneanAssaultForDebug()
    {
        EnsureKingdomHostileForDebugCombat();
        Map map = ResolveTargetMap();
        if (MapComponent_KingdomSubterraneanAssault.TryTriggerSubterraneanAssault(
                map,
                waveMultiplier: 1.0f,
                maxExits: SubterraneanAssaultTuning.DefaultMaxExits,
                spawnFlares: true,
                out SubterraneanAssaultWave wave,
                out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevSubterraneanTriggered".Translate(
                    wave.waveId, wave.finalPoints, wave.allocatedBudget, wave.totalPlannedSpent,
                    wave.exits.Count, wave.TotalPlannedTroopers),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevSubterraneanTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void TriggerSubterraneanPresetForDebug(int drillBudget, int maxExits)
    {
        EnsureKingdomHostileForDebugCombat();
        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(ResolveTargetMap());
        MapComponent_KingdomSubterraneanAssault comp = MapComponent_KingdomSubterraneanAssault.GetOrCreate(homeMap);
        if (comp == null)
            return;

        int simulatedFinalPoints = (drillBudget * 100) / SubterraneanAssaultTuning.DrillBudgetSharePercent;
        if (comp.TryTriggerWithBudget(
                rawPoints: simulatedFinalPoints / LastAutumnThreatPoints.Chapter5WhiteoutConcealmentMult,
                waveMultiplier: 1.0f,
                powerShiftMultiplier: 1.0f,
                finalPoints: simulatedFinalPoints,
                allocatedDrillBudget: drillBudget,
                maxExits: maxExits,
                spawnFlares: true,
                out SubterraneanAssaultWave wave,
                out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevSubterraneanTriggered".Translate(
                    wave.waveId, wave.finalPoints, wave.allocatedBudget, wave.totalPlannedSpent,
                    wave.exits.Count, wave.TotalPlannedTroopers),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevSubterraneanTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void FastForwardSubterraneanForDebug()
    {
        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(ResolveTargetMap());
        MapComponent_KingdomSubterraneanAssault comp = homeMap?.GetComponent<MapComponent_KingdomSubterraneanAssault>();
        if (comp == null)
        {
            Messages.Message("LastAutumn_DevSubterraneanNoPendingWave".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        bool ok = comp.DebugFastForwardPendingWave(out string msg);
        Messages.Message(msg, ok ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput, historical: false);
    }

    private static void PrintSubterraneanStatusForDebug()
    {
        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(ResolveTargetMap());
        MapComponent_KingdomSubterraneanAssault comp = homeMap?.GetComponent<MapComponent_KingdomSubterraneanAssault>();
        string summary = comp != null ? comp.BuildDebugSummary() : "No MapComponent_KingdomSubterraneanAssault on home map.";
        Log.Message("[Last Autumn][Subterranean]\n" + summary);
        Find.WindowStack?.Add(new Dialog_MessageBox(summary, "OK".Translate(), title: "Subterranean Assault Status"));
    }

    private static void TriggerRebelSuicideAssaultForDebug()
    {
        GameComponent_RebelSuicideAssault manager = Current.Game?.GetComponent<GameComponent_RebelSuicideAssault>();
        if (manager == null)
            return;

        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(ResolveTargetMap());
        if (homeMap == null)
        {
            Messages.Message(
                "LastAutumn_DevSuicideAssaultTriggerFailed".Translate("LastAutumn_SuicideAssaultFailNoHomeMap".Translate()),
                MessageTypeDefOf.RejectInput,
                historical: false);
            return;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        FactionPowerShift rebelShift = campaign?.Project144RebelPowerShift ?? FactionPowerShift.Normal;
        float powerShiftMult = LastAutumnThreatPoints.GetPowerShiftMultiplier(rebelShift);

        float evaluatedFloat = LastAutumnThreatPoints.EvaluateChapter5WavePoints(
            homeMap, waveMultiplier: 1.0f, powerShiftMultiplier: powerShiftMult, out float rawPoints);
        int evaluatedPoints = UnityEngine.Mathf.FloorToInt(evaluatedFloat);

        // If the debug map has < 1000 Ch5 points (e.g. fresh test map), bump to 3000 so the one-click button always demonstrates dispersed suicide bombers.
        bool usedDebugFloor = evaluatedPoints < 1000;
        int finalPoints = usedDebugFloor ? RebelSuicideBomberTuning.DebugOneClickMinTestPoints : evaluatedPoints;

        if (manager.TryTriggerWithBudget(
                homeMap,
                rawPoints: usedDebugFloor ? finalPoints / LastAutumnThreatPoints.Chapter5WhiteoutConcealmentMult : rawPoints,
                waveMultiplier: 1.0f,
                powerShiftMultiplier: usedDebugFloor ? 1.0f : powerShiftMult,
                finalPoints: finalPoints,
                allowSuicideBombers: true,
                sendLetter: true,
                ensureHostile: true,
                out RebelSuicideAssaultResult result,
                out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevSuicideAssaultTriggered".Translate(
                    result.waveId,
                    result.finalPoints,
                    result.actualBomberCount,
                    result.plannedBomberCount,
                    result.bomberSpent,
                    result.mainForcePawns.Count,
                    result.mainForceSpent,
                    result.mainForceBudget),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevSuicideAssaultTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void TriggerRebelSuicidePresetForDebug(int wavePoints)
    {
        GameComponent_RebelSuicideAssault manager = Current.Game?.GetComponent<GameComponent_RebelSuicideAssault>();
        if (manager == null)
            return;

        Map map = ResolveTargetMap();
        if (manager.TryTriggerWithBudget(
                map,
                rawPoints: wavePoints / LastAutumnThreatPoints.Chapter5WhiteoutConcealmentMult,
                waveMultiplier: 1.0f,
                powerShiftMultiplier: 1.0f,
                finalPoints: wavePoints,
                allowSuicideBombers: true,
                sendLetter: true,
                ensureHostile: true,
                out RebelSuicideAssaultResult result,
                out string failReason))
        {
            Messages.Message(
                "LastAutumn_DevSuicideAssaultTriggered".Translate(
                    result.waveId,
                    result.finalPoints,
                    result.actualBomberCount,
                    result.plannedBomberCount,
                    result.bomberSpent,
                    result.mainForcePawns.Count,
                    result.mainForceSpent,
                    result.mainForceBudget),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
        else
        {
            Messages.Message(
                "LastAutumn_DevSuicideAssaultTriggerFailed".Translate(failReason ?? "Unknown"),
                MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }

    private static void DownAllSuicideBombersForDebug()
    {
        int count = GameComponent_RebelSuicideAssault.DebugDownAllActiveBombers();
        Messages.Message(
            count > 0
                ? "LastAutumn_DevSuicideAssaultDownedCount".Translate(count)
                : "LastAutumn_DevSuicideAssaultNoActiveBombers".Translate(),
            count > 0 ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput,
            historical: false);
    }

    private static void KillAllSuicideBombersForDebug()
    {
        int count = GameComponent_RebelSuicideAssault.DebugInstantKillAllActiveBombers();
        Messages.Message(
            count > 0
                ? "LastAutumn_DevSuicideAssaultKilledCount".Translate(count)
                : "LastAutumn_DevSuicideAssaultNoActiveBombers".Translate(),
            count > 0 ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput,
            historical: false);
    }

    private static void StripAllSuicideBombersForDebug()
    {
        int count = GameComponent_RebelSuicideAssault.DebugForceStripAllActiveBombers();
        Messages.Message(
            count > 0
                ? "LastAutumn_DevSuicideAssaultStrippedCount".Translate(count)
                : "LastAutumn_DevSuicideAssaultNoActiveBombers".Translate(),
            count > 0 ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput,
            historical: false);
    }

    private static void PrintRebelSuicideAssaultStatusForDebug()
    {
        GameComponent_RebelSuicideAssault manager = Current.Game?.GetComponent<GameComponent_RebelSuicideAssault>();
        string summary = manager != null ? manager.BuildDebugSummary() : "No GameComponent_RebelSuicideAssault found.";
        Log.Message("[Last Autumn][Rebel Suicide Assault]\n" + summary);
        Find.WindowStack?.Add(new Dialog_MessageBox(summary, "OK".Translate(), title: "Rebel Suicide Assault Status"));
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
