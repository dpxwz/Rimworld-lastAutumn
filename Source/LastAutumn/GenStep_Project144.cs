using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_Project144 : GenStep
{
    public override int SeedPart => 14401;

    private static readonly string[] DefenderKindNames =
    {
        "RatkinEliteSoldier",
        "RatkinEliteSoldier",
        "RatkinEliteGuardener",
        "RatkinEliteGuardener",
        "RatkinDefender",
        "RatkinDefender",
        "RatkinDefender",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier",
        "RatkinSoldier"
    };

    public override void Generate(Map map, GenStepParams parms)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        QuestPart_Project144Raid questPart = (map.Parent as Site_Project144)?.FindQuestPart();
        Project144RouteMode routeMode = questPart?.RouteMode ?? Project144RouteMode.RebelAssault;
        Project144EntryVariant entryVariant = questPart?.EntryVariant ?? Project144EntryVariant.EntryB;
        bool spawnEnergyTowerCores = routeMode == Project144RouteMode.RebelAssault ||
                                     routeMode == Project144RouteMode.BetrayKingdom;
        bool spawnDeadMansSwitch = routeMode == Project144RouteMode.RebelAssault;
        IntVec3 center = map.Center;
        Building_Project144EnergyTower energyTower = null;
        var radios = new List<Building_OutpostKingdomRadio>(4);
        var (guardSpawns, patrolPoints) = OutpostStations.Spawn(
            map, LastAutumnDefs.LastAutumn_Project144Prefab, kingdom, thing =>
            {
                if (thing is Building_Project144EnergyTower tower)
                    energyTower = tower;
                if (thing is Building_OutpostKingdomRadio radio)
                    radios.Add(radio);
            }, includeCores: spawnEnergyTowerCores);

        var defenders = new List<Pawn>(15);
        for (int i = 0; i < DefenderKindNames.Length; i++)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(DefenderKindNames[i])
                ?? LastAutumnDefs.RatkinSoldier
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinCombatant")
                ?? LastAutumnDefs.RatkinColonist;

            IntVec3 spawnCell = guardSpawns[i];
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
            {
                CellFinder.TryFindRandomCellNear(center, map, 14,
                    c => c.InBounds(map) && c.Standable(map), out spawnCell);
            }

            var request = new PawnGenerationRequest(
                kind,
                faction: kingdom,
                tile: map.Tile,
                mustBeCapableOfViolence: true,
                allowDowned: false,
                forceGenerateNewPawn: true,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn defender = PawnGenerator.GeneratePawn(request);
            EnsureDefenderArmed(defender);
            GenSpawn.Spawn(defender, spawnCell, map);
            defenders.Add(defender);
        }

        // Equip 1 randomly selected defender with the Dead Man's Switch waist apparel ONLY on B (RebelAssault) route.
        Pawn switchCarrier = null;
        Apparel_DeadMansSwitch deadMansSwitch = null;
        if (spawnDeadMansSwitch && defenders.Count > 0 && LastAutumnDefs.LastAutumn_DeadMansSwitch != null)
        {
            switchCarrier = defenders[Rand.Range(0, defenders.Count)];
            if (switchCarrier.apparel != null)
            {
                // Remove any conflicting waist/belt apparel first so the switch always equips cleanly.
                List<Apparel> worn = switchCarrier.apparel.WornApparel;
                for (int i = worn.Count - 1; i >= 0; i--)
                {
                    Apparel existing = worn[i];
                    if (existing?.def?.apparel?.layers != null &&
                        existing.def.apparel.layers.Contains(ApparelLayerDefOf.Belt))
                    {
                        switchCarrier.apparel.Remove(existing);
                        existing.Destroy(DestroyMode.Vanish);
                    }
                }

                deadMansSwitch = (Apparel_DeadMansSwitch)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_DeadMansSwitch);
                switchCarrier.apparel.Wear(deadMansSwitch, dropReplacedApparel: false, locked: false);
                deadMansSwitch.AssignCarrier(switchCarrier);
            }
        }

        MapComponent_Project144Raid comp = map.GetComponent<MapComponent_Project144Raid>();
        comp?.InitializeCompound(
            routeMode,
            entryVariant,
            kingdom,
            energyTower,
            radios,
            defenders,
            switchCarrier,
            deadMansSwitch,
            patrolPoints);

        if (defenders.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_Project144Defenders(kingdom);
            LordMaker.MakeNewLord(kingdom, lordJob, map, defenders);
        }
    }

    private static void EnsureDefenderArmed(Pawn pawn)
    {
        if (pawn?.equipment == null || pawn.equipment.Primary != null)
            return;

        ThingDef weaponDef = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_BoltActionRifle")
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_LongSword");
        if (weaponDef == null)
            return;

        ThingDef stuff = weaponDef.MadeFromStuff ? ThingDefOf.Steel : null;
        if (ThingMaker.MakeThing(weaponDef, stuff) is ThingWithComps weapon)
            pawn.equipment.AddEquipment(weapon);
    }
}
