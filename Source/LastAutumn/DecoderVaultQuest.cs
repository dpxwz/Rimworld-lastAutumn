using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace LastAutumn;

public enum DecoderVaultQuestState
{
    Locked = 0,          // Not yet unlocked via Rebel Radio "Intel Analysis"
    SignalActive = 1,    // Unlocked; an active or captured unsolved CH-00 signal exists
    VaultSpawned = 2,    // CH-00 decrypted; world map blueprint vault site is active
    CooldownRetry = 3,   // Channel permanently unlocked, awaiting retry cooldown after missed signal or expired/abandoned site
    Completed = 4        // Blueprint obtained or decoder research unlocked/finished
}

public sealed class Site_DecoderVault : Site
{
    public override AcceptanceReport CanBeSettled => false;

    public override void PostRemove()
    {
        base.PostRemove();
        Current.Game?.GetComponent<LastAutumnRebelIntel>()?.NotifyVaultSiteRemoved(this);
    }
}

public sealed class MapComponent_DecoderVault : MapComponent
{
    private bool isVaultMap;
    private List<Pawn> localHostilePawns = new();

    public MapComponent_DecoderVault(Map map) : base(map)
    {
    }

    internal bool IsVaultMap => isVaultMap;
    internal bool LocalHostilityActive => isVaultMap && localHostilePawns.Count > 0;
    internal IReadOnlyList<Pawn> LocalHostilePawns => localHostilePawns;

    internal void MarkAsVaultMap() => isVaultMap = true;

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        if (!isVaultMap)
            return;

        List<Thing> terminals = map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_VaultAuthTerminal);
        for (int i = terminals.Count - 1; i >= 0; i--)
            (terminals[i] as Building_VaultAuthTerminal)?.MigrateToDoor();
    }

    internal void RegisterAlertGuards(List<Pawn> guards)
    {
        isVaultMap = true;
        if (guards == null)
            return;
        for (int i = 0; i < guards.Count; i++)
        {
            Pawn p = guards[i];
            if (p != null && !p.Dead && !p.Destroyed && !localHostilePawns.Contains(p))
                localHostilePawns.Add(p);
        }
    }

    internal bool IsLocalHostilePawn(Pawn pawn)
    {
        if (!isVaultMap || pawn == null || pawn.Dead || pawn.Destroyed)
            return false;
        if (pawn.IsPrisoner || pawn.Faction == Faction.OfPlayer)
            return false;
        return localHostilePawns.Contains(pawn);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isVaultMap, "isVaultMap", false);
        Scribe_Collections.Look(ref localHostilePawns, "localHostilePawns", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            localHostilePawns ??= new List<Pawn>();
            localHostilePawns.RemoveAll(p => p == null);
        }
    }
}

[HarmonyPatch]
internal static class DecoderVaultLocalHostilityPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    private static void LocalVaultHostility(Thing a, Thing b, ref bool __result)
    {
        if (__result || a == null || b == null)
            return;

        if (IsLocalHostileVsPlayer(a, b) || IsLocalHostileVsPlayer(b, a))
            __result = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Faction) })]
    private static void LocalVaultFactionHostility(Thing t, Faction fac, ref bool __result)
    {
        if (__result || t is not Pawn pawn || fac != Faction.OfPlayer)
            return;

        MapComponent_DecoderVault comp = pawn.Map?.GetComponent<MapComponent_DecoderVault>();
        if (comp != null && comp.IsLocalHostilePawn(pawn))
            __result = true;
    }

    private static bool IsLocalHostileVsPlayer(Thing maybeHostile, Thing maybePlayer)
    {
        if (maybeHostile is not Pawn pawn || maybePlayer.Faction?.IsPlayer != true)
            return false;

        MapComponent_DecoderVault comp = pawn.Map?.GetComponent<MapComponent_DecoderVault>();
        return comp != null && comp.IsLocalHostilePawn(pawn);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    private static void IncludeLocalVaultTargets(IAttackTargetSearcher th, List<IAttackTarget> __result)
    {
        Thing searcher = th?.Thing;
        Map map = searcher?.Map;
        MapComponent_DecoderVault comp = map?.GetComponent<MapComponent_DecoderVault>();
        if (comp == null || !comp.LocalHostilityActive)
            return;

        if (searcher is Pawn hostile && comp.IsLocalHostilePawn(hostile))
        {
            List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (playerPawns != null)
            {
                for (int i = 0; i < playerPawns.Count; i++)
                {
                    Pawn target = playerPawns[i];
                    if (target != null && !target.Dead && !__result.Contains(target))
                        __result.Add(target);
                }
            }
        }
        else if (searcher.Faction == Faction.OfPlayer)
        {
            IReadOnlyList<Pawn> localHostiles = comp.LocalHostilePawns;
            for (int i = 0; i < localHostiles.Count; i++)
            {
                Pawn target = localHostiles[i];
                if (target != null && target.Spawned && !target.Dead && !target.IsPrisoner &&
                    comp.IsLocalHostilePawn(target) && !__result.Contains(target))
                {
                    __result.Add(target);
                }
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttackOnVaultGuards(Thing clickedThing, ref bool __result)
    {
        if (__result || clickedThing is not Pawn pawn)
            return;

        MapComponent_DecoderVault comp = pawn.Map?.GetComponent<MapComponent_DecoderVault>();
        if (comp != null && comp.IsLocalHostilePawn(pawn))
            __result = true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool SuppressVaultGuardDamageGoodwill(Pawn member, DamageInfo dinfo)
    {
        MapComponent_DecoderVault comp = member?.Map?.GetComponent<MapComponent_DecoderVault>();
        return comp == null || !comp.IsLocalHostilePawn(member);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressVaultGuardDeathGoodwill(Pawn member, Map map)
    {
        MapComponent_DecoderVault comp = (map ?? member?.MapHeld)?.GetComponent<MapComponent_DecoderVault>();
        return comp == null || !comp.IsLocalHostilePawn(member);
    }
}

public sealed partial class LastAutumnRebelIntel
{
    internal const int Ch00ChannelUnlockIntelCost = 100;
    internal const int Ch00SignalLifetimeDays = 3;
    internal const int Ch00RetryCooldownDays = 5;
    internal const int VaultSiteTimeoutDays = 15;
    internal const int VaultSiteMinDist = 4;
    internal const int VaultSiteMaxDist = 9;
    internal const int VaultSiteWhiteoutMinDist = 1;
    internal const int VaultSiteWhiteoutMaxDist = 3;

    private bool ch00ChannelUnlocked;
    private DecoderVaultQuestState decoderVaultState = DecoderVaultQuestState.Locked;
    private int ch00NextRetryTick = -1;
    private int activeVaultSiteId = -1;
    private int decoderVaultAttempts;

    public bool Ch00ChannelUnlocked => ch00ChannelUnlocked;
    public DecoderVaultQuestState DecoderVaultState => decoderVaultState;
    public int Ch00NextRetryTick => ch00NextRetryTick;
    public int ActiveVaultSiteId => activeVaultSiteId;
    public int DecoderVaultAttempts => decoderVaultAttempts;

    private void SaveDecoderVaultData()
    {
        Scribe_Values.Look(ref ch00ChannelUnlocked, "ch00ChannelUnlocked", false);
        Scribe_Values.Look(ref decoderVaultState, "decoderVaultState", DecoderVaultQuestState.Locked);
        Scribe_Values.Look(ref ch00NextRetryTick, "ch00NextRetryTick", -1);
        Scribe_Values.Look(ref activeVaultSiteId, "activeVaultSiteId", -1);
        Scribe_Values.Look(ref decoderVaultAttempts, "decoderVaultAttempts", 0);
    }

    private void PostLoadMigrateDecoderVault()
    {
        if (IsDecoderBlueprintAlreadyObtained())
        {
            decoderVaultState = DecoderVaultQuestState.Completed;
            ch00NextRetryTick = -1;
        }
    }

    public bool IsDecoderBlueprintAlreadyObtained()
    {
        ResearchProjectDef research = LastAutumnDefs.ResolveEnergyTowerDecoderResearch();
        if (research != null)
        {
            if (research.IsFinished)
                return true;
            if (research.techprintCount > 0 &&
                Find.ResearchManager != null &&
                Find.ResearchManager.GetTechprints(research) >= research.techprintCount)
            {
                return true;
            }
        }

        ThingDef techprintDef = LastAutumnDefs.ResolveEnergyTowerDecoderTechprintDef();
        ThingDef decoderDef = EnergyTowerRemoteLockoutUtility.ResolveDecoderDef();
        if (techprintDef == null && decoderDef == null)
            return false;

        bool Matches(ThingDef def) =>
            def != null && (def == techprintDef || def == decoderDef);

        // 1. Maps (all items on player home maps; only pawn-held or transporter-loaded items on temporary sites)
        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map == null)
                    continue;

                if (map.IsPlayerHome)
                {
                    if (techprintDef != null && map.listerThings.ThingsOfDef(techprintDef).Count > 0)
                        return true;
                    if (decoderDef != null && map.listerThings.ThingsOfDef(decoderDef).Count > 0)
                        return true;
                }

                // Check all player pawns on any map (inventory, equipment, carried)
                List<Pawn> pawns = map.mapPawns?.FreeColonistsAndPrisonersSpawned;
                if (pawns != null)
                {
                    for (int i = 0; i < pawns.Count; i++)
                    {
                        Pawn pawn = pawns[i];
                        if (pawn == null || pawn.Faction != Faction.OfPlayer)
                            continue;
                        if (PawnHoldsTargetDef(pawn, Matches))
                            return true;
                    }
                }

                // Check active transporters / launchable pods on any map
                List<Thing> transporters = map.listerThings?.ThingsInGroup(ThingRequestGroup.ActiveTransporter);
                if (transporters != null)
                {
                    for (int i = 0; i < transporters.Count; i++)
                    {
                        if (ContainerHoldsTargetDef(transporters[i], Matches))
                            return true;
                    }
                }
            }
        }

        // 2. World caravans & travelling transporters
        List<WorldObject> worldObjects = Find.WorldObjects?.AllWorldObjects;
        if (worldObjects != null)
        {
            for (int i = 0; i < worldObjects.Count; i++)
            {
                WorldObject wo = worldObjects[i];
                if (wo is Caravan caravan && caravan.Faction == Faction.OfPlayer)
                {
                    List<Thing> inv = CaravanInventoryUtility.AllInventoryItems(caravan);
                    for (int j = 0; j < inv.Count; j++)
                    {
                        if (inv[j] != null && Matches(inv[j].def))
                            return true;
                    }

                    List<Pawn> members = caravan.PawnsListForReading;
                    for (int j = 0; j < members.Count; j++)
                    {
                        if (PawnHoldsTargetDef(members[j], Matches))
                            return true;
                    }
                }
                else if (wo is TravellingTransporters flight && flight.Faction == Faction.OfPlayer)
                {
                    var scratch = new List<Thing>();
                    ThingOwnerUtility.GetAllThingsRecursively(flight, scratch, allowUnreal: true);
                    for (int j = 0; j < scratch.Count; j++)
                    {
                        if (scratch[j] != null && Matches(scratch[j].def))
                            return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool PawnHoldsTargetDef(Pawn pawn, Func<ThingDef, bool> matches)
    {
        if (pawn == null)
            return false;

        if (pawn.carryTracker?.CarriedThing != null && matches(pawn.carryTracker.CarriedThing.def))
            return true;

        if (pawn.equipment != null)
        {
            List<ThingWithComps> eq = pawn.equipment.AllEquipmentListForReading;
            for (int i = 0; i < eq.Count; i++)
            {
                if (eq[i] != null && matches(eq[i].def))
                    return true;
            }
        }

        if (pawn.inventory?.innerContainer != null)
        {
            ThingOwner<Thing> inv = pawn.inventory.innerContainer;
            for (int i = 0; i < inv.Count; i++)
            {
                if (inv[i] != null && matches(inv[i].def))
                    return true;
            }
        }

        return false;
    }

    private static bool ContainerHoldsTargetDef(Thing thing, Func<ThingDef, bool> matches)
    {
        if (thing is not IThingHolder holder)
            return false;

        var scratch = new List<Thing>();
        ThingOwnerUtility.GetAllThingsRecursively(holder, scratch, allowUnreal: true);
        for (int i = 0; i < scratch.Count; i++)
        {
            if (scratch[i] != null && matches(scratch[i].def))
                return true;
        }
        return false;
    }

    internal string GetCh00UnlockDisabledReason()
    {
        if (IsDecoderBlueprintAlreadyObtained())
        {
            decoderVaultState = DecoderVaultQuestState.Completed;
            return "LastAutumn_RebelRadio_Ch00DisabledObtained".Translate();
        }

        if (decoderVaultState == DecoderVaultQuestState.VaultSpawned && FindActiveVaultSite() != null)
            return "LastAutumn_RebelRadio_Ch00DisabledVaultActive".Translate();

        if (ch00ChannelUnlocked)
            return "LastAutumn_RebelRadio_Ch00DisabledAlreadyUnlocked".Translate();

        if (rebelIntel < Ch00ChannelUnlockIntelCost)
            return "LastAutumn_RebelRadio_Ch00DisabledNoIntel".Translate(Ch00ChannelUnlockIntelCost);

        return null;
    }

    internal bool TryUnlockCh00Channel(out InterceptMessage spawnedMsg)
    {
        spawnedMsg = null;
        if (LastAutumnCampaign.RebelsAreHostile)
            return false;
        if (GetCh00UnlockDisabledReason() != null)
            return false;
        if (!TrySpend(Ch00ChannelUnlockIntelCost))
            return false;

        ch00ChannelUnlocked = true;
        ch00NextRetryTick = -1;
        decoderVaultState = DecoderVaultQuestState.SignalActive;
        spawnedMsg = SpawnCh00Signal(notify: false);
        return true;
    }

    internal InterceptMessage SpawnCh00Signal(bool notify = true)
    {
        InterceptMessage existing = FindUnsolvedCh00Packet();
        if (existing != null)
            return existing;

        InterceptMessage msg = Spawn(0);
        decoderVaultState = DecoderVaultQuestState.SignalActive;
        ch00NextRetryTick = -1;

        if (notify)
        {
            Thing radio = AvailableRadio();
            Messages.Message(
                "LastAutumn_Ch00SignalArrived".Translate(msg.DiscoveryName),
                radio != null ? new LookTargets(radio) : LookTargets.Invalid,
                MessageTypeDefOf.PositiveEvent);
        }

        return msg;
    }

    internal InterceptMessage FindUnsolvedCh00Packet()
    {
        for (int i = 0; i < packets.Count; i++)
        {
            if (packets[i].channel == 0 && !packets[i].Solved)
                return packets[i];
        }
        return null;
    }

    internal Site_DecoderVault FindActiveVaultSite()
    {
        if (activeVaultSiteId < 0 || Find.WorldObjects == null)
            return null;

        List<WorldObject> all = Find.WorldObjects.AllWorldObjects;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] is Site_DecoderVault site && site.ID == activeVaultSiteId && !site.Destroyed)
                return site;
        }
        return null;
    }

    internal void OnCh00Decrypted(InterceptMessage p)
    {
        if (p == null || p.channel != 0)
            return;

        if (IsDecoderBlueprintAlreadyObtained())
        {
            decoderVaultState = DecoderVaultQuestState.Completed;
            return;
        }

        if (TrySpawnDecoderVaultSite(out Site_DecoderVault site, sendLetter: true))
            return;

        // Fallback if world tile could somehow not be found: retry shortly.
        decoderVaultState = DecoderVaultQuestState.CooldownRetry;
        ch00NextRetryTick = Find.TickManager.TicksGame + GenDate.TicksPerDay;
    }

    internal bool TrySpawnDecoderVaultSite(out Site_DecoderVault spawnedSite, bool sendLetter = true)
    {
        spawnedSite = FindActiveVaultSite();
        if (spawnedSite != null)
        {
            decoderVaultState = DecoderVaultQuestState.VaultSpawned;
            return true;
        }

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null)
            return false;

        bool whiteout = IsWhiteoutActiveOn(home);
        int minDist = whiteout ? VaultSiteWhiteoutMinDist : VaultSiteMinDist;
        int maxDist = whiteout ? VaultSiteWhiteoutMaxDist : VaultSiteMaxDist;

        bool foundTile = TileFinder.TryFindNewSiteTile(
            out PlanetTile tile,
            home.Tile,
            minDist,
            maxDist,
            selectLandmarkChance: 0f,
            validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                Find.WorldReachability.CanReach(home.Tile, t));

        if (!foundTile)
        {
            foundTile = TileFinder.TryFindNewSiteTile(
                out tile,
                home.Tile,
                1,
                15,
                selectLandmarkChance: 0f,
                validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                    Find.WorldReachability.CanReach(home.Tile, t));
        }

        if (!foundTile)
            return false;

        SitePartDef partDef = LastAutumnDefs.LastAutumn_DecoderBlueprintVault
            ?? DefDatabase<SitePartDef>.GetNamedSilentFail("LastAutumn_DecoderBlueprintVault");
        WorldObjectDef woDef = LastAutumnDefs.LastAutumn_DecoderBlueprintVaultSite
            ?? DefDatabase<WorldObjectDef>.GetNamedSilentFail("LastAutumn_DecoderBlueprintVaultSite");
        if (partDef == null || woDef == null)
            return false;

        var site = (Site_DecoderVault)SiteMaker.MakeSite(
            partDef,
            tile,
            faction: null,
            threatPoints: 0f,
            worldObjectDef: woDef);

        site.doorsAlwaysOpenForPlayerPawns = false;
        site.forceRemoveWorldObjectWhenMapRemoved = true;
        site.GetComponent<TimeoutComp>()?.StartTimeout(VaultSiteTimeoutDays * GenDate.TicksPerDay);

        Find.WorldObjects.Add(site);
        activeVaultSiteId = site.ID;
        decoderVaultAttempts++;
        decoderVaultState = DecoderVaultQuestState.VaultSpawned;
        ch00NextRetryTick = -1;
        spawnedSite = site;

        if (sendLetter)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_DecoderVaultLocatedLetterLabel".Translate(),
                "LastAutumn_DecoderVaultLocatedLetterText".Translate(VaultSiteTimeoutDays),
                LetterDefOf.PositiveEvent,
                new LookTargets(site));
        }

        return true;
    }

    internal void NotifyVaultSiteRemoved(Site_DecoderVault removedSite)
    {
        if (removedSite == null || removedSite.ID != activeVaultSiteId)
            return;

        activeVaultSiteId = -1;

        if (IsDecoderBlueprintAlreadyObtained())
        {
            decoderVaultState = DecoderVaultQuestState.Completed;
            ch00NextRetryTick = -1;
            return;
        }

        if (decoderVaultState == DecoderVaultQuestState.VaultSpawned && ch00ChannelUnlocked)
        {
            decoderVaultState = DecoderVaultQuestState.CooldownRetry;
            ch00NextRetryTick = Find.TickManager.TicksGame + Ch00RetryCooldownDays * GenDate.TicksPerDay;
            Messages.Message(
                "LastAutumn_DecoderVaultSiteExpiredMsg".Translate(Ch00RetryCooldownDays),
                MessageTypeDefOf.NeutralEvent);
        }
    }

    private void TickDecoderVaultQuest(int now)
    {
        if (decoderVaultState == DecoderVaultQuestState.Completed)
            return;

        if (IsDecoderBlueprintAlreadyObtained())
        {
            decoderVaultState = DecoderVaultQuestState.Completed;
            ch00NextRetryTick = -1;
            return;
        }

        if (decoderVaultState == DecoderVaultQuestState.VaultSpawned)
        {
            if (FindActiveVaultSite() == null)
            {
                activeVaultSiteId = -1;
                if (ch00ChannelUnlocked)
                {
                    decoderVaultState = DecoderVaultQuestState.CooldownRetry;
                    ch00NextRetryTick = now + Ch00RetryCooldownDays * GenDate.TicksPerDay;
                }
                else
                {
                    decoderVaultState = DecoderVaultQuestState.Locked;
                }
            }
            return;
        }

        if (decoderVaultState == DecoderVaultQuestState.SignalActive)
        {
            if (FindUnsolvedCh00Packet() == null)
            {
                if (ch00ChannelUnlocked)
                {
                    decoderVaultState = DecoderVaultQuestState.CooldownRetry;
                    ch00NextRetryTick = now + Ch00RetryCooldownDays * GenDate.TicksPerDay;
                }
                else
                {
                    decoderVaultState = DecoderVaultQuestState.Locked;
                }
            }
            return;
        }

        if (decoderVaultState == DecoderVaultQuestState.CooldownRetry &&
            ch00ChannelUnlocked &&
            ch00NextRetryTick > 0 &&
            now >= ch00NextRetryTick &&
            !LastAutumnCampaign.RebelsAreHostile)
        {
            Thing radio = AvailableRadio();
            if (radio != null && Count(0) < 3)
            {
                SpawnCh00Signal(notify: true);
            }
        }
    }

    internal void DebugResetDecoderVaultState()
    {
        ch00ChannelUnlocked = false;
        decoderVaultState = DecoderVaultQuestState.Locked;
        ch00NextRetryTick = -1;
        activeVaultSiteId = -1;
        decoderVaultAttempts = 0;
    }

    internal InterceptMessage DebugUnlockAndSpawnCh00(bool capture)
    {
        ch00ChannelUnlocked = true;
        ch00NextRetryTick = -1;
        packets.RemoveAll(p => p.channel == 0 && !p.Solved);
        InterceptMessage msg = SpawnCh00Signal(notify: false);
        if (capture)
            msg.MarkCaptured();
        return msg;
    }
}
